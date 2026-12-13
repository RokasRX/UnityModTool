using System.Linq;
using AssetsTools.NET;
using AssetsTools.NET.Texture;
using UnityModTool.AssetHandling;

namespace UnityModTool.Tests;

public sealed class Texture2DAssetDecoderTests
{
    [Fact]
    public void Decode_ReturnsBgraPixelsWithoutEncodingAnImageFile()
    {
        var texture = new TextureFile
        {
            m_Width = 1,
            m_Height = 1,
            m_TextureFormat = (int)TextureFormat.RGBA32
        };

        var image = Texture2DAssetDecoder.Decode(texture, [10, 20, 30, 40]);

        Assert.Equal(1, image.Width);
        Assert.Equal(1, image.Height);
        Assert.Equal([30, 20, 10, 40], image.BgraPixels);
    }

    [Fact]
    public void Decode_FlipsUnityTextureRowsVertically()
    {
        var texture = new TextureFile
        {
            m_Width = 1,
            m_Height = 2,
            m_TextureFormat = (int)TextureFormat.RGBA32
        };

        var image = Texture2DAssetDecoder.Decode(
            texture,
            [10, 20, 30, 40, 50, 60, 70, 80]);

        Assert.Equal([70, 60, 50, 80, 30, 20, 10, 40], image.BgraPixels);
    }

    [Fact]
    public void Decode_RejectsInvalidTextureDimensions()
    {
        var texture = new TextureFile
        {
            m_Width = 0,
            m_Height = 1,
            m_TextureFormat = (int)TextureFormat.RGBA32
        };

        Assert.Throws<InvalidOperationException>(() => Texture2DAssetDecoder.Decode(texture, [10, 20, 30, 40]));
    }

    [Fact]
    public void Decode_ReadsInlineImageWithoutOptionalStreamMetadata()
    {
        var texture = Struct("Texture2D",
        [
            Scalar("m_Width", 1),
            Scalar("m_Height", 1),
            Scalar("m_TextureFormat", (int)TextureFormat.RGBA32),
            ByteArray("image data", [10, 20, 30, 40])
        ]);

        var image = Texture2DAssetDecoder.Decode(texture, []);

        Assert.Equal(1, image.Width);
        Assert.Equal(1, image.Height);
        Assert.Equal([30, 20, 10, 40], image.BgraPixels);
    }

    [Fact]
    public void Decode_ReadsInlineImageWithStreamMetadataMissingItsPath()
    {
        var texture = Struct("Texture2D",
        [
            Scalar("m_Width", 1),
            Scalar("m_Height", 1),
            Scalar("m_TextureFormat", (int)TextureFormat.RGBA32),
            ByteArray("image data", [10, 20, 30, 40]),
            Struct("m_StreamData", [Scalar("offset", 0), Scalar("size", 0)])
        ]);

        var image = Texture2DAssetDecoder.Decode(texture, []);

        Assert.Equal([30, 20, 10, 40], image.BgraPixels);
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
}
