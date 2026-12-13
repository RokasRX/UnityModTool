using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using AssetsTools.NET;

namespace UnityModTool.AssetHandling;

public sealed record UnityMeshConversionResult(AssetTypeValueField Data, bool ReplacedCollisionData);

public static class UnityMeshAssetConverter
{
    private const int PositionChannel = 0;
    private const int NormalChannel = 1;
    private const int TangentChannel = 2;
    private const int ColorChannel = 3;
    private const int FirstTextureCoordinateChannel = 4;

    public static UnityMeshConversionResult Convert(
        MeshGeometry geometry,
        AssetTypeValueField originalData,
        bool bigEndian)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(originalData);
        ValidateGeometry(geometry);
        EnsureSupportedMeshData(originalData);

        var replacement = originalData.Clone();
        var vertexData = FindChild(replacement, "m_VertexData");
        var channels = FindChild(vertexData, "m_Channels");
        var channelLayouts = ReadChannelLayouts(channels);
        var positionLayout = channelLayouts.FirstOrDefault(channel => channel.Channel == PositionChannel);
        if (positionLayout is null || positionLayout.Dimension < 3)
            throw new InvalidOperationException("The selected mesh does not have a supported position channel.");

        var minimumStride = GetVertexStride(channelLayouts);
        var existingVertexCount = ReadInteger(FindChild(vertexData, "m_VertexCount"));
        var streamData = FindChildOptional(replacement, "m_StreamData");
        var stride = GetExistingVertexStride(
            GetByteData(FindChild(vertexData, "m_DataSize")).Length,
            ReadIntegerOptional(FindChildOptional(streamData, "size")),
            existingVertexCount,
            minimumStride);
        var packedVertices = PackVertices(geometry, channelLayouts, stride, bigEndian);
        var indices = PackIndices(geometry.Indices, FindChildOptional(replacement, "m_IndexFormat"), bigEndian);

        SetInteger(FindChild(vertexData, "m_VertexCount"), geometry.Positions.Length);
        SetByteData(FindChild(vertexData, "m_DataSize"), packedVertices);
        SetByteData(FindChild(replacement, "m_IndexBuffer"), indices.Bytes);
        if (indices.IndexFormatField is not null)
            SetInteger(indices.IndexFormatField, indices.Format);

        ReplaceSubmeshes(
            FindChild(replacement, "m_SubMeshes"),
            geometry.Submeshes,
            geometry.Positions,
            geometry.Indices.Length,
            indices.BytesPerIndex);
        UpdateBounds(FindChildOptional(replacement, "m_LocalAABB"), geometry.Positions);
        ClearExternalVertexStream(streamData);

        var collisionField = FindChildOptional(replacement, "m_BakedTriangleCollisionMesh");
        var replacedCollisionData = collisionField is not null
            && GetByteData(collisionField).Length > 0;
        if (replacedCollisionData)
            SetByteData(collisionField!, PackTrianglePositions(geometry, bigEndian));

        replacement.WriteToByteArray(bigEndian);
        return new UnityMeshConversionResult(replacement, replacedCollisionData);
    }

    private static void ValidateGeometry(MeshGeometry geometry)
    {
        if (geometry.Positions.Length == 0)
            throw new InvalidOperationException("The imported model contains no vertices.");
        if (geometry.Indices.Length == 0 || geometry.Indices.Length % 3 != 0)
            throw new InvalidOperationException("The imported model must contain triangle indices.");
        if (geometry.Normals is { Length: var normalCount } && normalCount != geometry.Positions.Length
            || geometry.Tangents is { Length: var tangentCount } && tangentCount != geometry.Positions.Length
            || geometry.TextureCoordinates is { Length: var uvCount } && uvCount != geometry.Positions.Length
            || geometry.Colors is { Length: var colorCount } && colorCount != geometry.Positions.Length)
            throw new InvalidOperationException("Imported vertex attributes do not match the vertex count.");

        if (geometry.Indices.Any(index => index < 0 || index >= geometry.Positions.Length))
            throw new InvalidOperationException("The imported model contains an out-of-range vertex index.");
        if (geometry.Positions.Any(position => !IsFinite(position))
            || geometry.Normals?.Any(normal => !IsFinite(normal)) == true
            || geometry.Tangents?.Any(tangent => !IsFinite(tangent)) == true
            || geometry.TextureCoordinates?.Any(uv => !float.IsFinite(uv.X) || !float.IsFinite(uv.Y)) == true
            || geometry.Colors?.Any(color => !IsFinite(color)) == true)
            throw new InvalidOperationException("Imported mesh attributes must contain finite values.");

        var previousIndex = 0;
        foreach (var submesh in geometry.Submeshes)
        {
            if (submesh.FirstIndex != previousIndex
                || submesh.IndexCount <= 0
                || submesh.IndexCount % 3 != 0
                || (long)submesh.FirstIndex + submesh.IndexCount > geometry.Indices.Length)
                throw new InvalidOperationException("The imported model contains an invalid submesh range.");
            previousIndex = submesh.FirstIndex + submesh.IndexCount;
        }
        if (geometry.Submeshes.Length > 0 && previousIndex != geometry.Indices.Length)
            throw new InvalidOperationException("The imported submesh ranges do not cover the index buffer.");
    }

    private static List<VertexChannelLayout> ReadChannelLayouts(AssetTypeValueField channelsField)
    {
        var layouts = new List<VertexChannelLayout>();
        var channelArray = GetArrayField(channelsField);
        for (var index = 0; index < channelArray.Children.Count; index++)
        {
            var channel = channelArray.Children[index];
            var dimension = ReadInteger(FindChild(channel, "dimension"));
            if (dimension == 0)
                continue;

            var layout = new VertexChannelLayout(
                index,
                ReadInteger(FindChild(channel, "stream")),
                ReadInteger(FindChild(channel, "offset")),
                ReadInteger(FindChild(channel, "format")),
                dimension);
            if (layout.Stream != 0)
                throw new NotSupportedException("Mesh vertex data using multiple streams is not supported.");
            if (layout.Offset < 0)
                throw new NotSupportedException($"Vertex channel {index} has a negative byte offset.");
            if (layout.Dimension is < 1 or > 4)
                throw new NotSupportedException($"Vertex channel {index} has unsupported dimension {layout.Dimension}.");
            if (layout.Channel >= 12)
                throw new NotSupportedException("Skinned vertex channels cannot be replaced without matching bone-weight data.");
            _ = GetComponentSize(layout.Format);
            layouts.Add(layout);
        }

        if (layouts.Count == 0)
            throw new InvalidOperationException("The selected mesh has no active vertex channels.");
        return layouts;
    }

    private static void EnsureSupportedMeshData(AssetTypeValueField meshData)
    {
        var compression = FindChildOptional(meshData, "m_MeshCompression");
        if (compression is not null && ReadInteger(compression) != 0)
            throw new NotSupportedException("Compressed Unity meshes cannot be replaced safely.");

        if (HasNonemptyCollectionData(FindChildOptional(meshData, "m_CompressedMesh")))
            throw new NotSupportedException("Meshes with compressed vertex data cannot be replaced safely.");
        if (HasNonemptyCollectionData(FindChildOptional(meshData, "m_Shapes")))
            throw new NotSupportedException("Meshes with blend shapes cannot be replaced safely.");
        if (HasNonemptyCollectionData(FindChildOptional(meshData, "m_Skin"))
            || HasNonemptyCollectionData(FindChildOptional(meshData, "m_BindPose"))
            || HasNonemptyCollectionData(FindChildOptional(meshData, "m_BoneNameHashes")))
            throw new NotSupportedException("Skinned meshes cannot be replaced safely.");
    }

    private static bool HasNonemptyCollectionData(AssetTypeValueField? field)
    {
        if (field is null)
            return false;
        if (field.TemplateField.ValueType == AssetValueType.ByteArray)
            return field.Value.AsByteArray.Length > 0;
        if (field.TemplateField.IsArray)
            return field.Children.Count > 0;
        if (field.TemplateField.Type == "vector"
            && field.Children.Count == 1
            && field.Children[0].TemplateField.IsArray)
            return field.Children[0].Children.Count > 0;

        return field.Children.Any(HasNonemptyCollectionData);
    }

    private static int GetVertexStride(IEnumerable<VertexChannelLayout> layouts)
    {
        return layouts.Max(layout => checked(layout.Offset + GetComponentSize(layout.Format) * layout.Dimension));
    }

    private static int GetExistingVertexStride(int inlineDataSize, int externalDataSize, int vertexCount, int minimumStride)
    {
        if (vertexCount <= 0)
            return minimumStride;

        var dataSize = inlineDataSize > 0 ? inlineDataSize : externalDataSize;
        if (dataSize <= 0)
            return minimumStride;
        if (dataSize % vertexCount != 0)
            throw new NotSupportedException("The selected mesh vertex data size is not divisible by its vertex count.");

        var stride = dataSize / vertexCount;
        if (stride < minimumStride)
            throw new NotSupportedException("The selected mesh vertex data is smaller than its declared channel layout.");
        return stride;
    }

    private static byte[] PackVertices(
        MeshGeometry geometry,
        IReadOnlyList<VertexChannelLayout> layouts,
        int stride,
        bool bigEndian)
    {
        var data = new byte[checked(stride * geometry.Positions.Length)];
        foreach (var layout in layouts)
        {
            if (layout.Channel == PositionChannel && layout.Dimension < 3)
                throw new NotSupportedException("The selected mesh position channel must contain at least three components.");

            for (var vertexIndex = 0; vertexIndex < geometry.Positions.Length; vertexIndex++)
            {
                var attribute = GetAttribute(geometry, layout.Channel, vertexIndex);
                var baseOffset = checked(vertexIndex * stride + layout.Offset);
                for (var component = 0; component < layout.Dimension; component++)
                    WriteComponent(data, baseOffset + component * GetComponentSize(layout.Format), layout.Format, GetComponent(attribute, component), bigEndian);
            }
        }

        return data;
    }

    private static Vector4 GetAttribute(MeshGeometry geometry, int channel, int vertexIndex)
    {
        return channel switch
        {
            PositionChannel => new Vector4(geometry.Positions[vertexIndex], 1f),
            NormalChannel when geometry.Normals is not null => new Vector4(geometry.Normals[vertexIndex], 0f),
            TangentChannel when geometry.Tangents is not null => geometry.Tangents[vertexIndex],
            ColorChannel when geometry.Colors is not null => geometry.Colors[vertexIndex],
            >= FirstTextureCoordinateChannel when channel == FirstTextureCoordinateChannel
                && geometry.TextureCoordinates is not null =>
                    new Vector4(geometry.TextureCoordinates[vertexIndex], 0f, 0f),
            _ => Vector4.Zero
        };
    }

    private static float GetComponent(Vector4 value, int component)
    {
        return component switch
        {
            0 => value.X,
            1 => value.Y,
            2 => value.Z,
            3 => value.W,
            _ => 0f
        };
    }

    private static void WriteComponent(byte[] destination, int offset, int format, float value, bool bigEndian)
    {
        switch (format)
        {
            case 0:
                WriteInt32(destination, offset, BitConverter.SingleToInt32Bits(value), bigEndian);
                break;
            case 1:
                WriteUInt16(destination, offset, (ushort)BitConverter.HalfToUInt16Bits((Half)value), bigEndian);
                break;
            case 2:
                destination[offset] = (byte)MathF.Round(Math.Clamp(value, 0f, 1f) * byte.MaxValue);
                break;
            case 3:
                destination[offset] = unchecked((byte)(sbyte)MathF.Round(Math.Clamp(value, -1f, 1f) * sbyte.MaxValue));
                break;
            case 4:
                WriteUInt16(destination, offset, (ushort)MathF.Round(Math.Clamp(value, 0f, 1f) * ushort.MaxValue), bigEndian);
                break;
            case 5:
                WriteInt16(destination, offset, (short)MathF.Round(Math.Clamp(value, -1f, 1f) * short.MaxValue), bigEndian);
                break;
            case 6:
                destination[offset] = (byte)Math.Clamp(MathF.Round(value), byte.MinValue, byte.MaxValue);
                break;
            case 7:
                destination[offset] = unchecked((byte)(sbyte)Math.Clamp(MathF.Round(value), sbyte.MinValue, sbyte.MaxValue));
                break;
            case 8:
                WriteUInt16(destination, offset, (ushort)Math.Clamp(MathF.Round(value), ushort.MinValue, ushort.MaxValue), bigEndian);
                break;
            case 9:
                WriteInt16(destination, offset, (short)Math.Clamp(MathF.Round(value), short.MinValue, short.MaxValue), bigEndian);
                break;
            case 10:
                WriteUInt32(destination, offset, (uint)Math.Clamp(Math.Round(value), uint.MinValue, uint.MaxValue), bigEndian);
                break;
            case 11:
                WriteInt32(destination, offset, (int)Math.Clamp(Math.Round(value), int.MinValue, int.MaxValue), bigEndian);
                break;
            default:
                throw new NotSupportedException($"Unity vertex format {format} is not supported.");
        }
    }

    private static (byte[] Bytes, int Format, int BytesPerIndex, AssetTypeValueField? IndexFormatField) PackIndices(
        IReadOnlyList<int> sourceIndices,
        AssetTypeValueField? indexFormatField,
        bool bigEndian)
    {
        var maximumIndex = sourceIndices.Max();
        var format = indexFormatField is null ? 0 : ReadInteger(indexFormatField);
        if (format is not (0 or 1))
            throw new NotSupportedException($"Unity index format {format} is not supported.");
        if (maximumIndex > ushort.MaxValue)
        {
            if (indexFormatField is null)
                throw new NotSupportedException("The selected mesh does not support 32-bit indices.");
            format = 1;
        }

        var bytesPerIndex = format == 0 ? sizeof(ushort) : sizeof(uint);
        var bytes = new byte[checked(sourceIndices.Count * bytesPerIndex)];
        for (var index = 0; index < sourceIndices.Count; index++)
        {
            var value = sourceIndices[index];
            if (bytesPerIndex == sizeof(ushort))
                WriteUInt16(bytes, index * bytesPerIndex, checked((ushort)value), bigEndian);
            else
                WriteUInt32(bytes, index * bytesPerIndex, checked((uint)value), bigEndian);
        }

        return (bytes, format, bytesPerIndex, indexFormatField);
    }

    private static void ReplaceSubmeshes(
        AssetTypeValueField submeshesField,
        IReadOnlyList<MeshSubmeshRange> submeshes,
        IReadOnlyList<Vector3> positions,
        int indexCount,
        int bytesPerIndex)
    {
        var submeshesArray = GetArrayField(submeshesField);
        var templates = submeshesArray.Children;
        if (templates.Count == 0)
            throw new NotSupportedException("The selected mesh has no submesh template to preserve.");

        var template = templates[0];
        var ranges = submeshes.Count == 0
            ? [new MeshSubmeshRange(0, indexCount)]
            : submeshes;
        var replacements = new List<AssetTypeValueField>(ranges.Count);
        foreach (var range in ranges)
        {
            var submesh = template.Clone();
            SetIntegerIfPresent(submesh, "firstByte", checked(range.FirstIndex * bytesPerIndex));
            SetIntegerIfPresent(submesh, "indexCount", range.IndexCount);
            SetIntegerIfPresent(submesh, "topology", 0);
            SetIntegerIfPresent(submesh, "baseVertex", 0);
            SetIntegerIfPresent(submesh, "firstVertex", 0);
            SetIntegerIfPresent(submesh, "vertexCount", positions.Count);
            UpdateBounds(FindChildOptional(submesh, "localAABB"), positions);
            replacements.Add(submesh);
        }

        submeshesArray.Value = new AssetTypeValue(AssetValueType.Array, new AssetTypeArrayInfo(replacements.Count));
        submeshesArray.Children.Clear();
        submeshesArray.Children.AddRange(replacements);
    }

    private static void UpdateBounds(AssetTypeValueField? bounds, IReadOnlyList<Vector3> positions)
    {
        if (bounds is null || positions.Count == 0)
            return;

        var minimum = positions[0];
        var maximum = positions[0];
        for (var index = 1; index < positions.Count; index++)
        {
            minimum = Vector3.Min(minimum, positions[index]);
            maximum = Vector3.Max(maximum, positions[index]);
        }

        var center = (minimum + maximum) / 2f;
        var extents = (maximum - minimum) / 2f;
        SetVector3IfPresent(bounds, "m_Center", center);
        SetVector3IfPresent(bounds, "m_Extent", extents);
        SetVector3IfPresent(bounds, "center", center);
        SetVector3IfPresent(bounds, "extent", extents);
    }

    private static byte[] PackTrianglePositions(MeshGeometry geometry, bool bigEndian)
    {
        var bytes = new byte[checked(geometry.Indices.Length * 3 * sizeof(float))];
        var offset = 0;
        foreach (var index in geometry.Indices)
        {
            var position = geometry.Positions[index];
            WriteInt32(bytes, offset, BitConverter.SingleToInt32Bits(position.X), bigEndian);
            WriteInt32(bytes, offset + sizeof(float), BitConverter.SingleToInt32Bits(position.Y), bigEndian);
            WriteInt32(bytes, offset + 2 * sizeof(float), BitConverter.SingleToInt32Bits(position.Z), bigEndian);
            offset += 3 * sizeof(float);
        }

        return bytes;
    }

    private static void ClearExternalVertexStream(AssetTypeValueField? streamData)
    {
        if (streamData is null)
            return;

        SetIntegerIfPresent(streamData, "offset", 0);
        SetIntegerIfPresent(streamData, "size", 0);
        var path = FindChildOptional(streamData, "path");
        if (path?.TemplateField.ValueType == AssetValueType.String)
            path.Value.AsString = string.Empty;
    }

    private static void SetVector3IfPresent(AssetTypeValueField parent, string name, Vector3 value)
    {
        var field = FindChildOptional(parent, name);
        if (field is null)
            return;
        SetFloatIfPresent(field, "x", value.X);
        SetFloatIfPresent(field, "y", value.Y);
        SetFloatIfPresent(field, "z", value.Z);
    }

    private static void SetFloatIfPresent(AssetTypeValueField parent, string name, float value)
    {
        var field = FindChildOptional(parent, name);
        if (field?.TemplateField.ValueType == AssetValueType.Float)
            field.Value.AsFloat = value;
    }

    private static void SetIntegerIfPresent(AssetTypeValueField parent, string name, int value)
    {
        var field = FindChildOptional(parent, name);
        if (field is not null)
            SetInteger(field, value);
    }

    private static void SetInteger(AssetTypeValueField field, int value)
    {
        switch (field.TemplateField.ValueType)
        {
            case AssetValueType.Int8:
                field.Value.AsSByte = checked((sbyte)value);
                break;
            case AssetValueType.UInt8:
                field.Value.AsByte = checked((byte)value);
                break;
            case AssetValueType.Int16:
                field.Value.AsShort = checked((short)value);
                break;
            case AssetValueType.UInt16:
                field.Value.AsUShort = checked((ushort)value);
                break;
            case AssetValueType.Int32:
                field.Value.AsInt = value;
                break;
            case AssetValueType.UInt32:
                field.Value.AsUInt = checked((uint)value);
                break;
            case AssetValueType.Int64:
                field.Value.AsLong = value;
                break;
            case AssetValueType.UInt64:
                field.Value.AsULong = checked((ulong)value);
                break;
            default:
                throw new NotSupportedException($"Field '{field.TemplateField.Name}' is not an integer.");
        }
    }

    private static int ReadInteger(AssetTypeValueField field)
    {
        return field.TemplateField.ValueType switch
        {
            AssetValueType.Int8 => field.Value.AsSByte,
            AssetValueType.UInt8 => field.Value.AsByte,
            AssetValueType.Int16 => field.Value.AsShort,
            AssetValueType.UInt16 => field.Value.AsUShort,
            AssetValueType.Int32 => field.Value.AsInt,
            AssetValueType.UInt32 => checked((int)field.Value.AsUInt),
            AssetValueType.Int64 => checked((int)field.Value.AsLong),
            AssetValueType.UInt64 => checked((int)field.Value.AsULong),
            _ => throw new NotSupportedException($"Field '{field.TemplateField.Name}' is not an integer.")
        };
    }

    private static int ReadIntegerOptional(AssetTypeValueField? field)
    {
        return field is null ? 0 : ReadInteger(field);
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
    }

    private static bool IsFinite(Vector4 value)
    {
        return float.IsFinite(value.X)
            && float.IsFinite(value.Y)
            && float.IsFinite(value.Z)
            && float.IsFinite(value.W);
    }

    private static byte[] GetByteData(AssetTypeValueField field)
    {
        if (field.TemplateField.ValueType == AssetValueType.ByteArray)
            return field.Value.AsByteArray;

        var array = GetArrayField(field);
        if (array.TemplateField.ValueType == AssetValueType.ByteArray)
            return array.Value.AsByteArray;
        if (array.Children.Any(child => child.TemplateField.ValueType is not (AssetValueType.UInt8 or AssetValueType.Int8)))
            throw new NotSupportedException($"Field '{field.TemplateField.Name}' is not a byte array.");
        return array.Children.Select(child => child.TemplateField.ValueType == AssetValueType.UInt8
            ? child.Value.AsByte
            : unchecked((byte)child.Value.AsSByte)).ToArray();
    }

    private static void SetByteData(AssetTypeValueField field, byte[] bytes)
    {
        if (field.TemplateField.ValueType == AssetValueType.ByteArray)
        {
            field.Value.AsByteArray = bytes;
            return;
        }

        var array = GetArrayField(field);
        if (array.TemplateField.ValueType == AssetValueType.ByteArray)
        {
            array.Value.AsByteArray = bytes;
            return;
        }

        var elementTemplate = GetArrayElementTemplate(array, field.TemplateField.Name);
        if (elementTemplate.ValueType is not (AssetValueType.UInt8 or AssetValueType.Int8))
            throw new NotSupportedException($"Field '{field.TemplateField.Name}' is not a byte array.");

        array.Value = new AssetTypeValue(AssetValueType.Array, new AssetTypeArrayInfo(bytes.Length));
        array.Children.Clear();
        foreach (var value in bytes)
        {
            array.Children.Add(new AssetTypeValueField
            {
                TemplateField = elementTemplate,
                Value = elementTemplate.ValueType == AssetValueType.UInt8
                    ? new AssetTypeValue(value)
                    : new AssetTypeValue(unchecked((sbyte)value)),
                Children = []
            });
        }
    }

    private static AssetTypeTemplateField GetArrayElementTemplate(AssetTypeValueField array, string fieldName)
    {
        if (array.TemplateField.Children.Count < 2)
            throw new NotSupportedException($"Field '{fieldName}' has an unsupported array template.");

        return array.TemplateField.Children[^1];
    }

    private static int GetComponentSize(int format)
    {
        return format switch
        {
            0 or 10 or 11 => 4,
            1 or 4 or 5 or 8 or 9 => 2,
            2 or 3 or 6 or 7 => 1,
            _ => throw new NotSupportedException($"Unity vertex format {format} is not supported.")
        };
    }

    private static AssetTypeValueField FindChild(AssetTypeValueField parent, string name)
    {
        return FindChildOptional(parent, name)
            ?? throw new InvalidOperationException($"Unity mesh field '{name}' is missing.");
    }

    private static AssetTypeValueField GetArrayField(AssetTypeValueField field)
    {
        if (field.TemplateField.IsArray)
            return field;

        if (field.TemplateField.Type == "vector"
            && field.Children.Count == 1
            && field.Children[0].TemplateField.IsArray)
            return field.Children[0];

        throw new NotSupportedException($"Unity mesh field '{field.TemplateField.Name}' is not a supported array.");
    }

    private static AssetTypeValueField? FindChildOptional(AssetTypeValueField? parent, string name)
    {
        return parent?.Children.FirstOrDefault(child => child.TemplateField.Name == name);
    }

    private static void WriteInt16(byte[] destination, int offset, short value, bool bigEndian)
    {
        if (bigEndian)
            BinaryPrimitives.WriteInt16BigEndian(destination.AsSpan(offset), value);
        else
            BinaryPrimitives.WriteInt16LittleEndian(destination.AsSpan(offset), value);
    }

    private static void WriteUInt16(byte[] destination, int offset, ushort value, bool bigEndian)
    {
        if (bigEndian)
            BinaryPrimitives.WriteUInt16BigEndian(destination.AsSpan(offset), value);
        else
            BinaryPrimitives.WriteUInt16LittleEndian(destination.AsSpan(offset), value);
    }

    private static void WriteInt32(byte[] destination, int offset, int value, bool bigEndian)
    {
        if (bigEndian)
            BinaryPrimitives.WriteInt32BigEndian(destination.AsSpan(offset), value);
        else
            BinaryPrimitives.WriteInt32LittleEndian(destination.AsSpan(offset), value);
    }

    private static void WriteUInt32(byte[] destination, int offset, uint value, bool bigEndian)
    {
        if (bigEndian)
            BinaryPrimitives.WriteUInt32BigEndian(destination.AsSpan(offset), value);
        else
            BinaryPrimitives.WriteUInt32LittleEndian(destination.AsSpan(offset), value);
    }

    private sealed record VertexChannelLayout(int Channel, int Stream, int Offset, int Format, int Dimension);
}
