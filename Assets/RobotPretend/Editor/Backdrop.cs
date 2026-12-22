using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RobotPretend.EditorTools
{
    /// <summary>
    /// 공장 밖 풍경 (갈 수 없는 배경). 기준: 엔딩 컷 (art/story-cuts/for-video/cut4_ending.png, 엔딩 영상 1편).
    /// 끝없이 이어지는 낮은 공장 단지, 연기 나는 빨강·흰 줄무늬 굴뚝, 멀리 붉은 눈이 켜진 오르도 탑,
    /// 사이사이 나무, 그 너머 낮은 언덕, 뭉게구름.
    /// - 종류마다 메시 하나로 합쳐서(그리기 호출 몇 번) 가볍다. 빛과 먼 곳 흐림은 꼭짓점 색에 구워 둔다.
    /// - static이 아니라서 WorldCulling(48 m 밖 숨기기)이 건드리지 않는다.
    /// - 막마다 하늘 색은 BackdropSky가 바꾼다.
    /// 무료 팩(도시 · 자연)이 오면 상자 · 원뿔 대신 그 모델로 바꿀 예정.
    /// </summary>
    public static class Backdrop
    {
        const string Dir = "Assets/RobotPretend/Generated/Backdrop";
        static readonly Vector3 Center = new Vector3(75f, 0f, 0f); // 공장 단지 가운데
        const float Inner = 175f;   // 이 안쪽은 공장 (풍경을 두지 않는다)

        static readonly Vector3 SunDir = new Vector3(-0.45f, 0.75f, 0.5f).normalized;

        class MB
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Color> c = new List<Color>();
            public readonly List<int> t = new List<int>();

            public void Quad(Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Color col)
            {
                Vector3 n = Vector3.Cross(b - a, d - a).normalized;
                float sh = Shade(n);
                int i = v.Count;
                foreach (var p in new[] { a, b, cc, d }) { v.Add(p); c.Add(Lit(col, sh, p)); }
                t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }

            public void Tri(Vector3 a, Vector3 b, Vector3 cc, Color col)
            {
                Vector3 n = Vector3.Cross(b - a, cc - a).normalized;
                float sh = Shade(n);
                int i = v.Count;
                foreach (var p in new[] { a, b, cc }) { v.Add(p); c.Add(Lit(col, sh, p)); }
                t.AddRange(new[] { i, i + 1, i + 2 });
            }

            /// <summary>바닥 가운데 기준 상자 (아랫면은 안 보여서 뺀다).</summary>
            public void Box(Vector3 bottom, Vector3 size, float yaw, Color col)
            {
                var q = Quaternion.Euler(0, yaw, 0);
                float x = size.x / 2, z = size.z / 2, h = size.y;
                Vector3 P(float px, float py, float pz) => bottom + q * new Vector3(px, py, pz);
                Vector3 a = P(-x, 0, -z), b = P(x, 0, -z), cc = P(x, 0, z), d = P(-x, 0, z);
                Vector3 e = P(-x, h, -z), f = P(x, h, -z), g = P(x, h, z), hh = P(-x, h, z);
                Quad(e, hh, g, f, col);          // 위
                Quad(a, e, f, b, col);           // 앞 (-z)
                Quad(b, f, g, cc, col);          // 오른쪽
                Quad(cc, g, hh, d, col);         // 뒤
                Quad(d, hh, e, a, col);          // 왼쪽
            }

            public void Cylinder(Vector3 bottom, float r0, float r1, float h, int seg, System.Func<float, Color> colAt, int bands = 1)
            {
                for (int k = 0; k < bands; k++)
                {
                    float y0 = h * k / bands, y1 = h * (k + 1) / bands;
                    float ra = Mathf.Lerp(r0, r1, y0 / h), rb = Mathf.Lerp(r0, r1, y1 / h);
                    Color col = colAt((k + 0.5f) / bands);
                    for (int s = 0; s < seg; s++)
                    {
                        float a0 = s * Mathf.PI * 2f / seg, a1 = (s + 1) * Mathf.PI * 2f / seg;
                        Vector3 p0 = new Vector3(Mathf.Cos(a0), 0, Mathf.Sin(a0)), p1 = new Vector3(Mathf.Cos(a1), 0, Mathf.Sin(a1));
                        Quad(bottom + p0 * ra + Vector3.up * y0, bottom + p0 * rb + Vector3.up * y1,
                             bottom + p1 * rb + Vector3.up * y1, bottom + p1 * ra + Vector3.up * y0, col);
                    }
                }
            }

            /// <summary>나무 · 구름: 납작한 팔면체 덩어리.</summary>
            public void Blob(Vector3 c0, Vector3 r, Color col)
            {
                Vector3 up = c0 + Vector3.up * r.y, dn = c0 - Vector3.up * r.y;
                Vector3[] ring = { c0 + Vector3.right * r.x, c0 + Vector3.forward * r.z, c0 - Vector3.right * r.x, c0 - Vector3.forward * r.z };
                for (int k = 0; k < 4; k++)
                {
                    Vector3 a = ring[k], b = ring[(k + 1) % 4];
                    Tri(up, b, a, col);
                    Tri(dn, a, b, col);
                }
            }

            /// <summary>팩에서 구운 메시(꼭짓점 색 있음)를 옮겨 붙인다. 빛은 노멀로 다시 굽는다.</summary>
            public void Add(PackMesh pm, Vector3 bottom, float yaw, Vector3 scale, Color tint)
            {
                var q = Quaternion.Euler(0, yaw, 0);
                int i0 = v.Count;
                for (int k = 0; k < pm.v.Length; k++)
                {
                    Vector3 lp = Vector3.Scale(pm.v[k] - pm.pivot, scale);
                    Vector3 p = bottom + q * lp;
                    Vector3 n = (q * Vector3.Scale(pm.n[k], new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z))).normalized;
                    Color col = pm.c[k] * tint;
                    v.Add(p); c.Add(Lit(col, Shade(n), p));
                }
                for (int k = 0; k < pm.t.Length; k++) t.Add(i0 + pm.t[k]);
            }

            public Mesh Build(string name)
            {
                var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                m.SetVertices(v); m.SetColors(c); m.SetTriangles(t, 0);
                m.RecalculateNormals(); m.RecalculateBounds();
                return m;
            }
        }

        /// <summary>팩 메시 한 개의 꼭짓점 · 색 · 노멀 (바닥 가운데가 원점이 되게 pivot을 잡아 둔다).</summary>
        class PackMesh
        {
            public Vector3[] v, n; public Color[] c; public int[] t; public Vector3 pivot, size;
        }

        const string PackDir = "Assets/RobotPretend/Art/Packs/Backdrop/";

        static PackMesh LoadPack(string name)
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(PackDir + name + ".fbx");
            if (go == null) return null;
            var vs = new List<Vector3>(); var ns = new List<Vector3>(); var cs = new List<Color>(); var ts = new List<int>();
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                var m = mf.sharedMesh; if (m == null) continue;
                var mtx = go.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                int b = vs.Count;
                var mv = m.vertices; var mn = m.normals; var mc = m.colors;
                for (int k = 0; k < mv.Length; k++)
                {
                    vs.Add(mtx.MultiplyPoint3x4(mv[k]));
                    ns.Add(mn.Length == mv.Length ? mtx.MultiplyVector(mn[k]).normalized : Vector3.up);
                    cs.Add(mc.Length == mv.Length ? mc[k] : new Color(0.7f, 0.7f, 0.7f));
                }
                foreach (var ti in m.triangles) ts.Add(b + ti);
            }
            if (vs.Count == 0) return null;
            var bb = new Bounds(vs[0], Vector3.zero);
            foreach (var p in vs) bb.Encapsulate(p);
            return new PackMesh { v = vs.ToArray(), n = ns.ToArray(), c = cs.ToArray(), t = ts.ToArray(), pivot = new Vector3(bb.center.x, bb.min.y, bb.center.z), size = bb.size };
        }

        static List<PackMesh> LoadAll(params string[] names)
        {
            var l = new List<PackMesh>();
            foreach (var n in names) { var pm = LoadPack(n); if (pm != null) l.Add(pm); }
            return l;
        }

        static float Shade(Vector3 n) => 0.55f + 0.45f * Mathf.Clamp01(Vector3.Dot(n, SunDir)) + (n.y > 0.7f ? 0.05f : 0f);

        /// <summary>밝기를 곱하고, 알파에 "먼 정도"를 넣는다.</summary>
        static Color Lit(Color col, float sh, Vector3 p)
        {
            float dist = Vector3.Distance(new Vector3(p.x, 0, p.z), Center);
            float far = Mathf.Clamp01((dist - Inner) / 1300f);
            far = Mathf.Max(far, col.a < 1f ? 1f - col.a : 0f); // 색 알파로 따로 흐림을 줄 수도 있다 (구름 · 언덕)
            return new Color(col.r * sh, col.g * sh, col.b * sh, Mathf.Pow(far, 0.8f));
        }

        public static void Build(Transform parent)
        {
            if (parent == null) return;
            var shader = Resources.Load<Shader>("Shaders/Backdrop") ?? Shader.Find("RobotPretend/Backdrop");
            if (shader == null) { Debug.LogWarning("[Backdrop] 셰이더가 없어서 풍경을 건너뜀"); return; }
            EnsureFolder(Dir);
            var old = parent.Find("Backdrop");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var root = new GameObject("Backdrop").transform;
            root.SetParent(parent, false);
            root.gameObject.AddComponent<BackdropSky>();
            var rnd = new System.Random(4207);
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

            var mat = SaveMat("BD_Scenery", shader, 1f);
            var glow = SaveMat("BD_Glow", shader, 4f);

            // ---- 땅: 공장 둘레부터 지평선까지
            var ground = new MB();
            int segG = 64;
            for (int s = 0; s < segG; s++)
            {
                float a0 = s * Mathf.PI * 2f / segG, a1 = (s + 1) * Mathf.PI * 2f / segG;
                float[] rr = { Inner - 40f, 400f, 900f, 2200f };
                for (int k = 0; k < rr.Length - 1; k++)
                {
                    Vector3 Pt(float a, float r) => Center + new Vector3(Mathf.Cos(a) * r, -0.6f, Mathf.Sin(a) * r);
                    Color gc = k == 0 ? new Color(0.46f, 0.45f, 0.42f) : new Color(0.42f, 0.47f, 0.36f);
                    ground.Quad(Pt(a0, rr[k]), Pt(a0, rr[k + 1]), Pt(a1, rr[k + 1]), Pt(a1, rr[k]), gc);
                }
            }
            Put(root, "BD_Ground", ground, mat);

            // ---- 공장 단지: 낮고 넓은 건물들 (베이지 · 회색 · 벽돌), 지붕 위 작은 설비
            Color[] walls = { new Color(0.78f, 0.74f, 0.66f), new Color(0.66f, 0.66f, 0.64f), new Color(0.62f, 0.48f, 0.38f), new Color(0.72f, 0.70f, 0.64f), new Color(0.55f, 0.56f, 0.57f) };
            var town = new MB();
            var kBuild = LoadAll("building-a", "building-b", "building-c", "building-d", "building-e", "building-f", "building-g", "building-h", "building-i", "building-j",
                                 "building-k", "building-l", "building-m", "building-n", "building-o", "building-p", "building-q", "building-r", "building-s", "building-t");
            var kExtra = LoadAll("detail-tank-large", "water-tower");
            const float PackRange = 820f; // 이 안쪽은 Kenney 공장 모델, 바깥은 단순 상자 (멀어서 차이가 안 보인다)
            int placed = 0, packed = 0;
            for (int tries = 0; tries < 4000 && placed < 900; tries++)
            {
                float ang = R(0f, Mathf.PI * 2f), rad = Mathf.Lerp(Inner + 15f, 1050f, Mathf.Pow(R(0f, 1f), 0.75f));
                Vector3 p = Center + new Vector3(Mathf.Cos(ang) * rad, -0.5f, Mathf.Sin(ang) * rad);
                // 큰 길: 공장에서 뻗어 나가는 네 방향 길은 비운다
                float deg = Mathf.Repeat(ang * Mathf.Rad2Deg, 90f);
                if (deg < 2.2f || deg > 87.8f) continue;
                float sx = R(14f, 55f), sz = R(12f, 40f), sy = R(5f, 18f) * (R(0f, 1f) < 0.12f ? 1.8f : 1f);
                float yaw = Mathf.Round(R(-1f, 1f)) * 90f + R(-3f, 3f) + ang * Mathf.Rad2Deg * 0f;
                Color col = walls[rnd.Next(walls.Length)];
                if (rad < PackRange && kBuild.Count > 0)
                {
                    // 영상처럼 낮고 넓은 공장: Kenney 건물을 키워서 (팩 1칸 ≈ 2 m → 약 10~14배)
                    var pm = kBuild[rnd.Next(kBuild.Count)];
                    float k = R(9f, 14f);
                    town.Add(pm, p, Mathf.Round(R(0f, 3.99f)) * 90f, new Vector3(k, k * R(0.85f, 1.15f), k), Color.Lerp(Color.white, col, 0.25f));
                    if (kExtra.Count > 0 && R(0f, 1f) < 0.18f)
                    {
                        var ex = kExtra[rnd.Next(kExtra.Count)];
                        town.Add(ex, p + new Vector3(R(-1f, 1f), 0, R(-1f, 1f)).normalized * (pm.size.x * k * 0.7f + 8f), R(0f, 360f), Vector3.one * R(8f, 11f), Color.white);
                    }
                    placed++; packed++;
                    continue;
                }
                town.Box(p, new Vector3(sx, sy, sz), yaw, col);
                // 지붕 설비
                int n = rnd.Next(0, 3);
                for (int k = 0; k < n; k++)
                    town.Box(p + Quaternion.Euler(0, yaw, 0) * new Vector3(R(-sx / 3, sx / 3), sy, R(-sz / 3, sz / 3)), new Vector3(R(3f, 7f), R(1.5f, 4f), R(3f, 6f)), yaw, new Color(0.5f, 0.52f, 0.54f));
                // 톱니 지붕 공장 일부
                if (R(0f, 1f) < 0.15f)
                    for (float u = -sx / 2 + 3f; u < sx / 2 - 2f; u += 6f)
                        town.Box(p + Quaternion.Euler(0, yaw, 0) * new Vector3(u, sy, 0), new Vector3(2.5f, 3f, sz * 0.9f), yaw, col * 0.92f);
                placed++;
            }
            Put(root, "BD_Town", town, mat);

            // ---- 굴뚝: 빨강·흰 줄무늬 + 연기
            var stacks = new MB();
            var kChim = LoadAll("chimney-medium", "chimney-large");
            var smokeAt = new List<Vector3>();
            for (int k = 0; k < 26; k++)
            {
                float ang = R(0f, Mathf.PI * 2f), rad = R(Inner + 60f, 950f);
                Vector3 p = Center + new Vector3(Mathf.Cos(ang) * rad, -0.5f, Mathf.Sin(ang) * rad);
                float h = R(40f, 95f), r = R(2.2f, 4.2f);
                bool striped = k % 3 != 2;
                if (!striped && kChim.Count > 0)
                {
                    var cm = kChim[rnd.Next(kChim.Count)];
                    float sxz = 9f, sy = h / Mathf.Max(0.5f, cm.size.y);
                    stacks.Add(cm, p, R(0f, 360f), new Vector3(sxz, sy, sxz), Color.white);
                    if (smokeAt.Count < 12) smokeAt.Add(p + Vector3.up * h);
                    continue;
                }
                stacks.Cylinder(p, r, r * 0.75f, h, 10, f => striped ? ((int)(f * 8f) % 2 == 0 ? new Color(0.72f, 0.2f, 0.16f) : new Color(0.9f, 0.88f, 0.84f)) : new Color(0.52f, 0.5f, 0.48f), 8);
                if (smokeAt.Count < 12) smokeAt.Add(p + Vector3.up * h);
            }
            Put(root, "BD_Stacks", stacks, mat);
            var smokeMat = SmokeMaterial();
            foreach (var sp in smokeAt) Smoke(root, sp, smokeMat);

            // ---- 오르도 탑 (멀리, 북동쪽): 녹슨 둥근 탑 + 고리 + 붉은 눈
            Vector3 op = Center + new Vector3(520f, -0.5f, 420f);
            var ordo = new MB();
            Color rust = new Color(0.56f, 0.38f, 0.28f);
            ordo.Cylinder(op, 34f, 30f, 95f, 20, f => rust, 4);
            ordo.Cylinder(op + Vector3.up * 95f, 38f, 38f, 8f, 20, f => new Color(0.4f, 0.3f, 0.24f));
            ordo.Cylinder(op + Vector3.up * 103f, 26f, 20f, 40f, 20, f => rust * 1.05f, 2);
            ordo.Cylinder(op + Vector3.up * 143f, 4f, 1.5f, 30f, 8, f => new Color(0.3f, 0.3f, 0.32f));
            Put(root, "BD_OrdoTower", ordo, mat);
            var eye = new MB();
            Vector3 toFactory = (Center - op); toFactory.y = 0; toFactory.Normalize();
            Vector3 eyeC = op + Vector3.up * 122f + toFactory * 23.5f;
            Vector3 side = Vector3.Cross(Vector3.up, toFactory);
            for (int s = 0; s < 16; s++)
            {
                float a0 = s * Mathf.PI * 2f / 16, a1 = (s + 1) * Mathf.PI * 2f / 16;
                Vector3 o0 = side * Mathf.Cos(a0) + Vector3.up * Mathf.Sin(a0), o1 = side * Mathf.Cos(a1) + Vector3.up * Mathf.Sin(a1);
                eye.Quad(eyeC + o0 * 7f, eyeC + o0 * 9.5f, eyeC + o1 * 9.5f, eyeC + o1 * 7f, new Color(1f, 0.18f, 0.12f, 0.75f));
            }
            Put(root, "BD_OrdoEye", eye, glow);

            // ---- 나무: 단지 사이사이와 바깥 숲
            var trees = new MB();
            var nTrees = LoadAll("CommonTree_1", "CommonTree_2", "CommonTree_3", "Pine_1", "Pine_2", "Pine_3");
            var nBush = LoadAll("Bush_Common");
            int packedTrees = 0;
            for (int k = 0; k < 2200; k++)
            {
                float ang = R(0f, Mathf.PI * 2f), rad = Mathf.Lerp(Inner + 30f, 1500f, Mathf.Sqrt(R(0f, 1f)));
                Vector3 p = Center + new Vector3(Mathf.Cos(ang) * rad, -0.5f, Mathf.Sin(ang) * rad);
                float s = R(4f, 8f) * (rad > 1000f ? 1.4f : 1f);
                Color g = Color.Lerp(new Color(0.24f, 0.4f, 0.2f), new Color(0.38f, 0.5f, 0.26f), R(0f, 1f));
                if (rad < 900f && nTrees.Count > 0)
                {
                    // Quaternius 나무 (약 7 m짜리 → 1.6~2.6배). 덤불을 곁들인다.
                    var tm = nTrees[rnd.Next(nTrees.Count)];
                    float ts = R(1.6f, 2.6f);
                    trees.Add(tm, p, R(0f, 360f), Vector3.one * ts, Color.Lerp(Color.white, g * 1.6f, 0.3f));
                    if (nBush.Count > 0 && R(0f, 1f) < 0.3f) trees.Add(nBush[0], p + new Vector3(R(-6f, 6f), 0, R(-6f, 6f)), R(0f, 360f), Vector3.one * R(2f, 3f), Color.white);
                    packedTrees++;
                    continue;
                }
                trees.Blob(p + Vector3.up * s * 1.1f, new Vector3(s, s * 1.2f, s), g);
            }
            Put(root, "BD_Trees", trees, mat);

            // ---- 언덕: 지평선을 두르는 낮은 산줄기 (멀어서 푸르스름하게 흐림)
            var hills = new MB();
            int segH = 96;
            float Ht(int s) => 45f + 55f * Mathf.PerlinNoise(s * 0.18f, 3.1f) + 30f * Mathf.PerlinNoise(s * 0.55f, 7.7f);
            for (int s = 0; s < segH; s++)
            {
                float a0 = s * Mathf.PI * 2f / segH, a1 = (s + 1) * Mathf.PI * 2f / segH;
                Vector3 In(float a) => Center + new Vector3(Mathf.Cos(a) * 1500f, -0.5f, Mathf.Sin(a) * 1500f);
                Vector3 Top(float a, float h) => Center + new Vector3(Mathf.Cos(a) * 1850f, h, Mathf.Sin(a) * 1850f);
                hills.Quad(In(a0), Top(a0, Ht(s)), Top(a1, Ht(s + 1)), In(a1), new Color(0.36f, 0.44f, 0.36f, 0.35f));
            }
            Put(root, "BD_Hills", hills, mat);

            // ---- 구름: 높이 떠 있는 납작한 뭉게구름
            var clouds = new MB();
            for (int k = 0; k < 40; k++)
            {
                float ang = R(0f, Mathf.PI * 2f), rad = R(500f, 1600f);
                Vector3 p = Center + new Vector3(Mathf.Cos(ang) * rad, R(260f, 420f), Mathf.Sin(ang) * rad);
                int puffs = rnd.Next(3, 7);
                for (int q = 0; q < puffs; q++)
                    clouds.Blob(p + new Vector3(R(-60f, 60f), R(-8f, 14f), R(-30f, 30f)), new Vector3(R(30f, 60f), R(14f, 24f), R(22f, 40f)), new Color(1f, 1f, 1f, 0.65f));
            }
            Put(root, "BD_Clouds", clouds, mat);

            AssetDatabase.SaveAssets();
            Debug.Log($"[Backdrop] 풍경: 건물 {placed} (팩 모델 {packed}), 굴뚝 26 (연기 {smokeAt.Count}), 나무 2200 (팩 모델 {packedTrees})");
        }

        static void Put(Transform root, string name, MB mb, Material mat)
        {
            string path = $"{Dir}/{name}.asset";
            var mesh = mb.Build(name);
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            go.isStatic = false; // WorldCulling이 숨기지 않게
        }

        static Material SaveMat(string name, Shader sh, float emit)
        {
            string path = $"{Dir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh) { name = name }; AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            m.SetFloat("_Emit", emit);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material SmokeMaterial()
        {
            string path = $"{Dir}/BD_Smoke.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            bool urp = sh != null;
            if (!urp) sh = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            if (sh == null) return null;
            if (m == null) { m = new Material(sh) { name = "BD_Smoke" }; AssetDatabase.CreateAsset(m, path); }
            m.shader = sh;
            if (urp)
            {
                m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
            }
            var dot = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/RobotPretend/Generated/HeroLook/HL_SoftDot.png");
            if (dot != null) { if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", dot); if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", dot); }
            MaterialUtil.SetBaseColor(m, Color.white);
            m.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        static void Smoke(Transform root, Vector3 top, Material m)
        {
            var go = new GameObject("BD_Smoke");
            go.transform.SetParent(root, false);
            go.transform.position = top;
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.prewarm = true; main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(18f, 26f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 4f);
            main.startSize = new ParticleSystem.MinMaxCurve(10f, 18f);
            main.startColor = new Color(0.85f, 0.85f, 0.84f, 0.38f);
            main.maxParticles = 60;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = 2.2f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 8f; sh.radius = 1.5f;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(2.5f, 4f); vel.y = new ParticleSystem.MinMaxCurve(0f, 0f); vel.z = new ParticleSystem.MinMaxCurve(1f, 2f);
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 2.6f));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.8f, 0.8f, 0.8f), 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = m;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.maxParticleSize = 3f;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
