using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using AssetsTools.NET;

namespace UnityModTool.AssetHandling;

public static class AssetTypeFieldJsonConverter
{
    private const int MaximumJsonDepth = 64;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        IncludeFields = true,
        WriteIndented = true
    };

    public static string Serialize(AssetTypeValueField field)
    {
        return SerializeField(field).ToJsonString(SerializerOptions);
    }

    public static AssetTypeValueField Deserialize(string json, AssetTypeTemplateField template)
    {
        var node = JsonNode.Parse(
                       json,
                       documentOptions: new JsonDocumentOptions { MaxDepth = MaximumJsonDepth })
            ?? throw new JsonException("The JSON document cannot be null.");
        return DeserializeField(template, node);
    }

    private static JsonNode SerializeField(AssetTypeValueField field)
    {
        var template = field.TemplateField;
        if (template.IsArray)
        {
            if (template.ValueType == AssetValueType.ByteArray)
            {
                var hex = string.Join(
                    " ",
                    field.Value.AsByteArray.Select(value => value.ToString("X2")));
                return JsonValue.Create(hex)!;
            }

            var array = new JsonArray();
            foreach (var child in field.Children)
                array.Add(SerializeField(child));
            return array;
        }

        if (template.ValueType == AssetValueType.None)
        {
            var obj = new JsonObject();
            foreach (var child in field.Children)
                obj.Add(child.TemplateField.Name, SerializeField(child));
            return obj;
        }

        return template.ValueType switch
        {
            AssetValueType.Bool => JsonValue.Create(field.Value.AsBool)!,
            AssetValueType.Int8 => JsonValue.Create(field.Value.AsSByte)!,
            AssetValueType.UInt8 => JsonValue.Create(field.Value.AsByte)!,
            AssetValueType.Int16 => JsonValue.Create(field.Value.AsShort)!,
            AssetValueType.UInt16 => JsonValue.Create(field.Value.AsUShort)!,
            AssetValueType.Int32 => JsonValue.Create(field.Value.AsInt)!,
            AssetValueType.UInt32 => JsonValue.Create(field.Value.AsUInt)!,
            AssetValueType.Int64 => JsonValue.Create(field.Value.AsLong)!,
            AssetValueType.UInt64 => JsonValue.Create(field.Value.AsULong)!,
            AssetValueType.Float => JsonValue.Create(field.Value.AsFloat)!,
            AssetValueType.Double => JsonValue.Create(field.Value.AsDouble)!,
            AssetValueType.String => JsonValue.Create(field.Value.AsString)!,
            AssetValueType.ManagedReferencesRegistry => JsonSerializer.SerializeToNode(
                field.Value.AsManagedReferencesRegistry,
                SerializerOptions)!,
            _ => throw new JsonException($"Unsupported asset field type '{template.Type}'.")
        };
    }

    private static AssetTypeValueField DeserializeField(AssetTypeTemplateField template, JsonNode node)
    {
        var field = new AssetTypeValueField
        {
            TemplateField = template,
            Children = []
        };

        if (template.IsArray)
        {
            if (template.ValueType == AssetValueType.ByteArray)
            {
                field.Value = new AssetTypeValue(AssetValueType.ByteArray, ParseHexBytes(node));
                return field;
            }

            if (node is not JsonArray array)
                throw new JsonException($"Field '{template.Name}' must be a JSON array.");

            var elementTemplate = template.Children[1];
            field.Value = new AssetTypeValue(AssetValueType.Array, new AssetTypeArrayInfo(array.Count));
            foreach (var item in array)
            {
                if (item is null)
                    throw new JsonException($"Array field '{template.Name}' cannot contain null values.");

                field.Children.Add(DeserializeField(elementTemplate, item));
            }

            return field;
        }

        if (template.ValueType == AssetValueType.None)
        {
            if (node is not JsonObject obj)
                throw new JsonException($"Field '{template.Name}' must be a JSON object.");

            var expectedNames = template.Children.Select(child => child.Name).ToArray();
            foreach (var name in expectedNames)
            {
                if (!obj.TryGetPropertyValue(name, out var childNode) || childNode is null)
                    throw new JsonException($"Required field '{name}' is missing or null.");
            }

            var unexpectedName = obj.Select(property => property.Key)
                .FirstOrDefault(name => !expectedNames.Contains(name, StringComparer.Ordinal));
            if (unexpectedName is not null)
                throw new JsonException($"Field '{unexpectedName}' is not part of this component.");

            foreach (var childTemplate in template.Children)
                field.Children.Add(DeserializeField(childTemplate, obj[childTemplate.Name]!));

            return field;
        }

        field.Value = template.ValueType switch
        {
            AssetValueType.Bool => new AssetTypeValue(ReadValue<bool>(node)),
            AssetValueType.Int8 => new AssetTypeValue(ReadValue<sbyte>(node)),
            AssetValueType.UInt8 => new AssetTypeValue(ReadValue<byte>(node)),
            AssetValueType.Int16 => new AssetTypeValue(ReadValue<short>(node)),
            AssetValueType.UInt16 => new AssetTypeValue(ReadValue<ushort>(node)),
            AssetValueType.Int32 => new AssetTypeValue(ReadValue<int>(node)),
            AssetValueType.UInt32 => new AssetTypeValue(ReadValue<uint>(node)),
            AssetValueType.Int64 => new AssetTypeValue(ReadValue<long>(node)),
            AssetValueType.UInt64 => new AssetTypeValue(ReadValue<ulong>(node)),
            AssetValueType.Float => new AssetTypeValue(ReadValue<float>(node)),
            AssetValueType.Double => new AssetTypeValue(ReadValue<double>(node)),
            AssetValueType.String => new AssetTypeValue(ReadValue<string>(node)),
            AssetValueType.ManagedReferencesRegistry => new AssetTypeValue(
                JsonSerializer.Deserialize<ManagedReferencesRegistry>(
                    node.ToJsonString(),
                    SerializerOptions)),
            _ => throw new JsonException($"Unsupported asset field type '{template.Type}'.")
        };

        return field;
    }

    private static T ReadValue<T>(JsonNode node)
    {
        return JsonSerializer.Deserialize<T>(node.ToJsonString(), SerializerOptions)
            ?? throw new JsonException($"Expected a {typeof(T).Name} JSON value.");
    }

    private static byte[] ParseHexBytes(JsonNode node)
    {
        var hex = ReadValue<string>(node);
        var bytes = hex.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var result = new byte[bytes.Length];
        for (var index = 0; index < bytes.Length; index++)
        {
            if (bytes[index].Length != 2
                || !byte.TryParse(bytes[index], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out result[index]))
                throw new JsonException("TypelessData must contain space-separated, two-character hex bytes.");
        }

        return result;
    }
}
