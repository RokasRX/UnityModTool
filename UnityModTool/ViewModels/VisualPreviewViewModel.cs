using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Assimp;
using Dock.Model.Mvvm.Controls;
using UnityModTool.AssetHandling;

namespace UnityModTool.ViewModels;

public sealed class VisualPreviewViewModel : Tool
{
    private readonly AssetWorkspace _assetWorkspace;
    private readonly SceneHierarchyViewModel _sceneHierarchyViewModel;
    private readonly IMeshFormatCodec _meshFormatCodec;
    private ComponentViewModel? selectedComponent;
    private ComponentViewModel? observedComponent;
    private string statusMessage = string.Empty;
    private string? previewMessage;
    private MeshGeometry? previewMesh;
    private TexturePreviewImage? previewTexture;
    private bool isImporting;
    private bool hasActionError;

    public ComponentViewModel? SelectedComponent
    {
        get => selectedComponent;
        private set
        {
            if (SetProperty(ref selectedComponent, value))
            {
                UpdateStatus();
            }
        }
    }

    public MeshGeometry? PreviewMesh
    {
        get => previewMesh;
        private set
        {
            if (SetProperty(ref previewMesh, value))
                OnPropertyChanged(nameof(IsMeshPreview));
        }
    }

    public bool IsMeshPreview => PreviewMesh is not null;

    public TexturePreviewImage? PreviewTexture
    {
        get => previewTexture;
        private set
        {
            if (SetProperty(ref previewTexture, value))
                OnPropertyChanged(nameof(IsTexturePreview));
        }
    }

    public bool IsTexturePreview => PreviewTexture is not null;

    public string? SelectedFilePath => _sceneHierarchyViewModel.SelectedFile?.FilePath;

    public IReadOnlyList<MeshExportFormat> SupportedMeshExportFormats => _meshFormatCodec.GetSupportedExportFormats();

    public string? PreviewMessage
    {
        get => previewMessage;
        private set
        {
            if (SetProperty(ref previewMessage, value))
                OnPropertyChanged(nameof(HasPreviewMessage));
        }
    }

    public bool HasPreviewMessage => !string.IsNullOrWhiteSpace(PreviewMessage);

    public bool IsImporting
    {
        get => isImporting;
        private set => SetProperty(ref isImporting, value);
    }

    public string StatusMessage
    {
        get => statusMessage;
        private set
        {
            if (SetProperty(ref statusMessage, value))
            {
                OnPropertyChanged(nameof(HasStatusMessage));
                OnPropertyChanged(nameof(HasStatusInfo));
            }
        }
    }

    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(StatusMessage);
    public bool HasStatusInfo => HasStatusMessage && !HasActionError;

    public bool HasActionError
    {
        get => hasActionError;
        private set
        {
            if (SetProperty(ref hasActionError, value))
                OnPropertyChanged(nameof(HasStatusInfo));
        }
    }

    public VisualPreviewViewModel(
        AssetWorkspace assetWorkspace,
        SceneHierarchyViewModel sceneHierarchyViewModel,
        IMeshFormatCodec meshFormatCodec)
    {
        _assetWorkspace = assetWorkspace;
        _sceneHierarchyViewModel = sceneHierarchyViewModel;
        _meshFormatCodec = meshFormatCodec;
        _sceneHierarchyViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SceneHierarchyViewModel.SelectedComponent)
                || e.PropertyName == nameof(SceneHierarchyViewModel.SelectedFile))
            {
                if (observedComponent is not null)
                    observedComponent.DataChanged -= OnSelectedComponentDataChanged;

                HasActionError = false;
                SelectedComponent = _sceneHierarchyViewModel.SelectedComponent;
                observedComponent = SelectedComponent;
                if (observedComponent is not null)
                    observedComponent.DataChanged += OnSelectedComponentDataChanged;
                UpdateStatus();
                RefreshPreview();
            }
        };

        SelectedComponent = _sceneHierarchyViewModel.SelectedComponent;
        observedComponent = SelectedComponent;
        if (observedComponent is not null)
            observedComponent.DataChanged += OnSelectedComponentDataChanged;
        UpdateStatus();
        RefreshPreview();
    }

    public void ReportImportError(string message)
    {
        StatusMessage = message;
        HasActionError = true;
    }

    public void ReportExportError(string message)
    {
        StatusMessage = message;
        HasActionError = true;
    }

    public void ReportExportSuccess(string message)
    {
        HasActionError = false;
        StatusMessage = message;
    }

    public void ExportMesh(MeshGeometry mesh, MeshExportFormat format, string destinationPath)
    {
        try
        {
            _meshFormatCodec.Export(mesh, destinationPath, format.FormatId);
            ReportExportSuccess($"Exported mesh as .{format.FileExtension}.");
        }
        catch (Exception exception) when (exception is AssimpException
                                          or IOException
                                          or UnauthorizedAccessException
                                          or ArgumentException
                                          or InvalidOperationException
                                          or NotSupportedException
                                          or OverflowException
                                          or DllNotFoundException
                                          or BadImageFormatException)
        {
            ReportExportError($"Could not export mesh: {exception.Message}");
        }
    }

    private void OnSelectedComponentDataChanged(object? sender, EventArgs e)
    {
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        PreviewMesh = null;
        PreviewTexture = null;
        PreviewMessage = null;

        if (SelectedComponent is not { } component
            || _sceneHierarchyViewModel.SelectedFile is not { } file)
            return;

        try
        {
            switch (component.ComponentType)
            {
                case "Mesh":
                    PreviewMesh = UnityMeshAssetDecoder.Decode(
                        component.GetData(_assetWorkspace.Manager, file.AssetsFileInstance),
                        file.AssetsFileInstance,
                        file.FilePath);
                    break;
                case "Texture2D":
                    PreviewTexture = Texture2DAssetDecoder.Decode(
                        component.GetData(_assetWorkspace.Manager, file.AssetsFileInstance),
                        file.AssetsFileInstance,
                        file.FilePath);
                    break;
                default:
                    PreviewMessage = "Preview not available.";
                    break;
            }
        }
        catch (Exception exception) when (exception is IOException
                                          or UnauthorizedAccessException
                                          or ArgumentException
                                          or InvalidOperationException
                                          or NotSupportedException
                                          or OverflowException
                                          or InvalidCastException
                                          or IndexOutOfRangeException
                                          or NullReferenceException
                                          or FormatException)
        {
            PreviewMessage = $"Could not preview asset: {exception.Message}";
        }
    }

    public async Task ImportModelFileAsync(string path)
    {
        var targetComponent = SelectedComponent;
        var targetFile = _sceneHierarchyViewModel.SelectedFile;
        if (targetComponent is null || targetFile is null || targetComponent.ComponentType != "Mesh")
        {
            ReportImportError("Select a Unity Mesh asset before dropping a model file.");
            return;
        }

        if (IsImporting)
            return;

        IsImporting = true;
        HasActionError = false;
        StatusMessage = $"Importing {Path.GetFileName(path)}...";

        try
        {
            var geometry = await Task.Run(() => _meshFormatCodec.Import(path));
            if (!ReferenceEquals(_sceneHierarchyViewModel.SelectedComponent, targetComponent)
                || !ReferenceEquals(_sceneHierarchyViewModel.SelectedFile, targetFile))
            {
                ReportImportError("The selected asset changed while the model was importing. Select the target Mesh and try again.");
                return;
            }

            var originalData = targetComponent.GetData(_assetWorkspace.Manager, targetFile.AssetsFileInstance);
            var conversion = UnityMeshAssetConverter.Convert(
                geometry,
                originalData,
                targetFile.AssetsFileInstance.file.Header.Endianness);
            targetComponent.ReplaceData(conversion.Data);

            HasActionError = false;
            StatusMessage = conversion.ReplacedCollisionData
                ? $"Imported {Path.GetFileName(path)}. Triangle position bytes replaced the existing baked collision data; the game may require cooked collision data."
                : $"Imported {Path.GetFileName(path)}.";
        }
        catch (Exception exception) when (exception is AssimpException
                                          or IOException
                                          or UnauthorizedAccessException
                                          or ArgumentException
                                          or InvalidOperationException
                                          or NotSupportedException
                                          or OverflowException
                                          or InvalidCastException
                                          or DllNotFoundException
                                          or BadImageFormatException)
        {
            ReportImportError($"Could not import model: {exception.Message}");
        }
        finally
        {
            IsImporting = false;
        }
    }

    private void UpdateStatus()
    {
        if (HasActionError || IsImporting)
            return;

        StatusMessage = string.Empty;
    }
}
