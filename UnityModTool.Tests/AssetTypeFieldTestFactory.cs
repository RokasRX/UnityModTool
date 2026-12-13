using AssetsTools.NET;

namespace UnityModTool.Tests;

internal static class AssetTypeFieldTestFactory
{
    public static AssetTypeValueField Scalar(string name, int value)
    {
        return new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField { Name = name, Type = "int", ValueType = AssetValueType.Int32 },
            Value = new AssetTypeValue(value),
            Children = []
        };
    }

    public static AssetTypeValueField Scalar(string name, float value)
    {
        return new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField { Name = name, Type = "float", ValueType = AssetValueType.Float },
            Value = new AssetTypeValue(value),
            Children = []
        };
    }

    public static AssetTypeValueField Scalar(string name, bool value)
    {
        return new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField { Name = name, Type = "bool", ValueType = AssetValueType.Bool },
            Value = new AssetTypeValue(value),
            Children = []
        };
    }

    public static AssetTypeValueField Scalar(string name, string value)
    {
        return new AssetTypeValueField
        {
            TemplateField = new AssetTypeTemplateField { Name = name, Type = "string", ValueType = AssetValueType.String },
            Value = new AssetTypeValue(value),
            Children = []
        };
    }

    public static AssetTypeValueField Struct(string name, params AssetTypeValueField[] children)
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

    public static AssetTypeValueField Array(
        string name,
        AssetTypeTemplateField elementTemplate,
        params AssetTypeValueField[] elements)
    {
        var arrayTemplate = new AssetTypeTemplateField
        {
            Name = name,
            Type = "Array",
            ValueType = AssetValueType.Array,
            IsArray = true,
            Children =
            [
                new AssetTypeTemplateField { Name = "size", Type = "int", ValueType = AssetValueType.Int32 },
                elementTemplate
            ]
        };

        return new AssetTypeValueField
        {
            TemplateField = arrayTemplate,
            Value = new AssetTypeValue(AssetValueType.Array, new AssetTypeArrayInfo(elements.Length)),
            Children = [.. elements]
        };
    }

    public static AssetTypeValueField ByteArray(string name, byte[] bytes)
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
