using System.Collections.Generic;
using UnityEngine;

namespace Pseudo3D.Content
{
    /// <summary>
    /// コンテンツを実行時に組み立てるためのメッシュ生成の共通処理。
    /// </summary>
    public static class ContentMeshes
    {
        /// <summary>
        /// コライダーなしで組み込みメッシュの GameObject を作る。
        /// CreatePrimitive はコライダーを付けるが、ビルドでは物理モジュールが削られていてエラーになるため使わない。
        /// 組み込み FBX は CreatePrimitive と大きさ・縦横比が違うことがあるので、子の "Mesh" のスケールで軸ごとに合わせる。
        /// 返す GameObject（親）の localScale は CreatePrimitive と同じ意味で使える。
        /// </summary>
        public static GameObject CreateBuiltin(PrimitiveType type, string objName, Transform parent)
        {
            Mesh mesh = LoadBuiltinMesh(type);
            Vector3 expected = ExpectedPrimitiveSize(type);
            Vector3 actual = mesh.bounds.size;
            var scale = new Vector3(
                actual.x > 1e-6f ? expected.x / actual.x : 1f,
                actual.y > 1e-6f ? expected.y / actual.y : 1f,
                actual.z > 1e-6f ? expected.z / actual.z : 1f);
            return CreateWithMesh(mesh, objName, parent, scale);
        }

        /// <summary>メッシュを子 "Mesh" に持つ GameObject を作る（子のスケールで大きさを正規化できる）。</summary>
        public static GameObject CreateWithMesh(Mesh mesh, string objName, Transform parent, Vector3 meshScale)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(parent, false);

            var child = new GameObject("Mesh", typeof(MeshFilter), typeof(MeshRenderer));
            child.transform.SetParent(go.transform, false);
            child.transform.localScale = meshScale;
            child.GetComponent<MeshFilter>().sharedMesh = mesh;
            return go;
        }

        /// <summary>CreatePrimitive で作られる形の大きさ（バウンディングボックス）。厚みのない軸は 0。</summary>
        static Vector3 ExpectedPrimitiveSize(PrimitiveType type) => type switch
        {
            PrimitiveType.Cylinder => new Vector3(1f, 2f, 1f),
            PrimitiveType.Capsule => new Vector3(1f, 2f, 1f),
            PrimitiveType.Plane => new Vector3(10f, 0f, 10f),
            PrimitiveType.Quad => new Vector3(1f, 1f, 0f),
            _ => Vector3.one,
        };

        static Mesh LoadBuiltinMesh(PrimitiveType type)
        {
            string file = type switch
            {
                PrimitiveType.Sphere => "Sphere.fbx",
                PrimitiveType.Capsule => "Capsule.fbx",
                PrimitiveType.Cylinder => "Cylinder.fbx",
                PrimitiveType.Cube => "Cube.fbx",
                PrimitiveType.Plane => "Plane.fbx",
                _ => "Quad.fbx",
            };
            return Resources.GetBuiltinResource<Mesh>(file);
        }

        /// <summary>トーラス（滑らかな法線）。XZ 平面に輪、外径 = majorRadius + minorRadius。</summary>
        public static Mesh Torus(float majorRadius, float minorRadius, int majorSegments = 48, int minorSegments = 20)
        {
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i <= majorSegments; i++)
            {
                float u = (float)i / majorSegments * Mathf.PI * 2f;
                var center = new Vector3(Mathf.Cos(u), 0f, Mathf.Sin(u)) * majorRadius;
                var radial = new Vector3(Mathf.Cos(u), 0f, Mathf.Sin(u));
                for (int j = 0; j <= minorSegments; j++)
                {
                    float v = (float)j / minorSegments * Mathf.PI * 2f;
                    Vector3 n = radial * Mathf.Cos(v) + Vector3.up * Mathf.Sin(v);
                    verts.Add(center + n * minorRadius);
                    normals.Add(n);
                }
            }
            int stride = minorSegments + 1;
            for (int i = 0; i < majorSegments; i++)
            for (int j = 0; j < minorSegments; j++)
            {
                int a = i * stride + j, b = (i + 1) * stride + j, c = a + 1, d = b + 1;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
            var mesh = new Mesh { name = "Torus" };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>正二十面体（面ごとに平らな法線。外接球の半径 = radius）。</summary>
        public static Mesh Icosahedron(float radius)
        {
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            Vector3[] p =
            {
                new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
                new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
                new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
            };
            for (int i = 0; i < p.Length; i++) p[i] = p[i].normalized * radius;
            int[] f =
            {
                0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11,
                1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9,
                4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
            };
            return FlatMesh("Icosahedron", p, f);
        }

        /// <summary>正八面体（面ごとに平らな法線。頂点までの距離 = radius）。</summary>
        public static Mesh Octahedron(float radius)
        {
            Vector3[] p =
            {
                Vector3.right * radius, Vector3.left * radius, Vector3.up * radius,
                Vector3.down * radius, Vector3.forward * radius, Vector3.back * radius,
            };
            int[] f = { 2, 4, 0, 2, 0, 5, 2, 5, 1, 2, 1, 4, 3, 0, 4, 3, 5, 0, 3, 1, 5, 3, 4, 1 };
            return FlatMesh("Octahedron", p, f);
        }

        static Mesh FlatMesh(string meshName, Vector3[] p, int[] faces)
        {
            var verts = new Vector3[faces.Length];
            var normals = new Vector3[faces.Length];
            var tris = new int[faces.Length];
            for (int i = 0; i < faces.Length; i += 3)
            {
                Vector3 a = p[faces[i]], b = p[faces[i + 1]], c = p[faces[i + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                // 表を外向きにそろえる（Unity では Cross(b-a, c-a) の向きが表。RecalculateNormals と同じ）
                if (Vector3.Dot(n, a + b + c) < 0f) { (b, c) = (c, b); n = -n; }
                verts[i] = a; verts[i + 1] = b; verts[i + 2] = c;
                normals[i] = normals[i + 1] = normals[i + 2] = n;
                tris[i] = i; tris[i + 1] = i + 1; tris[i + 2] = i + 2;
            }
            var mesh = new Mesh { name = meshName, vertices = verts, normals = normals, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// 小さな八面体の粒を多数まとめた 1 つのメッシュ（ドローコール 1 回）。浮遊する塵として奥行きの手がかりにする。
        /// positions はローカル座標、sizes は粒の半径（m）。
        /// </summary>
        public static Mesh Particles(IReadOnlyList<Vector3> positions, IReadOnlyList<float> sizes)
        {
            Mesh unit = Octahedron(1f);
            Vector3[] uv = unit.vertices;
            Vector3[] un = unit.normals;
            int[] ut = unit.triangles;

            var verts = new List<Vector3>(positions.Count * uv.Length);
            var normals = new List<Vector3>(positions.Count * uv.Length);
            var tris = new List<int>(positions.Count * ut.Length);
            for (int i = 0; i < positions.Count; i++)
            {
                int baseIndex = verts.Count;
                for (int k = 0; k < uv.Length; k++)
                {
                    verts.Add(positions[i] + uv[k] * sizes[i]);
                    normals.Add(un[k]);
                }
                for (int k = 0; k < ut.Length; k++) tris.Add(baseIndex + ut[k]);
            }
            Object.Destroy(unit);

            var mesh = new Mesh { name = "Particles" };
            if (verts.Count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
