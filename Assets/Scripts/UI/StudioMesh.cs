using System.Collections.Generic;
using UnityEngine;

/// <summary>木製の家具と多面体を頂点色付きでまとめる。動く部位ごとに一つのメッシュ。</summary>
internal sealed class StudioMesh
{
    // 不透明メッシュの頂点色Aに、StudioClayが色を切り替える部位を記録する。
    public enum Surface : byte { Clay, Sky, Trees, Light, Signal }
    public Surface Finish { get; set; }

    private readonly List<Vector3> vertices = new();
    private readonly List<Vector3> normals = new();
    private readonly List<Color32> colors = new();
    private readonly List<int> indices = new();

    public void Box(float x, float y, float z, float w, float h, float depth, int color,
        float radius = .045f, float angle = 0, float tilt = 0)
    {
        var size = new Vector3(w, h, depth) * .5f;
        radius = Mathf.Min(radius, Mathf.Min(size.x, Mathf.Min(size.y, size.z)));
        Add(new Vector3(x, y, z), size, color, Quaternion.Euler(0, angle, tilt), radius, radius > .055f ? 3 : 1);
    }

    public void Oval(float x, float y, float z, float w, float h, float depth, int color, float tilt = 0)
    {
        Add(new Vector3(x, y, z), new Vector3(w, h, depth) * .5f, color, Quaternion.Euler(0, 0, tilt),
            0, w > 1.2f && h > .5f ? 4 : 2);
    }

    // 球面は正規化した立方体から、角丸箱は内箱と球の和から生成。
    private void Add(Vector3 at, Vector3 size, int rgb, Quaternion rotation, float radius, int steps)
    {
        var color = new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        var inner = size - Vector3.one * radius;
        var grid = new Vector3[(steps + 1) * (steps + 1)];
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
                    if (radius == 0)
                        p = Vector3.Scale(p.normalized, size);
                    else if (steps == 1)
                        p = Vector3.Scale(p, size);
                    else
                    {
                        Vector3 q = Vector3.zero;
                        for (int k = 0; k < 3; k++)
                        {
                            q[k] = Mathf.Sign(p[k]) * inner[k];
                            p[k] = Mathf.Abs(p[k]) > .9f ? Mathf.Sign(p[k]) : 0;
                        }
                        p = q + p.normalized * radius;
                    }
                    int a = j * (steps + 1) + i;
                    grid[a] = at + rotation * p;
                    if (i == 0 || j == 0) continue;
                    int b = a - steps - 1;
                    Triangle(grid[b - 1], grid[b], grid[a], color);
                    Triangle(grid[b - 1], grid[a], grid[a - 1], color);
                }
        }
    }

    // 面ごとに法線を分け、丸い頬や葉にも多面体の稜線を残す。
    private void Triangle(Vector3 a, Vector3 b, Vector3 c, Color32 color)
    {
        Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
        color.a = (byte)Finish;
        vertices.Add(a);
        vertices.Add(b);
        vertices.Add(c);
        for (int i = 0; i < 3; i++)
        {
            indices.Add(indices.Count);
            normals.Add(normal);
            colors.Add(color);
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
