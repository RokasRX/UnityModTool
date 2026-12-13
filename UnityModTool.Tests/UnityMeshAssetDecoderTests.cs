using System;
using System.Linq;
using System.Numerics;
using AssetsTools.NET;
using UnityModTool.AssetHandling;

namespace UnityModTool.Tests;

public sealed class UnityMeshAssetDecoderTests
{
    [Fact]
    public void Decode_ReadsInlineVerticesAndTriangleIndices()
    {
        var mesh = CreateMeshField(
            EncodeFloats(
                [1f, 2f, 3f, 0f, 0f, 1f,
                 4f, 5f, 6f, 0f, 1f, 0f,
                 7f, 8f, 9f, 1f, 0f, 0f]),
            [0, 1, 2]);

        var geometry = UnityMeshAssetDecoder.Decode(mesh, bigEndian: false);

        Assert.Equal([new Vector3(1f, 2f, -3f), new Vector3(4f, 5f, -6f), new Vector3(7f, 8f, -9f)], geometry.Positions);
        Assert.Equal(
            [new Vector3(0f, 0f, -1f), new Vector3(0f, 1f, 0f), new Vector3(1f, 0f, 0f)],
            geometry.Normals!);
        Assert.Equal([0, 2, 1], geometry.Indices);
        Assert.Equal([new MeshSubmeshRange(0, 3)], geometry.Submeshes);
    }

    [Fact]
    public void Decode_ReadsBigEndianVertexAndIndexData()
    {
        var mesh = CreateMeshField(
            EncodeFloats(
                [1f, 2f, 3f, 0f, 0f, 1f,
                 4f, 5f, 6f, 0f, 1f, 0f,
                 7f, 8f, 9f, 1f, 0f, 0f],
                bigEndian: true),
            [0, 1, 2],
            bigEndian: true);

        var geometry = UnityMeshAssetDecoder.Decode(mesh, bigEndian: true);

        Assert.Equal(new Vector3(1f, 2f, -3f), geometry.Positions[0]);
        Assert.Equal([0, 2, 1], geometry.Indices);
    }

    [Fact]
    public void Decode_RejectsNonTriangleSubmeshes()
    {
        var mesh = CreateMeshField(
            EncodeFloats(new float[18]),
            [0, 1, 2],
            topology: 1);

        Assert.Throws<NotSupportedException>(() => UnityMeshAssetDecoder.Decode(mesh, bigEndian: false));
    }

    [Fact]
    public void MeshPreviewModelBuilder_CreatesAnOrbitableModelFromDecodedGeometry()
    {
        var geometry = new MeshGeometry(
            [Vector3.Zero, Vector3.UnitX, Vector3.UnitY],
            [0, 1, 2],
            [new MeshSubmeshRange(0, 3)]);

        using var model = MeshPreviewModelBuilder.Create(geometry);

        Assert.NotNull(model.Model);
    }

    private static AssetTypeValueField CreateMeshField(byte[] vertexData, ushort[] indices, int topology = 0, bool bigEndian = false)
    {
        var positionChannel = Channel(0);
        var normalChannel = Channel(12);
        var vertexDataField = Struct("m_VertexData",
        [
            Scalar("m_VertexCount", 3U),
            Vector("m_Channels", [positionChannel, normalChannel]),
            ByteArray("m_DataSize", vertexData)
        ]);
        var submesh = Struct("SubMesh",
        [
            Scalar("firstByte", 0U),
            Scalar("indexCount", 3U),
            Scalar("topology", topology),
            Scalar("baseVertex", 0U)
        ]);
        var indexBytes = new byte[indices.Length * sizeof(ushort)];
        for (var index = 0; index < indices.Length; index++)
        {
            var value = indices[index];
            if (bigEndian)
            {
                indexBytes[index * 2] = (byte)(value >> 8);
                indexBytes[index * 2 + 1] = (byte)value;
            }
            else
            {
                indexBytes[index * 2] = (byte)value;
                indexBytes[index * 2 + 1] = (byte)(value >> 8);
            }
        }

        return Struct("Mesh",
        [
            vertexDataField,
            ByteArray("m_IndexBuffer", indexBytes),
            Scalar("m_IndexFormat", 0),
            Vector("m_SubMeshes", [submesh])
        ]);
    }

    private static AssetTypeValueField Channel(byte offset)
    {
        return Struct("Channel",
        [
            Scalar("stream", (byte)0),
            Scalar("offset", offset),
            Scalar("format", (byte)0),
            Scalar("dimension", (byte)3)
        ]);
    }

    private static byte[] EncodeFloats(float[] values, bool bigEndian = false)
    {
        var bytes = new byte[values.Length * sizeof(float)];
        for (var index = 0; index < values.Length; index++)
        {
            var encoded = BitConverter.GetBytes(values[index]);
            if (bigEndian)
                Array.Reverse(encoded);
            encoded.CopyTo(bytes, index * sizeof(float));
        }

        return bytes;
    }

    private static AssetTypeValueField Vector(string name, AssetTypeValueField[] entries)
    {
        var arrayTemplate = new AssetTypeTemplateField
        {
            Name = "Array",
            Type = "Array",
            ValueType = AssetValueType.Array,
            IsArray = true,
            Children =
            [
                new AssetTypeTemplateField { Name = "size", Type = "int", ValueType = AssetValueType.Int32 },
                entries[0].TemplateField
            ]
        };
        var array = new AssetTypeValueField
        {
            TemplateField = arrayTemplate,
            Value = new AssetTypeValue(AssetValueType.Array, new AssetTypeArrayInfo(entries.Length)),
            Children = [.. entries]
        };
        return new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField
            {
                Name = name,
                Type = "vector",
                ValueType = AssetValueType.None,
                Children = [arrayTemplate]
            },
            Value = new AssetTypeValue(AssetValueType.None),
            Children = [array]
        };
    }

    private static AssetTypeValueField Struct(string name, AssetTypeValueField[] children)
    {
        return new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField
            {
                Name = name,
                Type = "Base",
                ValueType = AssetValueType.None,
                Children = [.. children.Select(child => child.TemplateField)]
            },
            Value = new AssetTypeValue(AssetValueType.None),
            Children = [.. children]
        };
    }

    private static AssetTypeValueField Scalar(string name, int value)
    {
        return new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField { Name = name, Type = "int", ValueType = AssetValueType.Int32 },
            Value = new AssetTypeValue(value),
            Children = []
        };
    }

    private static AssetTypeValueField Scalar(string name, uint value)
    {
        return new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField { Name = name, Type = "UInt32", ValueType = AssetValueType.UInt32 },
            Value = new AssetTypeValue(value),
            Children = []
        };
    }

    private static AssetTypeValueField Scalar(string name, byte value)
    {
        return new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField { Name = name, Type = "UInt8", ValueType = AssetValueType.UInt8 },
            Value = new AssetTypeValue(value),
            Children = []
        };
    }

    private static AssetTypeValueField ByteArray(string name, byte[] bytes)
    {
        return new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField
            {
                Name = name,
                Type = "TypelessData",
                ValueType = AssetValueType.ByteArray,
                IsArray = true
            },
            Value = new AssetTypeValue(AssetValueType.ByteArray, bytes),
            Children = []
        };
    }
}
