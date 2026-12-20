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

        [Serializable] class Region { public float[] center; public float[] size; }
        [Serializable] class Hide { public Region region; public string[] names; public string[] prefixes; }
        [Serializable] class LightSet { public string prefix; public float intensity; public float range; public float[] color; }
        [Serializable] class LightAdd { public string type; public float[] p; public float[] color; public float intensity; public float range; }
        [Serializable] class Lights { public LightSet[] set; public LightAdd[] add; }
        [Serializable]
        class Item
        {
            public string m; public float[] c; public float yaw; public float[] s; public bool flip;
            public float[] tint; public bool col; public float[] face; public float[] box; public string mat;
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
            return PackRoot + (pack == "Q" ? "Quaternius_SciFi/" : "Kenney_Factory/") + rest + ".fbx";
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
            if (!assetPath.StartsWith(ArtPass.PackRoot)) return;
            var importer = (TextureImporter)assetImporter;
            if (assetPath.Contains("_Normal")) importer.textureType = TextureImporterType.NormalMap;
            if (assetPath.Contains("colormap")) importer.filterMode = FilterMode.Point; // 색 칸이 섞이지 않게
        }
    }
}
