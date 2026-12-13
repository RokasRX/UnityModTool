using System.Collections.Generic;

namespace UnityModTool.AssetHandling;

public sealed record MeshExportFormat(string FormatId, string Description, string FileExtension);

public interface IMeshFormatCodec
{
    IReadOnlyList<MeshExportFormat> GetSupportedExportFormats();

    MeshGeometry Import(string filePath);

    void Export(MeshGeometry mesh, string filePath, string formatId);
}
