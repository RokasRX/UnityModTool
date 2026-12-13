using System.Text.Json;
using AssetsTools.NET;
using UnityModTool.AssetHandling;

namespace UnityModTool.Tests;

public sealed class AssetTypeFieldJsonConverterTests
{
    [Fact]
    public void SerializeAndDeserialize_PreservesNestedFieldsAndArrayValues()
    {
        var value = AssetTypeFieldTestFactory.Struct(
            "Root",
            AssetTypeFieldTestFactory.Scalar("enabled", true),
            AssetTypeFieldTestFactory.Scalar("count", 12),
            AssetTypeFieldTestFactory.Scalar("label", "asset"),
            AssetTypeFieldTestFactory.Scalar("weight", 1.25f),
            AssetTypeFieldTestFactory.Struct(
                "nested",
                AssetTypeFieldTestFactory.Scalar("value", 7)),
            AssetTypeFieldTestFactory.Array(
                "items",
                new AssetTypeTemplateField { Name = "data", Type = "int", ValueType = AssetValueType.Int32 },
                AssetTypeFieldTestFactory.Scalar("data", 3),
                AssetTypeFieldTestFactory.Scalar("data", 9)));

        var json = AssetTypeFieldJsonConverter.Serialize(value);
        var deserialized = AssetTypeFieldJsonConverter.Deserialize(json, value.TemplateField);

        Assert.True(deserialized.Children[0].Value.AsBool);
        Assert.Equal(12, deserialized.Children[1].Value.AsInt);
        Assert.Equal("asset", deserialized.Children[2].Value.AsString);
        Assert.Equal(1.25f, deserialized.Children[3].Value.AsFloat);
        Assert.Equal(7, deserialized.Children[4].Children[0].Value.AsInt);
        Assert.Equal([3, 9], deserialized.Children[5].Children.Select(item => item.Value.AsInt));
        Assert.Equal(2, deserialized.Children[5].Value.AsArray.size);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"enabled\":true,\"count\":1,\"label\":\"x\",\"weight\":1,\"nested\":{\"value\":2},\"items\":[null]}")]
    public void Deserialize_RejectsMalformedJsonAndNullArrayItems(string json)
    {
        var template = CreateRootTemplate();

        Assert.ThrowsAny<JsonException>(() => AssetTypeFieldJsonConverter.Deserialize(json, template));
    }

    [Fact]
    public void Deserialize_RejectsMissingAndUnexpectedFields()
    {
        var template = CreateRootTemplate();

        var missingField = Assert.ThrowsAny<JsonException>(() =>
            AssetTypeFieldJsonConverter.Deserialize("{\"enabled\":true}", template));
        var extraField = Assert.ThrowsAny<JsonException>(() =>
            AssetTypeFieldJsonConverter.Deserialize(
                "{\"enabled\":true,\"count\":1,\"label\":\"x\",\"weight\":1,\"nested\":{\"value\":2},\"items\":[],\"extra\":0}",
                template));

        Assert.Contains("Required field", missingField.Message);
        Assert.Contains("not part of this component", extraField.Message);
    }

    [Fact]
    public void Deserialize_RejectsIncorrectScalarTypesAndExcessiveDepth()
    {
        var template = CreateRootTemplate();
        const string wrongScalar =
            "{\"enabled\":\"yes\",\"count\":1,\"label\":\"x\",\"weight\":1,\"nested\":{\"value\":2},\"items\":[]}";
        var excessiveDepth = new string('[', 65) + new string(']', 65);

        Assert.ThrowsAny<JsonException>(() => AssetTypeFieldJsonConverter.Deserialize(wrongScalar, template));
        Assert.ThrowsAny<JsonException>(() => AssetTypeFieldJsonConverter.Deserialize(excessiveDepth, template));
    }

    [Fact]
    public void SerializeAndDeserialize_UsesSpaceSeparatedHexForByteArrays()
    {
        var field = AssetTypeFieldTestFactory.ByteArray("data", [0, 15, 255]);

        var json = AssetTypeFieldJsonConverter.Serialize(field);
        var restored = AssetTypeFieldJsonConverter.Deserialize(json, field.TemplateField);

        Assert.Equal("\"00 0F FF\"", json);
        Assert.Equal(new byte[] { 0, 15, 255 }, restored.Value.AsByteArray);
    }

    [Theory]
    [InlineData("\"A\"")]
    [InlineData("\"0G\"")]
    [InlineData("\"00 1\"")]
    [InlineData("[]")]
    public void Deserialize_RejectsInvalidByteArrayHex(string json)
    {
        var template = AssetTypeFieldTestFactory.ByteArray("data", []).TemplateField;

        Assert.ThrowsAny<JsonException>(() => AssetTypeFieldJsonConverter.Deserialize(json, template));
    }

    [Fact]
    public void Deserialize_AllowsEmptyByteArray()
    {
        var template = AssetTypeFieldTestFactory.ByteArray("data", []).TemplateField;

        var restored = AssetTypeFieldJsonConverter.Deserialize("\"\"", template);

        Assert.Empty(restored.Value.AsByteArray);
    }

    private static AssetTypeTemplateField CreateRootTemplate()
    {
        return AssetTypeFieldTestFactory.Struct(
            "Root",
            AssetTypeFieldTestFactory.Scalar("enabled", true),
            AssetTypeFieldTestFactory.Scalar("count", 1),
            AssetTypeFieldTestFactory.Scalar("label", "x"),
            AssetTypeFieldTestFactory.Scalar("weight", 1f),
            AssetTypeFieldTestFactory.Struct("nested", AssetTypeFieldTestFactory.Scalar("value", 2)),
            AssetTypeFieldTestFactory.Array(
                "items",
                new AssetTypeTemplateField { Name = "data", Type = "int", ValueType = AssetValueType.Int32 }))
            .TemplateField;
    }
}
