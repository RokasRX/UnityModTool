using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Assimp;

namespace UnityModTool.AssetHandling;

public sealed class AssimpMeshFormatCodec : IMeshFormatCodec
{
    private const PostProcessSteps ImportSteps =
        PostProcessSteps.Triangulate | PostProcessSteps.PreTransformVertices;

    public IReadOnlyList<MeshExportFormat> GetSupportedExportFormats()
    {
        using var context = new AssimpContext();
        return context.GetSupportedExportFormats()
            .Select(format => new MeshExportFormat(
                format.FormatId,
                format.Description,
                format.FileExtension))
            .Where(format => !string.IsNullOrWhiteSpace(format.FormatId)
                && !string.IsNullOrWhiteSpace(format.FileExtension))
            .Where(format => format.FormatId.Equals("obj", StringComparison.OrdinalIgnoreCase)
                || format.FormatId.Equals("fbx", StringComparison.OrdinalIgnoreCase)
                || format.FileExtension.Equals("gltf", StringComparison.OrdinalIgnoreCase))
            .GroupBy(format => format.FileExtension, StringComparer.OrdinalIgnoreCase)
            .Select(formats => formats
                .OrderByDescending(format => format.FormatId.Equals("gltf2", StringComparison.OrdinalIgnoreCase))
                .ThenBy(format => format.FormatId, StringComparer.OrdinalIgnoreCase)
                .First())
            .OrderBy(format => format.FileExtension, StringComparer.OrdinalIgnoreCase)
            .ThenBy(format => format.Description, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public MeshGeometry Import(string filePath)
    {
        using var context = new AssimpContext();
        var scene = context.ImportFile(filePath, ImportSteps)
            ?? throw new InvalidOperationException("The model file did not contain a readable scene.");

        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var tangents = new List<Vector4>();
        var uvs = new List<Vector2>();
        var colors = new List<Vector4>();
        var indices = new List<int>();
        var submeshes = new List<MeshSubmeshRange>();
        var hasNormals = false;
        var hasTangents = false;
        var hasUvs = false;
        var hasColors = false;

        foreach (var mesh in scene.Meshes)
        {
            if (mesh.Vertices.Count == 0)
                continue;

            var vertexOffset = positions.Count;
            var firstIndex = indices.Count;
            hasNormals |= mesh.HasNormals;
            hasTangents |= mesh.HasTangentBasis;
            hasUvs |= mesh.HasTextureCoords(0);
            hasColors |= mesh.HasVertexColors(0);

            for (var i = 0; i < mesh.Vertices.Count; i++)
            {
                positions.Add(FlipZ(mesh.Vertices[i]));
                normals.Add(mesh.HasNormals ? FlipZ(mesh.Normals[i]) : Vector3.Zero);
                uvs.Add(mesh.HasTextureCoords(0)
                    ? new Vector2(mesh.TextureCoordinateChannels[0][i].X, mesh.TextureCoordinateChannels[0][i].Y)
                    : Vector2.Zero);
                colors.Add(mesh.HasVertexColors(0) ? mesh.VertexColorChannels[0][i] : Vector4.Zero);

                if (!mesh.HasTangentBasis)
                {
                    tangents.Add(Vector4.Zero);
                    continue;
                }

                var normal = FlipZ(mesh.Normals[i]);
                var tangent = FlipZ(mesh.Tangents[i]);
                var bitangent = FlipZ(mesh.BiTangents[i]);
                var handedness = Vector3.Dot(Vector3.Cross(normal, tangent), bitangent) < 0 ? -1f : 1f;
                tangents.Add(new Vector4(tangent, handedness));
            }

            foreach (var face in mesh.Faces.Where(face => face.Indices.Count == 3))
            {
                indices.Add(vertexOffset + face.Indices[0]);
                indices.Add(vertexOffset + face.Indices[2]);
                indices.Add(vertexOffset + face.Indices[1]);
            }

            if (indices.Count > firstIndex)
                submeshes.Add(new MeshSubmeshRange(firstIndex, indices.Count - firstIndex));
        }

        if (indices.Count == 0)
            throw new InvalidOperationException("The model file does not contain any triangle mesh geometry.");

        return new MeshGeometry(
            positions.ToArray(),
            indices.ToArray(),
            submeshes.ToArray(),
            hasNormals ? normals.ToArray() : null,
            hasTangents ? tangents.ToArray() : null,
            hasUvs ? uvs.ToArray() : null,
            hasColors ? colors.ToArray() : null);
    }

    public void Export(MeshGeometry mesh, string filePath, string formatId)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (mesh.Positions.Length == 0 || mesh.Indices.Length == 0 || mesh.Indices.Length % 3 != 0)
            throw new ArgumentException("Export requires vertices and complete triangle indices.", nameof(mesh));
        if (mesh.Indices.Any(index => index < 0 || index >= mesh.Positions.Length)
            || mesh.Normals is { } normals && normals.Length != mesh.Positions.Length
            || mesh.Tangents is { } tangents && tangents.Length != mesh.Positions.Length
            || mesh.TextureCoordinates is { } uvs && uvs.Length != mesh.Positions.Length
            || mesh.Colors is { } colors && colors.Length != mesh.Positions.Length)
            throw new ArgumentException("Export attributes or indices do not match the mesh.", nameof(mesh));

        var scene = new Scene();
        var output = new Assimp.Mesh("Mesh", PrimitiveType.Triangle);
        output.Vertices.AddRange(mesh.Positions.Select(FlipZ));

        if (mesh.Normals is not null)
            output.Normals.AddRange(mesh.Normals.Select(FlipZ));
        if (mesh.TextureCoordinates is not null)
            output.TextureCoordinateChannels[0].AddRange(
                mesh.TextureCoordinates.Select(uv => new Vector3(uv, 0f)));
        if (mesh.Colors is not null)
            output.VertexColorChannels[0].AddRange(mesh.Colors);
        if (mesh.Tangents is not null)
        {
            for (var i = 0; i < mesh.Tangents.Length; i++)
            {
                var tangent = mesh.Tangents[i];
                var normal = mesh.Normals is null ? Vector3.UnitZ : FlipZ(mesh.Normals[i]);
                var flippedTangent = FlipZ(new Vector3(tangent.X, tangent.Y, tangent.Z));
                output.Tangents.Add(flippedTangent);
                output.BiTangents.Add(Vector3.Cross(normal, flippedTangent) * tangent.W);
            }
        }

        var ranges = mesh.Submeshes.Length == 0
            ? [new MeshSubmeshRange(0, mesh.Indices.Length)]
            : mesh.Submeshes;
        var nextIndex = 0;
        foreach (var range in ranges)
        {
            if (range.FirstIndex != nextIndex
                || range.IndexCount <= 0
                || range.IndexCount % 3 != 0
                || (long)range.FirstIndex + range.IndexCount > mesh.Indices.Length)
                throw new ArgumentException("Invalid mesh submesh range.", nameof(mesh));

            for (var i = range.FirstIndex; i < range.FirstIndex + range.IndexCount; i += 3)
                output.Faces.Add(new Face([mesh.Indices[i], mesh.Indices[i + 1], mesh.Indices[i + 2]]));
            nextIndex += range.IndexCount;
        }
        if (nextIndex != mesh.Indices.Length)
            throw new ArgumentException("Submesh ranges do not cover the mesh indices.", nameof(mesh));

        scene.Meshes.Add(output);
        scene.RootNode = new Node("Root");
        scene.RootNode.MeshIndices.Add(0);

        using var context = new AssimpContext();
        if (!context.ExportFile(scene, filePath, formatId))
            throw new InvalidOperationException($"Assimp could not export format '{formatId}'.");
    }

    private static Vector3 FlipZ(Vector3 value) => new(value.X, value.Y, -value.Z);
}
