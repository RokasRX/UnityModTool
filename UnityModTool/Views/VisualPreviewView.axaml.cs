using System;
using System.ComponentModel;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using AssimpException = Assimp.AssimpException;
using AvaloniaContextMenu = Avalonia.Controls.ContextMenu;
using TKCode.Arc;
using TKCode.Arc.Graphics3D;
using UnityModTool.AssetHandling;
using UnityModTool.ViewModels;

namespace UnityModTool.Views;

public partial class VisualPreviewView : UserControl
{
    private VisualPreviewViewModel? observedViewModel;
    private MeshPreviewModel? meshPreviewModel;
    private Bitmap? textureBitmap;

    public VisualPreviewView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        InitializeMeshViewport();
        DragDrop.AddDragOverHandler(DropTarget, OnModelDragOver);
        DragDrop.AddDropHandler(DropTarget, OnModelDrop);
    }

    private void InitializeMeshViewport()
    {
        var camera = new PerspectiveCamera(35f, 1f, 0.05f, 2000f)
        {
            Position = new Vector3(0f, 0f, 4f)
        };
        MeshViewport.Camera = camera;
        MeshViewport.CameraControls = new OrbitControls(camera)
        {
            EnableDamping = true,
            ZoomToCursor = true
        };
        MeshViewport.Scene = CreateScene(null);
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (observedViewModel is not null)
            observedViewModel.PropertyChanged -= OnViewModelPropertyChanged;

        observedViewModel = DataContext as VisualPreviewViewModel;
        if (observedViewModel is not null)
            observedViewModel.PropertyChanged += OnViewModelPropertyChanged;

        RefreshPreviews();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(VisualPreviewViewModel.PreviewMesh)
            or nameof(VisualPreviewViewModel.PreviewTexture))
            RefreshPreviews();
    }

    private void RefreshPreviews()
    {
        var model = observedViewModel?.PreviewMesh;
        var replacement = model is null ? null : MeshPreviewModelBuilder.Create(model);
        MeshViewport.Scene = CreateScene(replacement?.Model);

        var previousModel = meshPreviewModel;
        meshPreviewModel = replacement;
        previousModel?.Dispose();

        var image = observedViewModel?.PreviewTexture;
        Bitmap? replacementBitmap = null;
        if (image is not null)
            replacementBitmap = CreateBitmap(image);

        TexturePreview.Source = replacementBitmap;
        var previousBitmap = textureBitmap;
        textureBitmap = replacementBitmap;
        previousBitmap?.Dispose();
    }

    private void OnPreviewContextMenuOpened(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not AvaloniaContextMenu menu)
            return;

        menu.Items.Clear();
        if (DataContext is not VisualPreviewViewModel viewModel)
            return;

        if (viewModel.PreviewMesh is not null)
        {
            try
            {
                foreach (var format in viewModel.SupportedMeshExportFormats)
                {
                    var extension = format.FileExtension.TrimStart('.');
                    var label = string.IsNullOrWhiteSpace(format.Description)
                        ? $"Export as {extension.ToUpperInvariant()}"
                        : $"Export as {extension.ToUpperInvariant()} ({format.Description})";
                    AddExportMenuItem(menu, label, format);
                }
            }
            catch (Exception exception) when (exception is AssimpException
                                              or InvalidOperationException
                                              or DllNotFoundException
                                              or BadImageFormatException)
            {
                viewModel.ReportExportError($"Could not list mesh export formats: {exception.Message}");
            }
        }
        else if (viewModel.PreviewTexture is not null)
        {
            AddExportMenuItem(menu, "Export as PNG", new TextureExportMenuOption());
        }
    }

    private void AddExportMenuItem(AvaloniaContextMenu menu, string label, object option)
    {
        var item = new MenuItem { Header = label, Tag = option };
        item.Click += OnExportMenuItemClick;
        menu.Items.Add(item);
    }

    private async void OnExportMenuItemClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (sender is not MenuItem { Tag: var option }
            || option is not (MeshExportFormat or TextureExportMenuOption)
            || DataContext is not VisualPreviewViewModel viewModel)
            return;

        var mesh = option is MeshExportFormat ? viewModel.PreviewMesh : null;
        var texture = option is TextureExportMenuOption ? viewModel.PreviewTexture : null;
        if (mesh is null && texture is null)
            return;

        var extension = option is MeshExportFormat meshFormat
            ? meshFormat.FileExtension.TrimStart('.')
            : "png";
        var fileType = option is MeshExportFormat exportFormat
            ? new FilePickerFileType(string.IsNullOrWhiteSpace(exportFormat.Description)
                ? $".{extension}"
                : exportFormat.Description) { Patterns = [$"*.{extension}"] }
            : new FilePickerFileType("PNG image") { Patterns = ["*.png"] };

        var storageProvider = TopLevel.GetTopLevel(this)?.StorageProvider;
        if (storageProvider is null)
        {
            viewModel.ReportExportError("The save file picker is unavailable.");
            return;
        }

        IStorageFile? destination;
        try
        {
            var startFolder = Path.GetDirectoryName(viewModel.SelectedFilePath ?? string.Empty);
            var suggestedStartLocation = string.IsNullOrEmpty(startFolder)
                ? null
                : await storageProvider.TryGetFolderFromPathAsync(startFolder);

            destination = await storageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = $"Export as {extension.ToUpperInvariant()}",
                SuggestedFileName = $"{viewModel.SelectedComponent?.ComponentType ?? "Asset"}.{extension}",
                SuggestedStartLocation = suggestedStartLocation,
                FileTypeChoices = [fileType]
            });
        }
        catch (Exception exception) when (exception is IOException
                                          or UnauthorizedAccessException
                                          or ArgumentException
                                          or InvalidOperationException)
        {
            viewModel.ReportExportError($"Could not open save dialog: {exception.Message}");
            return;
        }

        if (destination is null)
            return;

        var destinationPath = destination.TryGetLocalPath();
        if (destinationPath is null)
        {
            viewModel.ReportExportError("The selected destination is not a local file path.");
            return;
        }

        if (option is MeshExportFormat format)
        {
            viewModel.ExportMesh(mesh!, format, destinationPath);
            return;
        }

        try
        {
            using var bitmap = CreateBitmap(texture!);
            bitmap.Save(destinationPath, PngBitmapEncoderOptions.Default);
            viewModel.ReportExportSuccess($"Exported texture as .{extension}.");
        }
        catch (Exception exception) when (exception is IOException
                                          or UnauthorizedAccessException
                                          or ArgumentException
                                          or InvalidOperationException
                                          or NotSupportedException
                                          or OverflowException)
        {
            viewModel.ReportExportError($"Could not export texture: {exception.Message}");
        }
    }

    private static WriteableBitmap CreateBitmap(TexturePreviewImage image)
    {
        var bitmap = new WriteableBitmap(
            new PixelSize(image.Width, image.Height),
            new Avalonia.Vector(96, 96),
            PixelFormat.Bgra8888,
            AlphaFormat.Unpremul);
        using var framebuffer = bitmap.Lock();
        var bytesPerRow = checked(image.Width * 4);
        for (var row = 0; row < image.Height; row++)
            Marshal.Copy(image.BgraPixels, row * bytesPerRow, IntPtr.Add(framebuffer.Address, row * framebuffer.RowBytes), bytesPerRow);
        return bitmap;
    }

    private static Scene CreateScene(Mesh? model)
    {
        var scene = new Scene();
        if (model is not null)
            scene.Add(model);

        scene.Add(
            new DirectionalLight(2.2f) { Position = new Vector3(2.5f, 5f, 3.5f) },
            new HemisphereLight(ColorF.FromHex(0xffffff), ColorF.FromHex(0x8a8580), 0.5f));
        return scene;
    }

    private void OnModelDragOver(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        e.DragEffects = files is { Length: 1 }
            && DataContext is VisualPreviewViewModel
                ? DragDropEffects.Copy
                : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnModelDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        if (DataContext is not VisualPreviewViewModel viewModel)
            return;

        var files = e.DataTransfer.TryGetFiles();
        if (files is not { Length: 1 })
        {
            viewModel.ReportImportError("Drop one local model file onto the preview.");
            return;
        }

        var path = files[0].Path?.LocalPath;
        if (string.IsNullOrWhiteSpace(path) || !System.IO.File.Exists(path))
        {
            viewModel.ReportImportError("The dropped item is not an accessible local file.");
            return;
        }

        await viewModel.ImportModelFileAsync(path);
    }

    private sealed record TextureExportMenuOption;
}
