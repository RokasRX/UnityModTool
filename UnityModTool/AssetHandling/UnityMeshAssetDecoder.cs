using System;
using System.Buffers.Binary;
using System.IO;
using System.Linq;
using System.Numerics;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace UnityModTool.AssetHandling;

public static class UnityMeshAssetDecoder
{
    private const int PositionChannel = 0;
    private const int NormalChannel = 1;
    private const int FirstTextureCoordinateChannel = 4;

    public static MeshGeometry Decode(
        AssetTypeValueField meshData,
        AssetsFileInstance assetsFileInstance,
        string assetsFilePath)
    {
        ArgumentNullException.ThrowIfNull(meshData);
        ArgumentNullException.ThrowIfNull(assetsFileInstance);
        ArgumentException.ThrowIfNullOrWhiteSpace(assetsFilePath);

        var vertexData = FindChild(meshData, "m_VertexData");
        var vertexBytes = GetByteData(FindChild(vertexData, "m_DataSize"));
        if (vertexBytes.Length == 0)
            vertexBytes = ReadExternalVertexData(
                FindChildOptional(meshData, "m_StreamData"),
                assetsFileInstance,
                assetsFilePath);

        return Decode(meshData, assetsFileInstance.file.Header.Endianness, vertexBytes);
    }

    public static MeshGeometry Decode(AssetTypeValueField meshData, bool bigEndian)
    {
        ArgumentNullException.ThrowIfNull(meshData);
        var vertexData = FindChild(meshData, "m_VertexData");
        return Decode(meshData, bigEndian, GetByteData(FindChild(vertexData, "m_DataSize")));
    }

    private static MeshGeometry Decode(AssetTypeValueField meshData, bool bigEndian, byte[] vertexBytes)
    {
        var compression = FindChildOptional(meshData, "m_MeshCompression");
        if (compression is not null && ReadInteger(compression) != 0)
            throw new NotSupportedException("Compressed Unity meshes cannot be previewed.");
        if (HasNonemptyCollectionData(FindChildOptional(meshData, "m_CompressedMesh")))
            throw new NotSupportedException("Unity meshes with compressed vertex data cannot be previewed.");

        var vertexData = FindChild(meshData, "m_VertexData");
        var vertexCount = ReadInteger(FindChild(vertexData, "m_VertexCount"));
        if (vertexCount <= 0)
            throw new InvalidOperationException("The selected Unity mesh has no vertices.");

        var channels = ReadChannelLayouts(FindChild(vertexData, "m_Channels"));
        var positionLayout = channels.FirstOrDefault(channel => channel.Channel == PositionChannel);
        if (positionLayout is null || positionLayout.Dimension < 3)
            throw new NotSupportedException("The selected Unity mesh has no supported position channel.");

        if (vertexBytes.Length == 0)
            throw new InvalidOperationException("The selected Unity mesh has no inline vertex data.");

        var minimumStride = channels.Max(channel => checked(channel.Offset + GetComponentSize(channel.Format) * channel.Dimension));
        if (vertexBytes.Length % vertexCount != 0)
            throw new NotSupportedException("The selected Unity mesh vertex data size is not divisible by its vertex count.");

        var stride = vertexBytes.Length / vertexCount;
        if (stride < minimumStride)
            throw new NotSupportedException("The selected Unity mesh vertex data is smaller than its declared channel layout.");

        var positions = new Vector3[vertexCount];
        var normalsLayout = channels.FirstOrDefault(channel => channel.Channel == NormalChannel);
        var normals = normalsLayout is { Dimension: >= 3 } ? new Vector3[vertexCount] : null;
        var uvLayout = channels.FirstOrDefault(channel => channel.Channel == FirstTextureCoordinateChannel);
        var uvs = uvLayout is { Dimension: >= 2 } ? new Vector2[vertexCount] : null;
        for (var vertex = 0; vertex < vertexCount; vertex++)
        {
            positions[vertex] = FlipZ(ReadVector3(vertexBytes, vertex, stride, positionLayout, bigEndian));
            if (normals is not null)
                normals[vertex] = FlipZ(ReadVector3(vertexBytes, vertex, stride, normalsLayout!, bigEndian));
            if (uvs is not null)
            {
                var u = ReadComponent(vertexBytes, vertex, stride, uvLayout!, 0, bigEndian);
                var v = ReadComponent(vertexBytes, vertex, stride, uvLayout!, 1, bigEndian);
                uvs[vertex] = new Vector2(u, v);
            }
        }
        if (positions.Any(position => !IsFinite(position))
            || normals?.Any(normal => !IsFinite(normal)) == true
            || uvs?.Any(uv => !float.IsFinite(uv.X) || !float.IsFinite(uv.Y)) == true)
            throw new InvalidOperationException("The selected Unity mesh contains non-finite vertex data.");

        var indexFormat = ReadIntegerOptional(FindChildOptional(meshData, "m_IndexFormat"));
        var indexSize = indexFormat switch
        {
            0 => sizeof(ushort),
            1 => sizeof(uint),
            _ => throw new NotSupportedException($"Unity index format {indexFormat} cannot be previewed.")
        };
        var indexBytes = GetByteData(FindChild(meshData, "m_IndexBuffer"));
        if (indexBytes.Length % indexSize != 0)
            throw new InvalidOperationException("The selected Unity mesh index buffer has an invalid size.");

        var submeshArray = GetArrayField(FindChild(meshData, "m_SubMeshes"));
        if (submeshArray.Children.Count == 0)
            throw new NotSupportedException("The selected Unity mesh has no submeshes.");

        var indices = new System.Collections.Generic.List<int>();
        var submeshes = new System.Collections.Generic.List<MeshSubmeshRange>();
        foreach (var submesh in submeshArray.Children)
        {
            var topology = ReadInteger(FindChild(submesh, "topology"));
            if (topology != 0)
                throw new NotSupportedException("Only triangle Unity mesh submeshes can be previewed.");

            var firstByte = ReadInteger(FindChild(submesh, "firstByte"));
            var indexCount = ReadInteger(FindChild(submesh, "indexCount"));
            var baseVertex = ReadIntegerOptional(FindChildOptional(submesh, "baseVertex"));
            if (firstByte < 0 || firstByte % indexSize != 0 || indexCount < 0 || indexCount % 3 != 0)
                throw new InvalidOperationException("The selected Unity mesh has an invalid triangle submesh range.");
            if (indexCount == 0)
                continue;

            var firstIndexInBuffer = firstByte / indexSize;
            if ((long)firstIndexInBuffer + indexCount > indexBytes.Length / indexSize)
                throw new InvalidOperationException("A Unity mesh submesh references indices outside the index buffer.");

            var rangeStart = indices.Count;
            for (var offset = 0; offset < indexCount; offset += 3)
            {
                var first = ReadIndex(indexBytes, firstIndexInBuffer + offset, indexSize, bigEndian) + baseVertex;
                var second = ReadIndex(indexBytes, firstIndexInBuffer + offset + 1, indexSize, bigEndian) + baseVertex;
                var third = ReadIndex(indexBytes, firstIndexInBuffer + offset + 2, indexSize, bigEndian) + baseVertex;

                if (first < 0 || second < 0 || third < 0
                    || first >= vertexCount || second >= vertexCount || third >= vertexCount)
                    throw new InvalidOperationException("A Unity mesh triangle references a vertex outside the vertex buffer.");

                indices.Add(first);
                indices.Add(third);
                indices.Add(second);
            }

            submeshes.Add(new MeshSubmeshRange(rangeStart, indices.Count - rangeStart));
        }

        if (indices.Count == 0)
            throw new InvalidOperationException("The selected Unity mesh has no triangle indices.");

        return new MeshGeometry(positions, indices.ToArray(), submeshes.ToArray(), normals, TextureCoordinates: uvs);
    }

    private static System.Collections.Generic.List<VertexChannelLayout> ReadChannelLayouts(AssetTypeValueField channelsField)
    {
        var layouts = new System.Collections.Generic.List<VertexChannelLayout>();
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
                throw new NotSupportedException("Unity mesh vertex data using multiple streams cannot be previewed.");
            if (layout.Offset < 0 || layout.Dimension is < 1 or > 4)
                throw new NotSupportedException($"Unity mesh vertex channel {index} has an unsupported layout.");
            _ = GetComponentSize(layout.Format);
            layouts.Add(layout);
        }

        return layouts;
    }

    private static byte[] ReadExternalVertexData(
        AssetTypeValueField? streamData,
        AssetsFileInstance assetsFileInstance,
        string assetsFilePath)
    {
        if (streamData is null)
            throw new InvalidOperationException("The selected Unity mesh has no inline vertex data.");

        var size = ReadInteger(FindChild(streamData, "size"));
        var offset = ReadLongOptional(FindChildOptional(streamData, "offset"));
        var path = FindChild(streamData, "path").Value.AsString;
        if (offset < 0 || size <= 0 || string.IsNullOrWhiteSpace(path))
            throw new InvalidOperationException("The selected Unity mesh has no inline or streamed vertex data.");

        var resourceName = Path.GetFileName(path.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(resourceName))
            throw new InvalidOperationException("The Unity mesh vertex stream has an invalid resource path.");

        if (assetsFileInstance.parentBundle is { } parentBundle)
        {
            var resource = parentBundle.file.BlockAndDirInfo.DirectoryInfos
                .FirstOrDefault(entry => string.Equals(entry.Name, resourceName, StringComparison.Ordinal));
            if (resource is null)
                throw new FileNotFoundException($"The mesh vertex stream '{resourceName}' was not found in the asset bundle.");

            var reader = parentBundle.file.DataReader;
            reader.Position = checked(resource.Offset + offset);
            var bundledData = reader.ReadBytes(size);
            if (bundledData.Length != size)
                throw new EndOfStreamException("The Unity mesh vertex stream ended before all vertex data could be read.");
            return bundledData;
        }

        var resourcePath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(assetsFilePath))!, resourceName);
        using var stream = File.OpenRead(resourcePath);
        if (offset > stream.Length - size)
            throw new InvalidOperationException("The Unity mesh vertex stream range exceeds its resource file.");
        stream.Position = offset;
        var data = new byte[size];
        stream.ReadExactly(data);
        return data;
    }

    private static Vector3 ReadVector3(
        byte[] bytes,
        int vertex,
        int stride,
        VertexChannelLayout layout,
        bool bigEndian)
    {
        return new Vector3(
            ReadComponent(bytes, vertex, stride, layout, 0, bigEndian),
            ReadComponent(bytes, vertex, stride, layout, 1, bigEndian),
            ReadComponent(bytes, vertex, stride, layout, 2, bigEndian));
    }

    private static float ReadComponent(
        byte[] bytes,
        int vertex,
        int stride,
        VertexChannelLayout layout,
        int component,
        bool bigEndian)
    {
        var size = GetComponentSize(layout.Format);
        var offset = checked(vertex * stride + layout.Offset + component * size);
        return layout.Format switch
        {
            0 => BitConverter.Int32BitsToSingle(ReadInt32(bytes, offset, bigEndian)),
            1 => (float)BitConverter.UInt16BitsToHalf(ReadUInt16(bytes, offset, bigEndian)),
            2 => bytes[offset] / (float)byte.MaxValue,
            3 => MathF.Max(unchecked((sbyte)bytes[offset]) / (float)sbyte.MaxValue, -1f),
            4 => ReadUInt16(bytes, offset, bigEndian) / (float)ushort.MaxValue,
            5 => MathF.Max(ReadInt16(bytes, offset, bigEndian) / (float)short.MaxValue, -1f),
            6 => bytes[offset],
            7 => unchecked((sbyte)bytes[offset]),
            8 => ReadUInt16(bytes, offset, bigEndian),
            9 => ReadInt16(bytes, offset, bigEndian),
            10 => ReadUInt32(bytes, offset, bigEndian),
            11 => ReadInt32(bytes, offset, bigEndian),
            _ => throw new NotSupportedException($"Unity vertex format {layout.Format} cannot be previewed.")
        };
    }

    private static int ReadIndex(byte[] data, int index, int indexSize, bool bigEndian)
    {
        var offset = checked(index * indexSize);
        return indexSize == sizeof(ushort)
            ? ReadUInt16(data, offset, bigEndian)
            : checked((int)ReadUInt32(data, offset, bigEndian));
    }

    private static int GetComponentSize(int format)
    {
        return format switch
        {
            0 or 10 or 11 => 4,
            1 or 4 or 5 or 8 or 9 => 2,
            2 or 3 or 6 or 7 => 1,
            _ => throw new NotSupportedException($"Unity vertex format {format} cannot be previewed.")
        };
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

    private static long ReadLongOptional(AssetTypeValueField? field)
    {
        if (field is null)
            return 0;
        return field.TemplateField.ValueType switch
        {
            AssetValueType.Int8 => field.Value.AsSByte,
            AssetValueType.UInt8 => field.Value.AsByte,
            AssetValueType.Int16 => field.Value.AsShort,
            AssetValueType.UInt16 => field.Value.AsUShort,
            AssetValueType.Int32 => field.Value.AsInt,
            AssetValueType.UInt32 => field.Value.AsUInt,
            AssetValueType.Int64 => field.Value.AsLong,
            AssetValueType.UInt64 => checked((long)field.Value.AsULong),
            _ => throw new NotSupportedException($"Field '{field.TemplateField.Name}' is not an integer.")
        };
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

    private static AssetTypeValueField FindChild(AssetTypeValueField parent, string name)
    {
        return FindChildOptional(parent, name)
            ?? throw new InvalidOperationException($"Unity mesh field '{name}' is missing.");
    }

    private static AssetTypeValueField? FindChildOptional(AssetTypeValueField? parent, string name)
    {
        return parent?.Children.FirstOrDefault(child => child.TemplateField.Name == name);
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

    private static Vector3 FlipZ(Vector3 value) => new(value.X, value.Y, -value.Z);

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
    }

    private static ushort ReadUInt16(byte[] data, int offset, bool bigEndian)
    {
        return bigEndian
            ? BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(offset))
            : BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset));
    }

    private static short ReadInt16(byte[] data, int offset, bool bigEndian)
    {
        return bigEndian
            ? BinaryPrimitives.ReadInt16BigEndian(data.AsSpan(offset))
            : BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(offset));
    }

    private static int ReadInt32(byte[] data, int offset, bool bigEndian)
    {
        return bigEndian
            ? BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(offset))
            : BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));
    }

    private static uint ReadUInt32(byte[] data, int offset, bool bigEndian)
    {
        return bigEndian
            ? BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset))
            : BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));
    }

    private sealed record VertexChannelLayout(int Channel, int Stream, int Offset, int Format, int Dimension);
}
