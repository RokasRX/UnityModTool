using System;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Dock.Model.Mvvm.Controls;
using UnityModTool.AssetHandling;

namespace UnityModTool.ViewModels;

public sealed partial class JsonPreviewViewModel : Tool
{
    private readonly AssetWorkspace _assetWorkspace;
    private readonly SceneHierarchyViewModel _sceneHierarchyViewModel;
    private string? lastAppliedJsonText;

    [ObservableProperty]
    private ComponentViewModel? selectedComponent;

    [ObservableProperty]
    private string jsonText = string.Empty;

    [ObservableProperty]
    private bool autoApply;

    private string? jsonError;

    public string? JsonError
    {
        get => jsonError;
        private set
        {
            if (SetProperty(ref jsonError, value))
                OnPropertyChanged(nameof(HasJsonError));
        }
    }

    public bool HasJsonError => JsonError is not null;
    public bool HasSelectedComponent => SelectedComponent is not null;

    public JsonPreviewViewModel(AssetWorkspace assetWorkspace, SceneHierarchyViewModel sceneHierarchyViewModel)
    {
        _assetWorkspace = assetWorkspace;
        _sceneHierarchyViewModel = sceneHierarchyViewModel;
        _sceneHierarchyViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SceneHierarchyViewModel.SelectedComponent))
                UpdateSelectedComponent();
        };

        UpdateSelectedComponent();
    }

    [RelayCommand]
    private void ApplyJson()
    {
        if (SelectedComponent is not { } component)
        {
            JsonError = "Select a component before applying JSON.";
            return;
        }

        if (_sceneHierarchyViewModel.SelectedFile is not { } file)
        {
            JsonError = "No asset file is selected.";
            return;
        }

        try
        {
            var currentData = component.GetData(_assetWorkspace.Manager, file.AssetsFileInstance);
            var replacement = AssetTypeFieldJsonConverter.Deserialize(JsonText, currentData.TemplateField);
            component.ReplaceData(replacement);
            JsonError = null;
        }
        catch (Exception exception) when (exception is JsonException
                                          or InvalidOperationException
                                          or ArgumentException
                                          or OverflowException
                                          or NotSupportedException)
        {
            JsonError = $"Could not apply JSON: {exception.Message}";
        }
    }

    public void ImportJson(string json)
    {
        JsonText = json;
        if (AutoApply)
            ApplyJson();
    }

    public void ConfirmJsonEdit()
    {
        if (AutoApply && !string.Equals(JsonText, lastAppliedJsonText, StringComparison.Ordinal))
            ApplyJson();
    }

    public void ReportImportError(string message)
    {
        JsonError = message;
    }

    public async Task ImportJsonFileAsync(string path)
    {
        try
        {
            var json = await ReadJsonFileAsync(path);

            if (SelectedComponent is not { } component
                || _sceneHierarchyViewModel.SelectedFile is not { } file)
                return;

            AssetTypeValueField replacement;
            try
            {
                var currentData = component.GetData(_assetWorkspace.Manager, file.AssetsFileInstance);
                replacement = AssetTypeFieldJsonConverter.Deserialize(json, currentData.TemplateField);
            }
            catch (Exception exception) when (IsInvalidJsonImport(exception))
            {
                return;
            }

            JsonText = json;
            JsonError = null;
            if (AutoApply)
                component.ReplaceData(replacement);
        }
        catch (DecoderFallbackException)
        {
            return;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            JsonError = $"Could not read dropped JSON file: {exception.Message}";
        }
    }

    private static async Task<string> ReadJsonFileAsync(string path)
    {
        var json = await File.ReadAllTextAsync(path, new UTF8Encoding(false, true));
        return json.Length > 0 && json[0] == '\uFEFF' ? json[1..] : json;
    }

    private static bool IsInvalidJsonImport(Exception exception)
    {
        return exception is JsonException
            or InvalidOperationException
            or ArgumentException
            or OverflowException
            or NotSupportedException;
    }

    private void UpdateSelectedComponent()
    {
        if (SelectedComponent is not null)
            SelectedComponent.DataReplaced -= OnSelectedComponentDataReplaced;

        SelectedComponent = _sceneHierarchyViewModel.SelectedComponent;
        OnPropertyChanged(nameof(HasSelectedComponent));
        JsonError = null;

        if (SelectedComponent is not { } component
            || _sceneHierarchyViewModel.SelectedFile is not { } file)
        {
            JsonText = string.Empty;
            return;
        }

        component.DataReplaced += OnSelectedComponentDataReplaced;
        RefreshJson(component, file.AssetsFileInstance);
    }

    private void OnSelectedComponentDataReplaced(object? sender, EventArgs e)
    {
        if (SelectedComponent is { } component
            && _sceneHierarchyViewModel.SelectedFile is { } file)
            RefreshJson(component, file.AssetsFileInstance);
    }

    private void RefreshJson(ComponentViewModel component, AssetsFileInstance assetsFileInstance)
    {
        try
        {
            JsonText = AssetTypeFieldJsonConverter.Serialize(
                component.GetData(_assetWorkspace.Manager, assetsFileInstance));
            lastAppliedJsonText = JsonText;
            JsonError = null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            JsonText = string.Empty;
            lastAppliedJsonText = null;
            JsonError = $"Could not serialize component as JSON: {exception.Message}";
        }
    }
}
