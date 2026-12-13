using System.Collections.ObjectModel;
using System.IO;
using AssetsTools.NET;
using UnityModTool.AssetHandling;
using UnityModTool.Factories;
using UnityModTool.ViewModels;

namespace UnityModTool.Tests;

public sealed class ApplicationWorkflowTests
{
    [Fact]
    public void IsAssetsFileOpened_MatchesTheOriginalPath()
    {
        var originalPath = Path.Combine(Path.GetTempPath(), "source.assets");
        var savedPath = Path.Combine(Path.GetTempPath(), "copy.assets");
        var file = new AssetsFileViewModel(originalPath, null!, null!);
        var files = new ObservableCollection<AssetsFileViewModel> { file };

        Assert.True(AssetFileReader.IsAssetsFileOpened(files, originalPath));

        Assert.False(AssetFileReader.IsAssetsFileOpened(files, savedPath));
    }

    [Fact]
    public void TryOpenAssetsFile_ReturnsNullForMalformedFile()
    {
        using var workspace = new AssetWorkspace();
        var path = Path.Combine(Path.GetTempPath(), $"UnityModTool.Tests.{Guid.NewGuid():N}.assets");
        try
        {
            File.WriteAllText(path, "not a Unity assets file");

            Assert.Null(AssetFileReader.TryOpenAssetsFile(workspace.Manager, path));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void OpenFilesViewModel_DoesNotOpenMissingOrMalformedPaths()
    {
        using var workspace = new AssetWorkspace();
        var viewModel = new OpenFilesViewModel(workspace);
        var missingPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var malformedPath = Path.Combine(Path.GetTempPath(), $"UnityModTool.Tests.{Guid.NewGuid():N}.assets");

        try
        {
            File.WriteAllText(malformedPath, "not a Unity assets file");
            viewModel.OpenFiles([missingPath, malformedPath]);
            viewModel.OpenFiles([missingPath, malformedPath]);

            Assert.Empty(viewModel.Files);
            Assert.Null(viewModel.SelectedFile);
        }
        finally
        {
            File.Delete(malformedPath);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("missing-directory")]
    public void SaveFileAs_ReportsDestinationFailuresAndLeavesCurrentPathUnchanged(string destination)
    {
        using var workspace = new AssetWorkspace();
        var viewModel = new OpenFilesViewModel(workspace);
        var originalPath = Path.Combine(Path.GetTempPath(), "source.assets");
        var file = new AssetsFileViewModel(originalPath, null!, null!);
        var destinationPath = destination.Length == 0
            ? destination
            : Path.Combine(Path.GetTempPath(), $"UnityModTool.Tests.{Guid.NewGuid():N}", destination, "copy.assets");

        viewModel.SaveFileAs(file, destinationPath);

        Assert.True(viewModel.HasSaveError);
        Assert.False(string.IsNullOrWhiteSpace(viewModel.SaveError));
        Assert.Equal(originalPath, file.FilePath);
    }

    [Fact]
    public void JsonPreview_ReportsMissingSelectionInsteadOfApplying()
    {
        using var workspace = new AssetWorkspace();
        var files = new OpenFilesViewModel(workspace);
        var hierarchy = new SceneHierarchyViewModel(workspace, files);
        var preview = new JsonPreviewViewModel(workspace, hierarchy);

        preview.ApplyJsonCommand.Execute(null);

        Assert.Equal("Select a component before applying JSON.", preview.JsonError);
        Assert.True(preview.HasJsonError);
    }

    [Fact]
    public void SceneHierarchy_RejectsComponentActionsWithoutAnActiveAssetFile()
    {
        using var workspace = new AssetWorkspace();
        var files = new OpenFilesViewModel(workspace);
        var hierarchy = new SceneHierarchyViewModel(workspace, files);
        var unrelatedComponent = new ComponentViewModel(new AssetFileInfo());

        hierarchy.ExportComponent(unrelatedComponent, Path.Combine(Path.GetTempPath(), "component.dat"));
        Assert.Equal("The selected component is not part of the active asset file.", hierarchy.ComponentActionError);

        hierarchy.ReplaceComponentData(unrelatedComponent, [1]);
        Assert.Equal("The dropped component is not part of the active asset file.", hierarchy.ComponentActionError);
    }

    [Fact]
    public void DefaultLayoutFactory_CreatesARootLayoutWithItsMainDockAsDefault()
    {
        using var workspace = new AssetWorkspace();
        var layout = new DefaultLayoutFactory(workspace).CreateLayout();
        var defaultDockable = layout.DefaultDockable;

        Assert.False(layout.IsCollapsable);
        Assert.NotNull(defaultDockable);
        Assert.Same(defaultDockable, Assert.Single(layout.VisibleDockables!));
    }

    [Fact]
    public async Task VisualPreview_ReportsInvalidImportTargetAndExportFailures()
    {
        using var workspace = new AssetWorkspace();
        var files = new OpenFilesViewModel(workspace);
        var hierarchy = new SceneHierarchyViewModel(workspace, files);
        var codec = new FailingMeshFormatCodec();
        var preview = new VisualPreviewViewModel(workspace, hierarchy, codec);
        var mesh = new MeshGeometry(
            [System.Numerics.Vector3.Zero, System.Numerics.Vector3.UnitX, System.Numerics.Vector3.UnitY],
            [0, 1, 2],
            [new MeshSubmeshRange(0, 3)]);

        await preview.ImportModelFileAsync("triangle.obj");

        Assert.Equal("Select a Unity Mesh asset before dropping a model file.", preview.StatusMessage);
        Assert.True(preview.HasActionError);
        Assert.False(preview.IsImporting);
        Assert.Equal(0, codec.ImportCalls);

        preview.ExportMesh(mesh, new MeshExportFormat("obj", "Wavefront OBJ", "obj"), "output.obj");

        Assert.Equal("Could not export mesh: export failed", preview.StatusMessage);
        Assert.True(preview.HasActionError);

        preview.ReportExportSuccess("Export complete.");

        Assert.Equal("Export complete.", preview.StatusMessage);
        Assert.False(preview.HasActionError);
        Assert.True(preview.HasStatusInfo);
        Assert.Equal(1, codec.ExportCalls);
    }

    private sealed class FailingMeshFormatCodec : IMeshFormatCodec
    {
        public int ImportCalls { get; private set; }
        public int ExportCalls { get; private set; }

        public IReadOnlyList<MeshExportFormat> GetSupportedExportFormats() => [];

        public MeshGeometry Import(string filePath)
        {
            ImportCalls++;
            throw new IOException("import failed");
        }

        public void Export(MeshGeometry mesh, string filePath, string formatId)
        {
            ExportCalls++;
            throw new IOException("export failed");
        }
    }
}
