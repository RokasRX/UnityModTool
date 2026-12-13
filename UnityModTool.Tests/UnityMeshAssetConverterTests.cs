using System;
using System.Linq;
using System.Numerics;
using AssetsTools.NET;
using UnityModTool.AssetHandling;

namespace UnityModTool.Tests;

public sealed class UnityMeshAssetConverterTests
{
    [Fact]
    public void Convert_PreservesChannelsZeroFillsMissingAttributesAndReplacesCollisionTriangles()
    {
        var original = CreateMeshField(includeCollisionData: true, indexFormat: 0);
        var geometry = new MeshGeometry(
            [new Vector3(1f, 2f, 3f), new Vector3(4f, 5f, 6f), new Vector3(7f, 8f, 9f)],
            [0, 1, 2],
            [new MeshSubmeshRange(0, 3)]);

        var result = UnityMeshAssetConverter.Convert(geometry, original, bigEndian: false);
        var convertedVertexData = Child(Child(result.Data, "m_VertexData"), "m_DataSize").Value.AsByteArray;
        var convertedIndices = Bytes(Child(result.Data, "m_IndexBuffer"));
        var collisionBytes = Child(result.Data, "m_BakedTriangleCollisionMesh").Value.AsByteArray;

        Assert.Equal(72, convertedVertexData.Length);
        Assert.Equal(0, BitConverter.ToInt32(convertedVertexData, 12));
        Assert.Equal(0, BitConverter.ToInt32(convertedVertexData, 16));
        Assert.Equal(0, BitConverter.ToInt32(convertedVertexData, 20));
        Assert.Equal(new byte[] { 0, 0, 1, 0, 2, 0 }, convertedIndices);
        Assert.Equal(36, collisionBytes.Length);
        Assert.Equal(1f, BitConverter.ToSingle(collisionBytes, 0));
        Assert.Equal(2f, BitConverter.ToSingle(collisionBytes, sizeof(float)));
        Assert.Equal(3f, BitConverter.ToSingle(collisionBytes, 2 * sizeof(float)));
        Assert.True(result.ReplacedCollisionData);
        Assert.Equal(2, Child(Child(Child(result.Data, "m_VertexData"), "m_Channels"), "Array").Children.Count);
        Assert.NotEmpty(result.Data.WriteToByteArray(bigEndian: false));
    }

    [Fact]
    public void Convert_PreservesExistingVertexStridePadding()
    {
        var original = CreateMeshField(includeCollisionData: false, indexFormat: 0);
        Child(Child(original, "m_VertexData"), "m_DataSize").Value.AsByteArray = new byte[84];
        var geometry = new MeshGeometry(
            [Vector3.Zero, Vector3.UnitX, Vector3.UnitY],
            [0, 1, 2],
            [new MeshSubmeshRange(0, 3)]);

        var result = UnityMeshAssetConverter.Convert(geometry, original, bigEndian: false);

        Assert.Equal(84, Child(Child(result.Data, "m_VertexData"), "m_DataSize").Value.AsByteArray.Length);
    }

    [Fact]
    public void Convert_HandlesUInt64ExternalStreamOffsetAndSize()
    {
        var original = CreateMeshField(includeCollisionData: false, indexFormat: 0);
        original.Children.Add(Struct("m_StreamData",
        [
            Scalar("offset", 1UL << 40),
            Scalar("size", 72UL),
            String("path", "mesh.resS")
        ]));
        var geometry = new MeshGeometry(
            [Vector3.Zero, Vector3.UnitX, Vector3.UnitY],
            [0, 1, 2],
            [new MeshSubmeshRange(0, 3)]);

        var result = UnityMeshAssetConverter.Convert(geometry, original, bigEndian: false);
        var streamData = Child(result.Data, "m_StreamData");

        Assert.Equal(0UL, Child(streamData, "offset").Value.AsULong);
        Assert.Equal(0UL, Child(streamData, "size").Value.AsULong);
        Assert.Equal(string.Empty, Child(streamData, "path").Value.AsString);
        Assert.Equal(72, Child(Child(result.Data, "m_VertexData"), "m_DataSize").Value.AsByteArray.Length);
    }

    [Fact]
    public void Convert_SerializesVectorWrappedTypelessIndexBuffer()
    {
        var original = CreateMeshField(includeCollisionData: false, indexFormat: 0);
        var indexBufferIndex = original.Children.FindIndex(child => child.TemplateField.Name == "m_IndexBuffer");
        original.Children[indexBufferIndex] = WrappedByteArray("m_IndexBuffer", []);
        var geometry = new MeshGeometry(
            [Vector3.Zero, Vector3.UnitX, Vector3.UnitY],
            [0, 1, 2],
            [new MeshSubmeshRange(0, 3)]);

        var result = UnityMeshAssetConverter.Convert(geometry, original, bigEndian: false);
        var wrapped = Child(result.Data, "m_IndexBuffer");

        Assert.Equal(new byte[] { 0, 0, 1, 0, 2, 0 }, Child(wrapped, "Array").Value.AsByteArray);
        Assert.NotEmpty(result.Data.WriteToByteArray(bigEndian: false));
    }

    [Fact]
    public void Convert_UpgradesTo32BitIndicesWhenTheVertexIndexRequiresIt()
    {
        var original = CreateMeshField(includeCollisionData: false, indexFormat: 0);
        var positions = new Vector3[ushort.MaxValue + 2];
        var geometry = new MeshGeometry(
            positions,
            [0, ushort.MaxValue + 1, 0],
            [new MeshSubmeshRange(0, 3)]);

        var result = UnityMeshAssetConverter.Convert(geometry, original, bigEndian: false);

        Assert.Equal(1, Child(result.Data, "m_IndexFormat").Value.AsInt);
        Assert.Equal(12, Bytes(Child(result.Data, "m_IndexBuffer")).Length);
        Assert.False(result.ReplacedCollisionData);
    }

    [Fact]
    public void Convert_LeavesOriginalFieldUnmodifiedWhenItFailsValidation()
    {
        var original = CreateMeshField(includeCollisionData: false, indexFormat: 0);
        var invalidGeometry = new MeshGeometry(
            [Vector3.Zero, Vector3.UnitX, Vector3.UnitY],
            [0, 1, 7],
            [new MeshSubmeshRange(0, 3)]);

        Assert.Throws<InvalidOperationException>(
            () => UnityMeshAssetConverter.Convert(invalidGeometry, original, bigEndian: false));
        Assert.Empty(Bytes(Child(original, "m_IndexBuffer")));
    }

    [Fact]
    public void Convert_RejectsMeshesWithBlendShapeData()
    {
        var original = CreateMeshField(includeCollisionData: false, indexFormat: 0);
        original.Children.Add(Vector("m_Shapes", [Struct("Shape", [])]));
        var geometry = new MeshGeometry(
            [Vector3.Zero, Vector3.UnitX, Vector3.UnitY],
            [0, 1, 2],
            [new MeshSubmeshRange(0, 3)]);

        Assert.Throws<NotSupportedException>(
            () => UnityMeshAssetConverter.Convert(geometry, original, bigEndian: false));
    }

    private static AssetTypeValueField CreateMeshField(bool includeCollisionData, int indexFormat)
    {
        var positionChannel = Struct("Channel",
        [
            Scalar("stream", (byte)0),
            Scalar("offset", (byte)0),
            Scalar("format", (byte)0),
            Scalar("dimension", (byte)3)
        ]);
        var normalChannel = Struct("Channel",
        [
            Scalar("stream", (byte)0),
            Scalar("offset", (byte)12),
            Scalar("format", (byte)0),
            Scalar("dimension", (byte)3)
        ]);

        var vertexChannels = Vector("m_Channels", [positionChannel, normalChannel]);
        var vertexData = Struct("m_VertexData",
        [
            Scalar("m_VertexCount", 3U),
            vertexChannels,
            ByteArray("m_DataSize", [])
        ]);

        var submesh = Struct("SubMesh",
        [
            Scalar("firstByte", 0U),
            Scalar("indexCount", 3U),
            Scalar("topology", 0),
            Scalar("baseVertex", 0U),
            Scalar("firstVertex", 0U),
            Scalar("vertexCount", 3U),
            Struct("localAABB",
            [
                Struct("m_Center", [Scalar("x", 0f), Scalar("y", 0f), Scalar("z", 0f)]),
                Struct("m_Extent", [Scalar("x", 0f), Scalar("y", 0f), Scalar("z", 0f)])
            ])
        ]);

        var meshFields = new System.Collections.Generic.List<AssetTypeValueField>
        {
            vertexData,
            ByteVector("m_IndexBuffer", []),
            Scalar("m_IndexFormat", indexFormat),
            Vector("m_SubMeshes", [submesh]),
            Struct("m_LocalAABB",
            [
                Struct("m_Center", [Scalar("x", 0f), Scalar("y", 0f), Scalar("z", 0f)]),
                Struct("m_Extent", [Scalar("x", 0f), Scalar("y", 0f), Scalar("z", 0f)])
            ])
        };
        if (includeCollisionData)
            meshFields.Add(ByteArray("m_BakedTriangleCollisionMesh", [1, 2, 3]));

        return Struct("Mesh", meshFields.ToArray());
    }

    private static AssetTypeValueField Vector(string name, AssetTypeValueField[] entries)
    {
        var itemTemplate = entries[0].TemplateField;
        var arrayTemplate = new AssetTypeTemplateField
        {
            Name = "Array",
            Type = "Array",
            ValueType = AssetValueType.Array,
            IsArray = true,
            Children =
            [
                new AssetTypeTemplateField
                {
                    Name = "size",
                    Type = "int",
                    ValueType = AssetValueType.Int32
                },
                itemTemplate
            ]
        };
        var arrayField = new AssetTypeValueField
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
            Children = [arrayField]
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
            TemplateField = new AssetTypeTemplateField
            {
                Name = name,
                Type = "int",
                ValueType = AssetValueType.Int32
            },
            Value = new AssetTypeValue(value),
            Children = []
        };
    }

    private static AssetTypeValueField Scalar(string name, float value)
    {
        return new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField
            {
                Name = name,
                Type = "float",
                ValueType = AssetValueType.Float
            },
            Value = new AssetTypeValue(value),
            Children = []
        };
    }

    private static AssetTypeValueField Scalar(string name, ulong value)
    {
        return new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField
            {
                Name = name,
                Type = "UInt64",
                ValueType = AssetValueType.UInt64
            },
            Value = new AssetTypeValue(value),
            Children = []
        };
    }

    private static AssetTypeValueField Scalar(string name, uint value)
    {
        return new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField
            {
                Name = name,
                Type = "UInt32",
                ValueType = AssetValueType.UInt32
            },
            Value = new AssetTypeValue(value),
            Children = []
        };
    }

    private static AssetTypeValueField Scalar(string name, byte value)
    {
        return new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField
            {
                Name = name,
                Type = "UInt8",
                ValueType = AssetValueType.UInt8
            },
            Value = new AssetTypeValue(value),
            Children = []
        };
    }

    private static AssetTypeValueField String(string name, string value)
    {
        return new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField
            {
                Name = name,
                Type = "string",
                ValueType = AssetValueType.String
            },
            Value = new AssetTypeValue(value),
            Children = []
        };
    }

    private static AssetTypeValueField ByteArray(string name, byte[] value)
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
            Value = new AssetTypeValue(AssetValueType.ByteArray, value),
            Children = []
        };
    }

    private static AssetTypeValueField WrappedByteArray(string name, byte[] value)
    {
        var arrayTemplate = new AssetTypeTemplateField
        {
            Name = "Array",
            Type = "TypelessData",
            ValueType = AssetValueType.ByteArray,
            IsArray = true
        };
        var arrayField = new AssetTypeValueField
        {
            TemplateField = arrayTemplate,
            Value = new AssetTypeValue(value, asString: false),
            Children = []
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
            Children = [arrayField]
        };
    }

    private static AssetTypeValueField ByteVector(string name, byte[] values)
    {
        var element = new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField
            {
                Name = "data",
                Type = "UInt8",
                ValueType = AssetValueType.UInt8
            },
            Value = new AssetTypeValue((byte)0),
            Children = []
        };
        var vector = Vector(name, [element]);
        var array = Child(vector, "Array");
        array.Value = new AssetTypeValue(AssetValueType.Array, new AssetTypeArrayInfo(values.Length));
        array.Children.Clear();
        foreach (var value in values)
        {
            array.Children.Add(new AssetTypeValueField
            {
                TemplateField = element.TemplateField,
                Value = new AssetTypeValue(value),
                Children = []
            });
        }

        return vector;
    }

    private static byte[] Bytes(AssetTypeValueField field)
    {
        return field.TemplateField.ValueType == AssetValueType.ByteArray
            ? field.Value.AsByteArray
            : Child(field, "Array").Children.Select(item => item.TemplateField.ValueType == AssetValueType.UInt8
                ? item.Value.AsByte
                : unchecked((byte)item.Value.AsSByte)).ToArray();
    }

    private static AssetTypeValueField Child(AssetTypeValueField field, string name)
    {
        return field.Children.First(child => child.TemplateField.Name == name);
    }
}
