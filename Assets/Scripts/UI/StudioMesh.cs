using System.Collections.Generic;
using UnityEngine;

/// <summary>角丸の家具と楕円体を頂点色付きでまとめる。動く部位ごとに一つのメッシュ。</summary>
internal sealed class StudioMesh
{
    private readonly List<Vector3> vertices = new();
    private readonly List<Vector3> normals = new();
    private readonly List<Color32> colors = new();
    private readonly List<int> indices = new();

    public void Box(float x, float y, float z, float w, float h, float depth, int color,
        float radius = .045f, float angle = 0, float tilt = 0)
    {
        var size = new Vector3(w, h, depth) * .5f;
        radius = Mathf.Min(radius, Mathf.Min(size.x, Mathf.Min(size.y, size.z)));
        Add(new Vector3(x, y, z), size, color, Quaternion.Euler(0, angle, tilt), radius, 3);
    }

    public void Oval(float x, float y, float z, float w, float h, float depth, int color, float tilt = 0)
    {
        Add(new Vector3(x, y, z), new Vector3(w, h, depth) * .5f, color, Quaternion.Euler(0, 0, tilt),
            0, w > .6f && h > .35f ? 10 : 5);
    }

    // 球面は正規化した立方体から、角丸箱は内箱と球の和から生成。
    private void Add(Vector3 at, Vector3 size, int rgb, Quaternion rotation, float radius, int steps)
    {
        var color = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        var inner = size - Vector3.one * radius;
        for (int face = 0; face < 6; ++face)
        {
            int axis = face / 2, u = (axis + 1) % 3, v = (axis + 2) % 3;
            int sign = face % 2 == 0 ? 1 : -1;
            for (int j = 0; j <= steps; ++j)
                for (int i = 0; i <= steps; ++i)
                {
                    Vector3 p = Vector3.zero;
                    p[axis] = sign;
                    p[u] = sign * (2f * i / steps - 1);
                    p[v] = 2f * j / steps - 1;
                    Vector3 n;
                    if (radius == 0)
                    {
                        p.Normalize();
                        n = new Vector3(p.x / size.x, p.y / size.y, p.z / size.z).normalized;
                        p = Vector3.Scale(p, size);
                    }
                    else
                    {
                        Vector3 q = Vector3.zero;
                        for (int k = 0; k < 3; k++)
                        {
                            q[k] = Mathf.Sign(p[k]) * inner[k];
                            p[k] = Mathf.Abs(p[k]) > .9f ? Mathf.Sign(p[k]) : 0;
                        }
                        n = p.normalized;
                        p = q + n * radius;
                    }
                    int a = vertices.Count;
                    vertices.Add(at + rotation * p);
                    normals.Add(rotation * n);
                    colors.Add(color);
                    if (i == 0 || j == 0) continue;
                    int b = a - steps - 1;
                    indices.Add(b - 1); indices.Add(b); indices.Add(a);
                    indices.Add(b - 1); indices.Add(a); indices.Add(a - 1);
                }
        }
    }

    public Mesh Bake(string name)
    {
        var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetColors(colors);
        mesh.SetTriangles(indices, 0);
        mesh.UploadMeshData(true);
        return mesh;
    }
}
