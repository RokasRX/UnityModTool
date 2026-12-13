using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.VisualTree;
using UnityModTool.ViewModels;

namespace UnityModTool.Views;

public partial class JsonPreviewView : UserControl
{
    private TopLevel? _topLevel;

    public JsonPreviewView()
    {
        InitializeComponent();
        DragDrop.AddDragOverHandler(this, OnJsonDragOver);
        DragDrop.AddDropHandler(this, OnJsonDrop);
        JsonEditor.LostFocus += OnJsonEditorLostFocus;
    }

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(InputElement.PointerPressedEvent, OnPreviewPointerPressed, RoutingStrategies.Bubble, handledEventsToo: true);
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(InputElement.PointerPressedEvent, OnPreviewPointerPressed);
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnJsonEditorLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: JsonPreviewViewModel viewModel })
            viewModel.ConfirmJsonEdit();
    }

    private void OnPreviewPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (IsInsideJsonEditor(e.Source))
            return;

        if (DataContext is JsonPreviewViewModel viewModel)
            viewModel.ConfirmJsonEdit();
    }

    private bool IsInsideJsonEditor(object? source)
    {
        while (source is Avalonia.Visual visual)
        {
            if (ReferenceEquals(visual, JsonEditor))
                return true;

            source = visual.GetVisualParent();
        }

        return false;
    }

    private static void OnJsonDragOver(object? sender, DragEventArgs e)
    {
        var files = e.DataTransfer.TryGetFiles();
        var hasOneLocalFile = files is { Length: 1 }
            && files[0].Path?.IsFile == true
            && !string.IsNullOrEmpty(files[0].Path.LocalPath);

        e.DragEffects = hasOneLocalFile && e.Source is Control { DataContext: JsonPreviewViewModel }
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private static async void OnJsonDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        if (e.Source is not Control { DataContext: JsonPreviewViewModel viewModel })
            return;

        var files = e.DataTransfer.TryGetFiles();
        if (files is not { Length: 1 } || files[0].Path is not { IsFile: true } filePath)
        {
            viewModel.ReportImportError("Drop one JSON data file onto the preview.");
            return;
        }

        var path = filePath.LocalPath;
        if (string.IsNullOrEmpty(path))
        {
            viewModel.ReportImportError("The dropped file does not have a local path.");
            return;
        }

        await viewModel.ImportJsonFileAsync(path);
    }
}
