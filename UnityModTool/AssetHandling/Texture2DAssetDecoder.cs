using System;
using System.IO;
using System.Linq;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using AssetsTools.NET.Texture;

namespace UnityModTool.AssetHandling;

public sealed record TexturePreviewImage(int Width, int Height, byte[] BgraPixels);

public static class Texture2DAssetDecoder
{
    public static TexturePreviewImage Decode(
        AssetTypeValueField textureData,
        AssetsFileInstance assetsFileInstance,
        string assetsFilePath)
    {
        ArgumentNullException.ThrowIfNull(textureData);
        ArgumentNullException.ThrowIfNull(assetsFileInstance);
        ArgumentException.ThrowIfNullOrWhiteSpace(assetsFilePath);

        var texture = ReadTextureFile(textureData);
        var encodedData = texture.pictureData;
        if (encodedData.Length == 0)
            encodedData = ReadStreamData(texture.m_StreamData, assetsFileInstance, assetsFilePath);
        if (encodedData.Length == 0)
            throw new InvalidOperationException("The selected Texture2D has no readable image data.");

        return Decode(texture, encodedData);
    }

    public static TexturePreviewImage Decode(AssetTypeValueField textureData, byte[] encodedData)
    {
        ArgumentNullException.ThrowIfNull(textureData);
        ArgumentNullException.ThrowIfNull(encodedData);
        var texture = ReadTextureFile(textureData);
        return Decode(texture, encodedData.Length == 0 ? texture.pictureData : encodedData);
    }

    public static TexturePreviewImage Decode(TextureFile texture, byte[] encodedData)
    {
        ArgumentNullException.ThrowIfNull(texture);
        ArgumentNullException.ThrowIfNull(encodedData);
        if (texture.m_Width <= 0 || texture.m_Height <= 0)
            throw new InvalidOperationException("The selected Texture2D has invalid dimensions.");

        var pixelCount = checked(texture.m_Width * texture.m_Height);
        byte[] bgraPixels;
        try
        {
            bgraPixels = texture.DecodeTextureRaw(encodedData);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new NotSupportedException(
                $"Texture2D format {texture.m_TextureFormat} could not be decoded at {texture.m_Width}x{texture.m_Height}.",
                exception);
        }
        if (bgraPixels is not { Length: > 0 })
            throw new NotSupportedException($"The selected Texture2D format ({texture.m_TextureFormat}) cannot be decoded.");
        if (bgraPixels.Length != checked(pixelCount * 4))
            throw new InvalidOperationException("The decoded Texture2D pixel data does not match its dimensions.");

        var topDownPixels = new byte[bgraPixels.Length];
        var bytesPerRow = checked(texture.m_Width * 4);
        for (var row = 0; row < texture.m_Height; row++)
        {
            Buffer.BlockCopy(
                bgraPixels,
                row * bytesPerRow,
                topDownPixels,
                (texture.m_Height - row - 1) * bytesPerRow,
                bytesPerRow);
        }

        return new TexturePreviewImage(texture.m_Width, texture.m_Height, topDownPixels);
    }

    private static TextureFile ReadTextureFile(AssetTypeValueField textureData)
    {
        try
        {
            return TextureFile.ReadTextureFile(textureData);
        }
        catch (NullReferenceException)
        {
            // The library helper assumes optional serialized fields are present.
            return ReadTextureFields(textureData);
        }
    }

    private static TextureFile ReadTextureFields(AssetTypeValueField textureData)
    {
        return new TextureFile
        {
            m_Width = ReadInteger(FindChild(textureData, "m_Width")),
            m_Height = ReadInteger(FindChild(textureData, "m_Height")),
            m_TextureFormat = ReadInteger(FindChild(textureData, "m_TextureFormat")),
            pictureData = ReadByteData(
                FindChildOptional(textureData, "image data")
                ?? FindChildOptional(textureData, "m_ImageData")),
            m_StreamData = ReadStreamInfo(FindChildOptional(textureData, "m_StreamData"))
        };
    }

    private static TextureFile.StreamingInfo ReadStreamInfo(AssetTypeValueField? streamData)
    {
        if (streamData is null || streamData.IsDummy)
            return new TextureFile.StreamingInfo { path = string.Empty };

        var path = FindChildOptional(streamData, "path");
        return new TextureFile.StreamingInfo
        {
            offset = ReadUnsignedLongOptional(FindChildOptional(streamData, "offset")),
            size = checked((uint)ReadIntegerOptional(FindChildOptional(streamData, "size"))),
            path = path is null || path.IsDummy ? string.Empty : path.Value.AsString ?? string.Empty
        };
    }

    private static byte[] ReadByteData(AssetTypeValueField? field)
    {
        if (field is null || field.IsDummy)
            return [];
        if (field.TemplateField.ValueType == AssetValueType.ByteArray)
            return field.Value.AsByteArray ?? [];
        if (!field.TemplateField.IsArray && field.TemplateField.Type != "vector")
            throw new NotSupportedException($"Texture image data field '{field.TemplateField.Name}' is not a byte array.");

        var array = GetArrayField(field);
        if (array.TemplateField.ValueType == AssetValueType.ByteArray)
            return array.Value.AsByteArray ?? [];
        if (array.Children.Any(child => child.TemplateField.ValueType is not (AssetValueType.UInt8 or AssetValueType.Int8)))
            throw new NotSupportedException($"Texture image data field '{field.TemplateField.Name}' contains non-byte values.");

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
        throw new NotSupportedException($"Texture field '{field.TemplateField.Name}' is not a supported array.");
    }

    private static AssetTypeValueField FindChild(AssetTypeValueField parent, string name)
    {
        return FindChildOptional(parent, name)
            ?? throw new InvalidOperationException($"Texture2D field '{name}' is missing.");
    }

    private static AssetTypeValueField? FindChildOptional(AssetTypeValueField? parent, string name)
    {
        return parent?.Children.FirstOrDefault(child => child.TemplateField.Name == name);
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
            _ => throw new NotSupportedException($"Texture2D field '{field.TemplateField.Name}' is not an integer.")
        };
    }

    private static int ReadIntegerOptional(AssetTypeValueField? field)
    {
        return field is null || field.IsDummy ? 0 : ReadInteger(field);
    }

    private static ulong ReadUnsignedLongOptional(AssetTypeValueField? field)
    {
        if (field is null || field.IsDummy)
            return 0;
        return field.TemplateField.ValueType switch
        {
            AssetValueType.Int8 => checked((ulong)field.Value.AsSByte),
            AssetValueType.UInt8 => field.Value.AsByte,
            AssetValueType.Int16 => checked((ulong)field.Value.AsShort),
            AssetValueType.UInt16 => field.Value.AsUShort,
            AssetValueType.Int32 => checked((ulong)field.Value.AsInt),
            AssetValueType.UInt32 => field.Value.AsUInt,
            AssetValueType.Int64 => checked((ulong)field.Value.AsLong),
            AssetValueType.UInt64 => field.Value.AsULong,
            _ => throw new NotSupportedException($"Texture2D field '{field.TemplateField.Name}' is not an integer.")
        };
    }

    private static byte[] ReadStreamData(
        TextureFile.StreamingInfo streamInfo,
        AssetsFileInstance assetsFileInstance,
        string assetsFilePath)
    {
        if (streamInfo.size == 0 || string.IsNullOrWhiteSpace(streamInfo.path))
            return [];

        var resourceName = Path.GetFileName(streamInfo.path.Replace('\\', '/'));
        if (string.IsNullOrWhiteSpace(resourceName))
            throw new InvalidOperationException("The Texture2D stream has an invalid resource path.");

        if (assetsFileInstance.parentBundle is { } parentBundle)
        {
            var resource = parentBundle.file.BlockAndDirInfo.DirectoryInfos
                .FirstOrDefault(entry => string.Equals(entry.Name, resourceName, StringComparison.Ordinal));
            if (resource is null)
                throw new FileNotFoundException($"The Texture2D stream '{resourceName}' was not found in the asset bundle.");
            if (resource.DecompressedSize < 0
                || streamInfo.offset + streamInfo.size > (ulong)resource.DecompressedSize)
                throw new InvalidOperationException("The Texture2D stream range exceeds its bundle resource.");

            var reader = parentBundle.file.DataReader;
            reader.Position = checked(resource.Offset + (long)streamInfo.offset);
            var bundledData = reader.ReadBytes(checked((int)streamInfo.size));
            if (bundledData.Length != streamInfo.size)
                throw new EndOfStreamException("The Texture2D stream ended before all image data could be read.");
            return bundledData;
        }

        var relativePath = streamInfo.path.StartsWith("archive:/", StringComparison.Ordinal)
            ? resourceName
            : streamInfo.path;
        var resourcePath = Path.IsPathRooted(relativePath)
            ? relativePath
            : Path.Combine(Path.GetDirectoryName(Path.GetFullPath(assetsFilePath))!, relativePath);
        using var stream = File.OpenRead(resourcePath);
        if (streamInfo.offset + streamInfo.size > (ulong)stream.Length)
            throw new InvalidOperationException("The Texture2D stream range exceeds its resource file.");

        stream.Position = checked((long)streamInfo.offset);
        var data = new byte[checked((int)streamInfo.size)];
        stream.ReadExactly(data);
        return data;
    }

}
