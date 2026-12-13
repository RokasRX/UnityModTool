using AssetsTools.NET;
using UnityModTool.ViewModels;

namespace UnityModTool.Tests;

public sealed class ComponentViewModelTests
{
    [Fact]
    public void ReplaceData_MarksComponentModifiedAndNotifiesListeners()
    {
        var component = new ComponentViewModel(new AssetFileInfo());
        var changedEvents = 0;
        var replacedEvents = 0;
        component.DataChanged += (_, _) => changedEvents++;
        component.DataReplaced += (_, _) => replacedEvents++;
        component.SetData(AssetTypeFieldTestFactory.Struct(
            "Root",
            AssetTypeFieldTestFactory.Scalar("value", 1)));

        component.ReplaceData(AssetTypeFieldTestFactory.Struct(
            "Root",
            AssetTypeFieldTestFactory.Scalar("value", 2)));

        Assert.True(component.IsModified);
        Assert.EndsWith(" *", component.Name);
        Assert.Equal(1, changedEvents);
        Assert.Equal(1, replacedEvents);

        component.MarkSaved();

        Assert.False(component.IsModified);
        Assert.False(component.Name.EndsWith(" *", StringComparison.Ordinal));
    }

    [Fact]
    public void MarkModified_WithoutLoadedDataStillMarksTheComponentDirty()
    {
        var component = new ComponentViewModel(new AssetFileInfo());
        var changedEvents = 0;
        component.DataChanged += (_, _) => changedEvents++;

        component.MarkModified();

        Assert.True(component.IsModified);
        Assert.Equal(1, changedEvents);
    }

    [Fact]
    public void Name_UsesNonEmptyMNameAndFallsBackToComponentType()
    {
        var component = new ComponentViewModel(new AssetFileInfo());
        var componentType = component.ComponentType;

        component.SetData(AssetTypeFieldTestFactory.Struct(
            "Root",
            AssetTypeFieldTestFactory.Scalar("m_Name", "Player")));

        Assert.Equal("Player", component.Name);

        component.SetData(AssetTypeFieldTestFactory.Struct(
            "Root",
            AssetTypeFieldTestFactory.Scalar("m_Name", "")));

        Assert.Equal(componentType, component.Name);
    }

    [Fact]
    public void Name_UpdatesWhenMNameChangesAfterTheComponentIsModified()
    {
        var component = new ComponentViewModel(new AssetFileInfo());
        var name = AssetTypeFieldTestFactory.Scalar("m_Name", "Player");
        component.SetData(AssetTypeFieldTestFactory.Struct("Root", name));
        component.MarkModified();

        name.Value.AsString = "Enemy";
        component.MarkModified();

        Assert.Equal("Enemy *", component.Name);
    }
}
