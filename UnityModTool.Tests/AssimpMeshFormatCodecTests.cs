using System;
using System.IO;
using System.Numerics;
using UnityModTool.AssetHandling;

namespace UnityModTool.Tests;

public sealed class AssimpMeshFormatCodecTests
{
    [Fact]
    public void GetSupportedExportFormats_OnlyReturnsObjFbxAndGltf()
    {
        var formats = new AssimpMeshFormatCodec().GetSupportedExportFormats();

        Assert.Equal(
            new[] { "fbx", "gltf", "obj" },
            formats.Select(format => format.FileExtension.ToLowerInvariant()).OrderBy(extension => extension));
        Assert.All(formats, format =>
        {
            Assert.False(string.IsNullOrWhiteSpace(format.FormatId));
            Assert.False(string.IsNullOrWhiteSpace(format.FileExtension));
        });
    }

    [Fact]
    public void Import_ConvertsAnObjTriangleToUnityCoordinates()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "triangle.obj");
            File.WriteAllText(path, """
                o Triangle
                v 0 0 0
                v 1 0 0
                v 0 1 0
                vt 0 0
                vt 1 0
                vt 0 1
                vn 0 0 1
                f 1/1/1 2/2/1 3/3/1
                """);

            var geometry = new AssimpMeshFormatCodec().Import(path);

            Assert.Equal(3, geometry.Positions.Length);
            Assert.Equal(new[] { 0, 2, 1 }, geometry.Indices);
            Assert.Equal(new Vector3(0f, 0f, -1f), geometry.Normals![0]);
            Assert.Equal(new Vector2(1f, 0f), geometry.TextureCoordinates![1]);
            Assert.Single(geometry.Submeshes);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Export_WritesBinaryGltfThatCanBeImportedAgain()
    {
        var directory = CreateTemporaryDirectory();
        try
        {
            var path = Path.Combine(directory, "triangle.glb");
            var geometry = new MeshGeometry(
                [Vector3.Zero, Vector3.UnitX, Vector3.UnitY],
                [0, 1, 2],
                [new MeshSubmeshRange(0, 3)]);

            var codec = new AssimpMeshFormatCodec();
            codec.Export(geometry, path, "glb2");

            Assert.True(File.Exists(path));
            Assert.Equal("glTF", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, 4));
            var imported = codec.Import(path);
            Assert.Equal(3, imported.Positions.Length);
            Assert.Equal(3, imported.Indices.Length);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static string CreateTemporaryDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), $"UnityModTool.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }
}
