using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RobotPretend.EditorTools
{
    /// <summary>
    /// 아트 패스: 회색 상자로 만든 공간 위에 무료 팩 모델(Kenney, Quaternius)을 배치하고 조명을 다시 맞춘다.
    /// 배치 데이터: Assets/RobotPretend/Data/ArtPass/{name}.json (Tools/ArtPass/*.py가 만든다).
    /// - 상자(충돌체)는 그대로 두고 겉모습만 끈다. 게임 규칙, 길, 경비 경로는 바뀌지 않는다.
    /// - 모델은 바운딩 박스 바닥 가운데를 목표 위치에 맞춘다 (모델마다 원점이 달라도 된다).
    /// - 팩이 없으면 아무것도 하지 않는다 (상자 모습 그대로).
    /// </summary>
    public static class ArtPass
    {
        public const string PackRoot = "Assets/RobotPretend/Art/Packs/";
        const string DataDir = "Assets/RobotPretend/Data/ArtPass/";
        const string MatDir = "Assets/RobotPretend/Generated/Materials/ArtPass";
        const string QTex = PackRoot + "Quaternius_SciFi/Textures/";
        const string KTex = PackRoot + "Kenney_Factory/Textures/";
        const string ETex = PackRoot + "Quaternius_Essentials/Textures/";

        [Serializable] class Region { public float[] center; public float[] size; }
        [Serializable] class Hide { public Region region; public string[] names; public string[] prefixes; }
        [Serializable] class LightSet { public string prefix; public float intensity; public float range; public float[] color; }
        [Serializable] class LightAdd { public string type; public float[] p; public float[] color; public float intensity; public float range; }
        [Serializable] class Lights { public LightSet[] set; public LightAdd[] add; }
        [Serializable]
        class Item
        {
            public string m; public float[] c; public float yaw; public float[] s; public bool flip;
            public float[] tint; public bool col; public float[] face; public float[] box; public string mat; public float[] fit;
        }
        [Serializable] class Data { public string name; public Item[] items; public Hide hide; public Lights lights; }

        static readonly Dictionary<string, Material> s_Mats = new Dictionary<string, Material>();
        static Func<string, Material> s_Named;

        public static bool PacksPresent =>
            AssetDatabase.IsValidFolder(PackRoot + "Quaternius_SciFi") && AssetDatabase.IsValidFolder(PackRoot + "Kenney_Factory");

        /// <param name="namedMat">씬 빌더의 머티리얼 (Mustard 등), 상자 항목에 쓴다</param>
        public static void Apply(string name, Transform level, Func<string, Material> namedMat)
        {
            if (!PacksPresent) { Debug.Log("[ArtPass] 팩이 없어서 건너뜀: " + PackRoot); return; }
            string path = DataDir + name + ".json";
            if (!File.Exists(path)) { Debug.LogWarning("[ArtPass] 배치 데이터 없음: " + path); return; }
            var data = JsonUtility.FromJson<Data>(File.ReadAllText(path));
            s_Mats.Clear();
            s_Named = namedMat;
            EnsureFolder(MatDir);

            var root = new GameObject("ArtPass_" + name).transform;
            root.SetParent(level, false);

            HideOld(level, data.hide, root);

            int placed = 0, missing = 0;
            foreach (var it in data.items)
            {
                if (it.box != null && it.box.Length == 3)
                {
                    PlaceBox(it, root, namedMat);
                    continue;
                }
                if (Place(it, root)) placed++; else missing++;
            }
            RetuneLights(level, data.lights, data.hide?.region, root);
            Debug.Log($"[ArtPass] {name}: 모델 {placed}개 배치" + (missing > 0 ? $", 못 찾은 모델 {missing}개" : ""));
        }

        // ------------------------------------------------------------------
        // 배치
        // ------------------------------------------------------------------

        static string ModelPath(string id)
        {
            int k = id.IndexOf('/');
            string pack = id.Substring(0, k), rest = id.Substring(k + 1);
            string dir = pack == "Q" ? "Quaternius_SciFi/" : pack == "E" ? "Quaternius_Essentials/" : "Kenney_Factory/";
            return PackRoot + dir + rest + ".fbx";
        }

        static bool Place(Item it, Transform parent)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath(it.m));
            if (fbx == null) { Debug.LogWarning("[ArtPass] 모델 없음: " + ModelPath(it.m)); return false; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            go.transform.SetParent(parent, false);
            var rends = go.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) { UnityEngine.Object.DestroyImmediate(go); return false; }

            // 단위 보정: cm로 들어온 파일이면 100배 차이가 난다
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            var b0 = Bounds(rends);
            float big = Mathf.Max(b0.size.x, b0.size.y, b0.size.z);
            float unit = big > 60f ? 0.01f : (big < 0.06f && big > 0f ? 100f : 1f);

            Vector3 s = it.s != null && it.s.Length == 3 ? new Vector3(it.s[0], it.s[1], it.s[2]) : Vector3.one;
            go.transform.localScale = s * unit;
            Vector3 target = V(it.c);
            float yaw = it.yaw;
            if (it.fit != null && it.fit.Length == 3)
            {
                // 목표 크기(월드)에 맞게 축마다 늘린다
                go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                var bf = Bounds(rends);
                Vector3 k = new Vector3(it.fit[0] / Mathf.Max(0.001f, bf.size.x), it.fit[1] / Mathf.Max(0.001f, bf.size.y), it.fit[2] / Mathf.Max(0.001f, bf.size.z));
                if (Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)) < 1f || Mathf.Abs(Mathf.DeltaAngle(yaw, -90f)) < 1f) k = new Vector3(k.z, k.y, k.x);
                go.transform.localScale = Vector3.Scale(go.transform.localScale, k);
            }
            Settle(go, rends, yaw, it.flip, target);

            // 벽: 모델 원점은 늘 면 쪽에 있다. 원점이 반대편이면 180도 돌린다
            if (it.face != null && it.face.Length == 2)
            {
                var bc = Bounds(rends).center;
                Vector3 toPivot = go.transform.position - bc;
                if (toPivot.x * it.face[0] + toPivot.z * it.face[1] < -0.01f)
                    Settle(go, rends, yaw + 180f, it.flip, target);
            }

            foreach (var r in rends)
            {
                var src = r.sharedMaterials;
                var dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++) dst[i] = Remap(src[i], it.tint);
                r.sharedMaterials = dst;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            }

            if (it.col)
            {
                var b = Bounds(rends);
                var box = go.AddComponent<BoxCollider>();
                box.center = go.transform.InverseTransformPoint(b.center);
                Vector3 ls = go.transform.InverseTransformVector(b.size);
                box.size = new Vector3(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z));
            }
            SetStatic(go);
            return true;
        }

        static void Settle(GameObject go, Renderer[] rends, float yaw, bool flip, Vector3 target)
        {
            go.transform.rotation = Quaternion.Euler(flip ? 180f : 0f, yaw, 0f);
            go.transform.position = Vector3.zero;
            var b = Bounds(rends);
            go.transform.position = target - new Vector3(b.center.x, b.min.y, b.center.z);
        }

        static void PlaceBox(Item it, Transform parent, Func<string, Material> namedMat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "ArtBox_" + it.mat;
            UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.rotation = Quaternion.Euler(0, it.yaw, 0);
            go.transform.localScale = new Vector3(it.box[0], it.box[1], it.box[2]);
            go.transform.position = V(it.c);
            var m = namedMat != null ? namedMat(it.mat) : null;
            if (m != null) go.GetComponent<MeshRenderer>().sharedMaterial = m;
            go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            SetStatic(go);
        }

        static Bounds Bounds(Renderer[] rends)
        {
            var b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);
            return b;
        }

        // ------------------------------------------------------------------
        // 머티리얼: 팩 원본 이름 → 우리 색 (오프화이트 + 머스터드 + 어두운 강철)
        // ------------------------------------------------------------------

        static readonly Color OffWhite = new Color(0.93f, 0.91f, 0.86f);

        static Material Remap(Material src, float[] tint)
        {
            string n = src != null ? src.name : "";
            // 씬 빌더 머티리얼을 그대로 쓰는 것들 (유리, 검정, 빨간 경고등)
            string named = n.StartsWith("M_Glass") ? "GlassPane" : n.StartsWith("M_Black") ? "BlackRubber"
                : n.StartsWith("M_LightFade_Red") ? "RedGlow" : n.StartsWith("M_Decal_Screen") ? "CyanGlow" : null;
            if (named != null && s_Named != null)
            {
                var nm = s_Named(named);
                if (nm != null) return nm;
            }
            string key;
            if (n.StartsWith("MI_Trim_01")) key = "Q_Trim01";
            else if (n.StartsWith("MI_Trim_02")) key = "Q_Trim02";
            else if (n.Contains("Trim_03") || n.Contains("Cables")) key = "Q_Trim03";
            else if (n.StartsWith("MI_PaddedWall")) key = "Q_Padded";
            else if (n.StartsWith("M_Light")) key = "Q_Light";
            else if (n.StartsWith("M_Decal") || n.StartsWith("MI_Decal")) key = "Q_Decal";
            else if (n.StartsWith("colormap")) key = "K_Color";
            else if (n.StartsWith("MI_Props_Batch1")) key = "E_Props1";
            else if (n.StartsWith("MI_Props_Batch2")) key = "E_Props2";
            else if (n.StartsWith("MI_Props_Crates")) key = "E_Crates";
            else key = "Q_Trim02";

            Color t = tint != null && tint.Length == 3 ? new Color(tint[0], tint[1], tint[2]) : Color.white;
            string full = tint != null ? $"{key}_{ColorUtility.ToHtmlStringRGB(t)}" : key;
            if (s_Mats.TryGetValue(full, out var cached)) return cached;

            Material m;
            switch (key)
            {
                case "Q_Trim01": m = Lit(QTex + "T_Trim_01_BaseColor.png", QTex + "T_Trim_01_Normal.png", OffWhite * t, 0.5f, 0.25f); break;
                case "Q_Trim02": m = Lit(QTex + "T_Trim_02_BaseColor.png", QTex + "T_Trim_02_Normal.png", OffWhite * t, 0.45f, 0.15f); break;
                case "Q_Trim03": m = Lit(QTex + "T_Trim_03_BaseColor.png", QTex + "T_Trim_03_Normal.png", new Color(0.55f, 0.56f, 0.58f) * t, 0.5f, 0.4f); break;
                case "Q_Padded": m = Lit(QTex + "T_PaddedWall_BaseColor.png", QTex + "T_PaddedWall_Normal.png", new Color(1f, 0.92f, 0.7f) * t, 0.4f, 0.1f); break;
                case "E_Props1": m = Lit(ETex + "T_Props_Batch1_BaseColor.png", ETex + "T_Props_Batch1_Normal.png", Color.white * t, 0.45f, 0.2f); break;
                case "E_Props2": m = Lit(ETex + "T_Props_Batch2_BaseColor.png", ETex + "T_Props_Batch2_Normal.png", Color.white * t, 0.45f, 0.2f); break;
                case "E_Crates": m = Lit(ETex + "T_Props_Crates_BaseColor.png", ETex + "T_Props_Crates_Normal.png", Color.white * t, 0.35f, 0.1f); break;
                case "Q_Light": m = MaterialUtil.CreateEmissive(new Color(0.95f, 0.97f, 1f), 4f); break;
                case "Q_Decal": m = Lit(QTex + "T_Decals.png", null, Color.white * t, 0.4f, 0f); Cutout(m); break;
                default: m = Lit(KTex + "colormap_robotpretend.png", null, Color.white * t, 0.55f, 0.15f); break;
            }
            m.name = "ArtPass_" + full;
            string path = $"{MatDir}/{m.name}.mat";
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old != null) { old.shader = m.shader; old.CopyPropertiesFromMaterial(m); old.shaderKeywords = m.shaderKeywords; EditorUtility.SetDirty(old); m = old; }
            else AssetDatabase.CreateAsset(m, path);
            s_Mats[full] = m;
            return m;
        }

        static Material Lit(string basePath, string normalPath, Color color, float smooth, float metal)
        {
            var m = MaterialUtil.CreateLit(color, smooth, metal);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(basePath);
            if (tex != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            }
            if (normalPath != null)
            {
                var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
                if (nrm != null && m.HasProperty("_BumpMap"))
                {
                    m.SetTexture("_BumpMap", nrm);
                    m.EnableKeyword("_NORMALMAP");
                }
            }
            return m;
        }

        static void Cutout(Material m)
        {
            if (m.HasProperty("_AlphaClip")) { m.SetFloat("_AlphaClip", 1f); m.EnableKeyword("_ALPHATEST_ON"); }
            if (m.HasProperty("_Cutoff")) m.SetFloat("_Cutoff", 0.5f);
            if (m.HasProperty("_Mode")) { m.SetFloat("_Mode", 1f); m.EnableKeyword("_ALPHATEST_ON"); }
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        }

        // ------------------------------------------------------------------
        // 기존 상자 겉모습 끄기 · 조명 다시 맞추기
        // ------------------------------------------------------------------

        static bool InRegion(Region r, Vector3 p)
        {
            if (r == null || r.center == null || r.size == null) return true;
            var b = new Bounds(V(r.center), V(r.size));
            return b.Contains(p);
        }

        static void HideOld(Transform level, Hide hide, Transform skip)
        {
            if (hide == null) return;
            var names = new HashSet<string>(hide.names ?? new string[0]);
            int n = 0;
            foreach (var r in level.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.transform.IsChildOf(skip)) continue;
                if (!InRegion(hide.region, r.bounds.center)) continue;
                bool match = false;
                // 이름 또는 "부모/이름" 또는 KitProp처럼 자식 메시를 가진 물건의 이름
                for (var t = r.transform; t != null && t != level && !match; t = t.parent)
                {
                    if (names.Contains(t.name)) match = true;
                    else if (t.parent != null && names.Contains(t.parent.name + "/" + t.name)) match = true;
                    else if (hide.prefixes != null)
                        foreach (var p in hide.prefixes) if (t.name.StartsWith(p)) { match = true; break; }
                }
                if (!match) continue;
                r.enabled = false;
                n++;
            }
            Debug.Log($"[ArtPass] 상자 겉모습 {n}개 끔 (충돌체는 그대로)");
        }

        static void RetuneLights(Transform level, Lights lights, Region region, Transform root)
        {
            if (lights == null) return;
            if (lights.set != null)
                foreach (var l in level.GetComponentsInChildren<Light>(true))
                {
                    if (!InRegion(region, l.transform.position)) continue;
                    foreach (var s in lights.set)
                    {
                        if (!l.name.StartsWith(s.prefix)) continue;
                        if (s.intensity > 0f) l.intensity = s.intensity;
                        if (s.range > 0f) l.range = s.range;
                        if (s.color != null && s.color.Length == 3) l.color = new Color(s.color[0], s.color[1], s.color[2]);
                        break;
                    }
                }
            if (lights.add != null)
                foreach (var a in lights.add)
                {
                    var go = new GameObject("ArtLight");
                    go.transform.SetParent(root, false);
                    go.transform.position = V(a.p);
                    var l = go.AddComponent<Light>();
                    l.type = a.type == "spot" ? LightType.Spot : LightType.Point;
                    l.color = a.color != null && a.color.Length == 3 ? new Color(a.color[0], a.color[1], a.color[2]) : Color.white;
                    l.intensity = a.intensity;
                    l.range = a.range;
                    l.shadows = LightShadows.None;
                }
        }

        // ------------------------------------------------------------------
        // 자동 꾸미기: 챕터의 상자 벽 · 바닥 · 천장 · 기둥 · 천장 등 위에 팩 모델을 덧씌운다.
        // 상자는 그대로 두고(겉모습도 유지) 바깥에 판을 붙이므로, 모서리 틈이나 충돌이 바뀌지 않는다.
        // ------------------------------------------------------------------

        public class Style
        {
            public Color wall = Color.white, floor = Color.white, ceiling = new Color(0.32f, 0.33f, 0.36f);
            public string band = "DarkSteel"; // 벽 아래 띠 머티리얼 (null이면 없음). 노랑은 밋밋해서 어두운 금속으로
            public float bandHeight = 0.4f;
        }

        public static Style ActStyle(int chapter)
        {
            if (chapter <= 3) return new Style();
            if (chapter <= 6)   // 2막: 주황 나트륨등 물류동, 따뜻하고 낡은 회색
                return new Style { wall = new Color(0.9f, 0.82f, 0.7f), floor = new Color(0.85f, 0.8f, 0.72f), ceiling = new Color(0.3f, 0.27f, 0.24f) };
            // 3막: 남색 · 청록, 빨간 오르도 띠
            return new Style { wall = new Color(0.52f, 0.6f, 0.72f), floor = new Color(0.55f, 0.6f, 0.68f), ceiling = new Color(0.18f, 0.2f, 0.25f), band = "RedGlow", bandHeight = 0.06f };
        }

        static readonly HashSet<string> WallMats = new HashSet<string> { "OffWhite", "DarkSteel", "Corrugated", "Concrete", "ConcreteDark" };
        static readonly HashSet<string> FloorMats = new HashSet<string> { "Concrete", "FloorDark", "DarkSteel", "Corrugated", "ConcreteDark" };

        // ------------------------------------------------------------------
        // 하나로 이어진 공장 (RoomLayoutBuilder.BuildInto): 방마다 그 건물 막의 색으로 꾸미고, 복도에는 소품을 놓는다.
        // ------------------------------------------------------------------

        /// <summary>방의 막: 방에 적힌 막, 통로(0)는 위치로 (생산동 x&lt;50 = 1막, 물류동 = 2막, 관리동 x&gt;125 = 3막). B2 는 3막.</summary>
        static int ActOf(RoomAnchor a)
        {
            if (a.act > 0) return a.act;
            if (a.floor == "B2") return 3;
            float x = a.Center.x;
            return x < 50f ? 1 : x < 125f ? 2 : 3;
        }

        static bool s_Quiet;

        public static void AutoDressRooms(Transform factory, Func<string, Material> namedMat)
        {
            if (factory != null) Backdrop.Build(factory.parent != null ? factory.parent : factory); // 공장 밖 풍경 (팩 없이도)
            if (!PacksPresent || factory == null) return;
            int rooms = 0, halls = 0;
            s_Quiet = true;
            try
            {
                foreach (var a in factory.GetComponentsInChildren<RoomAnchor>(true))
                {
                    int act = ActOf(a);
                    if (a.id != "hideout") // 숨은 기지는 팩 벽판 대신 맨 콘크리트 지하실 그대로 (HeroLook이 질감을 입힌다)
                        AutoDress(a.transform, null, ActStyle(act == 1 ? 1 : act == 2 ? 4 : 7), namedMat, a.id);
                    rooms++;
                    if (a.passage && (a.id.StartsWith("hall_") || a.id.StartsWith("tunnel_") || a.id.StartsWith("pass_")))
                    { DressHall(a, act); halls++; }
                    if (!HeroLook.Rooms.Contains(a.id)) HeroLook.FillLamps(a); // 어두운 방(계단실 등)에 최소 조명
                    if (HeroLook.Rooms.Contains(a.id)) HeroLook.Apply(a); // 영상 느낌 완성본 (은률 님 확인 뒤 다른 방에도)
                }
            }
            finally { s_Quiet = false; }
            Debug.Log($"[ArtPass] 하나의 맵: 방 {rooms}곳 꾸밈, 복도 {halls}곳 소품");
        }

        /// <summary>복도 소품을 놓지 않는 구간 (월드 x): 게임 요소가 있는 곳.</summary>
        static readonly (string id, float x0, float x1)[] HallKeepClear =
        {
            ("hall_prod_3f", 25f, 43f),   // 3F 점호 줄
            ("hall_logi_3f", 128.5f, 134f), // 챕터 6 끝 셔터
            ("hall_prod_1f", 16.5f, 19.5f), // 정비실 문
            ("hall_logi_1f", 100.5f, 103.5f) // 정비실 문
        };

        /// <summary>
        /// 복도가 휑하지 않게: 벽이 있는 구간에만 (방 문 앞은 비움) 벽에 붙는 소품을 번갈아 놓고,
        /// 천장 아래에는 배관 받침을 이어 단다. 가운데 통로 폭은 2.4 m 이상 남긴다.
        /// </summary>
        static void DressHall(RoomAnchor a, int act)
        {
            var outRoot = new GameObject("ArtPass_Hall").transform;
            outRoot.SetParent(a.transform, false);
            bool alongX = a.size.x >= a.size.z;
            float len = alongX ? a.size.x : a.size.z;
            Vector3 c = a.Center, ax = alongX ? Vector3.right : Vector3.forward, side = alongX ? Vector3.forward : Vector3.right;
            float half = (alongX ? a.size.z : a.size.x) / 2f;
            bool outdoor = a.size.y < 2f || a.transform.Find("Geometry/Ceiling") == null;
            // 천장 배관: 한쪽 벽을 따라 4 m 받침을 잇는다
            if (!outdoor)
                for (float t = -len / 2f + 2.2f; t <= len / 2f - 2.2f; t += 4.1f)
                    Swap("Q/Props/Prop_PipeHolder", c + ax * t + side * (half - 0.55f) + Vector3.up * (a.size.y - 0.95f), alongX ? 0f : 90f, new Vector3(4.1f, 0.8f, 0.9f), outRoot);
            // 벽에 붙는 소품: 벽 조각(HallWall) 중 긴 쪽 벽만
            string[] cycle = act == 1
                ? new[] { "E/Prop_Locker", "Q/Props/Prop_Crate4", "Q/Props/Prop_Computer", "E/Prop_Shelves_ThinShort", "Q/Props/Prop_Barrel_Large" }
                : act == 2
                    ? new[] { "E/Prop_Crate_Tarp", "Q/Props/Prop_Barrel_Large", "E/Prop_Shelves_ThinShort", "E/Prop_Crate", "E/Prop_Barrel2_Closed" }
                    : new[] { "Q/Props/Prop_Computer", "E/Prop_Locker", "Q/Props/Prop_Chest", "E/Prop_Barrel2_Open", "E/Prop_Shelves_ThinTall" };
            int k = 0;
            var geo = a.transform.Find("Geometry");
            if (geo == null) return;
            foreach (Transform w in geo)
            {
                if (w.name != "HallWall") continue;
                var mr = w.GetComponent<MeshRenderer>();
                if (mr == null) continue;
                var b = mr.bounds;
                float wl = alongX ? b.size.x : b.size.z, thick = alongX ? b.size.z : b.size.x;
                if (thick > 0.6f || wl < 2.6f) continue;            // 끝벽이나 짧은 조각은 건너뜀
                float wallCoord = alongX ? b.center.z : b.center.x, centerCoord = alongX ? c.z : c.x;
                float inward = wallCoord > centerCoord ? -1f : 1f;
                float from = (alongX ? b.min.x : b.min.z) + 1.0f, to = (alongX ? b.max.x : b.max.z) - 1.0f;
                for (float u = from; u <= to; u += 5.5f)
                {
                    float wx = alongX ? u : wallCoord + inward * 0.65f, wz = alongX ? wallCoord + inward * 0.65f : u; // 벽 판(0.2 m) 앞
                    bool skip = false;
                    foreach (var kc in HallKeepClear) if (kc.id == a.id && wx >= kc.x0 && wx <= kc.x1) skip = true;
                    if (skip) continue;
                    string m = cycle[k++ % cycle.Length];
                    float yaw = alongX ? (inward > 0 ? 0f : 180f) : (inward > 0 ? 90f : 270f);
                    Vector3 fit = m.Contains("Locker") ? new Vector3(0.8f, 1.9f, 0.5f)
                        : m.Contains("Shelves") ? new Vector3(1.6f, m.Contains("Tall") ? 2.2f : 1.3f, 0.45f)
                        : m.Contains("Computer") ? new Vector3(0.75f, 1.6f, 0.5f)
                        : m.Contains("Barrel") ? new Vector3(0.55f, 1.0f, 0.55f)
                        : m.Contains("Tarp") ? new Vector3(1.0f, 0.9f, 0.6f)
                        : new Vector3(0.8f, 0.8f, 0.6f);
                    Swap(m, new Vector3(wx, a.Center.y, wz), yaw, fit, outRoot);
                    if (m.Contains("Barrel")) Swap(m, new Vector3(wx, a.Center.y, wz) + ax * 0.65f, yaw + 40f, fit, outRoot);
                    // 소품 위 벽 환풍구 (실내만)
                    if (!outdoor && k % 2 == 0)
                    {
                        float vx = alongX ? wx : wallCoord + inward * 0.42f, vz = alongX ? wallCoord + inward * 0.42f : wz;
                        Swap("Q/Props/Prop_Vent_Wide", new Vector3(vx, a.Center.y + 2.2f, vz), yaw, new Vector3(1.2f, 0.5f, 0.12f), outRoot);
                    }
                }
            }
            foreach (var r in outRoot.GetComponentsInChildren<Renderer>()) r.gameObject.isStatic = true;
        }

        /// <summary>챕터 뿌리(Chapter2 ...) 아래 상자들을 꾸민다.</summary>
        public static void AutoDressChapters(Transform level, Func<string, Material> namedMat)
        {
            if (!PacksPresent) return;
            for (int ch = 2; ch <= 10; ch++)
            {
                var root = level.Find("Chapter" + ch);
                if (root != null) AutoDress(root, null, ActStyle(ch), namedMat, "Chapter" + ch);
            }
            DressMoving(level, namedMat);
        }

        /// <summary>챕터 1의 부품 창고 통로 · 정비실 (x 14~36). 키트 벽 대신 상자 벽에 팩 판을 붙인다.</summary>
        public static void DressCh1Rest(Transform level, Func<string, Material> namedMat)
        {
            if (!PacksPresent) return;
            foreach (Transform t in level)
            {
                var mr = t.GetComponent<MeshRenderer>();
                if (mr == null) continue;
                if (t.name.StartsWith("Store_Wall_") || t.name.StartsWith("Maint_Wall_")) mr.enabled = true;
                if (t.name.StartsWith("Kit_Store_") || t.name.StartsWith("Kit_Maint_")) mr.enabled = false;
            }
            foreach (var r in level.GetComponentsInChildren<MeshRenderer>())
                if (r.transform.parent != level && (r.transform.parent.name.StartsWith("Kit_Store_") || r.transform.parent.name.StartsWith("Kit_Maint_"))) r.enabled = false;
            AutoDress(level, new Bounds(new Vector3(25.3f, 2.5f, 0f), new Vector3(22.2f, 8f, 13.2f)), new Style(), namedMat, "Ch1Rest");
        }

        /// <param name="region">null이면 전부, 아니면 이 상자 안에 가운데가 있는 것만</param>
        public static void AutoDress(Transform root, Bounds? region, Style st, Func<string, Material> namedMat, string label)
        {
            if (!PacksPresent) return;
            s_Named = namedMat;
            EnsureFolder(MatDir);
            var outRoot = new GameObject("ArtPass_Auto_" + label).transform;
            outRoot.SetParent(root, false);
            // 바닥 해치처럼 위를 덮으면 안 되는 곳 (이름에 Hatch): 그 위에는 바닥 판을 깔지 않는다.
            s_KeepOut.Clear();
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.Contains("Hatch")) continue;
                var rs = t.GetComponentsInChildren<Renderer>(true);
                if (rs.Length == 0) continue;
                var kb = rs[0].bounds;
                foreach (var rr in rs) kb.Encapsulate(rr.bounds);
                kb.Expand(new Vector3(0.3f, 0f, 0.3f));
                s_KeepOut.Add(kb);
            }

            var boxes = new List<MeshRenderer>();
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>(false))
            {
                if (!r.enabled || r.transform.IsChildOf(outRoot)) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.name != "Cube") continue;
                if (r.sharedMaterial == null) continue;
                if (region.HasValue && !region.Value.Contains(r.bounds.center)) continue;
                if (Moves(r.transform, root)) continue;
                var e = r.transform.eulerAngles;
                if (Mathf.Abs(Mathf.DeltaAngle(e.x, 0)) > 1f || Mathf.Abs(Mathf.DeltaAngle(e.z, 0)) > 1f) continue;
                if (Mathf.Abs(Mathf.DeltaAngle(e.y, Mathf.Round(e.y / 90f) * 90f)) > 1f) continue;
                boxes.Add(r);
            }

            int walls = 0, floors = 0, ceils = 0, pillars = 0, lamps = 0, props = 0;
            foreach (var r in boxes)
            {
                var b = r.bounds; // 축에 맞춘 상자라서 bounds = 실제 크기
                string mat = r.sharedMaterial.name;
                string nm = r.name;
                Vector3 sz = b.size;
                float thin = Mathf.Min(sz.x, sz.z), lng = Mathf.Max(sz.x, sz.z);

                if (nm == "NightCut") continue; // 낮에 숨는 문: 겉면은 안 뚫린 벽(NightWhole)에 붙이고 HiddenDoor가 오린다
                if (PropSwap(r, b, outRoot)) { props++; continue; }
                if (nm.EndsWith("_Panel") && mat == "LampPanel")
                {
                    LampSwap(r, outRoot); lamps++;
                    continue;
                }
                if (sz.y <= 0.35f && sz.x * sz.z >= 6f && FloorMats.Contains(mat))
                {
                    bool ceil = nm.Contains("Ceil") || nm.Contains("Roof");
                    TilePlate(b, ceil, ceil ? st.ceiling : (mat == "FloorDark" || mat == "DarkSteel" ? st.floor * 0.8f : st.floor),
                        ceil || mat == "FloorDark" ? "Q/Platforms/Platform_DarkPlates" : "Q/Platforms/Platform_Metal", outRoot);
                    if (ceil) ceils++; else floors++;
                    continue;
                }
                if (sz.y >= 2.4f && thin <= 0.6f && lng >= 1.2f && WallMats.Contains(mat))
                {
                    Color tint = st.wall * (mat == "DarkSteel" ? 0.55f : mat == "Corrugated" ? 0.85f : mat == "Concrete" ? 0.8f : 1f);
                    tint.a = 1f;
                    WallSkin(b, sz.x < sz.z, tint, st, outRoot, nm == "NightWall");
                    walls++;
                    continue;
                }
                if ((nm.Contains("Pillar") || nm.Contains("Column")) && sz.y >= 2.4f && sz.x <= 1.3f && sz.z <= 1.3f && sz.x >= 0.4f && sz.z >= 0.4f)
                {
                    var go = PlaceModel("Q/Columns/Column_Pipes", new Vector3(b.center.x, b.min.y, b.center.z), 0f,
                        new Vector3((sz.x + 0.08f) / 0.875f, sz.y / 5f, (sz.z + 0.08f) / 0.875f), null, outRoot);
                    if (go != null) { r.enabled = false; pillars++; }
                }
            }
            if (!s_Quiet) Debug.Log($"[ArtPass] {label}: 벽 {walls}, 바닥 {floors}, 천장 {ceils}, 기둥 {pillars}, 등 {lamps}, 소품 {props}");
        }

        /// <summary>선반 · 책상 · 상자 · 캐비닛 상자를 소품 모델로 바꾼다 (상자 크기에 맞춤, 충돌체는 상자 그대로).</summary>
        static bool PropSwap(MeshRenderer r, Bounds b, Transform outRoot)
        {
            string nm = r.name;
            var p = r.transform.parent;
            Vector3 sz = b.size;
            float yaw = sz.x >= sz.z ? 0f : 90f;
            Vector3 fitSz = yaw == 0f ? sz : new Vector3(sz.z, sz.y, sz.x); // 모델 기준(가로가 긴 쪽)
            if (nm == "Shelf_Body" && p != null && p.name == "Shelf")
            {
                // 선반 두 칸을 등을 맞대고 두 줄로 (3.2 x 0.9 상자 → 1.6 x 0.45 네 개)
                float half = (yaw == 0f ? sz.x : sz.z) / 2f, depth = (yaw == 0f ? sz.z : sz.x) / 2f;
                for (int i = 0; i < 2; i++)
                    for (int j = 0; j < 2; j++)
                    {
                        Vector3 along = yaw == 0f ? Vector3.right : Vector3.forward, across = yaw == 0f ? Vector3.forward : Vector3.right;
                        Vector3 c = new Vector3(b.center.x, b.min.y, b.center.z) + along * (half * (i - 0.5f)) + across * (depth * (j - 0.5f));
                        Swap("E/Prop_Shelves_WideTall", c, yaw + (j == 0 ? 180f : 0f), new Vector3(half, sz.y, depth), outRoot);
                    }
                foreach (var rr in p.GetComponentsInChildren<MeshRenderer>()) rr.enabled = false;
                return true;
            }
            string model = null;
            if (nm == "NightShelf") model = fitSz.x > 2.2f ? "E/Prop_Shelves_WideTall" : "E/Prop_Shelves_ThinTall"; // 밤 방 물건이 이 칸 높이에 맞춰 놓여 있다
            else if (nm.Contains("Desk") && sz.y < 1.6f) model = fitSz.x > 2.4f ? "E/Prop_Desk_Medium" : "E/Prop_Desk_Small";
            else if (nm.Contains("Crate") && !nm.Contains("Carried") && !nm.Contains("Belt"))
                model = fitSz.x / Mathf.Max(0.1f, fitSz.z) > 1.8f ? "E/Prop_Crate_Large" : "E/Prop_Crate";
            else if ((nm.Contains("Cabinet") || nm.Contains("Locker")) && sz.y > 1.2f) model = "E/Prop_Locker";
            if (model == null) return false;
            Swap(model, new Vector3(b.center.x, b.min.y, b.center.z), yaw, fitSz, outRoot);
            r.enabled = false;
            return true;
        }

        /// <summary>
        /// 방에 놓인 예전 키트 모델(직접 만든 단순한 선반 · 상자, 노란 보가 달림)을 팩 모델로 바꾼다.
        /// 키트 물체의 충돌체는 그대로 두고 겉모습만 끈다.
        /// </summary>
        internal static int KitToPack(RoomAnchor a, Transform outRoot)
        {
            if (!PacksPresent || a == null) return 0;
            int n = 0;
            foreach (Transform t in a.GetComponentsInChildren<Transform>(true))
            {
                string m = t.name;
                if (m != "shelf_full" && m != "shelf_empty" && m != "crate_single" && m != "crate_stack" && m != "pallet_boxes") continue;
                var rends = t.GetComponentsInChildren<MeshRenderer>();
                if (rends.Length == 0 || !rends[0].enabled) continue;
                Bounds b = rends[0].bounds;
                foreach (var r in rends) b.Encapsulate(r.bounds);
                float yaw = t.eulerAngles.y;
                Vector3 bottom = new Vector3(b.center.x, b.min.y, b.center.z);
                switch (m)
                {
                    case "shelf_full":
                    case "shelf_empty": // 낮은 선반 모델을 쓰면 그 위 1.4 m가 안 보이는 벽이 된다 (충돌체는 3 m)
                        Swap("E/Prop_Shelves_WideTall", bottom, yaw, new Vector3(2.35f, 2.9f, 0.95f), outRoot);
                        break;
                    case "crate_single":
                        Swap("E/Prop_Crate", bottom, yaw, new Vector3(0.95f, 0.95f, 0.95f), outRoot);
                        break;
                    case "crate_stack":
                        Swap("E/Prop_Crate_Large", bottom, yaw, new Vector3(2f, 1f, 1f), outRoot);
                        Swap("E/Prop_Crate", bottom + Vector3.up, yaw, new Vector3(1f, 1f, 1f), outRoot); // 충돌체와 같은 자리 (위 상자는 가운데)
                        break;
                    case "pallet_boxes":
                        Swap("E/Prop_Crate_Tarp", bottom, yaw, new Vector3(1.2f, 1f, 1f), outRoot);
                        break;
                }
                foreach (var r in rends) r.enabled = false;
                n++;
            }
            return n;
        }

        static void Swap(string model, Vector3 bottom, float yaw, Vector3 fit, Transform parent)
        {
            // fit은 모델 기준(x = 가로가 긴 쪽)인데 Place는 월드 크기로 맞춘다. 90도 돌린 것은 가로와 깊이를 바꿔 넘긴다
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, 90f)) < 1f || Mathf.Abs(Mathf.DeltaAngle(yaw, -90f)) < 1f) fit = new Vector3(fit.z, fit.y, fit.x);
            var it = new Item { m = model, c = new[] { bottom.x, bottom.y, bottom.z }, yaw = yaw, s = new[] { 1f, 1f, 1f }, fit = new[] { fit.x, fit.y, fit.z } };
            Place(it, parent);
        }

        // ------------------------------------------------------------------
        // 움직이는 것: 문 · 셔터에 팩 문 모델을 자식으로 붙이고(원래 움직임을 따라간다), 컨베이어가 돌아가게 한다.
        // ------------------------------------------------------------------

        // ---------------------------------------------------------------- 점호 · 전수 검사 자리
        // 바닥에 칠한 선 두 줄뿐이던 점호 자리를 검사대처럼 꾸민다 (보이는 것만, 콜라이더 없음).
        //  - 대기선: 바닥에 박힌 노란 조명 줄 (게임 신호 색 유지) + 어두운 홈
        //  - 한 명씩 서는 번호 발판 (1, 2, 3 ...)
        //  - 줄 위를 지나는 스캔 레일과 한쪽 끝의 오르도 눈 스캐너 (붉은 스캔 빔이 여기서 나오는 것처럼 보인다)
        // 판정(RollCallZone 크기)과 AI가 걸어 들어가는 길은 건드리지 않는다.
        public static void DressRollCall(Transform level)
        {
            if (level == null) return;
            EnsureFolder(MatDir);
            var cue = SavedMat("Roll_Cue", () => MaterialUtil.CreateEmissive(new Color(1f, 0.74f, 0.24f), 1.2f));
            var trough = SavedMat("Roll_Trough", () => MaterialUtil.CreateLit(new Color(0.09f, 0.10f, 0.11f), 0.5f, 0.6f));
            var pad = SavedMat("Roll_Pad", () => MaterialUtil.CreateLit(new Color(0.22f, 0.23f, 0.24f), 0.4f, 0.7f));
            var steel = SavedMat("Roll_Steel", () => MaterialUtil.CreateLit(new Color(0.16f, 0.17f, 0.19f), 0.45f, 0.75f));
            var eye = SavedMat("Roll_Eye", () => MaterialUtil.CreateEmissive(new Color(1f, 0.12f, 0.08f), 3f));
            var black = SavedMat("Roll_Pupil", () => MaterialUtil.CreateLit(new Color(0.02f, 0.02f, 0.02f), 0.8f, 0f));
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var lights = level.GetComponent<ScanLights>() ?? level.gameObject.AddComponent<ScanLights>();

            foreach (var z in level.GetComponentsInChildren<RollCallZone>(true))
            {
                var zt = z.transform;
                float len = Mathf.Max(1f, z.size.x), dep = Mathf.Max(0.8f, z.size.z);
                var root = new GameObject("RollCallDress").transform;
                root.SetParent(zt, false);
                root.position = zt.position;
                root.rotation = Quaternion.identity;

                // 1) 대기선 → 바닥 조명 줄
                var lines = new List<Transform>();
                foreach (Transform c in zt)
                    if (c.name.Contains("RollLine") || c.name.Contains("RollCallLine")) lines.Add(c);
                if (lines.Count == 0)
                {
                    foreach (float side in new[] { -1f, 1f })
                    {
                        var l = Cube("RollLine_Glow", root, new Vector3(0, 0.012f, side * dep / 2f), new Vector3(len, 0.02f, 0.1f), cue);
                        lines.Add(l);
                    }
                }
                foreach (var l in lines)
                {
                    var r = l.GetComponent<Renderer>();
                    if (r != null) { r.sharedMaterial = cue; lights.lines.Add(r); lights.lineZone.Add(z); }
                    var ls = l.lossyScale;
                    Cube("RollLine_Trough", root, l.position - root.position + new Vector3(0, -0.004f, 0), new Vector3(ls.x + 0.1f, 0.02f, Mathf.Max(ls.z, 0.1f) + 0.14f), trough);
                }

                // 2) 번호 발판: 1.5 m마다 한 명
                int n = Mathf.Max(1, Mathf.FloorToInt(len / 1.5f));
                float step = len / n;
                for (int i = 0; i < n; i++)
                {
                    float x = -len / 2f + step * (i + 0.5f);
                    var rimR = Cube("RollPad", root, new Vector3(x, 0.01f, 0), new Vector3(0.74f, 0.02f, 0.74f), cue).GetComponent<Renderer>();
                    lights.pads.Add(rimR); lights.padZone.Add(z);
                    Cube("RollPad", root, new Vector3(x, 0.014f, 0), new Vector3(0.62f, 0.02f, 0.62f), pad);
                    if (font != null)
                    {
                        var t = new GameObject("RollPadNo").transform;
                        t.SetParent(root, false);
                        t.localPosition = new Vector3(x, 0.03f, 0);
                        t.localRotation = Quaternion.Euler(90f, 0, 0);
                        var tm = t.gameObject.AddComponent<TextMesh>();
                        tm.text = (i + 1).ToString("00");
                        tm.font = font;
                        tm.fontSize = 64;
                        tm.characterSize = 0.045f;
                        tm.anchor = TextAnchor.MiddleCenter;
                        tm.alignment = TextAlignment.Center;
                        tm.color = new Color(1f, 0.8f, 0.35f);
                        t.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                    }
                }

                // 3) 스캔 레일 + 오르도 눈 스캐너 (빔이 지나가는 높이 바로 위)
                float railY = 3.2f;
                Physics.SyncTransforms();
                if (Physics.Raycast(zt.position + Vector3.up * 0.5f, Vector3.up, out var ceil, 6f, ~0, QueryTriggerInteraction.Ignore))
                    railY = Mathf.Clamp(ceil.distance + 0.5f - 0.3f, 2.4f, 3.2f); // 낮은 천장이면 그 바로 아래
                float half = len / 2f + 0.5f;
                Cube("ScanRail", root, new Vector3(0, railY, 0), new Vector3(len + 1.2f, 0.14f, 0.22f), steel);
                Cube("ScanRail_Under", root, new Vector3(0, railY - 0.08f, 0), new Vector3(len + 0.8f, 0.02f, 0.05f), eye);
                foreach (float sx in new[] { -1f, 1f })
                    Cube("ScanRail_Post", root, new Vector3(sx * half, railY / 2f, 0), new Vector3(0.12f, railY, 0.12f), steel);
                var unit = new GameObject("OrdoEyeScanner").transform;
                unit.SetParent(root, false);
                unit.localPosition = new Vector3(-half + 0.1f, railY - 0.42f, 0);
                unit.localRotation = Quaternion.Euler(0, 0, -12f); // 줄을 따라 조금 아래를 본다
                Cube("Housing", unit, Vector3.zero, new Vector3(0.5f, 0.46f, 0.5f), steel);
                Cube("Hood", unit, new Vector3(0.12f, 0.27f, 0), new Vector3(0.62f, 0.06f, 0.58f), steel);
                Disc("EyeRing", unit, new Vector3(0.26f, 0, 0), 0.36f, eye);
                Disc("EyePupil", unit, new Vector3(0.275f, 0, 0), 0.16f, black);
            }

            // 4) 작업대 앞 전수 검사 자리: 바닥 칸 대신 빛나는 고리 (어두운 원판 아래로 노란 테가 보인다)
            foreach (var w in level.GetComponentsInChildren<Workstation>(true))
            {
                var p = w.StandPosition;
                var root = new GameObject("ScanRing").transform;
                root.SetParent(w.transform, true);
                root.position = p;
                root.rotation = Quaternion.identity;
                var glow = FloorDisc("Ring", root, 0.008f, 0.86f, cue);
                FloorDisc("Inner", root, 0.014f, 0.7f, trough);
                lights.rings.Add(glow);
                lights.ringRadius.Add(Mathf.Min(w.radius, 1.2f));
            }
        }

        static Renderer FloorDisc(string name, Transform parent, float y, float diameter, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            g.name = name;
            UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = new Vector3(0, y, 0);
            g.transform.localScale = new Vector3(diameter, 0.006f, diameter);
            var r = g.GetComponent<Renderer>();
            r.sharedMaterial = m;
            return r;
        }

        static Material SavedMat(string name, Func<Material> make)
        {
            if (s_Mats.TryGetValue(name, out var cached) && cached != null) return cached;
            var m = make();
            m.name = "ArtPass_" + name;
            string path = $"{MatDir}/{m.name}.mat";
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old != null) { old.shader = m.shader; old.CopyPropertiesFromMaterial(m); old.shaderKeywords = m.shaderKeywords; EditorUtility.SetDirty(old); m = old; }
            else AssetDatabase.CreateAsset(m, path);
            s_Mats[name] = m;
            return m;
        }

        static Transform Cube(string name, Transform parent, Vector3 localPos, Vector3 size, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = localPos;
            g.transform.localScale = size;
            g.GetComponent<Renderer>().sharedMaterial = m;
            return g.transform;
        }

        static void Disc(string name, Transform parent, Vector3 localPos, float diameter, Material m)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            g.name = name;
            UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = localPos;
            g.transform.localRotation = Quaternion.Euler(0, 0, 90f); // 원기둥 축을 +x로
            g.transform.localScale = new Vector3(diameter, 0.012f, diameter);
            g.GetComponent<Renderer>().sharedMaterial = m;
        }

        public static void DressMoving(Transform level, Func<string, Material> namedMat)
        {
            if (!PacksPresent) return;
            s_Named = namedMat;
            int doors = 0, belts = 0;
            var seen = new HashSet<Transform>();
            foreach (var mb in level.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                foreach (var f in mb.GetType().GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
                {
                    if (f.FieldType != typeof(Transform)) continue;
                    string fn = f.Name.ToLowerInvariant();
                    if (!fn.Contains("door") && !fn.Contains("shutter")) continue;
                    var t = f.GetValue(mb) as Transform;
                    if (t == null || !seen.Add(t)) continue;
                    if (SkinDoor(t, mb.GetType().Name == "TimedShutter")) doors++;
                }
            }
            var beltMat = BeltMaterial();
            foreach (var t in level.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "Conveyor") continue;
                var belt = t.Find("Belt");
                if (belt == null || t.GetComponent("ConveyorFlow") != null) continue;
                var mr = belt.GetComponent<MeshRenderer>();
                if (mr == null) continue;
                // 이미 팩 컨베이어 모델로 덮인 곳(챕터 1 조립홀)은 벨트 상자를 다시 켜지 않고 위로 부품만 흘린다.
                bool covered = !mr.enabled;
                if (!covered) mr.sharedMaterial = beltMat;
                // 꺼진 렌더러는 bounds가 비어 있을 수 있어서, 상자 크기로 직접 계산한다.
                var b = new Bounds(belt.position, Vector3.Scale(belt.lossyScale, Vector3.one));
                bool alongX = b.size.x >= b.size.z;
                float len = alongX ? b.size.x : b.size.z;
                var flow = t.gameObject.AddComponent<ConveyorFlow>();
                flow.belt = covered ? null : mr;
                flow.axis = alongX ? Vector3.right : Vector3.forward;
                flow.length = len;
                flow.stripesAlongV = !alongX;
                flow.start = new Vector3(alongX ? b.min.x : b.center.x, b.max.y + (covered ? 0.12f : 0f), alongX ? b.center.z : b.min.z);
                int n = Mathf.Clamp(Mathf.RoundToInt(len / 2.2f), 1, 8);
                var items = new List<Transform>();
                string[] cargo = { "E/Prop_Crate", "E/Prop_Barrel2_Closed", "E/Prop_Chest" };
                for (int i = 0; i < n; i++)
                {
                    var it = new Item { m = cargo[i % cargo.Length], c = new[] { flow.start.x, flow.start.y, flow.start.z }, yaw = alongX ? 0f : 90f, s = new[] { 1f, 1f, 1f },
                        fit = i % cargo.Length == 0 ? new[] { 0.55f, 0.5f, 0.5f } : i % cargo.Length == 1 ? new[] { 0.4f, 0.55f, 0.4f } : new[] { 0.7f, 0.36f, 0.4f } };
                    int before = t.childCount;
                    if (!Place(it, t)) continue;
                    var go = t.GetChild(t.childCount - 1);
                    foreach (var tr in go.GetComponentsInChildren<Transform>(true)) tr.gameObject.isStatic = false;
                    // 바닥 가운데가 벨트 위에 오도록 원점을 맞춘 빈 부모로 감싼다
                    var holder = new GameObject("Cargo").transform;
                    holder.SetParent(t, false);
                    holder.position = flow.start;
                    go.SetParent(holder, true);
                    items.Add(holder);
                }
                flow.items = items.ToArray();
                belts++;
            }
            Debug.Log($"[ArtPass] 문 {doors}개, 컨베이어 {belts}개 꾸밈");
        }

        static bool SkinDoor(Transform door, bool rollingShutter)
        {
            var mr = door.GetComponent<MeshRenderer>();
            Renderer[] rends = mr != null ? new Renderer[] { mr } : door.GetComponentsInChildren<MeshRenderer>();
            if (rends.Length == 0) return false;
            var b = Bounds(rends);
            if (b.size.y < 1.2f) return false;
            bool alongX = b.size.x >= b.size.z;
            string model = rollingShutter ? "K/door-wide-closed" : "Q/Platforms/Door_DarkMetal";
            var holder = new GameObject("ArtDoor").transform;
            holder.SetParent(door, true);
            var it = new Item { m = model, c = new[] { b.center.x, b.min.y, b.center.z }, yaw = alongX ? 0f : 90f, s = new[] { 1f, 1f, 1f },
                fit = new[] { alongX ? b.size.x : b.size.z, b.size.y, Mathf.Max(0.12f, alongX ? b.size.z : b.size.x) + 0.04f } };
            if (!Place(it, holder)) { UnityEngine.Object.DestroyImmediate(holder.gameObject); return false; }
            foreach (var tr in holder.GetComponentsInChildren<Transform>(true)) tr.gameObject.isStatic = false;
            foreach (var r in rends) r.enabled = false;
            return true;
        }

        static Material BeltMaterial()
        {
            const string texPath = MatDir + "/BeltStripes.png";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null)
            {
                var t = new Texture2D(64, 16, TextureFormat.RGB24, false);
                for (int x = 0; x < 64; x++)
                    for (int y = 0; y < 16; y++)
                    {
                        bool rib = x % 32 < 6;
                        float v = rib ? 0.2f : 0.07f;
                        t.SetPixel(x, y, new Color(v, v, v * 1.05f));
                    }
                File.WriteAllBytes(texPath, t.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(texPath);
                tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            }
            string path = MatDir + "/ArtPass_Belt.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = MaterialUtil.CreateLit(Color.white, 0.25f, 0f);
                AssetDatabase.CreateAsset(m, path);
            }
            if (tex != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        static readonly string[] MovingWords = { "Door", "Shutter", "Gate", "Lift", "Hatch", "Elevator", "Relay", "Lid", "Vault" };

        /// <summary>움직이거나 스크립트가 만지는 물건이면 건드리지 않는다 (판이 공중에 남지 않게).</summary>
        static bool Moves(Transform t, Transform root)
        {
            for (var x = t; x != null && x != root; x = x.parent)
            {
                foreach (var w in MovingWords) if (x.name.Contains(w)) return true;
                foreach (var mb in x.GetComponents<MonoBehaviour>())
                    if (mb != null && !(mb is RoomAnchor) && mb.GetType().Name != "RoomInfo") return true; // 방 기준점은 움직이지 않는다
            }
            return false;
        }

        /// <summary>바닥(위 면) 또는 천장(아래 면)에 4 m 판을 깐다. 크기에 맞게 판을 조금 늘린다.</summary>
        static readonly List<Bounds> s_KeepOut = new List<Bounds>();

        static bool HitsKeepOut(float x0, float z0, float x1, float z1)
        {
            foreach (var k in s_KeepOut)
                if (x1 > k.min.x && x0 < k.max.x && z1 > k.min.z && z0 < k.max.z) return true;
            return false;
        }

        static void TilePlate(Bounds b, bool ceiling, Color tint, string model, Transform parent)
        {
            int nx = Mathf.Max(1, Mathf.RoundToInt(b.size.x / 4f)), nz = Mathf.Max(1, Mathf.RoundToInt(b.size.z / 4f));
            float tx = b.size.x / nx, tz = b.size.z / nz;
            var t = new[] { tint.r, tint.g, tint.b };
            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    float x = b.min.x + tx * (i + 0.5f), z = b.min.z + tz * (j + 0.5f);
                    float y = ceiling ? b.min.y - 0.01f : b.max.y + 0.005f;
                    if (!ceiling && HitsKeepOut(x - tx / 2, z - tz / 2, x + tx / 2, z + tz / 2))
                    {
                        // 해치 근처 칸은 1 m 조각으로 나눠서, 해치와 겹치는 조각만 비운다.
                        int sx = Mathf.Max(1, Mathf.RoundToInt(tx)), sz = Mathf.Max(1, Mathf.RoundToInt(tz));
                        float ux = tx / sx, uz = tz / sz;
                        for (int a = 0; a < sx; a++)
                            for (int c = 0; c < sz; c++)
                            {
                                float x0 = x - tx / 2 + ux * a, z0 = z - tz / 2 + uz * c;
                                if (HitsKeepOut(x0, z0, x0 + ux, z0 + uz)) continue;
                                PlaceModel(model, new Vector3(x0 + ux / 2, y, z0 + uz / 2), 0f, new Vector3(ux / 4f, 1f, uz / 4f), t, parent, false);
                            }
                        continue;
                    }
                    PlaceModel(model, new Vector3(x, y, z), 0f, new Vector3(tx / 4f, 1f, tz / 4f), t, parent, ceiling, topAnchor: ceiling);
                }
        }

        /// <summary>벽 상자 양쪽 면에 벽 판을 붙인다. alongZ = 벽이 z 방향으로 길다.
        /// small = 작은 방(밤 방 · 정비실): 2 m마다 이음선, 위 0.7 m는 케이블 벽. 아니면 낮은 방은 판 한 장이라 밋밋하다.</summary>
        static void WallSkin(Bounds b, bool alongZ, Color tint, Style st, Transform parent, bool small = false)
        {
            float len = alongZ ? b.size.z : b.size.x;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / (small ? 2f : 4f)));
            float seg = len / n, h = b.size.y, y0 = b.min.y;
            var t = new[] { tint.r, tint.g, tint.b };
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 normal = alongZ ? new Vector3(side, 0, 0) : new Vector3(0, 0, side);
                float face = alongZ ? (side > 0 ? b.max.x : b.min.x) : (side > 0 ? b.max.z : b.min.z);
                // yaw: 벽 판 모델은 yaw 0일 때 x 방향을 본다(면 방향은 원점 쪽으로 자동 보정)
                float yaw = alongZ ? (side > 0 ? 180f : 0f) : (side > 0 ? -90f : 90f);
                for (int i = 0; i < n; i++)
                {
                    float a = (alongZ ? b.min.z : b.min.x) + seg * (i + 0.5f);
                    // 아래 3 m: 띠 벽, 그 위: 케이블 · 단순 판을 높이에 맞게
                    float lower = small ? h - 0.7f : Mathf.Min(3f, h);
                    Stick("Q/Walls/WallBand_Straight", alongZ, face, a, y0, yaw, new Vector3(1f, lower / 3f, seg / 4f), normal, t, parent);
                    float rest = h - lower;
                    if (rest > 0.3f)
                        Stick(small || i % 2 == 0 ? "Q/Walls/TopCables_Straight" : "Q/Walls/TopSimple_Straight", alongZ, face, a, y0 + lower, yaw,
                            new Vector3(1f, rest / 2f, seg / 4f), normal, t, parent);
                }
                if (!string.IsNullOrEmpty(st.band) && s_Named != null)
                {
                    var bm = s_Named(st.band);
                    if (bm != null)
                    {
                        var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        g.name = "ArtBand";
                        UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
                        g.transform.SetParent(parent, false);
                        float off = 0.24f;
                        Vector3 c = alongZ ? new Vector3(face + side * off, y0 + st.bandHeight / 2f, b.center.z) : new Vector3(b.center.x, y0 + st.bandHeight / 2f, face + side * off);
                        g.transform.position = c;
                        g.transform.localScale = alongZ ? new Vector3(0.04f, st.bandHeight, len) : new Vector3(len, st.bandHeight, 0.04f);
                        var mr = g.GetComponent<MeshRenderer>();
                        mr.sharedMaterial = bm;
                        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        g.isStatic = true;
                    }
                }
            }
        }

        static void Stick(string model, bool alongZ, float face, float along, float y, float yaw, Vector3 scale, Vector3 normal, float[] tint, Transform parent)
        {
            var go = PlaceModel(model, alongZ ? new Vector3(face, y, along) : new Vector3(along, y, face), yaw, scale, tint, parent,
                faceDir: normal);
            if (go == null) return;
            // 벽 면에 붙도록 판 두께의 절반만큼 바깥으로 민다
            var b = Bounds(go.GetComponentsInChildren<Renderer>());
            float half = (alongZ ? b.size.x : b.size.z) * 0.5f;
            go.transform.position += normal * (half + 0.005f);
        }

        static void LampSwap(MeshRenderer panel, Transform parent)
        {
            string baseName = panel.name.Substring(0, panel.name.Length - "_Panel".Length);
            var p = panel.transform.parent;
            // 깜빡이는 등은 스크립트가 패널을 다시 켜므로 그대로 둔다
            var lightT = p != null ? p.Find(baseName) : null;
            if (lightT != null && lightT.GetComponent("LightFlicker") != null) return;
            foreach (var suffix in new[] { "_Panel", "_Housing", "_Cable" })
            {
                var t = p != null ? p.Find(baseName + suffix) : null;
                var mr = t != null ? t.GetComponent<MeshRenderer>() : null;
                if (mr != null) mr.enabled = false;
            }
            var b = panel.bounds;
            float yaw = b.size.x >= b.size.z ? 0f : 90f;
            PlaceModel("Q/Props/Prop_Light_Wide", new Vector3(b.center.x, b.min.y, b.center.z), yaw, Vector3.one * 1.2f, null, parent);
        }

        /// <summary>모델 하나를 놓는다. pos = 바운딩 박스 바닥 가운데 (topAnchor면 위 가운데).</summary>
        static GameObject PlaceModel(string id, Vector3 pos, float yaw, Vector3 scale, float[] tint, Transform parent,
            bool flip = false, bool topAnchor = false, Vector3? faceDir = null)
        {
            var it = new Item { m = id, c = new[] { pos.x, pos.y, pos.z }, yaw = yaw, s = new[] { scale.x, scale.y, scale.z }, flip = flip, tint = tint };
            if (faceDir.HasValue) it.face = new[] { faceDir.Value.x, faceDir.Value.z };
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath(id));
            if (fbx == null) return null;
            int before = parent.childCount;
            if (!Place(it, parent)) return null;
            var go = parent.GetChild(parent.childCount - 1).gameObject;
            if (topAnchor)
            {
                var b = Bounds(go.GetComponentsInChildren<Renderer>());
                go.transform.position += Vector3.down * b.size.y;
            }
            return go;
        }

        // ------------------------------------------------------------------

        static Vector3 V(float[] a) => a != null && a.Length == 3 ? new Vector3(a[0], a[1], a[2]) : Vector3.zero;

        static void SetStatic(GameObject go)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }

    /// <summary>팩 모델 · 텍스처 가져오기 설정 (Art/Packs 아래만).</summary>
    public class PackImportSettings : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(ArtPass.PackRoot)) return;
            var importer = (ModelImporter)assetImporter;
            importer.bakeAxisConversion = true;
            importer.globalScale = 1f;
            importer.importAnimation = false;
            importer.importCameras = false;
            importer.importLights = false;
            importer.addCollider = false;
        }

        void OnPreprocessTexture()
        {
            if (assetPath.StartsWith("Assets/RobotPretend/Art/Textures/AmbientCG/"))
            {
                var ti = (TextureImporter)assetImporter;
                if (assetPath.Contains("_Normal")) ti.textureType = TextureImporterType.NormalMap;
                if (assetPath.Contains("_Detail")) ti.sRGBTexture = false; // 0.5 = 그대로 (선형 값)
                return;
            }
            if (!assetPath.StartsWith(ArtPass.PackRoot)) return;
            var importer = (TextureImporter)assetImporter;
            if (assetPath.Contains("_Normal")) importer.textureType = TextureImporterType.NormalMap;
            if (assetPath.Contains("colormap")) importer.filterMode = FilterMode.Point; // 색 칸이 섞이지 않게
        }
    }
}
