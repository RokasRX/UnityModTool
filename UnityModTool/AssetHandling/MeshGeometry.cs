using System.Numerics;

namespace UnityModTool.AssetHandling;

public sealed record MeshSubmeshRange(int FirstIndex, int IndexCount);

public sealed record MeshGeometry(
    Vector3[] Positions,
    int[] Indices,
    MeshSubmeshRange[] Submeshes,
    Vector3[]? Normals = null,
    Vector4[]? Tangents = null,
    Vector2[]? TextureCoordinates = null,
    Vector4[]? Colors = null);
