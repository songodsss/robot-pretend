using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace RobotPretend.EditorTools
{
    /// <summary>
    /// 낮에는 벽으로 보이는 문. 안 뚫린 벽에 붙은 겉면(팩 벽판, 바닥 띠)을 문 모양대로 오려서
    /// 안쪽 조각은 문짝에 붙이고 바깥쪽 조각은 벽에 남긴다. 닫혀 있으면 오리기 전과 똑같아 보인다.
    /// 오린 자리에는 벽까지 이어지는 옆면을 만들어서, 열렸을 때 벽판 뒤의 빈틈이 안 보인다.
    /// 좌표는 문 기준: 원점 = 벽 두께 가운데 바닥, +Z = 숨은 방 안쪽.
    /// </summary>
    public static class HiddenDoor
    {
        const float WallHalf = 0.15f;  // 벽 두께의 절반
        const float SkinDepth = 0.5f;  // 벽 면에서 이만큼까지가 겉면

        struct Vert { public Vector3 p, n; public Vector4 t; public Vector2 uv; public Color c; }

        class Part
        {
            public readonly List<Vert> verts = new List<Vert>();
            public readonly List<List<int>> tris = new List<List<int>>();
            public readonly List<Material> mats = new List<Material>();

            public void Add(List<Vert> poly, Material mat)
            {
                if (poly.Count < 3) return;
                int s = mats.IndexOf(mat);
                if (s < 0) { s = mats.Count; mats.Add(mat); tris.Add(new List<int>()); }
                int i0 = verts.Count;
                verts.AddRange(poly);
                for (int i = 2; i < poly.Count; i++) { tris[s].Add(i0); tris[s].Add(i0 + i - 1); tris[s].Add(i0 + i); }
            }

            public void Build(string name, Transform door, Transform parent, bool isStatic)
            {
                if (verts.Count == 0) return;
                var go = new GameObject(name);
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(door.position, door.rotation);
                var ps = new List<Vector3>(); var ns = new List<Vector3>(); var ts = new List<Vector4>(); var uv = new List<Vector2>(); var cs = new List<Color>();
                foreach (var v in verts) { ps.Add(v.p); ns.Add(v.n); ts.Add(v.t); uv.Add(v.uv); cs.Add(v.c); }
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(ps); m.SetNormals(ns); m.SetTangents(ts); m.SetUVs(0, uv); m.SetColors(cs);
                m.subMeshCount = tris.Count;
                for (int i = 0; i < tris.Count; i++) m.SetTriangles(tris[i], i);
                m.RecalculateBounds();
                go.AddComponent<MeshFilter>().sharedMesh = m;
                go.AddComponent<MeshRenderer>().sharedMaterials = mats.ToArray();
                go.isStatic = isStatic;
            }
        }

        /// <param name="big">문이 난 큰 방</param>
        /// <param name="door">문 기준점. leaf = 움직이는 문짝 (닫힌 자리)</param>
        public static void Cut(RoomAnchor big, Transform door, Transform leaf, float width, float height, Material edge)
        {
            float hw = width / 2f;
            var wall = new Part(); var panel = new Part();
            int cut = 0;
            foreach (var mr in big.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null) continue;
                var b = LocalBounds(door, mr.bounds);
                if (mr.name == "NightWhole")
                {
                    // 겉면을 붙이는 데만 쓴 안 뚫린 벽: 이 문의 벽이면 지운다
                    if (b.min.x < 0f && b.max.x > 0f && Mathf.Abs(b.center.z) < 0.1f) Object.DestroyImmediate(mr.gameObject);
                    continue;
                }
                if (!mr.enabled || mr.name != "Stripe" && !OnSkin(mr.transform)) continue;
                if (b.max.x <= -hw || b.min.x >= hw || b.min.y >= height || b.max.y <= 0f) continue;
                // 벽을 따라 납작하게 붙은 것만 (바닥 판과 옆벽은 문 방향으로 길다)
                bool front = b.max.z < 0f && b.min.z > -WallHalf - SkinDepth, back = b.min.z > 0f && b.max.z < WallHalf + SkinDepth;
                if (!front && !back || b.size.x < width * 0.5f) continue;
                var mf = mr.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null) continue;
                Slice(mf, mr, door, hw, height, wall, front ? panel : null, front ? -WallHalf : WallHalf, edge);
                mr.enabled = false;
                cut++;
            }
            wall.Build("NightDoorWall", door, big.transform, true);
            panel.Build("Skin", door, leaf, false);
            if (cut == 0) Debug.LogWarning($"[숨은 문] {door.name}: 오릴 벽 겉면이 없어요. 낮에 문이 보일 수 있어요.");
        }

        /// <summary>ArtPass가 붙인 겉면인가 (방 안의 다른 물건은 오리지 않는다).</summary>
        static bool OnSkin(Transform t)
        {
            for (; t != null; t = t.parent) if (t.name.StartsWith("ArtPass_Auto_")) return true;
            return false;
        }

        static Bounds LocalBounds(Transform t, Bounds w)
        {
            var b = new Bounds(t.InverseTransformPoint(w.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
                b.Encapsulate(t.InverseTransformPoint(w.center + Vector3.Scale(w.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1))));
            return b;
        }

        static void Slice(MeshFilter mf, MeshRenderer mr, Transform door, float hw, float height, Part outside, Part inside, float wallZ, Material edge)
        {
            var m = mf.sharedMesh;
            var toDoor = door.worldToLocalMatrix * mf.transform.localToWorldMatrix;
            var nrm = toDoor.inverse.transpose;
            bool mirror = toDoor.determinant < 0f;
            var ps = m.vertices; var ns = m.normals; var ts = m.tangents; var uv = m.uv; var cs = m.colors;
            var vs = new Vert[ps.Length];
            for (int i = 0; i < ps.Length; i++)
            {
                Vector3 t = ts.Length > i ? toDoor.MultiplyVector(ts[i]).normalized : Vector3.right;
                vs[i] = new Vert
                {
                    p = toDoor.MultiplyPoint3x4(ps[i]),
                    n = ns.Length > i ? nrm.MultiplyVector(ns[i]).normalized : Vector3.back,
                    t = new Vector4(t.x, t.y, t.z, ts.Length > i ? ts[i].w : 1f),
                    uv = uv.Length > i ? uv[i] : Vector2.zero,
                    c = cs.Length > i ? cs[i] : Color.white,
                };
            }
            var mats = mr.sharedMaterials;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                if (m.GetTopology(s) != MeshTopology.Triangles) continue;
                var mat = mats.Length > 0 ? mats[Mathf.Min(s, mats.Length - 1)] : null;
                var tr = m.GetTriangles(s);
                for (int i = 0; i + 2 < tr.Length; i += 3)
                {
                    var poly = mirror ? new List<Vert> { vs[tr[i]], vs[tr[i + 2]], vs[tr[i + 1]] } : new List<Vert> { vs[tr[i]], vs[tr[i + 1]], vs[tr[i + 2]] };
                    // 왼쪽 · 오른쪽 · 위를 차례로 잘라 내고, 남는 것이 문 조각이다
                    poly = Split(poly, 0, -hw, false, outside, mat);
                    poly = Split(poly, 0, hw, true, outside, mat);
                    poly = Split(poly, 1, height, true, outside, mat);
                    if (poly.Count < 3) continue;
                    if (inside != null) inside.Add(poly, mat);
                    // 문 테두리에 닿은 변마다 벽까지 옆면을 만든다
                    for (int k = 0; k < poly.Count; k++)
                    {
                        Vert a = poly[k], c = poly[(k + 1) % poly.Count];
                        if ((a.p - c.p).sqrMagnitude < 1e-8f) continue;
                        bool rim = On(a.p.x, c.p.x, -hw) || On(a.p.x, c.p.x, hw) || On(a.p.y, c.p.y, height);
                        if (!rim) continue;
                        Side(a.p, c.p, wallZ, outside, edge);
                        if (inside != null) Side(a.p, c.p, wallZ, inside, edge);
                    }
                }
            }
        }

        static bool On(float a, float b, float at) => Mathf.Abs(a - at) < 1e-4f && Mathf.Abs(b - at) < 1e-4f;

        /// <summary>축에 수직인 면으로 자른다. 바깥쪽은 outside에 넣고 안쪽을 돌려준다. above = at보다 큰 쪽이 바깥.</summary>
        static List<Vert> Split(List<Vert> poly, int axis, float at, bool above, Part outside, Material mat)
        {
            var keep = new List<Vert>(); var rest = new List<Vert>();
            for (int i = 0; i < poly.Count; i++)
            {
                Vert a = poly[i], b = poly[(i + 1) % poly.Count];
                float da = (a.p[axis] - at) * (above ? -1f : 1f), db = (b.p[axis] - at) * (above ? -1f : 1f); // 0 이상 = 안쪽
                if (da >= 0f) keep.Add(a);
                if (da <= 0f) rest.Add(a);
                if (da * db < 0f)
                {
                    var v = Mix(a, b, da / (da - db));
                    v.p[axis] = at;
                    keep.Add(v); rest.Add(v);
                }
            }
            outside.Add(rest, mat);
            return keep;
        }

        static Vert Mix(Vert a, Vert b, float k)
        {
            Vector3 t = Vector3.Lerp(a.t, b.t, k).normalized;
            return new Vert
            {
                p = Vector3.Lerp(a.p, b.p, k), n = Vector3.Lerp(a.n, b.n, k).normalized,
                t = new Vector4(t.x, t.y, t.z, a.t.w), uv = Vector2.Lerp(a.uv, b.uv, k), c = Color.Lerp(a.c, b.c, k),
            };
        }

        /// <summary>변 a-b에서 벽 면까지 이어지는 네모. 어느 쪽에서도 보이게 앞뒤로 만든다.</summary>
        static void Side(Vector3 a, Vector3 b, float wallZ, Part part, Material mat)
        {
            Vector3 a2 = new Vector3(a.x, a.y, wallZ), b2 = new Vector3(b.x, b.y, wallZ);
            Vector3 n = Vector3.Cross(b - a, a2 - a);
            if (n.sqrMagnitude < 1e-10f) n = Vector3.Cross(b - a, b2 - a);
            if (n.sqrMagnitude < 1e-10f) return;
            n.Normalize();
            Vert V(Vector3 p, Vector3 nn) => new Vert { p = p, n = nn, t = new Vector4(0f, 0f, 1f, 1f), uv = new Vector2(p.z, p.y), c = Color.white };
            part.Add(new List<Vert> { V(a, n), V(b, n), V(b2, n), V(a2, n) }, mat);
            part.Add(new List<Vert> { V(a, -n), V(a2, -n), V(b2, -n), V(b, -n) }, mat);
        }
    }
}
