using AssetsTools.NET;
using UnityModTool.ViewModels;

namespace UnityModTool.Tests;

public sealed class PropertyViewModelTests
{
    [Fact]
    public void NumberValue_UpdatesFieldAndSavesOnlyForValidWholeNumbers()
    {
        var saves = 0;
        var field = AssetTypeFieldTestFactory.Scalar("count", 4);
        var property = new PropertyViewModel("count", field, () => saves++);

        property.NumberValue = 8;

        Assert.Equal(8, field.Value.AsInt);
        Assert.Equal(1, saves);
        Assert.Null(property.ValidationMessage);

        property.NumberValue = 8.5m;

        Assert.Equal(8, field.Value.AsInt);
        Assert.Equal(1, saves);
        Assert.Equal("Enter a whole number in the supported range.", property.ValidationMessage);
        Assert.Equal(8m, property.NumberValue);
    }

    [Fact]
    public void NumberValue_RejectsValuesOutsideTheRepresentableRange()
    {
        var field = AssetTypeFieldTestFactory.Scalar("count", 4);
        var property = new PropertyViewModel("count", field, () => { });

        property.NumberValue = (decimal)int.MaxValue + 1;

        Assert.Equal(4, field.Value.AsInt);
        Assert.Equal(4m, property.NumberValue);
        Assert.NotNull(property.ValidationMessage);
    }

    [Fact]
    public void TextValue_UsesInvariantFloatingPointParsingAndReportsInvalidInput()
    {
        var previousCulture = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture =
                System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
            var saves = 0;
            var field = AssetTypeFieldTestFactory.Scalar("weight", 2f);
            var property = new PropertyViewModel("weight", field, () => saves++);

            property.TextValue = "1.5";

            Assert.Equal(1.5f, field.Value.AsFloat);
            Assert.Equal(1, saves);
            Assert.Null(property.ValidationMessage);

            property.TextValue = "not-a-number";

            Assert.Equal(1.5f, field.Value.AsFloat);
            Assert.Equal(1, saves);
            Assert.Equal("Enter a valid number.", property.ValidationMessage);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Fact]
    public void BooleanAndStringEdits_UpdateValuesAndInvokeSave()
    {
        var saves = 0;
        var enabled = AssetTypeFieldTestFactory.Scalar("enabled", false);
        var label = AssetTypeFieldTestFactory.Scalar("label", "before");
        var booleanProperty = new PropertyViewModel("enabled", enabled, () => saves++);
        var textProperty = new PropertyViewModel("label", label, () => saves++);

        booleanProperty.BooleanValue = true;
        textProperty.TextValue = "after";

        Assert.True(enabled.Value.AsBool);
        Assert.Equal("after", label.Value.AsString);
        Assert.Equal(2, saves);
    }

    [Fact]
    public void ArrayActions_KeepFieldValuesCountAndDisplayedIndicesInSync()
    {
        var saves = 0;
        var first = AssetTypeFieldTestFactory.Scalar("item", 5);
        var array = AssetTypeFieldTestFactory.Array("items", first.TemplateField, first);
        var property = new PropertyViewModel("items", array, () => saves++);

        Assert.Equal(1, property.ArrayCount);
        Assert.Equal("[0]", property.Children[0].Name);
        Assert.True(property.Children[^1].IsArrayAction);

        property.Children[^1].ActionCommand!.Execute(null);

        Assert.Equal(2, array.Children.Count);
        Assert.Equal(2, array.Value.AsArray.size);
        Assert.Equal("[1]", property.Children[1].Name);
        Assert.Equal(0, array.Children[1].Value.AsInt);
        Assert.Equal(1, saves);

        property.Children[0].ActionCommand!.Execute(null);

        Assert.Single(array.Children);
        Assert.Equal(1, array.Value.AsArray.size);
        Assert.Equal("[0]", property.Children[0].Name);
        Assert.True(property.Children[^1].IsArrayAction);
        Assert.Equal(2, saves);
    }

    [Fact]
    public void ByteArrayPreview_ImportsBytesAndClearsPriorImportError()
    {
        var saves = 0;
        var field = AssetTypeFieldTestFactory.ByteArray("data", [0x01]);
        var property = new PropertyViewModel("data", field, () => saves++);
        var preview = property.Children.Single();

        Assert.True(preview.CanImportByteArray);
        Assert.Equal("01", preview.DisplayValue);
        preview.SetImportError("read failed");
        Assert.Equal("read failed", preview.ValidationMessage);

        preview.ImportByteArray([0xAB, 0xCD]);

        Assert.Equal(new byte[] { 0xAB, 0xCD }, field.Value.AsByteArray);
        Assert.Equal("AB CD", preview.DisplayValue);
        Assert.Null(preview.ValidationMessage);
        Assert.Equal(2, property.ArrayCount);
        Assert.Equal(1, saves);
    }

    [Fact]
    public void ImportByteArray_RejectsNonPreviewProperties()
    {
        var property = new PropertyViewModel("value", AssetTypeFieldTestFactory.Scalar("value", 1), () => { });

        Assert.Throws<InvalidOperationException>(() => property.ImportByteArray([1]));
    }
}
