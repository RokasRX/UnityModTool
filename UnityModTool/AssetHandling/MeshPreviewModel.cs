using System;
using System.Linq;
using System.Numerics;
using TKCode.Arc.Graphics3D;

namespace UnityModTool.AssetHandling;

public sealed class MeshPreviewModel : IDisposable
{
    private readonly BufferGeometry geometry;
    private readonly StandardMaterial material;

    internal MeshPreviewModel(BufferGeometry geometry, StandardMaterial material, Mesh model)
    {
        this.geometry = geometry;
        this.material = material;
        Model = model;
    }

    public Mesh Model { get; }

    public void Dispose()
    {
        geometry.Dispose();
        material.Dispose();
    }
}

public static class MeshPreviewModelBuilder
{
    private const float PreviewRadius = 1f;

    public static MeshPreviewModel Create(MeshGeometry mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (mesh.Positions.Length == 0 || mesh.Indices.Length == 0)
            throw new ArgumentException("A mesh preview requires vertices and indices.", nameof(mesh));

        var minimum = mesh.Positions[0];
        var maximum = mesh.Positions[0];
        foreach (var position in mesh.Positions)
        {
            minimum = Vector3.Min(minimum, position);
            maximum = Vector3.Max(maximum, position);
        }

        var center = (minimum + maximum) / 2f;
        var radius = mesh.Positions.Max(position => Vector3.Distance(position, center));
        var scale = radius > 0f ? PreviewRadius / radius : 1f;
        var positions = mesh.Positions
            .Select(position => (position - center) * scale)
            .ToArray();

        var geometry = new BufferGeometry();
        var material = new StandardMaterial { Color = ColorF.FromHex(0xb4c9e2) };
        try
        {
            geometry.SetAttribute(BufferGeometry.Position, VertexAttribute.Float(positions));
            if (mesh.Normals is { } normals)
                geometry.SetAttribute(BufferGeometry.Normal, VertexAttribute.Float(normals));
            else
                geometry.ComputeVertexNormals();

            geometry.SetIndex(mesh.Indices.Select(index => checked((uint)index)).ToArray());
            foreach (var submesh in mesh.Submeshes)
                geometry.AddGroup(submesh.FirstIndex, submesh.IndexCount, 0);

            return new MeshPreviewModel(geometry, material, new Mesh(geometry, material));
        }
        catch
        {
            geometry.Dispose();
            material.Dispose();
            throw;
        }
    }
}
