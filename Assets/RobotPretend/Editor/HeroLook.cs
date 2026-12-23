using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace RobotPretend.EditorTools
{
    /// <summary>
    /// 오프닝 영상 느낌을 방 하나에 입히는 "완성본" 꾸미기 (지금은 챕터 1 조립홀만).
    /// 영상에서 뽑은 특징: 밝은 회백색 공간에 하얀 안개가 끼고, 천장 등 아래로 빛줄기가 떨어지고,
    /// 오르도의 붉은 고리와 등이 번지듯 빛나며, 바닥은 은은하게 반사된다.
    /// - 천장 등: 그림자 있는 스포트라이트 + 빛줄기(더하기 섞기 원뿔) + 떠다니는 먼지
    /// - 공기: RoomAtmosphere (방에 들어가면 안개 · 주변광이 이 방 값으로 바뀐다)
    /// - 재질: 바닥 판은 반짝이게, 벽 · 바닥에 때와 긁힘 무늬(디테일 맵)
    /// - 눈에 띄는 것: 오르도 고리를 강하게 빛나게, 천장 보 아래 줄 조명
    /// 게임 자리와 충돌체는 건드리지 않는다 (보이는 물체만 더한다).
    /// </summary>
    public static class HeroLook
    {
        const string Dir = "Assets/RobotPretend/Generated/HeroLook";
        const int MaxShadowLights = 6; // 그림자 있는 등은 비싸서 개수를 묶는다

        /// <summary>완성본을 입히는 방. 은률 님이 확인한 방만 늘린다.</summary>
        public static readonly HashSet<string> Rooms = new HashSet<string> { "assembly", "storage", "hideout" };

        /// <summary>따뜻한 방 (숨은 기지): 노란 안개 · 빛줄기 없음 · 덜 반짝이는 바닥 · 천장 줄 조명 없음.</summary>
        static readonly HashSet<string> WarmRooms = new HashSet<string> { "hideout" };
        static bool s_Warm;

        public static void Apply(RoomAnchor a)
        {
            if (a == null) return;
            EnsureFolder(Dir);
            var root = new GameObject("HeroLook").transform;
            root.SetParent(a.transform, false);
            float floorY = a.transform.position.y, h = a.size.y;
            s_Warm = WarmRooms.Contains(a.id);

            Atmosphere(a);
            int kits = ArtPass.KitToPack(a, root);
            int added = AddLamps(a, root, floorY, h);
            int shafts = LampShafts(a, root, floorY, h);
            Dust(a, root, floorY, h);
            Probe(a, root, floorY, h);
            int glossy = Surfaces(a, floorY);
            int rings = OrdoGlow(a);
            int strips = s_Warm ? 0 : BeamStrips(a, root, floorY, h);
            AssetDatabase.SaveAssets();
            Debug.Log($"[HeroLook] {a.id}: 팩으로 바꾼 키트 {kits}, 더한 등 {added}, 빛줄기 {shafts}, 반짝이는 판 {glossy}, 고리 {rings}, 줄 조명 {strips}");
        }

        // ------------------------------------------------------------ 공기
        static void Atmosphere(RoomAnchor a)
        {
            var at = a.GetComponent<RoomAtmosphere>() ?? a.gameObject.AddComponent<RoomAtmosphere>();
            if (s_Warm)
            {
                // 숨은 기지: 꼬마전구 빛이 고인 따뜻한 지하실 (그림 hideout_eye.png)
                at.fogColor = new Color(0.40f, 0.32f, 0.24f);
                at.fogStart = 4f; at.fogEnd = 30f;
                at.ambientSky = new Color(0.58f, 0.48f, 0.38f);
                at.ambientEquator = new Color(0.40f, 0.32f, 0.24f);
                at.ambientGround = new Color(0.20f, 0.16f, 0.12f);
                return;
            }
            at.fogColor = new Color(0.84f, 0.86f, 0.89f);
            at.fogStart = 3f; at.fogEnd = 42f;       // 영상처럼 멀리 있는 벽이 하얗게 흐려진다
            at.ambientSky = new Color(0.86f, 0.88f, 0.92f);
            at.ambientEquator = new Color(0.66f, 0.68f, 0.72f);
            at.ambientGround = new Color(0.44f, 0.44f, 0.46f);
        }

        // ------------------------------------------------------------ 천장 등
        static int LampShafts(RoomAnchor a, Transform root, float floorY, float h)
        {
            var shaftMat = AdditiveMat("HL_Shaft", null);
            var mesh = ShaftMesh();
            int n = 0, shadows = 0;
            foreach (var l in a.GetComponentsInChildren<Light>(true))
            {
                if (l.type != LightType.Point) continue;
                float y = l.transform.position.y - floorY;
                if (y < h * 0.6f) continue; // 천장 근처 등만
                Color c = l.color;
                bool red = c.r > 0.8f && c.g < 0.4f;
                if (red) continue; // 오르도 화면 빛은 그대로

                // 위에서 아래로 비추는 스포트라이트: 바닥에 빛 웅덩이와 그림자를 만든다
                var sgo = new GameObject("HL_Spot");
                sgo.transform.SetParent(root, false);
                sgo.transform.position = l.transform.position + Vector3.down * 0.1f;
                sgo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
                var s = sgo.AddComponent<Light>();
                s.type = LightType.Spot;
                s.color = Color.Lerp(c, Color.white, 0.5f);
                s.spotAngle = 75f; s.innerSpotAngle = 35f;
                s.range = y + 2f;
                s.intensity = Mathf.Max(2.5f, l.intensity * 1.8f);
                if (shadows < MaxShadowLights) { s.shadows = LightShadows.Soft; s.shadowStrength = 0.75f; shadows++; }
                else s.shadows = LightShadows.None;
                l.intensity *= 0.55f; // 원래 점광원은 채우는 빛으로만 남긴다 (명암 차이를 키운다)

                // 빛줄기: 등에서 바닥 쪽으로 넓어지는 원뿔 두 겹 (안쪽이 조금 진하다). 따뜻한 방은 빛 웅덩이만.
                if (s_Warm) { s.spotAngle = 95f; s.intensity *= 0.7f; n++; continue; }
                for (int k = 0; k < 2; k++)
                {
                    var cone = new GameObject("HL_Shaft");
                    cone.transform.SetParent(root, false);
                    cone.transform.position = l.transform.position + Vector3.down * 0.15f;
                    float r = k == 0 ? 1.9f : 1.15f;
                    cone.transform.localScale = new Vector3(r, y - 0.2f, r);
                    cone.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = cone.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = shaftMat;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    var mpb = new MaterialPropertyBlock();
                    Color tint = Color.Lerp(c, Color.white, 0.6f) * (k == 0 ? 0.55f : 0.7f);
                    mpb.SetColor("_BaseColor", tint); mpb.SetColor("_Color", tint);
                    mr.SetPropertyBlock(mpb);
                }
                n++;
            }
            return n;
        }

        /// <summary>
        /// 천장 등이 모자란 방(부품 보관실처럼 채광창 빛 하나뿐인 곳)에 줄 조명 등을 격자로 단다.
        /// 등마다 점광원을 두면 LampShafts가 그 아래에 스포트라이트와 빛줄기를 더한다.
        /// </summary>
        static int AddLamps(RoomAnchor a, Transform root, float floorY, float h)
        {
            var m = Saved("HL_Strip", () => MaterialUtil.CreateEmissive(new Color(0.95f, 0.97f, 1f), 3.5f));
            // 층이 여러 개인 높은 공간(계단실 · 승강기 통로)은 7 m마다 한 층으로 보고 층마다 따로 센다
            int levels = Mathf.Max(1, Mathf.FloorToInt((h + 1f) / 7f));
            float levelH = h / levels;
            int n = 0;
            for (int lv = 0; lv < levels; lv++)
            {
                float y0 = lv * levelH, y1 = y0 + Mathf.Min(levelH, 6.5f);
                int have = 0;
                foreach (var l in a.GetComponentsInChildren<Light>(true))
                {
                    float ly = l.transform.position.y - floorY;
                    if (l.type == LightType.Point && ly > y0 + 2f && ly < y0 + levelH + 0.5f && !(l.color.r > 0.8f && l.color.g < 0.4f)) have++;
                }
                int want = Mathf.Clamp(Mathf.RoundToInt(a.size.x * a.size.z / 55f), 1, 12);
                if (have >= want) continue;
                int nx = Mathf.Max(1, Mathf.RoundToInt(a.size.x / 7f)), nz = Mathf.Max(1, Mathf.RoundToInt(a.size.z / 7f));
                for (int i = 0; i < nx; i++)
                    for (int j = 0; j < nz; j++)
                    {
                        Vector3 p = a.FromCorner((i + 0.5f) * a.size.x / nx, (j + 0.5f) * a.size.z / nz, y1 - 0.35f);
                        var fix = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        Object.DestroyImmediate(fix.GetComponent<Collider>());
                        fix.name = "HL_LampBar";
                        fix.transform.SetParent(root, true);
                        fix.transform.position = p + Vector3.up * 0.1f;
                        fix.transform.localScale = new Vector3(Mathf.Min(1.6f, a.size.x * 0.4f), 0.06f, 0.22f);
                        var r = fix.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;
                        var lg = new GameObject("HL_Lamp");
                        lg.transform.SetParent(root, true);
                        lg.transform.position = p;
                        var l = lg.AddComponent<Light>();
                        l.type = LightType.Point; l.color = new Color(0.95f, 0.96f, 1f); l.range = 9f; l.intensity = 1.6f; l.shadows = LightShadows.None;
                        n++;
                    }
            }
            return n;
        }

        /// <summary>
        /// 완성본이 아닌 방에도 최소한의 천장 등을 단다 (계단실이 거의 검게 보였다). 빛줄기 · 안개는 넣지 않는다.
        /// </summary>
        public static int FillLamps(RoomAnchor a)
        {
            if (a == null || a.size.y < 2f || a.transform.Find("Geometry/Ceiling") == null) return 0; // 지붕 없는 바깥은 건너뛴다
            EnsureFolder(Dir);
            var root = a.transform.Find("HL_Lamps") ?? new GameObject("HL_Lamps").transform;
            root.SetParent(a.transform, false);
            return AddLamps(a, root, a.transform.position.y, a.size.y);
        }

        // ------------------------------------------------------------ 먼지
        static void Dust(RoomAnchor a, Transform root, float floorY, float h)
        {
            var go = new GameObject("HL_Dust");
            go.transform.SetParent(root, false);
            go.transform.position = a.Center + Vector3.up * (h * 0.5f);
            go.transform.rotation = Quaternion.identity;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = true; main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(10f, 16f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.08f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.05f);
            main.startColor = s_Warm ? new Color(1f, 0.82f, 0.55f, 0.4f) : new Color(1f, 0.98f, 0.94f, 0.55f);
            main.maxParticles = 900;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = ps.emission; em.rateOverTime = Mathf.Clamp(a.size.x * a.size.z * 0.08f, 20f, 70f);
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Box; sh.scale = new Vector3(a.size.x - 1f, h - 0.6f, a.size.z - 1f);
            var noise = ps.noise; noise.enabled = true; noise.strength = 0.12f; noise.frequency = 0.2f; noise.scrollSpeed = 0.05f;
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = AdditiveMat("HL_Dust", SoftDot());
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        // ------------------------------------------------------------ 반사
        static void Probe(RoomAnchor a, Transform root, float floorY, float h)
        {
            var go = new GameObject("HL_Reflection");
            go.transform.SetParent(root, false);
            go.transform.position = a.Center + Vector3.up * 1.7f;
            var p = go.AddComponent<ReflectionProbe>();
            p.mode = ReflectionProbeMode.Realtime;
            p.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            p.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            p.boxProjection = true;
            p.size = new Vector3(a.size.x, h, a.size.z);
            p.center = new Vector3(0f, h * 0.5f - 1.7f, 0f);
            p.resolution = 128;
            p.importance = 2;
        }

        // ------------------------------------------------------------ 재질
        static readonly Dictionary<Material, Material> s_Variants = new Dictionary<Material, Material>();

        static int Surfaces(RoomAnchor a, float floorY)
        {
            s_Variants.Clear();
            var grime = Grime();
            int n = 0;
            foreach (var mr in a.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (!mr.enabled || mr.name.StartsWith("HL_")) continue;
                var b = mr.bounds;
                bool floor = b.max.y - floorY < 0.35f && b.size.x > 1.5f && b.size.z > 1.5f;
                bool wall = !floor && b.size.y > 2f && (b.size.x < 0.8f || b.size.z < 0.8f);
                bool metal = !floor && !wall && IsTrimMetal(mr.sharedMaterial);
                if (!floor && !wall && !metal) continue;
                var mats = mr.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || !m.HasProperty("_BaseColor")) continue;
                    mats[i] = Variant(m, floor ? Kind.Floor : wall ? Kind.Wall : Kind.Metal, grime);
                    changed = true;
                }
                if (changed) { mr.sharedMaterials = mats; n++; }
            }
            return n;
        }

        enum Kind { Floor, Wall, Metal }
        const string Acg = "Assets/RobotPretend/Art/Textures/AmbientCG/";

        /// <summary>난간 · 문틀 · 보처럼 어두운 금속으로 칠한 것 (PR 79 기준).</summary>
        static bool IsTrimMetal(Material m) => m != null && (m.name.Contains("Mustard") || m.name.Contains("SafetyYellow") || m.name.Contains("DarkSteel") || m.name.Contains("Cage"));

        /// <summary>
        /// ambientCG(CC0) 사실 재질을 "약하게" 섞는다: 색은 빼고 대비를 낮춘 디테일 맵 + 약한 노멀.
        /// 단순한 저폴리 그림체가 묻히지 않게 (바닥 Concrete031, 벽 PaintedMetal012, 금속 MetalPlates013).
        /// </summary>
        static (Texture2D albedo, Texture2D normal, float scale, float nScale, Vector2 tiling) DetailFor(Kind k, Texture2D grime)
        {
            string n = k == Kind.Floor || (k == Kind.Wall && s_Warm) ? "Concrete031" : k == Kind.Wall ? "PaintedMetal012" : "MetalPlates013";
            var a = AssetDatabase.LoadAssetAtPath<Texture2D>(Acg + n + "_Detail.png");
            var nm = AssetDatabase.LoadAssetAtPath<Texture2D>(Acg + n + "_Normal.png");
            if (a == null) return (grime, null, k == Kind.Floor ? 1f : 0.8f, 0f, k == Kind.Floor ? new Vector2(0.6f, 0.6f) : new Vector2(0.45f, 0.45f));
            return k == Kind.Floor ? (a, nm, 0.8f, 0.35f, new Vector2(0.5f, 0.5f))
                 : k == Kind.Wall ? (a, nm, 0.6f, 0.25f, new Vector2(0.4f, 0.4f))
                 : (a, nm, 0.9f, 0.4f, new Vector2(1f, 1f));
        }

        static Material Variant(Material src, Kind kind, Texture2D grime)
        {
            bool floor = kind == Kind.Floor;
            if (s_Variants.TryGetValue(src, out var v)) return v;
            string path = $"{Dir}/{src.name}_{kind}{(s_Warm ? "_Warm" : "")}.mat";
            v = new Material(src) { name = Path.GetFileNameWithoutExtension(path) };
            if (floor)
            {
                // 영상처럼 바닥에 등과 벽이 은은하게 비친다
                float gloss = s_Warm ? 0.32f : 0.68f; // 지하실 콘크리트는 덜 반짝인다
                if (v.HasProperty("_Smoothness")) v.SetFloat("_Smoothness", gloss);
                if (v.HasProperty("_Glossiness")) v.SetFloat("_Glossiness", gloss);
                if (v.HasProperty("_Metallic")) v.SetFloat("_Metallic", 0.05f);
            }
            var det = DetailFor(kind, grime);
            if (det.albedo != null && v.HasProperty("_DetailAlbedoMap"))
            {
                v.SetTexture("_DetailAlbedoMap", det.albedo);
                v.SetTextureScale("_DetailAlbedoMap", det.tiling);
                if (v.HasProperty("_DetailAlbedoMapScale")) v.SetFloat("_DetailAlbedoMapScale", det.scale);
                if (det.normal != null && v.HasProperty("_DetailNormalMap"))
                {
                    v.SetTexture("_DetailNormalMap", det.normal);
                    if (v.HasProperty("_DetailNormalMapScale")) v.SetFloat("_DetailNormalMapScale", det.nScale);
                }
                v.EnableKeyword("_DETAIL_MULX2");
            }
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old != null) { old.shader = v.shader; old.CopyPropertiesFromMaterial(v); old.shaderKeywords = v.shaderKeywords; EditorUtility.SetDirty(old); v = old; }
            else AssetDatabase.CreateAsset(v, path);
            s_Variants[src] = v;
            return v;
        }

        // ------------------------------------------------------------ 눈에 띄는 것
        static int OrdoGlow(RoomAnchor a)
        {
            var m = Saved("HL_OrdoRing", () => MaterialUtil.CreateEmissive(new Color(1f, 0.16f, 0.12f), 9f));
            int n = 0;
            foreach (var mr in a.GetComponentsInChildren<MeshRenderer>(true))
                if (mr.name == "OrdoRing") { mr.sharedMaterial = m; mr.shadowCastingMode = ShadowCastingMode.Off; n++; }
            return n;
        }

        /// <summary>천장을 가로지르는 긴 보 아래에 얇은 줄 조명 (영상의 천장 등 줄).</summary>
        static int BeamStrips(RoomAnchor a, Transform root, float floorY, float h)
        {
            var m = Saved("HL_Strip", () => MaterialUtil.CreateEmissive(new Color(0.95f, 0.97f, 1f), 3.5f));
            int n = 0;
            foreach (var mr in a.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr.name.StartsWith("HL_")) continue;
                var b = mr.bounds;
                float top = b.max.y - floorY;
                bool beam = top > h - 1.2f && top < h + 0.05f && b.size.y < 0.6f && Mathf.Max(b.size.x, b.size.z) > a.size.x * 0.7f && Mathf.Min(b.size.x, b.size.z) < 0.6f;
                if (!beam) continue;
                var s = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(s.GetComponent<Collider>());
                s.name = "HL_Strip";
                s.transform.SetParent(root, true);
                bool alongX = b.size.x > b.size.z;
                s.transform.position = new Vector3(b.center.x, b.min.y - 0.03f, b.center.z);
                s.transform.rotation = Quaternion.identity;
                s.transform.localScale = alongX ? new Vector3(b.size.x * 0.9f, 0.05f, 0.12f) : new Vector3(0.12f, 0.05f, b.size.z * 0.9f);
                var r = s.GetComponent<MeshRenderer>();
                r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;
                n++;
            }
            return n;
        }

        // ------------------------------------------------------------ 만들어 두는 자산
        static Material Saved(string name, System.Func<Material> make)
        {
            string path = $"{Dir}/{name}.mat";
            var m = make(); m.name = name;
            var old = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (old != null) { old.shader = m.shader; old.CopyPropertiesFromMaterial(m); old.shaderKeywords = m.shaderKeywords; EditorUtility.SetDirty(old); return old; }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>더하기로 섞이는 투명 재질 (빛줄기, 먼지). 꼭짓점 색을 곱한다.</summary>
        static Material AdditiveMat(string name, Texture2D tex)
        {
            return Saved(name, () =>
            {
                var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                bool urp = sh != null;
                if (!urp) sh = Shader.Find("Legacy Shaders/Particles/Additive");
                if (sh == null) return MaterialUtil.CreateTransparent(Color.white, 0.2f);
                var m = new Material(sh);
                if (urp)
                {
                    m.SetFloat("_Surface", 1f);
                    m.SetFloat("_Blend", 2f); // 더하기
                    m.SetOverrideTag("RenderType", "Transparent");
                    m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                    m.SetInt("_DstBlend", (int)BlendMode.One);
                    m.SetInt("_ZWrite", 0);
                    if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);
                    if (m.HasProperty("_SoftParticlesEnabled")) m.SetFloat("_SoftParticlesEnabled", 0f);
                }
                if (tex != null) { if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex); if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex); }
                MaterialUtil.SetBaseColor(m, Color.white);
                if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
                m.renderQueue = (int)RenderQueue.Transparent;
                return m;
            });
        }

        /// <summary>위가 원점, 아래(-1)로 넓어지는 원뿔 옆면. 위쪽 꼭짓점 알파가 진하고 바닥 쪽은 0.</summary>
        static Mesh ShaftMesh()
        {
            string path = $"{Dir}/HL_ShaftCone.asset";
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (m != null) return m;
            const int seg = 24, rings = 4;
            var v = new List<Vector3>(); var c = new List<Color>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int r = 0; r <= rings; r++)
            {
                float f = r / (float)rings;              // 0 = 위, 1 = 바닥
                float rad = Mathf.Lerp(0.18f, 1f, f);
                float alpha = Mathf.Pow(1f - f, 1.6f) * 0.32f;
                for (int s = 0; s <= seg; s++)
                {
                    float ang = s / (float)seg * Mathf.PI * 2f;
                    v.Add(new Vector3(Mathf.Cos(ang) * rad, -f, Mathf.Sin(ang) * rad));
                    c.Add(new Color(1f, 1f, 1f, alpha));
                    uv.Add(new Vector2(s / (float)seg, 1f - f));
                }
            }
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < seg; s++)
                {
                    int i0 = r * (seg + 1) + s, i1 = i0 + 1, i2 = i0 + seg + 1, i3 = i2 + 1;
                    t.AddRange(new[] { i0, i2, i1, i1, i2, i3 });
                }
            m = new Mesh { name = "HL_ShaftCone" };
            m.SetVertices(v); m.SetColors(c); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static Texture2D SoftDot() => MakeTex("HL_SoftDot", 32, (x, y) =>
        {
            float dx = x - 0.5f, dy = y - 0.5f;
            float d = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy) * 2f);
            return new Color(1f, 1f, 1f, d * d);
        }, true);

        /// <summary>때와 긁힘: 0.5가 "그대로", 어두운 얼룩과 가는 긁힘 선 (디테일 맵, x2 곱하기).</summary>
        static Texture2D Grime() => MakeTex("HL_Grime", 256, (x, y) =>
        {
            float n = Mathf.PerlinNoise(x * 6f, y * 6f) * 0.6f + Mathf.PerlinNoise(x * 23f + 7f, y * 23f + 3f) * 0.4f;
            float blot = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 0.8f, Mathf.PerlinNoise(x * 3f + 11f, y * 3f + 5f)));
            float v = 0.5f + (n - 0.5f) * 0.08f - blot * 0.07f;
            // 비스듬한 가는 긁힘
            float sc = Mathf.Abs(Mathf.Sin((x * 0.8f + y * 0.35f) * 140f + Mathf.PerlinNoise(x * 4f, y * 4f) * 9f));
            if (sc > 0.995f && Mathf.PerlinNoise(x * 9f + 2f, y * 9f) > 0.55f) v += 0.06f;
            return new Color(v, v, v, 1f);
        }, false);

        /// <summary>낡은 경고 줄무늬: 채도를 낮춘 노랑과 검정 사선, 벗겨진 자국과 때.</summary>
        public static Texture2D HazardStripes()
        {
            EnsureFolder(Dir);
            return MakeTex("HL_Hazard", 256, (x, y) =>
            {
                bool yel = Mathf.Repeat((x + y) * 4f, 1f) < 0.5f;
                Color c = yel ? new Color(0.70f, 0.58f, 0.24f) : new Color(0.10f, 0.10f, 0.11f);
                float wear = Mathf.PerlinNoise(x * 14f + 3f, y * 14f + 9f);
                if (yel && wear > 0.62f) c = Color.Lerp(c, new Color(0.32f, 0.32f, 0.33f), Mathf.InverseLerp(0.62f, 0.8f, wear)); // 벗겨져 금속이 드러남
                float dirt = Mathf.PerlinNoise(x * 5f + 1f, y * 5f + 2f) * 0.25f + Mathf.PerlinNoise(x * 31f, y * 31f) * 0.1f;
                c *= 1f - dirt * 0.6f;
                c.a = 1f;
                return c;
            }, false, true);
        }

        /// <summary>수면 캡슐 속 사람 얼굴을 가리는 모자이크 (얼굴을 따로 디자인하지 않는다). 칸마다 피부 · 머리색, 가장자리는 부드럽게 사라진다.</summary>
        public static Texture2D FaceBlur()
        {
            return MakeTex("FaceBlur", 64, (u, v) =>
            {
                const int cells = 7;
                float cu = (Mathf.Floor(u * cells) + 0.5f) / cells, cv = (Mathf.Floor(v * cells) + 0.5f) / cells;
                float n = Mathf.PerlinNoise(cu * 9.1f + 3f, cv * 9.1f + 7f);
                var skin = new Color(0.78f, 0.62f, 0.52f);
                var hair = new Color(0.20f, 0.16f, 0.14f);
                float hairAmt = Mathf.SmoothStep(0f, 1f, (cv - 0.6f) / 0.25f);
                var c = Color.Lerp(skin, hair, hairAmt) * (0.85f + n * 0.3f);
                float dx = (cu - 0.5f) / 0.45f, dy = (cv - 0.5f) / 0.5f;
                c.a = Mathf.Clamp01((1f - (dx * dx + dy * dy)) * 2.2f);
                return c;
            }, true);
        }

        static Texture2D MakeTex(string name, int size, System.Func<float, float, Color> f, bool alpha, bool srgb = false)
        {
            string path = $"{Dir}/{name}.png";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex != null) return tex;
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                    t.SetPixel(x, y, f(x / (float)size, y / (float)size));
            t.Apply();
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp != null)
            {
                imp.sRGBTexture = alpha || srgb; // 디테일 맵은 선형 값, 색 텍스처는 sRGB
                imp.alphaIsTransparency = alpha;
                imp.wrapMode = alpha ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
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
