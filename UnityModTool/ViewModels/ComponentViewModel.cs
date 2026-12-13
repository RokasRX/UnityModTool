using System;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace UnityModTool.ViewModels;

public sealed class ComponentViewModel(AssetFileInfo assetFileInfo) : ViewModelBase
{
    private AssetTypeValueField? data;

    public long PathID => AssetFileInfo.PathId;
    public string ComponentType => ((AssetClassID)AssetFileInfo.TypeId).ToString();
    public string Name => $"{DisplayName}{(IsModified ? " *" : string.Empty)}";

    public AssetFileInfo AssetFileInfo { get; } = assetFileInfo;
    public bool IsModified { get; private set; }
    public event EventHandler? DataReplaced;
    public event EventHandler? DataChanged;

    private string DisplayName
    {
        get
        {
            if (data is not null)
            {
                foreach (var child in data.Children)
                {
                    if (child.TemplateField.Name == "m_Name"
                        && child.TemplateField.ValueType == AssetValueType.String
                        && !string.IsNullOrEmpty(child.Value.AsString))
                        return child.Value.AsString;
                }
            }

            return ComponentType;
        }
    }

    public void SetData(AssetTypeValueField componentData)
    {
        data = componentData;
        OnPropertyChanged(nameof(Name));
    }

    public AssetTypeValueField GetData(AssetsManager manager, AssetsFileInstance assetsFileInstance)
    {
        if (data is null)
        {
            manager.LoadClassDatabaseFromPackage(assetsFileInstance.file.Metadata.UnityVersion);
            data = manager.GetBaseField(assetsFileInstance, AssetFileInfo);
            OnPropertyChanged(nameof(Name));
        }

        return data;
    }

    public byte[] GetRawBytes(AssetsManager manager, AssetsFileInstance assetsFileInstance)
    {
        return GetData(manager, assetsFileInstance).WriteToByteArray(assetsFileInstance.file.Header.Endianness);
    }

    public void ReplaceRawData(byte[] bytes)
    {
        AssetFileInfo.SetNewData(bytes);
        data = null;
        SetModified();
        DataChanged?.Invoke(this, EventArgs.Empty);
        DataReplaced?.Invoke(this, EventArgs.Empty);
    }

    public void ReplaceData(AssetTypeValueField componentData)
    {
        data = componentData;
        MarkModified();
        DataReplaced?.Invoke(this, EventArgs.Empty);
    }

    public void MarkModified()
    {
        if (data is not null)
            AssetFileInfo.SetNewData(data);

        SetModified();
        DataChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SetModified()
    {
        if (!IsModified)
        {
            IsModified = true;
            OnPropertyChanged(nameof(IsModified));
        }

        OnPropertyChanged(nameof(Name));
    }

    public void MarkSaved()
    {
        if (!IsModified)
            return;

        IsModified = false;
        OnPropertyChanged(nameof(IsModified));
        OnPropertyChanged(nameof(Name));
    }
}
