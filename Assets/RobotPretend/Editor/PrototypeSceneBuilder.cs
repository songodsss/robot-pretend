using System.Collections.Generic;
using System.IO;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace RobotPretend.EditorTools
{
    /// <summary>
    /// 메뉴 한 번으로 챕터 1 프로토타입 씬을 통째로 만들어 주는 도구.
    /// Unity 위쪽 메뉴: Robot Pretend > 1. 챕터 1 프로토타입 씬 만들기
    ///
    /// 만드는 것: 공장 홀 + 정비실 + 수용 케이지 + 튜토리얼 거울, 감시 카메라 3대, 경비 로봇,
    /// NPC 작업 로봇, 작업대, 충전소, 부품 3개, 조립대, 음성 기록, 네트워크 설정, 플레이어 프리팹.
    /// 다시 실행하면 씬을 새로 만든다 (직접 고친 부분은 사라지니 주의).
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        const string Root = "Assets/RobotPretend";
        const string GenDir = Root + "/Generated";
        const string MatDir = GenDir + "/Materials";
        const string PrefabDir = GenDir + "/Prefabs";
        const string SceneDir = Root + "/Scenes";
        const string ScenePath = SceneDir + "/Chapter1_Prototype.unity";
        const string PlayerPrefabPath = PrefabDir + "/Player.prefab";
        const string U07Path = Root + "/Art/Models/U07/U07.fbx";
        const string KitDir = Root + "/Art/Models/FactoryKit/";

        static readonly Dictionary<string, Material> s_Mats = new Dictionary<string, Material>();
        static Transform s_Level;

        [MenuItem("Robot Pretend/1. 챕터 1 프로토타입 씬 만들기", priority = 1)]
        public static void BuildFromMenu()
        {
            if (!EditorUtility.DisplayDialog("챕터 1 프로토타입 씬 만들기",
                    "공장 맵, 플레이어 프리팹, 네트워크 설정을 자동으로 만들어요.\n" +
                    "이미 만든 씬이 있으면 새로 덮어써요. 계속할까요?", "만들기", "취소"))
                return;
            Build();
        }

        [MenuItem("Robot Pretend/2. 만든 씬 열기", priority = 2)]
        public static void OpenScene()
        {
            if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
            else EditorUtility.DisplayDialog("씬이 없어요", "먼저 '1. 챕터 1 프로토타입 씬 만들기'를 실행하세요.", "확인");
        }

        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            EnsureFolder(Root, "Generated");
            EnsureFolder(GenDir, "Materials");
            EnsureFolder(GenDir, "Prefabs");
            EnsureFolder(Root, "Scenes");
            s_Mats.Clear();
            CreateMaterials();

            GameObject playerPrefab = BuildPlayerPrefab();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ScenePath); // 먼저 저장해야 네트워크 오브젝트 ID가 제대로 생긴다

            BuildEnvironment();
            // 하나로 이어진 공장 (방 48곳) + 그 안의 챕터 1~5. 예전 따로 떨어진 챕터 1~5 구역(BuildLevel, BuildChapter2~5)은 더 안 만든다
            BuildWorld(); // 숨은 기지(로비)도 맵 안 지하 1층에 있다 (BuildWorldHideout)
            ArtPass.AutoDressChapters(s_Level, Mat); // 챕터 2~10 상자 벽 · 바닥 · 천장에 팩 판 (맵 스레드 담당)
            BuildAct2TestBay();
            BuildOrdoEye(s_Level);
            PlaceWorldOrdoEye();
            BuildCutsceneStages();
            BuildNetworkAndUi(playerPrefab);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuildSettings(ScenePath);

            // 다시 열어서 저장: in-scene NetworkObject의 GlobalObjectIdHash를 확실히 만든다
            scene = EditorSceneManager.OpenScene(ScenePath);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            EditorUtility.DisplayDialog("완료!",
                "챕터 1~3 프로토타입 씬을 만들었어요.\n\n" +
                "위쪽 ▶ (Play) 버튼을 누르고 '방 만들기'를 눌러 보세요.\n" +
                "둘이 테스트하려면 README의 '2인 테스트' 부분을 보세요.", "좋아요");
        }

        // =====================================================================
        // 머티리얼
        // =====================================================================

        static void CreateMaterials()
        {
            SaveMat("Concrete", MaterialUtil.CreateLit(new Color(0.55f, 0.56f, 0.58f), 0.15f));
            SaveMat("FloorDark", MaterialUtil.CreateLit(new Color(0.36f, 0.37f, 0.40f), 0.2f));
            SaveMat("OffWhite", MaterialUtil.CreateLit(new Color(0.88f, 0.87f, 0.82f), 0.25f));
            SaveMat("Mustard", MaterialUtil.CreateLit(new Color(0.86f, 0.64f, 0.15f), 0.3f));
            SaveMat("DarkSteel", MaterialUtil.CreateLit(new Color(0.22f, 0.24f, 0.27f), 0.5f, 0.6f));
            SaveMat("BlackRubber", MaterialUtil.CreateLit(new Color(0.08f, 0.08f, 0.09f), 0.1f));
            SaveMat("SafetyYellow", MaterialUtil.CreateLit(new Color(0.98f, 0.82f, 0.1f), 0.2f));
            SaveMat("Copper", MaterialUtil.CreateLit(new Color(0.78f, 0.45f, 0.25f), 0.6f, 0.8f));
            SaveMat("LampPanel", MaterialUtil.CreateEmissive(new Color(0.92f, 0.96f, 1f), 1.6f));
            SaveMat("CyanGlow", MaterialUtil.CreateEmissive(new Color(0.2f, 0.95f, 1f), 2.5f));
            SaveMat("RedGlow", MaterialUtil.CreateEmissive(new Color(1f, 0.15f, 0.1f), 2.5f));
            SaveMat("GreenGlow", MaterialUtil.CreateEmissive(new Color(0.3f, 1f, 0.45f), 1.5f));
            SaveMat("Cage", MaterialUtil.CreateLit(new Color(0.45f, 0.12f, 0.1f), 0.3f));
            SaveMat("ConeTransparent", MaterialUtil.CreateTransparent(new Color(1f, 0.92f, 0.55f), 0.12f));
            SaveMat("MirrorGlass", CreateUnlit(new Color(0.85f, 0.9f, 0.95f)));
            SaveMat("MistYellow", MaterialUtil.CreateTransparent(new Color(0.95f, 0.85f, 0.45f), 0.38f));
            SaveMat("PaintBurnt", MaterialUtil.CreateLit(new Color(0.75f, 0.35f, 0.12f), 0.3f));
            // 컷신용
            SaveMat("Human", MaterialUtil.CreateLit(new Color(0.62f, 0.63f, 0.65f), 0.1f));
            SaveMat("Corrugated", MaterialUtil.CreateLit(new Color(0.46f, 0.4f, 0.33f), 0.35f, 0.4f));
            SaveMat("WarmGlow", MaterialUtil.CreateEmissive(new Color(1f, 0.75f, 0.42f), 3f));
            SaveMat("FaceGlow", MaterialUtil.CreateEmissive(new Color(1f, 0.88f, 0.82f), 2.2f));
            SaveMat("Sodium", MaterialUtil.CreateEmissive(new Color(1f, 0.6f, 0.25f), 1.8f));
            SaveMat("GlassPane", MaterialUtil.CreateTransparent(new Color(0.75f, 0.88f, 0.95f), 0.14f));
            SaveMat("CyanRing", MaterialUtil.CreateTransparent(new Color(0.3f, 0.95f, 1f), 0.35f));
            SaveMat("FaceHolo", MaterialUtil.CreateTransparent(new Color(1f, 0.45f, 0.4f), 0.45f));
            SaveMat("Skin", MaterialUtil.CreateLit(new Color(0.86f, 0.68f, 0.55f), 0.3f));
            SaveMat("Hair", MaterialUtil.CreateLit(new Color(0.1f, 0.08f, 0.07f), 0.2f));
            SaveMat("Pants", MaterialUtil.CreateLit(new Color(0.18f, 0.2f, 0.25f), 0.2f));
            SaveMat("ClothBlue", MaterialUtil.CreateLit(new Color(0.24f, 0.34f, 0.5f), 0.25f));
            SaveMat("ClothTan", MaterialUtil.CreateLit(new Color(0.6f, 0.5f, 0.36f), 0.25f));
            SaveMat("ClothGray", MaterialUtil.CreateLit(new Color(0.45f, 0.46f, 0.48f), 0.25f));
            SaveMat("ClothRed", MaterialUtil.CreateLit(new Color(0.55f, 0.2f, 0.17f), 0.25f));
            SaveMat("ClothGreen", MaterialUtil.CreateLit(new Color(0.3f, 0.42f, 0.3f), 0.25f));
        }

        static void SaveMat(string name, Material m)
        {
            string path = $"{MatDir}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                existing.shader = m.shader;
                existing.CopyPropertiesFromMaterial(m);
                existing.shaderKeywords = m.shaderKeywords;
                existing.renderQueue = m.renderQueue;
                EditorUtility.SetDirty(existing);
                s_Mats[name] = existing;
                return;
            }
            m.name = name;
            AssetDatabase.CreateAsset(m, path);
            s_Mats[name] = m;
        }

        static Material CreateUnlit(Color tint)
        {
            bool urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            Shader sh = urp ? Shader.Find("Universal Render Pipeline/Unlit") : Shader.Find("Unlit/Texture");
            if (sh == null) sh = Shader.Find("Unlit/Texture");
            var m = new Material(sh);
            MaterialUtil.SetBaseColor(m, tint);
            return m;
        }

        static Material Mat(string name) => s_Mats.TryGetValue(name, out var m) ? m : null;

        // =====================================================================
        // 플레이어 프리팹
        // =====================================================================

        static GameObject BuildPlayerPrefab()
        {
            var root = new GameObject("Player");
            var cc = root.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.35f;
            cc.slopeLimit = 50f;

            root.AddComponent<NetworkObject>();
            var nt = root.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner; // 내 컴퓨터가 위치를 정한다
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.SyncRotAngleX = nt.SyncRotAngleZ = false;

            root.AddComponent<RobotPlayer>();
            root.AddComponent<SuspicionMeter>();
            root.AddComponent<VoiceChat>();

            var model = CreateRobotModel(root.transform, 1f);
            var visual = root.AddComponent<RobotVisual>();
            visual.model = model;

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefabPath);
            Object.DestroyImmediate(root);

            // 한 번 더 열고 저장해서 NetworkObject ID를 확실히 만든다
            var contents = PrefabUtility.LoadPrefabContents(PlayerPrefabPath);
            PrefabUtility.SaveAsPrefabAsset(contents, PlayerPrefabPath);
            PrefabUtility.UnloadPrefabContents(contents);
            return AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath) ?? prefab;
        }

        /// <summary>U-07 모델을 넣는다. 모델이 없으면 상자로 만든 임시 로봇.</summary>
        static Transform CreateRobotModel(Transform parent, float scale)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(U07Path);
            GameObject model;
            if (fbx != null)
            {
                model = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
                model.name = "Model";
                model.transform.SetParent(parent, false);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                model.transform.localScale = Vector3.one;
                FitRobotModel(model.transform, 1.8f * scale);
                foreach (var col in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
            }
            else
            {
                model = new GameObject("Model");
                model.transform.SetParent(parent, false);
                float s = scale;
                Box("Body", new Vector3(0, 1.15f, 0) * s, new Vector3(0.5f, 0.6f, 0.38f) * s, "OffWhite", model.transform, false);
                Box("Hips", new Vector3(0, 0.8f, 0) * s, new Vector3(0.42f, 0.15f, 0.3f) * s, "Mustard", model.transform, false);
                Box("Head", new Vector3(0, 1.62f, 0) * s, new Vector3(0.4f, 0.34f, 0.38f) * s, "OffWhite", model.transform, false);
                Box("Visor", new Vector3(0, 1.63f, 0.2f) * s, new Vector3(0.33f, 0.09f, 0.03f) * s, "CyanGlow", model.transform, false);
                Box("LegL", new Vector3(-0.17f, 0.37f, 0) * s, new Vector3(0.17f, 0.74f, 0.19f) * s, "OffWhite", model.transform, false);
                Box("LegR", new Vector3(0.17f, 0.37f, 0) * s, new Vector3(0.17f, 0.74f, 0.19f) * s, "OffWhite", model.transform, false);
                Box("Pack", new Vector3(0, 1.2f, -0.26f) * s, new Vector3(0.36f, 0.3f, 0.17f) * s, "OffWhite", model.transform, false);
            }
            return model.transform;
        }

        /// <summary>
        /// 모델 키를 맞추고, 얼굴이 +Z(앞)를 보도록 돌린다.
        /// U-07은 등에 배낭이 있어서, 가슴 높이 부분이 뒤쪽으로 더 튀어나온 걸로 앞뒤를 알아낸다.
        /// </summary>
        static void FitRobotModel(Transform model, float targetHeight)
        {
            Transform root = model.parent;
            var pts = ToLocal(root, CollectVertices(model));
            if (pts.Count == 0) return;

            Bounds b = Encapsulate(pts);
            if (b.size.y > 0.01f && Mathf.Abs(b.size.y - targetHeight) / targetHeight > 0.15f)
            {
                model.localScale *= targetHeight / b.size.y;
                pts = ToLocal(root, CollectVertices(model));
                b = Encapsulate(pts);
            }

            // 가슴 높이 띠의 가운데가 어느 쪽으로 치우쳤는지 = 등(배낭) 방향
            float h = b.size.y;
            var band = new List<Vector3>();
            foreach (var p in pts)
            {
                float t = (p.y - b.min.y) / h;
                if (t >= 0.56f && t <= 0.75f) band.Add(p);
            }
            if (band.Count > 0)
            {
                Vector3 back = Encapsulate(band).center; back.y = 0f;
                Vector3 backAxis = Mathf.Abs(back.x) > Mathf.Abs(back.z)
                    ? new Vector3(Mathf.Sign(back.x), 0, 0)
                    : new Vector3(0, 0, Mathf.Sign(back.z));
                float yaw = Vector3.SignedAngle(-backAxis, Vector3.forward, Vector3.up);
                model.localRotation = Quaternion.AngleAxis(yaw, Vector3.up) * model.localRotation;
            }

            // 발이 바닥에 닿게
            pts = ToLocal(root, CollectVertices(model));
            if (pts.Count > 0) model.localPosition += Vector3.up * (-Encapsulate(pts).min.y);
        }

        static List<Vector3> ToLocal(Transform root, List<Vector3> world)
        {
            for (int i = 0; i < world.Count; i++) world[i] = root.InverseTransformPoint(world[i]);
            return world;
        }

        static Bounds Encapsulate(List<Vector3> pts)
        {
            var b = new Bounds(pts[0], Vector3.zero);
            foreach (var p in pts) b.Encapsulate(p);
            return b;
        }

        static List<Vector3> CollectVertices(Transform root)
        {
            var list = new List<Vector3>();
            foreach (var smr in root.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var baked = new Mesh();
                smr.BakeMesh(baked);
                var m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                foreach (var v in baked.vertices) list.Add(m.MultiplyPoint3x4(v));
                Object.DestroyImmediate(baked);
            }
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                foreach (var v in mf.sharedMesh.vertices) list.Add(mf.transform.TransformPoint(v));
            }
            return list;
        }

        // =====================================================================
        // 빛, 분위기
        // =====================================================================

        static void BuildEnvironment()
        {
            var sun = new GameObject("Directional Light");
            var l = sun.AddComponent<Light>();
            l.type = LightType.Directional;
            // 1막: 하얀 공장 조명 + 머스터드. 실내라서 해는 약하게, 그림자만 살짝
            l.color = new Color(0.95f, 0.97f, 1f);
            l.intensity = 0.4f;
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.55f;
            sun.transform.rotation = Quaternion.Euler(62f, -30f, 0f);

            // 위(천장)는 밝고 아래(바닥)는 조금 어두운 3단 주변광
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.62f, 0.65f, 0.70f);
            RenderSettings.ambientEquatorColor = new Color(0.46f, 0.47f, 0.50f);
            RenderSettings.ambientGroundColor = new Color(0.26f, 0.25f, 0.24f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = FogColor;
            RenderSettings.fogStartDistance = 30f;
            RenderSettings.fogEndDistance = 90f;

            // URP를 켰으면 (메뉴 0번) 빛 번짐 · 색 보정 후처리 볼륨을 넣는다. 아니면 아무것도 안 함
            UrpSetup.AddGlobalVolume(null);

            s_Level = new GameObject("Level").transform;
        }

        // =====================================================================
        // 맵: 구역 A 조립 라인 홀 (28 x 20) → 구역 B 부품 창고 통로 (12 x 12) → 구역 C 정비실 (10 x 10)
        // =====================================================================

        static readonly Color FogColor = new Color(0.20f, 0.21f, 0.23f);
        const float WallH = 4.5f;
        const float WallT = 0.3f;

        /// <summary>다른 챕터용 케이지: 챕터 1 케이지를 같은 모양으로 만들어 offset만큼 옮긴다.</summary>
        static void BuildCage(Transform parent, Vector3 offset, int chapter)
        {
            var root = new GameObject($"Ch{chapter}_Cage").transform;
            root.SetParent(parent, false);
            BuildCage(root);
            root.position = offset;
            foreach (var cell in root.GetComponentsInChildren<HoldingCell>()) cell.chapter = chapter;
        }

        static void BuildCage(Transform parent)
        {
            var cage = new GameObject("HoldingCage").transform;
            cage.SetParent(parent, false);
            const float x0 = -13.85f, x1 = -11.2f, z0 = 6.6f, z1 = 9.85f, h = 3f;

            // 보이지 않는 벽 (충돌만)
            Invisible("Cage_Block_S", new Vector3((x0 + x1) / 2, h / 2, z0), new Vector3(x1 - x0, h, 0.2f), cage);
            Invisible("Cage_Block_E", new Vector3(x1, h / 2, (z0 + z1) / 2), new Vector3(0.2f, h, z1 - z0), cage);
            Box("Cage_Roof", new Vector3((x0 + x1) / 2, h + 0.05f, (z0 + z1) / 2), new Vector3(x1 - x0 + 0.2f, 0.1f, z1 - z0 + 0.2f), "Cage", cage);
            Box("Cage_Floor", new Vector3((x0 + x1) / 2, 0.01f, (z0 + z1) / 2), new Vector3(x1 - x0, 0.02f, z1 - z0), "Cage", cage, false);

            // 창살
            for (float x = x0 + 0.15f; x < x1; x += 0.32f)
                Box("Bar", new Vector3(x, h / 2, z0), new Vector3(0.05f, h, 0.05f), "DarkSteel", cage, false);
            for (float z = z0; z < z1; z += 0.32f)
                Box("Bar", new Vector3(x1, h / 2, z), new Vector3(0.05f, h, 0.05f), "DarkSteel", cage, false);
            Box("BarTop_S", new Vector3((x0 + x1) / 2, h - 0.05f, z0), new Vector3(x1 - x0, 0.1f, 0.1f), "Cage", cage, false);
            Box("BarTop_E", new Vector3(x1, h - 0.05f, (z0 + z1) / 2), new Vector3(0.1f, 0.1f, z1 - z0), "Cage", cage, false);
            PointLight("Cage_Light", new Vector3(-12.5f, 2.7f, 8.2f), new Color(1f, 0.3f, 0.25f), 6f, 1.6f, cage);
            Sign("수용 케이지", new Vector3(x1 + 0.08f, 2.6f, 8.2f), 90f, new Color(1f, 0.45f, 0.35f), cage);

            // 구출 패널 (케이지 밖, 동쪽 면)
            var panel = Box("Cage_Panel", new Vector3(x1 + 0.35f, 1.1f, 7.2f), new Vector3(0.25f, 0.6f, 0.45f), "Mustard", cage);
            Box("Cage_PanelButton", new Vector3(x1 + 0.49f, 1.15f, 7.2f), new Vector3(0.04f, 0.18f, 0.18f), "RedGlow", cage, false);

            var cellGo = new GameObject("HoldingCell");
            cellGo.transform.SetParent(cage, false);
            cellGo.transform.SetPositionAndRotation(new Vector3(-12.5f, 0.05f, 8.2f), Quaternion.Euler(0, 90f, 0));
            var cell = cellGo.AddComponent<HoldingCell>();
            var inside = new GameObject("Inside").transform; inside.SetParent(cellGo.transform, false);
            inside.position = new Vector3(-12.5f, 0.05f, 8.2f);
            var release = new GameObject("ReleasePoint").transform; release.SetParent(cellGo.transform, false);
            release.position = new Vector3(-10.2f, 0.05f, 6.0f);
            cell.inside = inside;
            cell.releasePoint = release;
            cell.panel = panel.transform;
            cell.panelRange = 1.8f;
        }

        static void BuildMirror(Vector3 floorPos, Transform parent)
        {
            var root = new GameObject("TutorialMirror").transform;
            root.SetParent(parent, false);
            // 뒤판 (충돌 있음) + 테두리
            Box("Mirror_Back", floorPos + new Vector3(-0.06f, 1.1f, 0), new Vector3(0.08f, 2.2f, 1.3f), "DarkSteel", root);
            Box("Mirror_FrameTop", floorPos + new Vector3(0.0f, 2.22f, 0), new Vector3(0.1f, 0.08f, 1.36f), "Mustard", root, false);
            Box("Mirror_FrameBottom", floorPos + new Vector3(0.0f, 0.1f, 0), new Vector3(0.1f, 0.2f, 1.36f), "Mustard", root, false);

            // 반사 면: Quad는 -Z 쪽에서 보이므로, 앞(+X 쪽 통로)을 보게 돌린다
            var glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            glass.name = "Mirror_Glass";
            Object.DestroyImmediate(glass.GetComponent<Collider>());
            glass.transform.SetParent(root, false);
            glass.transform.position = floorPos + new Vector3(0.0f, 1.15f, 0);
            glass.transform.rotation = Quaternion.Euler(0, -90f, 0);
            glass.transform.localScale = new Vector3(1.2f, 1.9f, 1f);
            glass.GetComponent<MeshRenderer>().sharedMaterial = Mat("MirrorGlass");
            glass.AddComponent<Mirror>();
        }

        static void Invisible(string name, Vector3 center, Vector3 size, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = size;
            go.isStatic = true;
        }

        /// <summary>창고 선반 (길이 3.2 m, 높이 2.6 m). 상자가 올려져 있다.</summary>
        static void Shelf(Vector3 floorPos, Transform parent)
        {
            var sh = new GameObject("Shelf").transform;
            sh.SetParent(parent, false);
            Box("Shelf_Body", floorPos + new Vector3(0, 1.3f, 0), new Vector3(3.2f, 2.6f, 0.9f), "DarkSteel", sh);
            for (int i = 0; i < 3; i++)
            {
                float y = 0.5f + i * 0.85f;
                Box("Shelf_Edge", floorPos + new Vector3(0, y, 0.47f * Mathf.Sign(-floorPos.z)), new Vector3(3.22f, 0.08f, 0.04f), "Mustard", sh, false);
                Box("Shelf_Box", floorPos + new Vector3(-0.9f + i * 0.7f, y + 0.25f, 0.2f * Mathf.Sign(-floorPos.z)), new Vector3(0.55f, 0.42f, 0.4f), "OffWhite", sh, false);
            }
        }

        static void Conveyor(Vector3 center, float length, Transform parent)
        {
            var c = new GameObject("Conveyor").transform;
            c.SetParent(parent, false);
            Box("Belt", center + new Vector3(0, 0.8f, 0), new Vector3(length, 0.2f, 1.2f), "BlackRubber", c);
            Box("Body", center + new Vector3(0, 0.35f, 0), new Vector3(length, 0.7f, 1.0f), "DarkSteel", c);
            Box("RailL", center + new Vector3(0, 0.95f, 0.65f), new Vector3(length, 0.15f, 0.1f), "Mustard", c, false);
            Box("RailR", center + new Vector3(0, 0.95f, -0.65f), new Vector3(length, 0.15f, 0.1f), "Mustard", c, false);
        }

        // =====================================================================
        // 게임 요소
        // =====================================================================

        // ---------------- 챕터 1 단서 (설계 페이지 "단서" 탭 기준) ----------------

        static void BuildClues(Transform L)
        {
            // 1) 작업대 밑 메모 (조사, 숨은): 작업 동작 순서를 알려 준다
            var memo = Clue("ch1_a_memo", "작업대 밑 메모", false, ClueTrigger.Mode.Interact, new Vector3(-1f, 0.3f, -3.1f), 1.6f);
            memo.place = "조립 라인 A · 작업대 아래";
            memo.lines = new[] { "(작업대 밑에 손톱으로 새긴 글씨)", "\"조이고, 풀고, 조이고. Q, E, Q. 박자를 놓치면 카메라가 본다.\"" };
            Box("Memo", new Vector3(-1f, 0.02f, -3.35f), new Vector3(0.28f, 0.01f, 0.2f), "OffWhite", memo.transform, false);

            // 2) 옆 로봇의 중얼거림 (근접 3 m, 숨은): 다른 로봇 안에도 사람이 남아 있다
            var murmur = Clue("ch1_b_murmur", "옆 로봇의 중얼거림", false, ClueTrigger.Mode.Proximity, new Vector3(3f, 1.4f, 2.2f), 3f);
            murmur.speaker = "옆 작업 로봇";
            murmur.place = "조립 라인 A · 북쪽 작업대";
            murmur.sound = ClueTrigger.Sound.Murmur;
            murmur.lines = new[] { "작업 효율 98%... 작업 효율 98%...", "...민지야.", "...작업 효율 98%. 오르도께 감사를." };

            // 3) 톡, 톡, 톡 소리 (근접 10 m + 가만히 서 있기, 메인): 소리가 정비실로 이끈다
            var knock = Clue("ch1_c_knock", "톡, 톡, 톡 소리", true, ClueTrigger.Mode.Proximity, new Vector3(26f, 1f, 0f), 10f);
            knock.place = "부품 창고 · 정비실 문 근처";
            knock.requireStill = true;
            knock.stillSeconds = 1.5f;
            knock.sound = ClueTrigger.Sound.Knocks;
            var knockAt = new GameObject("KnockSoundPoint").transform;
            knockAt.SetParent(knock.transform, false);
            knockAt.position = new Vector3(30f, 1.1f, -4.1f); // 정비실 녹음기 자리
            knock.soundPoint = knockAt;
            knock.lines = new[] { "(가만히 있으니 들린다. 톡, 톡, 톡. 정비실 쪽이다.)" };

            // 4) 환기구의 긁힌 자국 세 줄 (시선 3초, 숨은): 챕터 3 비밀 통로 복선
            var vent = Clue("ch1_d_vent", "환기구의 긁힌 자국", false, ClueTrigger.Mode.Look, new Vector3(28f, 0.08f, 4.4f), 1f);
            vent.place = "정비실 · 바닥 환기구";
            vent.lookDistance = 6f;
            vent.lookAngle = 12f;
            vent.lookSeconds = 3f;
            vent.lines = new[] { "(환기구 덮개에 긁힌 자국 세 줄. 안쪽에서 긁은 것 같다.)" };
            for (int i = 0; i < 3; i++)
                Box("Scratch", new Vector3(27.8f + i * 0.18f, 0.115f, 4.4f), new Vector3(0.03f, 0.01f, 0.7f), "BlackRubber", vent.transform, false);

            // 5) 숨은 기록 1-B (조사 + 카메라 시야 밖, 숨은): 배터리 용량 +20%
            var b1 = Clue("ch1_e_log1b", "숨은 기록 1-B", false, ClueTrigger.Mode.Interact, new Vector3(1f, 0.35f, 9.5f), 1.9f);
            b1.place = "조립 라인 A · 북쪽 상자 더미 뒤";
            b1.requireUnseen = true;
            b1.speaker = "한서진";
            b1.sound = ClueTrigger.Sound.Recorder;
            b1.upgrade = ClueUpgrade.BatteryPlus20;
            b1.interactVerb = "듣기";
            b1.lines = new[] { "(톡, 톡, 톡)", "여기까지 찾아왔구나. 배터리 제한도 조금 풀어 둘게.", "오래 버텨. ...기다리는 사람이 있잖아." };
            Recorder(b1.transform, L);

            // 6) 음성 기록 #2 (조사, 메인): 대시 해금. 부품 창고 선반 맨 안쪽
            var log2 = Clue("ch1_f_log2", "음성 기록 #2", true, ClueTrigger.Mode.Interact, new Vector3(15.3f, 0.95f, 5.3f), 1.8f);
            log2.place = "부품 창고 · 선반 맨 안쪽";
            log2.requireVoiceLog1 = true;
            log2.speaker = "한서진";
            log2.sound = ClueTrigger.Sound.Recorder;
            log2.unlocks = Ability.Dash;
            log2.interactVerb = "듣기";
            log2.lines = new[]
            {
                "(톡, 톡, 톡)",
                "그 몸은 원래 빨라. 필요할 때만 써.",
                "순간 출력 제한을 풀게. 짧게, 한 번에 튀어 나갈 수 있어. 보이는 데선 절대 쓰지 마.",
                "다음 기록은 더 높은 곳에 있어. 목소리를 끝까지 모아 줘.",
            };
            Box("Log2_Stand", new Vector3(15.3f, 0.4f, 5.3f), new Vector3(0.7f, 0.8f, 0.6f), "Mustard", log2.transform);
            Recorder(log2.transform, L);

            // 7) 부품 보관실 재고표 (조사, 메인): 대형 배터리가 어디 있는지 알려 준다
            var stock = Clue("ch1_g_stock", "재고 단말기", true, ClueTrigger.Mode.Interact, new Vector3(19f, 1.2f, -5.4f), 1.9f);
            stock.speaker = "재고 단말기";
            stock.place = "부품 창고 · 남쪽 벽";
            stock.lines = new[]
            {
                "구리 코일 12 · 기어 40 · 대형 배터리 3",
                "대형 배터리 1개: '분실' 처리. 마지막 위치 = 조립 라인 A 충전소 옆.",
            };
            Box("Terminal", new Vector3(19f, 0.7f, -5.6f), new Vector3(0.7f, 1.4f, 0.35f), "DarkSteel", stock.transform);
            Box("TerminalScreen", new Vector3(19f, 1.15f, -5.41f), new Vector3(0.55f, 0.35f, 0.02f), "CyanGlow", stock.transform, false);
        }

        // =====================================================================
        // 챕터 2 · 부품 보관실 + 도장 부스 (챕터 1 공장에서 북쪽으로 멀리, z = 60)
        // 서쪽 = 부품 보관실 (선반 미로, 분류대, 고층 선반), 동쪽 = 도장 부스 (도장 안개, 화물 승강기)
        // 목표: 부품 3개를 화물 승강기에 싣기. 음성 기록 #3 = 높이 뛰기 (고층 선반 위 부품에 필요)
        // =====================================================================

        static readonly Vector3 Ch2 = new Vector3(0f, 0f, 60f);

        static Vector3 C2(float x, float y, float z) => Ch2 + new Vector3(x, y, z);

        // =====================================================================
        // 챕터 3 · 감독관의 통로 (z = 130). 1막 마무리.
        // 높이 3층: 바닥(감시받음) / 2.5 m 캣워크 / 6 m 천장 길(슈퍼점프로만, 카메라가 못 봄)
        // 기록 #3-B = 슈퍼점프 (캣워크 서쪽 끝 사다리 위). 부품 3개 → 남동쪽 비상 승강기(숨은 기지행)
        // =====================================================================

        static readonly Vector3 Ch3 = new Vector3(0f, 0f, 130f);
        static Vector3 C3(float x, float y, float z) => Ch3 + new Vector3(x, y, z);


        // =====================================================================
        // 챕터 4 · 물류동 (2막 시작). 밤. 서쪽 마당(하역 작업대, 탐조등 2개) → 동쪽 물류 창고(선반 미로, 드론, 크레인).
        // 게이지 "이상 개체", 잡히면 재세뇌실. 부품 3개를 창고 동쪽 화물 승강기로.
        // 마당 → 창고 길: 하역장 셔터 (운반 교대·충전 시간에만 열림) / 유리 다리 (2층, 빠르지만 카메라가 다 봄)
        // =====================================================================

        static readonly Vector3 Ch4 = new Vector3(0f, 0f, 215f);
        static Vector3 C4(float x, float y, float z) => Ch4 + new Vector3(x, y, z);

        // =====================================================================
        // 챕터 5 · 관제실 (물류동 3층 관제실 + 재세뇌실). z = 290
        // 서쪽 입구 홀 (작업대, 2층 유리 관제실, 3층 오르도 관제실) | 스캔 게이트 | 동쪽 재세뇌실 (케이지, 레버 두 개)
        // 입구 홀 남서쪽 뒷문 (출입 카드) → 기록 보관소 통로 → 뒷문 승강기 (탈출)
        // =====================================================================

        static readonly Vector3 Ch5 = new Vector3(0f, 0f, 290f);
        static Vector3 C5(float x, float y, float z) => Ch5 + new Vector3(x, y, z);
        static Transform s_C5Keypad, s_C5Console, s_C5LeverA, s_C5LeverB, s_C5HandleA, s_C5HandleB, s_C5GateDoor;
        static Collider s_C5GateBlocker;
        static Light s_C5GateLight;

        /// <summary>계단: from(바닥)에서 dir 방향으로 steps칸 (한 칸 0.25 m 오르고 0.5 m 나아감).</summary>
        static void Stairs(string name, Vector3 from, Vector3 dir, int steps, float width, Transform parent)
        {
            bool alongX = Mathf.Abs(dir.x) > 0.5f;
            for (int i = 0; i < steps; i++)
            {
                float h = (i + 1) * 0.25f;
                Vector3 c = from + dir * (0.25f + i * 0.5f) + Vector3.up * (h / 2f);
                Box($"{name}{i}", c, alongX ? new Vector3(0.5f, h, width) : new Vector3(width, h, 0.5f), "DarkSteel", parent);
            }
        }

        /// <summary>비상 정지 레버 (받침 + 돌아가는 손잡이).</summary>
        static Transform Lever(string name, Vector3 floorPos, float yaw, Transform parent, out Transform handle)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.SetPositionAndRotation(floorPos, Quaternion.Euler(0, yaw, 0));
            var bas = Box("Base", floorPos + Vector3.up * 0.55f, new Vector3(0.7f, 1.1f, 0.5f), "SafetyYellow", root);
            bas.transform.rotation = root.rotation;
            handle = new GameObject("Handle").transform;
            handle.SetParent(root, false);
            handle.localPosition = new Vector3(0, 1.1f, 0);
            handle.localRotation = Quaternion.Euler(-35f, 0, 0);
            var stick = Box("Stick", handle.position + handle.up * 0.4f, new Vector3(0.08f, 0.8f, 0.08f), "DarkSteel", handle, false);
            stick.transform.localPosition = new Vector3(0, 0.4f, 0);
            stick.transform.localRotation = Quaternion.identity;
            var knob = Box("Knob", handle.position, new Vector3(0.22f, 0.22f, 0.22f), "RedGlow", handle, false);
            knob.transform.localPosition = new Vector3(0, 0.85f, 0);
            knob.transform.localRotation = Quaternion.identity;
            PointLight("LeverGlow", floorPos + Vector3.up * 2f, new Color(1f, 0.3f, 0.15f), 4f, 1.4f, root);
            return root;
        }

        // =====================================================================
        // 챕터 6 · 기록 보관소 (관리동). z = 370
        // 서쪽 검문소 로비 (작업대, 경비 부스 = 기록 #6) | 검문소 스캔 게이트 | 동쪽 2층 기록 보관소 (중앙 금고, 상층 캣워크)
        // 금고를 열면 경보 → 상층 동쪽 비상구가 열림 → 바깥 비상계단 → 출구
        // =====================================================================

        static readonly Vector3 Ch6 = new Vector3(0f, 0f, 370f);
        static Vector3 C6(float x, float y, float z) => Ch6 + new Vector3(x, y, z);
        static Transform s_C6PushBackInside;
        static Transform s_C6GateZone, s_C6PushBack, s_C6VaultPanel, s_C6VaultDoor;
        static Collider s_C6VaultBlocker;
        static Light s_C6GateLight;
        static readonly List<Light> s_C6AlarmLights = new List<Light>();

        // =====================================================================
        // 챕터 7 · 오르도의 기억 (관리동 2층 복도 → 봉인된 연구실). z = 450
        // 복도 끝 봉인 문 (음성 원본 릴로 인증) → 연구실 (케이블 3개 → 모니터 → 반전) → U-01 정비 승강기
        // =====================================================================

        static readonly Vector3 Ch7 = new Vector3(0f, 0f, 450f);
        static Vector3 C7(float x, float y, float z) => Ch7 + new Vector3(x, y, z);
        static Transform s_C7Auth, s_C7Seal, s_C7Lift;
        static Collider s_C7SealBlocker, s_C7LiftBlocker;
        static Light s_C7SealLight;
        static Renderer s_C7Monitor;
        static readonly List<Transform> s_C7Sockets = new List<Transform>();
        static readonly List<Renderer> s_C7SocketLamps = new List<Renderer>();
        static readonly List<Light> s_C7Alarm = new List<Light>();

        // =====================================================================
        // 챕터 8 · 슈트 아래 (3막 시작). z = 530
        // 지하 1층 불량품 처리장(시작) → 지하 2층 중앙 서버실. 내려가는 길: 불량품 슈트 / U-01 정비 계단.
        // 서버 랙 냉각 주기 중에만 부품 3개를 꺼낸다 → 빨간 케이블 샤프트(방송탑 쪽)로 탈출.
        // =====================================================================

        static readonly Vector3 Ch8 = new Vector3(0f, 0f, 530f);
        static Vector3 C8(float x, float y, float z) => Ch8 + new Vector3(x, y, z);
        static readonly List<Light> s_C8RackLights = new List<Light>();
        static readonly List<Renderer> s_C8RackLeds = new List<Renderer>();
        static Vector3 s_C8HeatCenter, s_C8HeatSize;
        static Transform s_C8Core;
        static Light s_C8CoreLight;

        // =====================================================================
        // 챕터 9 · 방송탑 (지붕). z = 610
        // 서쪽 드론 격납고(시작) → 지붕 마당 (드론 순찰, 출격 40초) → 방송탑 1·2·3층 콘솔 → 화물 승강기 → 꼭대기 제어실 소켓.
        // =====================================================================

        static readonly Vector3 Ch9 = new Vector3(0f, 0f, 610f);
        static Vector3 C9(float x, float y, float z) => Ch9 + new Vector3(x, y, z);
        static readonly List<Transform> s_C9Consoles = new List<Transform>();
        static readonly List<Renderer> s_C9ConsoleLamps = new List<Renderer>();
        static Transform s_C9LiftZone, s_C9LiftTop, s_C9LiftDoor;
        static Collider s_C9LiftBlocker;

        /// <summary>구멍 하나가 뚫린 바닥판 (x0..x1, z0..z1 안에서 hx0..hx1, hz0..hz1을 비운다).</summary>
        static void SlabWithHole(string name, float y, float x0, float x1, float z0, float z1, float hx0, float hx1, float hz0, float hz1, System.Func<float, float, float, Vector3> at, Transform parent)
        {
            void B(string n, float a0, float a1, float b0, float b1)
            {
                if (a1 - a0 < 0.01f || b1 - b0 < 0.01f) return;
                Box(n, at((a0 + a1) / 2f, y - 0.1f, (b0 + b1) / 2f), new Vector3(a1 - a0, 0.2f, b1 - b0), "DarkSteel", parent);
            }
            B(name + "_W", x0, hx0, z0, z1);
            B(name + "_E", hx1, x1, z0, z1);
            B(name + "_S", hx0, hx1, z0, hz0);
            B(name + "_N", hx0, hx1, hz1, z1);
        }

        // =====================================================================
        // 챕터 10 · 열쇠 목소리 (엔딩). z = 690
        // 방송탑 꼭대기 제어실(깨움 장치 꽂힘) + 둘레 지붕 데크의 중계기 3개. 방송을 지켜 낸 뒤 U-01을 톡톡톡으로 깨운다.
        // =====================================================================

        static readonly Vector3 Ch10 = new Vector3(0f, 0f, 690f);
        static Vector3 C10(float x, float y, float z) => Ch10 + new Vector3(x, y, z);
        static Vector3 s_C10RoomCenter, s_C10RoomSize;
        static Light s_C10DeviceLight;
        static readonly List<Transform> s_C10Relays = new List<Transform>();
        static readonly List<Light> s_C10RelayLights = new List<Light>();
        static GameObject s_C10U01;

        /// <summary>기둥 위 탐조등. 아래쪽을 크게 훑는다.</summary>
        static void SearchLightPole(string name, Vector3 floorPos, float yaw, float phase, int chapter, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = floorPos;
            Box("Pole", floorPos + new Vector3(0, 4f, 0), new Vector3(0.25f, 8f, 0.25f), "DarkSteel", go.transform);
            var head = new GameObject("Head").transform;
            head.SetParent(go.transform, false);
            head.position = floorPos + new Vector3(0, 8.2f, 0);
            head.rotation = Quaternion.Euler(50f, yaw, 0f);
            var housing = Box("Housing", head.position, new Vector3(0.7f, 0.7f, 0.9f), "DarkSteel", head, false);
            housing.transform.localRotation = Quaternion.identity;
            var lens = Box("Lens", head.position, new Vector3(0.6f, 0.6f, 0.05f), "LampPanel", head, false);
            lens.transform.localPosition = new Vector3(0, 0, 0.46f);
            lens.transform.localRotation = Quaternion.identity;
            var lightGo = new GameObject("Spot");
            lightGo.transform.SetParent(head, false);
            var spot = lightGo.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.range = 22f;
            spot.spotAngle = 30f;
            spot.intensity = 9f;
            spot.shadows = LightShadows.Hard;
            var sl = go.AddComponent<SearchLight>();
            sl.chapter = chapter;
            sl.head = head;
            sl.spot = spot;
            sl.pitch = 50f;
            sl.fieldOfView = 26f;
            sl.range = 20f;
            sl.sweepAngle = 55f;
            sl.sweepPeriod = 9f;
            sl.phaseOffset = phase;
            sl.suspicionMultiplier = 1.3f;
        }

        /// <summary>창고 선반 (높이 4 m, 깊이 1.2 m, 위를 걸을 수 있다). 상자가 층마다 올려져 있다.</summary>
        static void TallShelf(Vector3 center, float length, Transform parent)
        {
            var sh = new GameObject("TallShelf").transform;
            sh.SetParent(parent, false);
            Box("Body", center + new Vector3(0, 2f, 0), new Vector3(length, 4f, 1.2f), "DarkSteel", sh);
            for (int lv = 0; lv < 3; lv++)
            {
                float y = 0.9f + lv * 1.2f;
                Box("Edge", center + new Vector3(0, y, 0.62f), new Vector3(length, 0.07f, 0.04f), "Mustard", sh, false);
                Box("Edge", center + new Vector3(0, y, -0.62f), new Vector3(length, 0.07f, 0.04f), "Mustard", sh, false);
                for (float x = -length / 2f + 0.8f; x < length / 2f - 0.5f; x += 1.7f)
                    Box("Box", center + new Vector3(x + (lv % 2) * 0.4f, y + 0.3f, 0), new Vector3(0.9f, 0.5f, 1.24f), lv % 2 == 0 ? "OffWhite" : "Mustard", sh, false);
            }
            Box("TopEdge", center + new Vector3(0, 4.02f, 0), new Vector3(length, 0.04f, 1.2f), "SafetyYellow", sh, false);
        }

        // =====================================================================
        // 2막 시험장 (에디터 전용, 챕터 번호 99): 드론, "이상 개체" 게이지, 재세뇌실을 시험한다
        // 챕터 1 공장 남쪽 멀리 (z = -60). 2막 색: 주황 나트륨 불빛
        // =====================================================================

        static readonly Vector3 TB = new Vector3(0f, 0f, -60f);
        static Vector3 T2(float x, float y, float z) => TB + new Vector3(x, y, z);

        static void BuildAct2TestBay()
        {
            const int ch = ChapterDirector.TestChapter;
            var L = new GameObject("Act2_TestBay").transform;
            L.SetParent(s_Level, false);
            const float hx = 14f, hz = 9f;

            Box("TB_Floor", T2(0, -0.1f, 0), new Vector3(hx * 2, 0.2f, hz * 2), "FloorDark", L);
            Box("TB_Wall_N", T2(0, WallH / 2, hz), new Vector3(hx * 2 + WallT, WallH, WallT), "OffWhite", L);
            Box("TB_Wall_S", T2(0, WallH / 2, -hz), new Vector3(hx * 2 + WallT, WallH, WallT), "OffWhite", L);
            Box("TB_Wall_W", T2(-hx, WallH / 2, 0), new Vector3(WallT, WallH, hz * 2), "OffWhite", L);
            Box("TB_Wall_E", T2(hx, WallH / 2, 0), new Vector3(WallT, WallH, hz * 2), "OffWhite", L);
            Box("TB_Ceiling", T2(0, WallH + 0.1f, 0), new Vector3(hx * 2, 0.2f, hz * 2), "DarkSteel", L, false);
            for (int i = 0; i < 3; i++)
                CeilingLamp($"TB_Lamp{i}", T2(-8 + i * 8, 4.1f, 0), new Color(1f, 0.62f, 0.3f), 13f, 1.7f, L);
            Sign("2막 시험장 · 드론 / 이상 개체 / 재세뇌실", T2(0, 3.4f, -8.8f), 0f, new Color(1f, 0.6f, 0.3f), L);

            // 작업대와 시작 위치
            float[] xs = { -9f, -5f, -1f, 3f };
            foreach (float x in xs) MakeWorkstation(T2(x, 0, -7.6f), 180f, L);
            for (int i = 0; i < 4; i++) Spawn(i, T2(xs[i], 0, -6.6f), 180f, ch);
            var tbReal = Npc("TB_NPC_1", T2(7, 0, -6.6f), 180f, NpcWorker.Job.Work);
            Habit(tbReal, NpcHabit.Kind.Hum); // 진짜 습관: 간격이 들쭉날쭉, K에 대답
            // 3막 미끼: 기계가 콧노래를 흉내 낸다. 박자가 매번 똑같고, K에 대답하지 않는다
            var bait = Npc("TB_NPC_Bait", T2(-11f, 0, -2f), 90f, NpcWorker.Job.Work);
            var baitHabit = bait.AddComponent<NpcHabit>();
            baitHabit.kind = NpcHabit.Kind.Hum;
            baitHabit.fake = true;
            Sign("미끼 로봇 (가짜 습관)", T2(-11f, 2.6f, -2f), 90f, new Color(1f, 0.35f, 0.3f), L);
            BuildDormTest(L, ch);

            // 드론 2대
            Drone("TB_Drone_A", ch, new[] { T2(-11, 0, -3), T2(11, 0, -3), T2(11, 0, 5), T2(-11, 0, 5) }, 0f);
            Drone("TB_Drone_B", ch, new[] { T2(0, 0, 6), T2(0, 0, -4) }, 7f);

            // 재세뇌실: 케이지 모양을 다시 쓰고, 옆에 재세뇌 장치와 컨베이어를 둔다
            BuildCage(L, new Vector3(T2(-11.2f, 0, 5.5f).x + 12.5f, 0f, T2(0, 0, 5.5f).z - 8.2f), ch);
            foreach (var cell in L.GetComponentsInChildren<HoldingCell>())
                if (cell.chapter == ch) cell.reformatSeconds = 120f;
            Conveyor(T2(-6.5f, 0, 7.8f), 7f, L);
            Box("TB_Reformatter", T2(-1.8f, 1.4f, 7.8f), new Vector3(2.2f, 2.8f, 2f), "DarkSteel", L);
            Box("TB_ReformatterMouth", T2(-2.95f, 1.2f, 7.8f), new Vector3(0.1f, 1.2f, 1.4f), "RedGlow", L, false);
            PointLight("TB_ReformatGlow", T2(-3.5f, 1.6f, 7.8f), new Color(1f, 0.2f, 0.1f), 6f, 2.2f, L);
            Sign("재세뇌실", T2(-1.8f, 3.2f, 6.75f), 180f, new Color(1f, 0.35f, 0.3f), L);

            // 부품 1개 + 출구
            MakePart("TB_Part_Coil", "시험용 코일", false, T2(10f, 0, 6.5f), PartShape.Coil, ch);
            var exitGo = new GameObject("TB_ExitZone");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = T2(11.5f, 0, -6.5f);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = ch;
            exit.size = new Vector3(3.5f, 3f, 3.5f);
            Box("TB_ExitPlate", T2(11.5f, 0.01f, -6.5f), new Vector3(3.5f, 0.02f, 3.5f), "GreenGlow", exitGo.transform, false);

            // 경비 로봇 (재세뇌실에 보내는 역할)
            Vector3[] pts = { T2(-10, 0, 1), T2(10, 0, 1), T2(10, 0, -4), T2(-10, 0, -4) };
            BuildGuard("GuardRobot_TestBay", ch, T2(12, 0, 1), -90f, pts, T2(0, 1f, 0), new Vector3(32f, 8f, 22f));
        }

        static void Drone(string name, int chapter, Vector3[] waypoints, float phase)
        {
            var go = new GameObject(name);
            go.transform.position = waypoints[0] + Vector3.up * 3.4f;
            Box("Body", go.transform.position, new Vector3(0.7f, 0.22f, 0.7f), "DarkSteel", go.transform, false);
            Box("Stripe", go.transform.position + Vector3.up * 0.12f, new Vector3(0.5f, 0.04f, 0.5f), "Mustard", go.transform, false);
            var rotors = new List<Transform>();
            for (int i = 0; i < 4; i++)
            {
                float ax = (i % 2 == 0 ? 1 : -1) * 0.48f, az = (i < 2 ? 1 : -1) * 0.48f;
                Box("Arm" + i, go.transform.position + new Vector3(ax * 0.5f, 0, az * 0.5f), new Vector3(0.08f, 0.05f, 0.08f) + new Vector3(Mathf.Abs(ax), 0, Mathf.Abs(az)) * 0.0f, "DarkSteel", go.transform, false);
                var rotor = Box("Rotor" + i, go.transform.position + new Vector3(ax, 0.1f, az), new Vector3(0.5f, 0.02f, 0.06f), "BlackRubber", go.transform, false);
                rotors.Add(rotor.transform);
            }
            var eye = new GameObject("Eye").transform;
            eye.SetParent(go.transform, false);
            eye.localPosition = new Vector3(0, -0.15f, 0.3f);
            eye.localRotation = Quaternion.Euler(55f, 0, 0); // 앞쪽 아래를 비스듬히 본다
            var lens = Box("Lens", eye.position, new Vector3(0.14f, 0.1f, 0.06f), "RedGlow", eye, false);
            lens.transform.localPosition = Vector3.zero;
            var lightGo = new GameObject("Spot");
            lightGo.transform.SetParent(eye, false);
            var spot = lightGo.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.range = 9f;
            spot.spotAngle = 60f;
            spot.intensity = 5f;
            spot.shadows = LightShadows.None;

            var d = go.AddComponent<SecurityDrone>();
            d.waypoints = waypoints;
            d.chapter = chapter;
            d.phaseOffset = phase;
            d.eye = eye;
            d.rotors = rotors.ToArray();
            d.spot = spot;
            d.fieldOfView = 60f;
            d.range = 8f;
            d.suspicionMultiplier = 1.2f;
        }

        // ---------------- 숨은 기지 (로비): 방을 만들면 여기서 모인다 ----------------
        // 공장 홀에서 멀리 떨어진 곳(x -60~-44)에 있다. 안개 때문에 공장에서는 안 보인다.

        // 홀 북쪽 벽의 오르도의 빨간 눈 (타이틀 배경에서도 보인다)
        static void BuildOrdoEye(Transform L)
        {
            var root = new GameObject("OrdoEye").transform;
            root.SetParent(L, false);
            root.position = new Vector3(2f, 3.7f, 9.55f);
            root.rotation = Quaternion.Euler(0, 180f, 0);
            Box("Mount", root.position + new Vector3(0, 0, 0.15f), new Vector3(0.5f, 0.5f, 0.3f), "DarkSteel", root, false);
            var head = new GameObject("Head").transform;
            head.SetParent(root, false);
            head.localPosition = new Vector3(0, -0.1f, 0.2f);
            var housing = Box("Housing", Vector3.zero, new Vector3(0.6f, 0.45f, 0.7f), "OffWhite", head, false);
            housing.transform.localPosition = Vector3.zero;
            var lens = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            lens.name = "RedEye";
            Object.DestroyImmediate(lens.GetComponent<Collider>());
            lens.transform.SetParent(head, false);
            lens.transform.localPosition = new Vector3(0, 0, 0.36f);
            lens.transform.localScale = Vector3.one * 0.3f;
            lens.GetComponent<MeshRenderer>().sharedMaterial = Mat("RedGlow");
            var glow = PointLight("EyeGlow", Vector3.zero, new Color(1f, 0.15f, 0.1f), 4f, 1.6f, head);
            glow.transform.localPosition = new Vector3(0, 0, 0.6f);
            var eye = root.gameObject.AddComponent<OrdoEye>();
            eye.head = head;
            eye.glow = glow;
        }

        static ClueTrigger Clue(string id, string title, bool main, ClueTrigger.Mode mode, Vector3 pos, float radius)
        {
            var go = new GameObject("Clue_" + id);
            go.transform.position = pos;
            var c = go.AddComponent<ClueTrigger>();
            c.id = id;
            c.title = title;
            c.main = main;
            c.mode = mode;
            c.radius = radius;
            return c;
        }

        static void Recorder(Transform clue, Transform L)
        {
            Vector3 p = clue.position;
            Box("Recorder", p + new Vector3(0, 0.08f, 0), new Vector3(0.3f, 0.16f, 0.2f), "DarkSteel", clue, false);
            Box("RecorderLight", p + new Vector3(0.08f, 0.17f, 0.05f), new Vector3(0.06f, 0.03f, 0.06f), "CyanGlow", clue, false);
            PointLight("RecorderGlow", p + Vector3.up * 0.4f, new Color(0.3f, 0.9f, 1f), 2.5f, 1.2f, clue);
        }

        static void MakeWorkstation(Vector3 benchPos, float yaw, Transform parent)
        {
            // 작업대는 컨베이어 쪽에 있고, 플레이어는 통로 쪽(가운데)에 서서 일한다
            var bench = KitProp("workbench", benchPos, yaw + 180f, new Vector3(1.8f, 1f, 0.8f), parent);
            var ws = bench.AddComponent<Workstation>();
            var stand = new GameObject("StandPoint").transform;
            stand.SetParent(bench.transform, true);
            stand.position = benchPos + new Vector3(0, 0, benchPos.z > 0 ? -1.0f : 1.0f);
            ws.standPoint = stand;
            ws.radius = 1.2f;
        }

        static void Spawn(int index, Vector3 pos, float yaw, int chapter = 1)
        {
            var go = new GameObject(chapter == 1 ? $"SpawnPoint_{index}" : $"SpawnPoint_Ch{chapter}_{index}");
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            var sp = go.AddComponent<SpawnPoint>();
            sp.index = index;
            sp.chapter = chapter;
        }

        static GameObject Npc(string name, Vector3 pos, float yaw, NpcWorker.Job job)
        {
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            var model = CreateRobotModel(go.transform, 1f);
            var visual = go.AddComponent<RobotVisual>();
            visual.model = model;
            var npc = go.AddComponent<NpcWorker>();
            npc.job = job;
            // 부딪히면 막힌다 (예전엔 운반 로봇은 그냥 통과됐다). 움직이는 로봇은 키네마틱 리지드바디로
            var col = go.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0, 0.9f, 0);
            col.height = 1.8f;
            col.radius = 0.3f;
            if (job == NpcWorker.Job.Carry)
            {
                var rb = go.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = false;
            }
            return go;
        }

        /// <summary>NPC에 사람 시절 습관을 붙인다. clueId를 주면 습관을 3초 지켜볼 때 열리는 단서도 만든다.</summary>
        static ClueTrigger Habit(GameObject npc, NpcHabit.Kind kind, string clueId = null, string title = null)
        {
            var h = npc.AddComponent<NpcHabit>();
            h.kind = kind;
            if (clueId == null) return null;
            var c = Clue(clueId, title, false, ClueTrigger.Mode.Look, npc.transform.position + Vector3.up * 1.5f, 1f);
            c.transform.SetParent(npc.transform, true);
            c.lookDistance = 5f;
            c.lookAngle = 14f;
            c.lookSeconds = 3f;
            return c;
        }

        /// <summary>구역 A 남쪽 벽: 허리 높이 벽 + 유리창 + 윗벽. 유리는 막혀 있다.</summary>
        static void BuildSouthWindow(Transform L)
        {
            const float z = -10f, low = 1.1f, top = 2.8f;
            Box("WindowS_Low", new Vector3(0, low / 2, z), new Vector3(28 + WallT, low, WallT), "OffWhite", L);
            Box("WindowS_Top", new Vector3(0, (top + WallH) / 2, z), new Vector3(28 + WallT, WallH - top, WallT), "OffWhite", L);
            Invisible("WindowS_GlassBlock", new Vector3(0, (low + top) / 2, z), new Vector3(28, top - low, WallT), L);
            var glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
            glass.name = "WindowS_Glass";
            Object.DestroyImmediate(glass.GetComponent<Collider>());
            glass.transform.SetParent(L, false);
            glass.transform.position = new Vector3(0, (low + top) / 2, z);
            glass.transform.localScale = new Vector3(28f, top - low, 1f);
            glass.GetComponent<MeshRenderer>().sharedMaterial = Mat("GlassPane");
            var back = Object.Instantiate(glass, L);
            back.name = "WindowS_GlassBack";
            back.transform.rotation = Quaternion.Euler(0, 180f, 0);
            for (float x = -14f; x <= 14.01f; x += 3.5f)
                Box("WindowS_Mullion", new Vector3(x, (low + top) / 2, z), new Vector3(0.12f, top - low, 0.36f), "Mustard", L, false);
            Box("WindowS_Sill", new Vector3(0, low + 0.03f, z + 0.25f), new Vector3(28f, 0.06f, 0.3f), "DarkSteel", L, false);
        }

        /// <summary>시험장: 충전 숙소 칸 4개 + 순찰 빛 (밤 숙소 탈출 미션 뼈대).</summary>
        static void BuildDormTest(Transform L, int ch)
        {
            var booths = new List<DormBooth>();
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = T2(2.5f + i * 1.6f, 0, 7.6f);
                var go = new GameObject($"TB_DormBooth_{i + 1}");
                go.transform.SetParent(L, false);
                go.transform.position = p;
                Box("Back", p + new Vector3(0, 1.15f, 0.6f), new Vector3(1.4f, 2.3f, 0.12f), "DarkSteel", go.transform);
                Box("SideL", p + new Vector3(-0.72f, 1.15f, 0.1f), new Vector3(0.08f, 2.3f, 1.1f), "OffWhite", go.transform);
                Box("Plug", p + new Vector3(0, 1.3f, 0.52f), new Vector3(0.2f, 0.2f, 0.06f), "CyanGlow", go.transform, false);
                Sign($"{i + 1}", p + new Vector3(0, 2.5f, 0.5f), 180f, new Color(0.3f, 0.95f, 1f), go.transform);
                var b = go.AddComponent<DormBooth>();
                b.chapter = ch;
                b.playerIndex = i;
                var cs = go.AddComponent<ChargingStation>();
                cs.radius = 0.9f;
                booths.Add(b);
            }
            Sign("충전 숙소 (순찰 시험)", T2(4.9f, 3.1f, 8.2f), 180f, new Color(0.3f, 0.95f, 1f), L);

            var lightRoot = new GameObject("TB_PatrolLight").transform;
            lightRoot.SetParent(L, false);
            lightRoot.position = T2(2.5f, 3.4f, 6.8f);
            Box("Lamp", lightRoot.position, new Vector3(0.4f, 0.15f, 0.4f), "RedGlow", lightRoot, false);
            var spotGo = new GameObject("Spot");
            spotGo.transform.SetParent(lightRoot, false);
            spotGo.transform.localRotation = Quaternion.Euler(90f, 0, 0);
            var spot = spotGo.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.range = 6f;
            spot.spotAngle = 50f;
            spot.intensity = 6f;
            spot.color = new Color(1f, 0.9f, 0.8f);

            var patrolGo = new GameObject("TB_DormPatrol");
            patrolGo.transform.SetParent(L, false);
            var patrol = patrolGo.AddComponent<DormPatrol>();
            patrol.chapter = ch;
            patrol.booths = booths.ToArray();
            patrol.lightRoot = lightRoot;
        }

        static void SetCarryPath(GameObject npcGo, Vector3 a, Vector3 b)
        {
            var npc = npcGo.GetComponent<NpcWorker>();
            var pa = new GameObject("PathA").transform; pa.position = a; pa.SetParent(s_Level, true);
            var pb = new GameObject("PathB").transform; pb.position = b; pb.SetParent(s_Level, true);
            npc.pointA = pa;
            npc.pointB = pb;
            // 상자를 들고 다닌다 (상자 옮기기 작업)
            var crate = Box("CarriedCrate", npcGo.transform.position + new Vector3(0, 1.0f, 0) + npcGo.transform.forward * 0.45f,
                new Vector3(0.5f, 0.4f, 0.4f), "Mustard", npcGo.transform, false);
            crate.transform.rotation = npcGo.transform.rotation;
        }

        static void ChargingStation(Vector3 pos, float yaw)
        {
            var go = KitProp("charging_station", pos, yaw, new Vector3(1f, 2f, 0.6f), s_Level);
            var cs = go.AddComponent<ChargingStation>();
            cs.radius = 1.7f;
            PointLight("ChargeGlow", pos + Vector3.up * 1.5f, new Color(0.3f, 0.95f, 1f), 4f, 1.4f, go.transform);
        }

        static SecurityCamera SecurityCam(string name, Vector3 pos, float yaw, float phase, bool sweeping = true, float multiplier = 1f, float sweep = 70f)
        {
            var go = new GameObject(name);
            go.transform.position = pos;
            Box("Mount", pos + new Vector3(0, 0.25f, 0), new Vector3(0.15f, 0.5f, 0.15f), "DarkSteel", go.transform, false);

            var head = new GameObject("Head").transform;
            head.SetParent(go.transform, false);
            head.position = pos;
            head.rotation = Quaternion.Euler(30f, yaw, 0f);
            var housing = Box("Housing", head.position, new Vector3(0.3f, 0.25f, 0.55f), "OffWhite", head, false);
            housing.transform.localPosition = new Vector3(0, 0, 0.1f);
            housing.transform.localRotation = Quaternion.identity;
            var lens = Box("Lens", head.position, new Vector3(0.16f, 0.12f, 0.04f), "RedGlow", head, false);
            lens.transform.localPosition = new Vector3(0, 0, 0.39f);
            lens.transform.localRotation = Quaternion.identity;

            var lightGo = new GameObject("SpotLight");
            lightGo.transform.SetParent(head, false);
            var spot = lightGo.AddComponent<Light>();
            spot.type = LightType.Spot;
            spot.range = 16f;
            spot.spotAngle = 55f;
            spot.intensity = 4f;
            spot.shadows = LightShadows.None;

            var cam = go.AddComponent<SecurityCamera>();
            cam.head = head;
            cam.pitch = 30f;
            cam.fieldOfView = 55f;
            cam.range = 13f;
            cam.sweepAngle = sweep;
            cam.sweeping = sweeping;
            cam.suspicionMultiplier = multiplier;
            cam.sweepPeriod = 10f;
            cam.phaseOffset = phase;
            cam.spotLight = spot;
            cam.coneMaterialTemplate = Mat("ConeTransparent");
            return cam;
        }

        // ---------------- 네트워크 오브젝트 (씬 최상위에 둔다) ----------------

        static void BuildNetworkObjects()
        {
            // 챕터 진행 + 펌웨어 업데이트
            var director = new GameObject("ChapterDirector");
            director.AddComponent<NetworkObject>();
            director.AddComponent<ChapterDirector>().connectedChapters = ConnectedChapters;
            director.AddComponent<FirmwareUpdate>();
            director.AddComponent<ClueDirector>(); // 챕터 단서 (발견 판정, 자막, 능력/업그레이드)
            director.AddComponent<OrdoMimic>(); // 오르도의 목소리 흉내 (녹음 재생)
            director.AddComponent<RobotTalk>(); // 로봇 말투 시험 (NPC가 말을 건다)
            var c5 = director.AddComponent<Ch5Control>(); // 챕터 5: 납치, 스캔 게이트 암호, 레버, 관제 콘솔
            c5.keypad = s_C5Keypad;
            c5.console = s_C5Console;
            c5.leverA = s_C5LeverA;
            c5.leverB = s_C5LeverB;
            c5.leverHandleA = s_C5HandleA;
            c5.leverHandleB = s_C5HandleB;
            c5.gateDoor = s_C5GateDoor;
            c5.gateBlocker = s_C5GateBlocker;
            c5.gateLight = s_C5GateLight;
            var c6 = director.AddComponent<Ch6Control>(); // 챕터 6: 검문소 게이트, 중앙 금고, 경보
            c6.gateZone = s_C6GateZone;
            c6.pushBack = s_C6PushBack;
            c6.pushBackInside = s_C6PushBackInside;
            c6.gateLight = s_C6GateLight;
            c6.vaultPanel = s_C6VaultPanel;
            c6.vaultDoor = s_C6VaultDoor;
            c6.vaultBlocker = s_C6VaultBlocker;
            c6.alarmLights = s_C6AlarmLights.ToArray();
            var c7 = director.AddComponent<Ch7Control>(); // 챕터 7: 봉인 문, 케이블 3개, 반전
            c7.authZone = s_C7Auth;
            c7.sealDoor = s_C7Seal;
            c7.sealBlocker = s_C7SealBlocker;
            c7.sealLight = s_C7SealLight;
            c7.sockets = s_C7Sockets.ToArray();
            c7.socketLamps = s_C7SocketLamps.ToArray();
            c7.monitor = s_C7Monitor;
            c7.liftDoor = s_C7Lift;
            c7.liftBlocker = s_C7LiftBlocker;
            c7.alarmLights = s_C7Alarm.ToArray();
            var c8 = director.AddComponent<Ch8Control>(); // 챕터 8: 랙 냉각 주기, 주조실 열기, 오르도 코어
            c8.rackLights = s_C8RackLights.ToArray();
            c8.rackLeds = s_C8RackLeds.ToArray();
            c8.heatCenter = s_C8HeatCenter;
            c8.heatSize = s_C8HeatSize;
            c8.core = s_C8Core;
            c8.coreLight = s_C8CoreLight;
            var c9 = director.AddComponent<Ch9Control>(); // 챕터 9: 드론 출격, 층별 콘솔, 화물 승강기
            c9.consoles = s_C9Consoles.ToArray();
            c9.consoleLamps = s_C9ConsoleLamps.ToArray();
            c9.liftZone = s_C9LiftZone;
            c9.liftTop = s_C9LiftTop;
            c9.liftDoor = s_C9LiftDoor;
            c9.liftBlocker = s_C9LiftBlocker;
            var c10 = director.AddComponent<Ch10Control>(); // 챕터 10: 방송, 중계기 3개, U-01 깨우기
            c10.roomCenter = s_C10RoomCenter;
            c10.roomSize = s_C10RoomSize;
            c10.deviceLight = s_C10DeviceLight;
            c10.relays = s_C10Relays.ToArray();
            c10.relayLights = s_C10RelayLights.ToArray();
            c10.u01 = s_C10U01;

            // 챕터 1의 점호 줄, 스캔 빔, 부품, 경비 로봇은 이어진 공장 안에 있다 (BuildWorldCh1)
        }

        enum PartShape { Gear, Coil, Battery }

        static Part MakePart(string name, string display, bool heavy, Vector3 pos, PartShape shape, int chapter = 1)
        {
            var go = new GameObject(name);
            go.AddComponent<NetworkObject>();
            var nt = go.AddComponent<NetworkTransform>();
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            var part = go.AddComponent<Part>();
            part.displayName = display;
            part.heavy = heavy;
            part.chapter = chapter;

            Vector3 size;
            switch (shape)
            {
                case PartShape.Gear:
                {
                    size = new Vector3(0.6f, 0.3f, 0.6f);
                    Cylinder("Gear", Vector3.zero, new Vector3(0.6f, 0.08f, 0.6f), "Mustard", go.transform);
                    Cylinder("Gear2", new Vector3(0.15f, 0.16f, 0.1f), new Vector3(0.4f, 0.08f, 0.4f), "DarkSteel", go.transform);
                    Cylinder("Hub", new Vector3(0, 0.05f, 0), new Vector3(0.15f, 0.12f, 0.15f), "CyanGlow", go.transform);
                    break;
                }
                case PartShape.Coil:
                {
                    size = new Vector3(0.45f, 0.5f, 0.45f);
                    Cylinder("Coil", Vector3.zero, new Vector3(0.45f, 0.25f, 0.45f), "Copper", go.transform);
                    Cylinder("Cap", new Vector3(0, 0.26f, 0), new Vector3(0.5f, 0.02f, 0.5f), "DarkSteel", go.transform);
                    Cylinder("Cap2", new Vector3(0, -0.24f, 0), new Vector3(0.5f, 0.02f, 0.5f), "DarkSteel", go.transform);
                    break;
                }
                default:
                {
                    size = new Vector3(1.4f, 0.7f, 0.7f);
                    var body = Box("BatteryBody", Vector3.zero, size, "DarkSteel", go.transform, false);
                    body.transform.localPosition = Vector3.zero;
                    var strip = Box("GlowStrip", Vector3.zero, new Vector3(1.42f, 0.12f, 0.72f), "CyanGlow", go.transform, false);
                    strip.transform.localPosition = new Vector3(0, 0.12f, 0);
                    var h1 = Box("HandleL", Vector3.zero, new Vector3(0.1f, 0.1f, 0.4f), "Mustard", go.transform, false);
                    h1.transform.localPosition = new Vector3(-0.76f, 0.1f, 0);
                    var h2 = Box("HandleR", Vector3.zero, new Vector3(0.1f, 0.1f, 0.4f), "Mustard", go.transform, false);
                    h2.transform.localPosition = new Vector3(0.76f, 0.1f, 0);
                    break;
                }
            }

            var col = go.AddComponent<BoxCollider>();
            col.size = size;
            go.transform.position = pos + Vector3.up * (size.y * 0.5f);

            var glow = PointLight("PartGlow", go.transform.position + Vector3.up * 0.6f, new Color(0.3f, 0.95f, 1f), 3.5f, 1.6f, go.transform);
            glow.transform.localPosition = new Vector3(0, 0.6f, 0);
            return part;
        }

        static void BuildGuard(string name, int chapter, Vector3 homePos, float homeYaw, Vector3[] pts, Vector3 navCenter, Vector3 navSize)
        {
            var go = new GameObject(name);
            go.transform.SetPositionAndRotation(homePos, Quaternion.Euler(0, homeYaw, 0));

            go.AddComponent<NetworkObject>();
            var nt = go.AddComponent<NetworkTransform>();
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.SyncRotAngleX = nt.SyncRotAngleZ = false;

            var agent = go.AddComponent<NavMeshAgent>();
            agent.radius = 0.45f;
            agent.height = 2.1f;
            agent.speed = 2.4f;
            agent.angularSpeed = 360f;
            agent.acceleration = 14f;
            agent.stoppingDistance = 0.2f;
            agent.enabled = false; // 길 지도가 만들어진 뒤 호스트에서 켠다

            var capsule = go.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0, 1.05f, 0);
            capsule.height = 2.1f;
            capsule.radius = 0.4f;

            var model = CreateRobotModel(go.transform, 1.18f);
            var visual = go.AddComponent<RobotVisual>();
            visual.model = model;
            visual.applyTint = true;
            visual.tintBody = new Color(0.22f, 0.23f, 0.26f);
            visual.tintAccent = new Color(0.85f, 0.15f, 0.1f);

            var eyeGo = new GameObject("GuardEye");
            eyeGo.transform.SetParent(go.transform, false);
            eyeGo.transform.localPosition = new Vector3(0, 1.95f, 0.3f);
            eyeGo.transform.localRotation = Quaternion.Euler(12f, 0, 0);
            var eye = eyeGo.AddComponent<GuardEye>();
            eye.fieldOfView = 70f;
            eye.range = 10f;

            var alarmGo = new GameObject("AlarmLight");
            alarmGo.transform.SetParent(go.transform, false);
            alarmGo.transform.localPosition = new Vector3(0, 2.4f, 0);
            var alarm = alarmGo.AddComponent<Light>();
            alarm.type = LightType.Point;
            alarm.color = new Color(1f, 0.1f, 0.05f);
            alarm.range = 7f;
            alarm.intensity = 3f;
            alarm.enabled = false;

            var guard = go.AddComponent<GuardRobot>();
            guard.chapter = chapter;
            eye.guard = guard;
            guard.eye = eye;
            guard.alarmLight = alarm;

            var paths = new GameObject(name + "_Path").transform;
            paths.SetParent(s_Level, false);
            var home = new GameObject("GuardHome").transform;
            home.SetParent(paths, false);
            home.SetPositionAndRotation(homePos, Quaternion.Euler(0, homeYaw, 0));
            guard.home = home;

            var list = new List<Transform>();
            for (int i = 0; i < pts.Length; i++)
            {
                var t = new GameObject($"Patrol_{i}").transform;
                t.SetParent(paths, false);
                t.position = pts[i];
                list.Add(t);
            }
            guard.patrolPoints = list.ToArray();
            guard.navBoundsCenter = navCenter;
            guard.navBoundsSize = navSize;

            // 경비 초소 표시
            Box("GuardPost", homePos + new Vector3(0, 0.01f, 0), new Vector3(1.6f, 0.02f, 1.6f), "SafetyYellow", s_Level, false);
        }

        // ---------------- NetworkManager, 카메라, UI ----------------

        static void BuildNetworkAndUi(GameObject playerPrefab)
        {
            BuildNetworkObjects();

            var nmGo = new GameObject("NetworkManager");
            var nm = nmGo.AddComponent<NetworkManager>();
            var utp = nmGo.AddComponent<UnityTransport>();
            if (nm.NetworkConfig == null) nm.NetworkConfig = new NetworkConfig();
            nm.NetworkConfig.NetworkTransport = utp;
            nm.NetworkConfig.PlayerPrefab = playerPrefab;
            nm.NetworkConfig.EnableSceneManagement = true;
            utp.SetConnectionData("127.0.0.1", 7777);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = FogColor;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 120f; // 안개가 90 m에서 끝나서 그 너머는 안 그린다
            cam.fieldOfView = 65f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<PlayerCamera>();
            // 접속 전에 보이는 전경
            camGo.transform.SetPositionAndRotation(new Vector3(-12f, 11f, -16f), Quaternion.Euler(35f, 35f, 0f));

            var ui = new GameObject("UI");
            ui.AddComponent<ConnectionMenu>();
            ui.AddComponent<GameHud>();
            ui.AddComponent<TutorialDirector>();
            ui.AddComponent<ClueJournal>(); // J: 단서 수첩
            ui.AddComponent<VisionMemo>();  // T: 시야 메모 (나만 보임)
            ui.AddComponent<TitleScreen>(); // 접속 전: 1인칭으로 조립 라인을 둘러보는 타이틀 배경
            ui.AddComponent<CutscenePlayer>(); // 스토리 컷신 (무대는 x=300 쪽)
        }

        // =====================================================================
        // 스토리 컷신 무대 4개 (art/story-cuts 그림과 같은 구도). 게임 맵에서 멀리 떨어진 x=300에 둔다.
        // 카메라 샷과 자막은 CutscenePlayer.Cuts에 있다. 여기 좌표는 그 샷과 맞춰져 있다.
        // =====================================================================

        static readonly Vector3[] CutStage =
        {
            new Vector3(300f, 0f, 0f),   // 0 오프닝
            new Vector3(300f, 0f, 70f),  // 1 숨은 기지
            new Vector3(300f, 0f, 140f), // 2 오르도 코어
            new Vector3(300f, 0f, 220f), // 3 방송탑 (먼 도시가 +z로 120 m 넘게 펼쳐진다)
        };

        static Transform s_Stage;
        static Vector3 s_StageOrigin;
        static Vector3 S(float x, float y, float z) => s_StageOrigin + new Vector3(x, y, z);

        static void BuildCutsceneStages()
        {
            var all = new GameObject("CutsceneStages").transform;
            BuildCut0Opening(BeginStage(0, all));
            BuildCut1Hideout(BeginStage(1, all));
            BuildCut2Core(BeginStage(2, all));
            BuildCut3Tower(BeginStage(3, all));
        }

        static Transform BeginStage(int id, Transform all)
        {
            var root = new GameObject("Cutscene_" + id).transform;
            root.SetParent(all, false);
            root.position = CutStage[id];
            s_Stage = root;
            s_StageOrigin = CutStage[id];
            return root;
        }

        // ---- 도우미 ----

        static GameObject CsBox(string name, Vector3 local, Vector3 size, string mat, Transform parent = null, float yaw = 0f)
        {
            var go = Box(name, S(local.x, local.y, local.z), size, mat, parent ?? s_Stage, false);
            if (yaw != 0f) go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            return go;
        }

        /// <summary>원판 (원기둥을 납작하게). normal 방향을 바라본다.</summary>
        static GameObject CsDisc(string name, Vector3 local, float diameter, float thickness, Vector3 normal, string mat, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent ?? s_Stage, false);
            go.transform.position = S(local.x, local.y, local.z);
            go.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal.normalized);
            go.transform.localScale = new Vector3(diameter, thickness * 0.5f, diameter);
            var m = Mat(mat);
            if (m != null) go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        static GameObject CsActor(string name, Vector3 local, float yaw, bool u01 = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(s_Stage, false);
            go.transform.SetPositionAndRotation(S(local.x, local.y, local.z), Quaternion.Euler(0, yaw, 0));
            var model = CreateRobotModel(go.transform, 1f);
            var vis = go.AddComponent<RobotVisual>();
            vis.model = model;
            vis.idleLookAround = false;
            vis.footstepVolume = 0.12f;
            if (u01)
            {
                vis.applyTint = true; // U-01: 진회색 + 탄 주황
                vis.tintBody = new Color(0.25f, 0.25f, 0.28f);
                vis.tintAccent = new Color(0.8f, 0.35f, 0.1f);
            }
            return go;
        }

        /// <summary>회색 사람 실루엣 (오프닝에서 문으로 걸어 들어가는 사람들).</summary>
        static readonly string[] Cloth = { "ClothBlue", "ClothTan", "ClothGray", "ClothRed", "ClothGreen" };

        /// <summary>사람 (작업복 차림). 팔다리가 따로 움직이고 CutsceneHuman이 걷는 모양을 만든다.</summary>
        static GameObject CsHuman(string name, Vector3 local, float yaw, float height, int variant = 0)
        {
            var go = new GameObject(name);
            go.transform.SetParent(s_Stage, false);
            go.transform.SetPositionAndRotation(S(local.x, local.y, local.z), Quaternion.Euler(0, yaw, 0));
            float k = height / 1.75f;
            string cloth = Cloth[Mathf.Abs(variant) % Cloth.Length];
            Transform t = go.transform;

            GameObject Part(string n, Transform parent, PrimitiveType type, Vector3 lp, Vector3 ls, string mat)
            {
                var p = GameObject.CreatePrimitive(type);
                p.name = n;
                Object.DestroyImmediate(p.GetComponent<Collider>());
                p.transform.SetParent(parent, false);
                p.transform.localPosition = lp * k;
                p.transform.localScale = ls * k;
                p.GetComponent<MeshRenderer>().sharedMaterial = Mat(mat);
                return p;
            }
            Transform Pivot(string n, Vector3 lp)
            {
                var p = new GameObject(n).transform;
                p.SetParent(t, false);
                p.localPosition = lp * k;
                return p;
            }

            Part("Torso", t, PrimitiveType.Cube, new Vector3(0, 1.2f, 0), new Vector3(0.44f, 0.56f, 0.25f), cloth);
            Part("Collar", t, PrimitiveType.Cube, new Vector3(0, 1.47f, 0.02f), new Vector3(0.26f, 0.05f, 0.2f), cloth);
            Part("Belt", t, PrimitiveType.Cube, new Vector3(0, 0.93f, 0), new Vector3(0.42f, 0.07f, 0.24f), "BlackRubber");
            Part("Hips", t, PrimitiveType.Cube, new Vector3(0, 0.84f, 0), new Vector3(0.4f, 0.14f, 0.23f), "Pants");
            Part("Badge", t, PrimitiveType.Cube, new Vector3(0.11f, 1.33f, 0.13f), new Vector3(0.08f, 0.1f, 0.01f), "OffWhite");

            var legL = Pivot("LegL", new Vector3(-0.1f, 0.8f, 0));
            var legR = Pivot("LegR", new Vector3(0.1f, 0.8f, 0));
            foreach (var leg in new[] { legL, legR })
            {
                Part("Leg", leg, PrimitiveType.Cube, new Vector3(0, -0.38f, 0), new Vector3(0.16f, 0.76f, 0.18f), "Pants");
                Part("Shoe", leg, PrimitiveType.Cube, new Vector3(0, -0.77f, 0.04f), new Vector3(0.17f, 0.07f, 0.27f), "BlackRubber");
            }
            var armL = Pivot("ArmL", new Vector3(-0.28f, 1.44f, 0));
            var armR = Pivot("ArmR", new Vector3(0.28f, 1.44f, 0));
            foreach (var arm in new[] { armL, armR })
            {
                Part("Arm", arm, PrimitiveType.Cube, new Vector3(0, -0.29f, 0), new Vector3(0.12f, 0.58f, 0.14f), cloth);
                Part("Hand", arm, PrimitiveType.Cube, new Vector3(0, -0.63f, 0), new Vector3(0.09f, 0.11f, 0.1f), "Skin");
            }
            var head = Pivot("HeadPivot", new Vector3(0, 1.52f, 0));
            Part("Neck", head, PrimitiveType.Cube, new Vector3(0, 0.03f, 0), new Vector3(0.11f, 0.08f, 0.11f), "Skin");
            Part("Head", head, PrimitiveType.Sphere, new Vector3(0, 0.17f, 0.01f), new Vector3(0.21f, 0.25f, 0.23f), "Skin");
            Part("Hair", head, PrimitiveType.Sphere, new Vector3(0, 0.23f, -0.02f), new Vector3(0.23f, 0.18f, 0.25f), "Hair");

            var h = go.AddComponent<CutsceneHuman>();
            h.legL = legL; h.legR = legR; h.armL = armL; h.armR = armR; h.head = head;
            return go;
        }

        /// <summary>고리 (도넛). normal 방향을 바라본다. Unity 기본 도형에 없어서 직접 만든다.</summary>
        static GameObject CsRing(string name, Vector3 local, float radius, float tube, Vector3 normal, string mat, Transform parent = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent ?? s_Stage, false);
            go.transform.position = S(local.x, local.y, local.z);
            go.transform.rotation = Quaternion.FromToRotation(Vector3.forward, normal.normalized);
            go.AddComponent<MeshFilter>().sharedMesh = TorusMesh(radius, tube, 48, 12);
            go.AddComponent<MeshRenderer>().sharedMaterial = Mat(mat);
            return go;
        }

        static Mesh TorusMesh(float R, float r, int seg, int sides)
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var tri = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                var c = new Vector3(Mathf.Cos(a) * R, Mathf.Sin(a) * R, 0f);
                var dir = c.normalized;
                for (int j = 0; j <= sides; j++)
                {
                    float b = j * Mathf.PI * 2f / sides;
                    var nn = dir * Mathf.Cos(b) + Vector3.forward * Mathf.Sin(b);
                    v.Add(c + nn * r); n.Add(nn);
                }
            }
            for (int i = 0; i < seg; i++)
                for (int j = 0; j < sides; j++)
                {
                    int a0 = i * (sides + 1) + j, a1 = a0 + sides + 1;
                    tri.AddRange(new[] { a0, a1, a0 + 1, a1, a1 + 1, a0 + 1 });
                }
            var m = new Mesh { name = "Torus" };
            m.SetVertices(v); m.SetNormals(n); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }

        static CutsceneMover CsMove(GameObject go, int cut, float start, float speed, bool hideAtEnd, bool hiddenBefore, params Vector3[] localPath)
        {
            var m = go.AddComponent<CutsceneMover>();
            m.cut = cut;
            m.startTime = start;
            m.speed = speed;
            m.hideAtEnd = hideAtEnd;
            m.hiddenBeforeStart = hiddenBefore;
            m.path = new Vector3[localPath.Length];
            for (int i = 0; i < localPath.Length; i++) m.path[i] = s_StageOrigin + localPath[i];
            if (hiddenBefore) foreach (var r in go.GetComponentsInChildren<Renderer>()) r.enabled = false;
            return m;
        }

        static CutscenePose CsPose(GameObject go, int cut, CutscenePose.Pose pose, float reachAt = 0f, float turnAt = -1f, float turnDeg = 0f)
        {
            var p = go.AddComponent<CutscenePose>();
            p.cut = cut;
            p.pose = pose;
            p.reachAt = reachAt;
            p.turnHeadAt = turnAt;
            p.turnHeadDegrees = turnDeg;
            return p;
        }

        static CutsceneFx CsFx(GameObject go, int cut, CutsceneFx.Kind kind, float start = 0f, float duration = 2f, float speed = 1f, float amount = 1f, Light light = null)
        {
            var f = go.AddComponent<CutsceneFx>();
            f.cut = cut;
            f.kind = kind;
            f.start = start;
            f.duration = duration;
            f.speed = speed;
            f.amount = amount;
            f.targetLight = light;
            return f;
        }

        static Light CsLight(string name, Vector3 local, Color color, float range, float intensity, Transform parent = null)
            => PointLight(name, S(local.x, local.y, local.z), color, range, intensity, parent ?? s_Stage);

        static GameObject CsKit(string kit, Vector3 local, float yaw, Vector3 fallback)
        {
            var go = KitProp(kit, S(local.x, local.y, local.z), yaw, fallback, s_Stage);
            foreach (var c in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            return go;
        }

        // ---- 0 · 오프닝: 왼쪽 빛나는 문으로 사람들이 줄지어 들어가고, 오른쪽 개조 포드에서 U-07들이 줄 맞춰 나온다 ----

        static void BuildCut0Opening(Transform st)
        {
            const int cut = CutscenePlayer.Opening;
            CsBox("Floor", new Vector3(0, -0.1f, 3f), new Vector3(46f, 0.2f, 36f), "FloorDark");
            CsBox("BackWall", new Vector3(0, 6f, 18.2f), new Vector3(46f, 12f, 0.4f), "Concrete");
            CsBox("LeftWall", new Vector3(-23f, 6f, 3f), new Vector3(0.4f, 12f, 36f), "Concrete");
            CsBox("RightWall", new Vector3(23f, 6f, 3f), new Vector3(0.4f, 12f, 36f), "Concrete");
            CsBox("Ceiling", new Vector3(0, 12.1f, 3f), new Vector3(46f, 0.2f, 36f), "DarkSteel");
            // 노란 안전선: 사람 줄과 로봇 줄
            CsBox("LineHuman", new Vector3(-13f, 0.01f, 0f), new Vector3(0.12f, 0.02f, 20f), "SafetyYellow");
            CsBox("LineRobotL", new Vector3(4.6f, 0.01f, 2f), new Vector3(0.12f, 0.02f, 14f), "SafetyYellow");
            CsBox("LineRobotR", new Vector3(13.4f, 0.01f, 2f), new Vector3(0.12f, 0.02f, 14f), "SafetyYellow");

            // 뒷벽 캣워크
            CsBox("Catwalk", new Vector3(0, 5f, 16.6f), new Vector3(44f, 0.15f, 2.6f), "DarkSteel");
            CsBox("CatwalkRail", new Vector3(0, 6f, 15.35f), new Vector3(44f, 0.06f, 0.06f), "SafetyYellow");
            for (float x = -20f; x <= 20f; x += 5f)
                CsBox("CatwalkPost", new Vector3(x, 5.5f, 15.35f), new Vector3(0.06f, 1f, 0.06f), "SafetyYellow");

            // 변환의 문 (왼쪽): 두꺼운 문틀 + 안쪽이 하얗게 빛난다
            CsBox("GatePillarL", new Vector3(-16f, 3.2f, 9.6f), new Vector3(1.2f, 6.4f, 1.6f), "OffWhite");
            CsBox("GatePillarR", new Vector3(-10f, 3.2f, 9.6f), new Vector3(1.2f, 6.4f, 1.6f), "OffWhite");
            CsBox("GateTop", new Vector3(-13f, 7f, 9.6f), new Vector3(7.2f, 1.4f, 1.6f), "OffWhite");
            CsBox("GateStripe", new Vector3(-13f, 7f, 8.78f), new Vector3(7.2f, 0.3f, 0.05f), "Mustard");
            CsBox("GateLight", new Vector3(-13f, 3.2f, 10f), new Vector3(4.8f, 6.4f, 0.1f), "LampPanel");
            CsLight("GateGlow", new Vector3(-13f, 3f, 7.5f), new Color(1f, 0.97f, 0.9f), 14f, 3.2f);
            Sign("변환 게이트 · 1열 입장", S(-13f, 8.1f, 8.75f), 180f, new Color(0.15f, 0.15f, 0.15f), st);

            // 사람들: 줄 서서 문으로 걸어 들어가 사라진다
            for (int i = 0; i < 14; i++)
            {
                var start = new Vector3(-13f + ((i * 7) % 3 - 1) * 0.12f, 0f, -12f + i * 1.35f);
                var h = CsHuman("Human_" + i, start, 0f, 1.6f + (i * 37 % 5) * 0.05f, i);
                CsMove(h.gameObject, cut, 0f, 1.05f, true, false, start, new Vector3(-13f, 0f, 9.8f));
            }

            // 개조 포드 3개 (오른쪽)
            float[] podX = { 6f, 9f, 12f };
            foreach (float x in podX)
            {
                CsBox("PodBase", new Vector3(x, 0.15f, 10f), new Vector3(2.2f, 0.3f, 2.2f), "DarkSteel");
                CsBox("PodBack", new Vector3(x, 1.8f, 11f), new Vector3(2.2f, 3.6f, 0.3f), "OffWhite");
                CsBox("PodSideL", new Vector3(x - 1f, 1.8f, 10f), new Vector3(0.2f, 3.6f, 2.2f), "OffWhite");
                CsBox("PodSideR", new Vector3(x + 1f, 1.8f, 10f), new Vector3(0.2f, 3.6f, 2.2f), "OffWhite");
                CsBox("PodTop", new Vector3(x, 3.7f, 10f), new Vector3(2.4f, 0.3f, 2.4f), "Mustard");
                CsBox("PodGlow", new Vector3(x, 3.5f, 8.85f), new Vector3(1.6f, 0.08f, 0.05f), "CyanGlow");
                CsLight("PodLight", new Vector3(x, 2.6f, 9.4f), new Color(0.5f, 0.95f, 1f), 5f, 1.2f);
            }

            // 로봇들: 포드에서 한 줄씩 나와 앞으로 걸어와 선다 (먼저 나온 로봇이 더 앞에)
            for (int c = 0; c < 3; c++)
                for (int row = 0; row < 3; row++)
                {
                    float x = podX[c];
                    var robot = CsActor($"Robot_{c}_{row}", new Vector3(x, 0f, 10f), 180f);
                    float start = 4f + row * 3.2f + c * 0.35f;
                    CsMove(robot, cut, start, 1.1f, false, true, new Vector3(x, 0f, 10f), new Vector3(x, 0f, 1f + row * 2.2f));
                }

            // 주인공 U-07: 맨 앞에 서 있다가 마지막에 시야가 지직거린다
            var hero = CsActor("Hero_U07", new Vector3(7.8f, 0f, -1.5f), 180f);
            CsPose(hero, cut, CutscenePose.Pose.None, 0f, 24.2f, 18f);
            var flash = CsBox("HeroVisorFlash", new Vector3(7.8f, 1.5f, -1.73f), new Vector3(0.36f, 0.1f, 0.02f), "CyanGlow", hero.transform);
            CsFx(flash, cut, CutsceneFx.Kind.Blink, 22.6f, 1.6f, 7f);

            // 오르도의 빨간 눈 (뒷벽 오른쪽 위)
            CsBox("EyeMount", new Vector3(15f, 9f, 17.9f), new Vector3(1.6f, 1.6f, 0.4f), "DarkSteel");
            CsDisc("EyeRing", new Vector3(15f, 9f, 17.65f), 1.3f, 0.08f, Vector3.back, "RedGlow");
            var eyeLight = CsLight("EyeGlow", new Vector3(15f, 9f, 16.8f), new Color(1f, 0.15f, 0.1f), 9f, 2.2f);
            CsFx(eyeLight.gameObject, cut, CutsceneFx.Kind.Pulse, 0f, 0f, 0.4f, 0.35f, eyeLight);

            // 천장 조명 + 소품
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 3; j++)
                    CeilingLamp("CutLamp", S(-15f + i * 10f, 10.5f, -6f + j * 9f), new Color(0.95f, 0.97f, 1f), 16f, 1.3f, st);
            CsKit("pillar", new Vector3(-4f, 0f, 14f), 0f, new Vector3(0.8f, 12f, 0.8f));
            CsKit("pillar", new Vector3(18f, 0f, 14f), 0f, new Vector3(0.8f, 12f, 0.8f));
            CsKit("crate_stack", new Vector3(19f, 0f, 4f), 20f, new Vector3(1.6f, 1.6f, 1.6f));
            CsKit("crate_stack", new Vector3(-20f, 0f, 12f), -10f, new Vector3(1.6f, 1.6f, 1.6f));
            CsKit("conveyor_straight", new Vector3(-4f, 0f, 4f), 0f, new Vector3(1.2f, 0.9f, 4f));
            CsKit("conveyor_straight", new Vector3(-4f, 0f, 8f), 0f, new Vector3(1.2f, 0.9f, 4f));

            // 꾸밈: 벽 배관, 구호 현수막, 위험 줄무늬, 관제실, 천장 크레인, 문 옆 경비 로봇
            CsBox("PipeA", new Vector3(0, 8.2f, 17.8f), new Vector3(46f, 0.35f, 0.35f), "DarkSteel");
            CsBox("PipeB", new Vector3(0, 8.8f, 17.8f), new Vector3(46f, 0.22f, 0.22f), "Copper");
            for (int i = 0; i < 6; i++) CsBox("PipeDown", new Vector3(-21f, 4f, -8f + i * 5f), new Vector3(0.3f, 8f, 0.3f), "DarkSteel");
            foreach (float x in new[] { -13f, 9f })
            {
                CsBox("Banner", new Vector3(x, 10.2f, 17.95f), new Vector3(7f, 1.2f, 0.05f), "OffWhite");
                CsBox("BannerStripe", new Vector3(x, 9.55f, 17.93f), new Vector3(7f, 0.15f, 0.05f), "RedGlow");
                Sign(x < 0 ? "오르도께 감사를" : "효율 = 행복", S(x, 10.25f, 17.9f), 180f, new Color(0.15f, 0.15f, 0.15f), st);
            }
            for (int i = 0; i < 8; i++)
                CsBox("Hazard", new Vector3(-15.75f + i * 0.7f, 0.015f, 8.2f), new Vector3(0.35f, 0.02f, 0.9f), i % 2 == 0 ? "SafetyYellow" : "BlackRubber");
            CsBox("Booth", new Vector3(0, 6.6f, 16.8f), new Vector3(5f, 3f, 2.2f), "OffWhite");
            CsBox("BoothWindow", new Vector3(0, 6.9f, 15.68f), new Vector3(4.2f, 1.1f, 0.04f), "LampPanel");
            CsBox("CraneBeam", new Vector3(2f, 10.6f, 4f), new Vector3(0.6f, 0.5f, 34f), "Mustard");
            CsBox("CraneHook", new Vector3(2f, 9.3f, 6f), new Vector3(0.25f, 2.2f, 0.25f), "DarkSteel");
            CsBox("CraneLoad", new Vector3(2f, 7.9f, 6f), new Vector3(1.4f, 0.8f, 1.4f), "OffWhite");
            for (int i = 0; i < 5; i++)
                CsBox("BeltCrate", new Vector3(-4f, 1.1f, 2.6f + i * 1.6f), new Vector3(0.7f, 0.4f, 0.6f), i % 2 == 0 ? "Mustard" : "OffWhite");
            foreach (var (x, yaw) in new[] { (-17.2f, 90f), (-8.8f, -90f) })
            {
                var guard = CsActor("GateGuard", new Vector3(x, 0f, 7.2f), yaw);
                var gv = guard.GetComponent<RobotVisual>();
                gv.applyTint = true;
                gv.tintBody = new Color(0.3f, 0.31f, 0.34f);
                gv.tintAccent = new Color(0.75f, 0.12f, 0.1f);
            }
        }

        // ---- 1 · 숨은 기지: 골함석 오두막, 매달린 백열등 아래 네 로봇이 상자에 앉아 녹음기를 둘러싼다 ----

        static void BuildCut1Hideout(Transform st)
        {
            const int cut = CutscenePlayer.Midpoint;
            CsBox("Floor", new Vector3(0, -0.1f, 0f), new Vector3(30f, 0.2f, 30f), "FloorDark");
            // 오두막 (앞쪽이 열려 있다)
            CsBox("HutBack", new Vector3(0, 1.6f, 3.2f), new Vector3(7.4f, 3.2f, 0.12f), "Corrugated");
            CsBox("HutLeft", new Vector3(-3.6f, 1.6f, 0.6f), new Vector3(0.12f, 3.2f, 5.2f), "Corrugated");
            CsBox("HutRight", new Vector3(3.6f, 1.6f, 0.6f), new Vector3(0.12f, 3.2f, 5.2f), "Corrugated");
            var roof = CsBox("HutRoof", new Vector3(0, 3.35f, 0.6f), new Vector3(7.8f, 0.1f, 5.6f), "Corrugated");
            roof.transform.rotation = Quaternion.Euler(-6f, 0, 0);
            for (float x = -3.3f; x <= 3.4f; x += 0.55f)
                CsBox("Rib", new Vector3(x, 1.6f, 3.13f), new Vector3(0.06f, 3.2f, 0.04f), "DarkSteel");
            CsBox("Rug", new Vector3(0, 0.01f, 0.6f), new Vector3(4.2f, 0.02f, 3.2f), "PaintBurnt");
            CsBox("Shelf", new Vector3(-2.9f, 1.1f, 2.7f), new Vector3(1.1f, 0.06f, 0.5f), "DarkSteel");
            CsBox("ShelfJunk", new Vector3(-2.9f, 1.3f, 2.7f), new Vector3(0.6f, 0.35f, 0.4f), "Mustard");
            CsBox("Sign", new Vector3(2.6f, 2.2f, 3.12f), new Vector3(1.1f, 0.5f, 0.02f), "OffWhite");

            // 녹음기 수레 (가운데)
            CsBox("CartTop", new Vector3(0, 0.7f, 0.2f), new Vector3(1.1f, 0.06f, 0.7f), "DarkSteel");
            CsBox("CartLegs", new Vector3(0, 0.35f, 0.2f), new Vector3(0.9f, 0.7f, 0.5f), "BlackRubber");
            CsBox("Recorder", new Vector3(0, 0.84f, 0.2f), new Vector3(0.72f, 0.22f, 0.44f), "OffWhite");
            CsBox("RecorderFace", new Vector3(0, 0.84f, -0.03f), new Vector3(0.64f, 0.14f, 0.02f), "Mustard");
            foreach (float x in new[] { -0.18f, 0.18f })
            {
                var reel = CsDisc("Reel", new Vector3(x, 1.06f, 0.2f), 0.3f, 0.03f, Vector3.back, "BlackRubber");
                CsDisc("ReelHub", new Vector3(x, 1.06f, 0.18f), 0.08f, 0.04f, Vector3.back, "OffWhite", reel.transform);
                CsBox("ReelSpoke", new Vector3(x, 1.06f, 0.175f), new Vector3(0.26f, 0.025f, 0.01f), "OffWhite", reel.transform);
                CsFx(reel, cut, CutsceneFx.Kind.Spin, 0f, 0f, x < 0 ? 0.9f : 1.2f);
            }
            // 나팔 두 개
            foreach (float x in new[] { -0.45f, 0.45f })
            {
                var horn = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                horn.name = "Horn";
                Object.DestroyImmediate(horn.GetComponent<Collider>());
                horn.transform.SetParent(st, false);
                horn.transform.position = S(x, 1.12f, 0.35f);
                horn.transform.rotation = Quaternion.Euler(35f, x < 0 ? -30f : 30f, 0f);
                horn.transform.localScale = new Vector3(0.22f, 0.18f, 0.22f);
                horn.GetComponent<MeshRenderer>().sharedMaterial = Mat("Copper");
            }

            // 네 로봇이 상자에 앉아 있다
            var seats = new (Vector3 pos, float yaw)[]
            {
                (new Vector3(-1.35f, 0f, 0.0f), 80f),
                (new Vector3(1.35f, 0f, 0.0f), -80f),
                (new Vector3(-0.8f, 0f, 1.35f), 150f),
                (new Vector3(0.8f, 0f, 1.35f), 210f),
            };
            for (int i = 0; i < seats.Length; i++)
            {
                var (pos, yaw) = seats[i];
                Vector3 back = Quaternion.Euler(0, yaw, 0) * Vector3.back * 0.12f;
                CsBox("Crate", pos + back + new Vector3(0, 0.25f, 0), new Vector3(0.6f, 0.5f, 0.55f), "Mustard", null, yaw);
                var r = CsActor("Sitter_" + i, pos + new Vector3(0, -0.36f, 0), yaw);
                // 녹음기가 "톡톡톡" 할 때 둘이 고개를 돌린다
                CsPose(r, cut, CutscenePose.Pose.Sit, 0f, i < 2 ? 9.6f : -1f, i == 0 ? 12f : -12f);
            }

            // 매달린 백열등: 천천히 흔들리고 빛이 숨 쉬듯 바뀐다
            var lampPivot = new GameObject("LampPivot").transform;
            lampPivot.SetParent(st, false);
            lampPivot.position = S(0, 3.25f, 0.4f);
            CsBox("LampCable", new Vector3(0, 2.85f, 0.4f), new Vector3(0.02f, 0.8f, 0.02f), "BlackRubber", lampPivot);
            CsBox("LampShade", new Vector3(0, 2.42f, 0.4f), new Vector3(0.36f, 0.12f, 0.36f), "DarkSteel", lampPivot);
            var bulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bulb.name = "Bulb";
            Object.DestroyImmediate(bulb.GetComponent<Collider>());
            bulb.transform.SetParent(lampPivot, false);
            bulb.transform.position = S(0, 2.32f, 0.4f);
            bulb.transform.localScale = Vector3.one * 0.14f;
            bulb.GetComponent<MeshRenderer>().sharedMaterial = Mat("WarmGlow");
            var warm = CsLight("LampLight", new Vector3(0, 2.15f, 0.4f), new Color(1f, 0.72f, 0.4f), 7f, 2.4f, lampPivot);
            warm.shadows = LightShadows.Soft;
            CsFx(lampPivot.gameObject, cut, CutsceneFx.Kind.Swing, 0f, 0f, 0.9f, 4f);
            CsFx(warm.gameObject, cut, CutsceneFx.Kind.Pulse, 0f, 0f, 0.35f, 0.08f, warm);

            // 뒤쪽 어두운 창고 (오두막 옆으로 살짝 보인다)
            for (int i = 0; i < 5; i++)
            {
                CsKit("shelf_full", new Vector3(-9f + i * 4.5f, 0f, 9f), 0f, new Vector3(2.4f, 3f, 0.8f));
                CsKit("shelf_full", new Vector3(-9f + i * 4.5f, 0f, -9f), 180f, new Vector3(2.4f, 3f, 0.8f));
            }
            CsLight("FarCold", new Vector3(-7f, 5f, 6f), new Color(0.4f, 0.5f, 0.7f), 12f, 0.5f);

            // 꾸밈: 작업대와 공구, 늘어진 전선, 드럼통, 쌓인 상자, 작은 전구 줄, 벽에 붙인 사진과 메모
            CsBox("Bench", new Vector3(3.05f, 0.85f, 1.6f), new Vector3(0.8f, 0.06f, 1.8f), "DarkSteel");
            CsBox("BenchLegs", new Vector3(3.05f, 0.42f, 1.6f), new Vector3(0.7f, 0.84f, 1.6f), "BlackRubber");
            CsBox("Toolboard", new Vector3(3.5f, 1.8f, 1.6f), new Vector3(0.04f, 1f, 1.6f), "Corrugated");
            for (int i = 0; i < 5; i++)
                CsBox("Tool", new Vector3(3.46f, 1.55f + (i % 2) * 0.4f, 1.0f + i * 0.3f), new Vector3(0.03f, 0.3f, 0.06f), i % 2 == 0 ? "Copper" : "DarkSteel");
            CsBox("BenchPart", new Vector3(3.0f, 0.95f, 1.2f), new Vector3(0.3f, 0.15f, 0.25f), "Mustard");
            CsBox("BenchPart2", new Vector3(3.1f, 0.93f, 2.0f), new Vector3(0.2f, 0.1f, 0.2f), "Copper");
            foreach (var p in new[] { new Vector3(-2.9f, 0f, 1.7f), new Vector3(-2.5f, 0f, 2.4f) })
            {
                var drum = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                drum.name = "Drum";
                Object.DestroyImmediate(drum.GetComponent<Collider>());
                drum.transform.SetParent(st, false);
                drum.transform.position = S(p.x, 0.45f, p.z);
                drum.transform.localScale = new Vector3(0.55f, 0.45f, 0.55f);
                drum.GetComponent<MeshRenderer>().sharedMaterial = Mat("PaintBurnt");
            }
            CsBox("CrateStackA", new Vector3(4.6f, 0.4f, 0.2f), new Vector3(0.8f, 0.8f, 0.8f), "Mustard", null, 12f);
            CsBox("CrateStackB", new Vector3(4.7f, 1.15f, 0.3f), new Vector3(0.6f, 0.7f, 0.6f), "OffWhite", null, -8f);
            CsBox("CrateStackC", new Vector3(-4.6f, 0.35f, -0.4f), new Vector3(0.7f, 0.7f, 0.7f), "Mustard", null, -20f);
            for (int i = 0; i < 9; i++)
            {
                float x = -3.4f + i * 0.85f;
                CsBox("WireSag", new Vector3(x, 3.05f - Mathf.Sin(i * 0.9f) * 0.08f, -1.95f), new Vector3(0.85f, 0.015f, 0.015f), "BlackRubber");
                var b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                b.name = "TinyBulb";
                Object.DestroyImmediate(b.GetComponent<Collider>());
                b.transform.SetParent(st, false);
                b.transform.position = S(x, 2.98f, -1.95f);
                b.transform.localScale = Vector3.one * 0.06f;
                b.GetComponent<MeshRenderer>().sharedMaterial = Mat("WarmGlow");
            }
            foreach (var (x, y) in new[] { (-1.6f, 2.0f), (-1.1f, 2.15f), (-0.7f, 1.9f), (0.9f, 2.1f) })
                CsBox("Photo", new Vector3(x, y, 3.13f), new Vector3(0.28f, 0.2f, 0.01f), "OffWhite", null, 0f);
            CsBox("Map", new Vector3(1.5f, 1.8f, 3.13f), new Vector3(0.9f, 0.6f, 0.01f), "ClothTan");
            CsBox("MapPin", new Vector3(1.7f, 1.9f, 3.12f), new Vector3(0.04f, 0.04f, 0.01f), "RedGlow");
        }

        // ---- 2 · 반전: 어두운 서버실, 거대한 오르도 코어의 빨간 고리 눈 속에 사람 얼굴이 떠오른다 ----

        static void BuildCut2Core(Transform st)
        {
            const int cut = CutscenePlayer.Twist;
            CsBox("Floor", new Vector3(0, -0.1f, -4f), new Vector3(24f, 0.2f, 32f), "FloorDark");
            CsBox("Ceiling", new Vector3(0, 13f, -4f), new Vector3(24f, 0.2f, 32f), "DarkSteel");
            CsBox("BackWall", new Vector3(0, 6.5f, 6f), new Vector3(24f, 13f, 0.4f), "DarkSteel");
            CsBox("WallL", new Vector3(-12f, 6.5f, -4f), new Vector3(0.4f, 13f, 32f), "DarkSteel");
            CsBox("WallR", new Vector3(12f, 6.5f, -4f), new Vector3(0.4f, 13f, 32f), "DarkSteel");
            CsBox("FloorStripL", new Vector3(-1.6f, 0.01f, -9f), new Vector3(0.08f, 0.02f, 14f), "RedGlow");
            CsBox("FloorStripR", new Vector3(1.6f, 0.01f, -9f), new Vector3(0.08f, 0.02f, 14f), "RedGlow");

            // 오르도 코어: 검은 기계 탑. 모서리마다 빨간 빛줄기, 층마다 띠
            CsBox("CorePlinth", new Vector3(0, 0.4f, 0), new Vector3(6f, 0.8f, 6f), "DarkSteel");
            CsBox("CoreBody", new Vector3(0, 6.6f, 0), new Vector3(4f, 11.6f, 4f), "BlackRubber");
            foreach (var c in new[] { new Vector2(-2f, -2f), new Vector2(2f, -2f), new Vector2(-2f, 2f), new Vector2(2f, 2f) })
                CsBox("CoreSeam", new Vector3(c.x, 6.6f, c.y), new Vector3(0.12f, 11.6f, 0.12f), "RedGlow");
            for (int i = 0; i < 6; i++)
            {
                float y = 1.4f + i * 2f;
                if (Mathf.Abs(y - 6.2f) < 1.3f) continue; // 눈 자리는 비운다
                CsBox("CoreBand", new Vector3(0, y, 0), new Vector3(4.2f, 0.25f, 4.2f), "DarkSteel");
                for (int j = 0; j < 7; j++)
                    CsBox("CoreLed", new Vector3(-1.5f + j * 0.5f, y + 0.5f, -2.02f), new Vector3(0.18f, 0.05f, 0.02f), j % 3 == 0 ? "RedGlow" : "DarkSteel");
            }
            // 천장에서 내려오는 굵은 케이블
            for (int i = 0; i < 6; i++)
            {
                float a = i * 60f * Mathf.Deg2Rad;
                Vector3 top = new Vector3(Mathf.Cos(a) * 1.4f, 12.9f, Mathf.Sin(a) * 1.4f);
                CsBox("Cable", new Vector3(top.x * 1.6f, 12.6f, top.z * 1.6f), new Vector3(0.14f, 0.8f, 0.14f), "BlackRubber");
                var cab = CsBox("CableDrop", new Vector3(top.x * 1.3f, 12.2f, top.z * 1.3f), new Vector3(0.12f, 1.4f, 0.12f), "BlackRubber");
                cab.transform.rotation = Quaternion.Euler(Mathf.Sin(a) * 25f, 0, -Mathf.Cos(a) * 25f);
            }
            for (int i = 0; i < 5; i++)
                CsBox("FloorCable", new Vector3(-2.4f - i * 0.25f, 0.05f, -2f + i * 1.2f), new Vector3(5f, 0.1f, 0.12f), "BlackRubber", null, 20f + i * 8f);

            // 눈: 두꺼운 테 + 빨간 고리 + 검은 렌즈 + 동공 고리
            CsRing("EyeHousing", new Vector3(0, 6.2f, -2.05f), 1.45f, 0.24f, Vector3.back, "DarkSteel");
            CsRing("EyeRing", new Vector3(0, 6.2f, -2.15f), 1.15f, 0.07f, Vector3.back, "RedGlow");
            CsDisc("EyeLens", new Vector3(0, 6.2f, -2.06f), 2.3f, 0.06f, Vector3.back, "BlackRubber");
            var pupil = CsRing("EyePupil", new Vector3(0, 6.2f, -2.12f), 0.32f, 0.035f, Vector3.back, "RedGlow");
            CsFx(pupil, cut, CutsceneFx.Kind.Pulse, 0f, 0f, 0.6f, 0.4f);
            var eyeLight = CsLight("EyeLight", new Vector3(0, 6.2f, -4f), new Color(1f, 0.1f, 0.06f), 12f, 2.6f);
            CsFx(eyeLight.gameObject, cut, CutsceneFx.Kind.Pulse, 0f, 0f, 0.5f, 0.3f, eyeLight);
            var under = CsLight("UnderGlow", new Vector3(0, 0.5f, -3.5f), new Color(1f, 0.15f, 0.1f), 7f, 1.2f);

            // 렌즈 속에 떠오르는 사람 얼굴 (붉은 홀로그램, 지직거림)
            var face = new GameObject("Face").transform;
            face.SetParent(st, false);
            face.position = S(0, 6.2f, -2.2f);
            var head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.name = "FaceHead";
            Object.DestroyImmediate(head.GetComponent<Collider>());
            head.transform.SetParent(face, false);
            head.transform.position = S(0, 6.18f, -2.2f);
            head.transform.localScale = new Vector3(0.95f, 1.25f, 0.12f);
            head.GetComponent<MeshRenderer>().sharedMaterial = Mat("FaceHolo");
            // 눈구멍(어둡게) + 그 안의 작은 빨간 눈동자
            foreach (float x in new[] { -0.2f, 0.2f })
            {
                var socket = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                socket.name = "Socket";
                Object.DestroyImmediate(socket.GetComponent<Collider>());
                socket.transform.SetParent(face, false);
                socket.transform.position = S(x, 6.3f, -2.27f);
                socket.transform.localScale = new Vector3(0.3f, 0.19f, 0.03f);
                socket.GetComponent<MeshRenderer>().sharedMaterial = Mat("BlackRubber");
                CsBox("Iris", new Vector3(x, 6.29f, -2.29f), new Vector3(0.03f, 0.03f, 0.01f), "FaceGlow", face);
            }
            CsBox("NoseShadow", new Vector3(0, 6.08f, -2.27f), new Vector3(0.09f, 0.04f, 0.01f), "BlackRubber", face);
            var mouth = GameObject.CreatePrimitive(PrimitiveType.Sphere); // 살짝 벌어진 입
            mouth.name = "Mouth";
            Object.DestroyImmediate(mouth.GetComponent<Collider>());
            mouth.transform.SetParent(face, false);
            mouth.transform.position = S(0, 5.88f, -2.27f);
            mouth.transform.localScale = new Vector3(0.2f, 0.15f, 0.03f);
            mouth.GetComponent<MeshRenderer>().sharedMaterial = Mat("BlackRubber");
            for (int i = 0; i < 14; i++) // 희미한 주사선
                CsBox("ScanLine", new Vector3(0, 5.5f + i * 0.1f, -2.3f), new Vector3(0.9f, 0.008f, 0.005f), "FaceHolo", face);
            var faceLight = CsLight("FaceLight", new Vector3(0, 6.2f, -3f), new Color(1f, 0.4f, 0.35f), 5f, 1.4f, face);
            CsFx(face.gameObject, cut, CutsceneFx.Kind.GrowIn, 12.5f, 2.5f, 1f, 1f, faceLight);
            var glitch = new GameObject("FaceGlitch").transform; // 얼굴만 따로 흔들리게 한 겹 더
            glitch.SetParent(face, false);
            glitch.position = face.position;
            var kids = new List<Transform>();
            foreach (Transform c in face) kids.Add(c);
            foreach (var c in kids) if (c != glitch && c.GetComponent<Light>() == null) c.SetParent(glitch, true);
            CsFx(glitch.gameObject, cut, CutsceneFx.Kind.Glitch, 12.5f, 99f, 1f, 0.12f);

            // 양옆 서버 랙 (빨간 불)
            for (int i = 0; i < 7; i++)
            {
                float z = -16f + i * 2.4f;
                foreach (float x in new[] { -5f, -8f, 5f, 8f })
                    CsKit("server_rack_tall", new Vector3(x, 0f, z), x < 0 ? 90f : -90f, new Vector3(0.8f, 2.6f, 1.2f));
                CsLight("RackGlow", new Vector3(-6.5f, 1.2f, z), new Color(0.9f, 0.2f, 0.15f), 3f, 0.35f);
                CsLight("RackGlow", new Vector3(6.5f, 1.2f, z), new Color(0.9f, 0.2f, 0.15f), 3f, 0.35f);
            }

            // 세 로봇이 뒤돌아 서서 올려다본다. 가운데 로봇이 손을 뻗는다.
            var left = CsActor("Watcher_L", new Vector3(-1.2f, 0f, -5.2f), 8f);
            CsPose(left, cut, CutscenePose.Pose.LookUp);
            var mid = CsActor("Watcher_M", new Vector3(0f, 0f, -5f), 0f);
            CsPose(mid, cut, CutscenePose.Pose.Reach, 9.5f);
            var right = CsActor("Watcher_R", new Vector3(1.2f, 0f, -5.2f), -8f);
            CsPose(right, cut, CutscenePose.Pose.LookUp);
            CsMove(left, cut, 1f, 0.5f, false, false, new Vector3(-1.2f, 0f, -5.2f), new Vector3(-1.2f, 0f, -3.6f));
            CsMove(mid, cut, 0.6f, 0.5f, false, false, new Vector3(0f, 0f, -5f), new Vector3(0f, 0f, -3.4f));
            CsMove(right, cut, 1.3f, 0.5f, false, false, new Vector3(1.2f, 0f, -5.2f), new Vector3(1.2f, 0f, -3.6f));
        }

        // ---- 3 · 엔딩: 방송탑 꼭대기, 녹음기 나팔에서 청록 음파가 퍼지고 멀리 오르도 탑의 눈이 꺼진다 ----

        static void BuildCut3Tower(Transform st)
        {
            const int cut = CutscenePlayer.Ending;
            // 탑 꼭대기 발판 + 난간
            CsBox("Platform", new Vector3(0, -0.1f, 0.5f), new Vector3(7f, 0.2f, 6f), "DarkSteel");
            CsBox("Grating", new Vector3(0, 0.005f, 0.5f), new Vector3(6.6f, 0.01f, 5.6f), "Concrete");
            CsBox("RailN", new Vector3(0, 1.05f, 3.45f), new Vector3(7f, 0.06f, 0.06f), "SafetyYellow");
            CsBox("RailE", new Vector3(3.45f, 1.05f, 0.5f), new Vector3(0.06f, 0.06f, 6f), "SafetyYellow");
            CsBox("RailW", new Vector3(-3.45f, 1.05f, 0.5f), new Vector3(0.06f, 0.06f, 6f), "SafetyYellow");
            for (float x = -3.4f; x <= 3.5f; x += 1.15f) CsBox("Post", new Vector3(x, 0.52f, 3.45f), new Vector3(0.05f, 1.05f, 0.05f), "SafetyYellow");
            // 탑 몸통과 안테나
            CsBox("TowerBody", new Vector3(0, -16f, 0.5f), new Vector3(3f, 32f, 3f), "DarkSteel");
            CsBox("Antenna", new Vector3(2.8f, 3f, -1.8f), new Vector3(0.15f, 6f, 0.15f), "DarkSteel");
            var tip = CsBox("AntennaTip", new Vector3(2.8f, 6.1f, -1.8f), new Vector3(0.22f, 0.22f, 0.22f), "RedGlow");
            CsFx(tip, cut, CutsceneFx.Kind.Blink, 0f, 99f, 0.8f);
            CsKit("broadcast_console", new Vector3(-2.2f, 0f, -0.6f), 90f, new Vector3(1f, 1.2f, 0.6f));

            // 녹음기와 나팔 (도시 쪽을 본다)
            Vector3 recPos = new Vector3(1.8f, 0f, 1.4f);
            Vector3 toTower = (new Vector3(40f, 14f, 70f) - (recPos + Vector3.up)).normalized;
            float faceYaw = Mathf.Atan2(toTower.x, toTower.z) * Mathf.Rad2Deg;
            CsBox("RecStand", recPos + new Vector3(0, 0.4f, 0), new Vector3(0.6f, 0.8f, 0.5f), "DarkSteel", null, faceYaw);
            CsBox("Recorder", recPos + new Vector3(0, 0.92f, 0), new Vector3(0.7f, 0.24f, 0.44f), "OffWhite", null, faceYaw);
            var horn = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            horn.name = "Horn";
            Object.DestroyImmediate(horn.GetComponent<Collider>());
            horn.transform.SetParent(st, false);
            horn.transform.position = S(recPos.x, 1.35f, recPos.z) + toTower * 0.3f;
            horn.transform.rotation = Quaternion.FromToRotation(Vector3.up, toTower);
            horn.transform.localScale = new Vector3(0.5f, 0.3f, 0.5f);
            horn.GetComponent<MeshRenderer>().sharedMaterial = Mat("Copper");
            // 청록 음파 고리 (나팔에서 퍼져 나간다)
            for (int i = 0; i < 4; i++)
            {
                Vector3 p = recPos + new Vector3(0, 1.35f, 0) + toTower * (0.9f + i * 0.5f);
                var ring = CsDisc("SoundRing_" + i, p, 1.2f, 0.02f, toTower, "CyanRing");
                CsFx(ring, cut, CutsceneFx.Kind.Ripple, 10.3f + i * 0.35f, 0f, 0.7f, 3.5f);
            }
            var cyan = CsLight("RingLight", recPos + new Vector3(0, 1.6f, 0) + toTower, new Color(0.3f, 0.95f, 1f), 6f, 0f);
            CsFx(cyan.gameObject, cut, CutsceneFx.Kind.GrowIn, 10.3f, 2f, 1f, 1f, cyan);
            cyan.intensity = 1.6f; // GrowIn이 0에서 이 값까지 올린다

            // U-01: 리모컨을 들고 있다가 마지막에 고개를 든다
            var u01 = CsActor("U01", new Vector3(0.2f, 0f, 0.4f), 150f, true);
            CsPose(u01, cut, CutscenePose.Pose.Hold, 0f, 23.6f, -15f);
            CsBox("Remote", new Vector3(0.38f, 1.0f, 0.1f), new Vector3(0.12f, 0.05f, 0.2f), "BlackRubber", u01.transform, 150f);
            CsBox("RemoteLed", new Vector3(0.4f, 1.03f, 0.05f), new Vector3(0.03f, 0.02f, 0.03f), "GreenGlow", u01.transform);

            // 난간 앞 세 로봇 (도시를 바라본다)
            CsActor("Watcher_0", new Vector3(-2f, 0f, 2.7f), 25f);
            CsActor("Watcher_1", new Vector3(-0.8f, 0f, 2.85f), 30f);
            CsActor("Watcher_2", new Vector3(0.5f, 0f, 2.75f), 35f);

            // 해 질 녘 공장 도시 (발판보다 30 m 아래)
            var rnd = new System.Random(42);
            for (int i = 0; i < 70; i++)
            {
                float x = -60f + (float)rnd.NextDouble() * 150f;
                float z = 18f + (float)rnd.NextDouble() * 130f;
                if (Mathf.Abs(x - 40f) < 6f && Mathf.Abs(z - 70f) < 6f) continue;
                float h = 6f + (float)rnd.NextDouble() * 22f;
                float wdt = 4f + (float)rnd.NextDouble() * 8f;
                CsBox("Building", new Vector3(x, -30f + h * 0.5f, z), new Vector3(wdt, h, 4f + (float)rnd.NextDouble() * 8f), rnd.NextDouble() < 0.5 ? "DarkSteel" : "Concrete");
                if (rnd.NextDouble() < 0.35)
                    CsBox("Chimney", new Vector3(x, -30f + h + 3f, z), new Vector3(0.9f, 6f, 0.9f), "DarkSteel");
            }
            CsBox("Ground", new Vector3(15f, -30.1f, 80f), new Vector3(300f, 0.2f, 260f), "FloorDark");

            // 멀리 오르도 탑: 빨간 눈이 서서히 꺼진다
            CsBox("OrdoTower", new Vector3(40f, -7f, 70f), new Vector3(4f, 46f, 4f), "OffWhite");
            CsBox("OrdoTowerTop", new Vector3(40f, 16.6f, 70f), new Vector3(5f, 1.2f, 5f), "Mustard");
            var towerEye = CsDisc("OrdoTowerEye", new Vector3(40f, 14f, 67.9f), 2.2f, 0.1f, Vector3.back, "RedGlow");
            var towerLight = CsLight("OrdoTowerGlow", new Vector3(40f, 14f, 65.5f), new Color(1f, 0.12f, 0.08f), 18f, 3f, towerEye.transform);
            CsFx(towerEye, cut, CutsceneFx.Kind.FadeOut, 17.8f, 2.6f, 1f, 1f, towerLight);

            // 노을빛
            var sunset = new GameObject("SunsetLight").AddComponent<Light>();
            sunset.transform.SetParent(st, false);
            sunset.type = LightType.Spot;
            sunset.transform.position = S(-20f, 25f, -30f);
            sunset.transform.LookAt(S(0, 0, 0.5f));
            sunset.color = new Color(1f, 0.66f, 0.38f);
            sunset.spotAngle = 40f;
            sunset.range = 90f;
            sunset.intensity = 2.2f;
            sunset.shadows = LightShadows.Soft;
        }

        // =====================================================================
        // 도우미
        // =====================================================================

        static GameObject Box(string name, Vector3 center, Vector3 size, string mat, Transform parent, bool collider = true)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.localScale = size;
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            var m = Mat(mat);
            if (m != null) go.GetComponent<MeshRenderer>().sharedMaterial = m;
            go.isStatic = collider && parent == s_Level;
            return go;
        }

        static GameObject Cylinder(string name, Vector3 localPos, Vector3 size, string mat, Transform parent)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = new Vector3(size.x, size.y, size.z);
            var m = Mat(mat);
            if (m != null) go.GetComponent<MeshRenderer>().sharedMaterial = m;
            return go;
        }

        static Light PointLight(string name, Vector3 pos, Color color, float range, float intensity, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.range = range;
            l.intensity = intensity;
            l.shadows = LightShadows.None;
            return l;
        }

        /// <summary>매달린 등: 빛나는 패널 + 아래쪽 점광원. 반환값은 빛.</summary>
        static Light CeilingLamp(string name, Vector3 pos, Color color, float range, float intensity, Transform parent)
        {
            Box(name + "_Panel", pos, new Vector3(1.6f, 0.06f, 0.35f), "LampPanel", parent, false);
            Box(name + "_Housing", pos + Vector3.up * 0.06f, new Vector3(1.7f, 0.08f, 0.45f), "DarkSteel", parent, false);
            Box(name + "_Cable", pos + Vector3.up * 0.6f, new Vector3(0.03f, 1.1f, 0.03f), "DarkSteel", parent, false);
            // 깜빡임 스크립트(LightFlicker)는 같은 부모 아래의 "이름_Panel"을 찾아 같이 끈다
            return PointLight(name, pos + Vector3.down * 0.3f, color, range, intensity, parent);
        }

        /// <summary>
        /// 글자 판. TextMesh는 한쪽 면에서만 바르게 보이고 뒤에서 보면 거울처럼 뒤집힌다.
        /// 그래서 한 장만 두고, 카메라가 뒤에 있으면 SignFlip이 180도 뒤집어 어느 쪽에서 봐도 바르게 읽히게 한다.
        /// </summary>
        static void Sign(string text, Vector3 pos, float yaw, Color color, Transform parent)
        {
            var go = new GameObject("Sign_" + text);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            // 한 장만 둔다 (글자 재질이 뒷면도 그려서 두 장이면 겹쳐 보였다). 뒤에서 보면 SignFlip이 뒤집는다
            var face = SignFace(go.transform, "Face", 0f, text, color);
            face.AddComponent<SignFlip>();
        }

        static GameObject SignFace(Transform parent, string name, float yaw, string text, Color color)
        {
            var face = new GameObject(name);
            face.transform.SetParent(parent, false);
            face.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var tm = face.AddComponent<TextMesh>();
            tm.text = text;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.characterSize = 0.12f;
            tm.fontSize = 48;
            tm.color = color;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font != null)
            {
                tm.font = font;
                face.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }
            return face;
        }

        /// <summary>
        /// 공장 키트 FBX 조각을 놓는다. 바닥에 딱 붙이고 가운데를 맞춘다.
        /// FBX가 없거나 크기가 이상하면 같은 크기의 상자로 대신한다.
        /// </summary>
        static GameObject KitProp(string kitName, Vector3 floorPos, float yaw, Vector3 fallbackSize, Transform parent)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(KitDir + kitName + ".fbx");
            GameObject go = null;
            if (fbx != null)
            {
                go = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
                go.name = kitName;
                go.transform.SetParent(parent, false);
                go.transform.rotation = Quaternion.Euler(0, yaw, 0);
                go.transform.position = Vector3.zero;

                var rends = go.GetComponentsInChildren<Renderer>();
                if (rends.Length > 0)
                {
                    var b = rends[0].bounds;
                    foreach (var r in rends) b.Encapsulate(r.bounds);
                    float big = Mathf.Max(b.size.x, b.size.y, b.size.z);
                    if (big > 50f) go.transform.localScale *= 0.01f;       // cm 단위로 들어온 경우
                    else if (big < 0.05f) go.transform.localScale *= 100f;
                    b = rends[0].bounds;
                    foreach (var r in rends) b.Encapsulate(r.bounds);
                    go.transform.position = floorPos - new Vector3(b.center.x, b.min.y, b.center.z);

                    // 충돌체가 없으면 상자 충돌체를 붙인다
                    if (go.GetComponentInChildren<Collider>() == null)
                    {
                        b = rends[0].bounds;
                        foreach (var r in rends) b.Encapsulate(r.bounds);
                        var bc = go.AddComponent<BoxCollider>();
                        bc.center = go.transform.InverseTransformPoint(b.center);
                        Vector3 ls = go.transform.InverseTransformVector(b.size);
                        bc.size = new Vector3(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z));
                    }
                    SetStaticRecursive(go);
                    return go;
                }
                Object.DestroyImmediate(go);
            }

            go = Box(kitName + "_box", floorPos + Vector3.up * fallbackSize.y * 0.5f, fallbackSize, "DarkSteel", parent);
            go.transform.rotation = Quaternion.Euler(0, yaw, 0);
            return go;
        }

        const float DoorH = 2.8f;     // 키트 문 높이 (wall_doorway)
        const float KitPiece = 4f;    // 키트 벽 한 조각 길이

        /// <summary>
        /// from→to 직선을 키트 벽 조각(wall_straight)으로 채운다. 겉모습만 놓고 충돌은 상자 벽이 맡는다.
        /// inward: 방 안쪽 방향 (파이프와 배전함이 있는 앞면이 그쪽을 본다).
        /// </summary>
        static void KitWallRun(string name, Vector3 from, Vector3 to, Vector3 inward, Transform parent)
        {
            float len = Vector3.Distance(from, to);
            if (len < 0.5f) return;
            int n = Mathf.Max(1, Mathf.RoundToInt(len / KitPiece));
            Vector3 dir = (to - from) / len;
            float piece = len / n;
            for (int i = 0; i < n; i++)
            {
                Vector3 c = from + dir * (piece * (i + 0.5f));
                KitWallPiece(name + "_" + i, "wall_straight", c, dir, piece, inward, parent);
            }
        }

        /// <summary>가운데에 문(너비 약 2.8 m)이 있는 벽: 양옆은 일반 벽, 가운데는 wall_doorway.</summary>
        static void KitWallWithDoor(string name, Vector3 from, Vector3 to, Vector3 inward, Transform parent)
        {
            float len = Vector3.Distance(from, to);
            Vector3 dir = (to - from) / len;
            Vector3 mid = (from + to) * 0.5f;
            // 키트 문 구멍은 조각 길이 4 m 중 1.8 m. 구멍이 2.8 m가 되도록 문 조각을 늘린다.
            float doorPiece = KitPiece * 2.8f / 1.8f;
            Vector3 a = mid - dir * (doorPiece * 0.5f);
            Vector3 b = mid + dir * (doorPiece * 0.5f);
            KitWallRun(name + "_A", from, a, inward, parent);
            KitWallPiece(name + "_Door", "wall_doorway", mid, dir, doorPiece, inward, parent);
            KitWallRun(name + "_B", b, to, inward, parent);
        }

        /// <summary>
        /// 키트 벽 조각 하나를 center에 놓는다. FBX 축 방향이 어떻게 들어왔든
        /// 실제 모양(경계 상자)을 재서 길이 방향과 앞면 방향을 맞춘다.
        /// </summary>
        static GameObject KitWallPiece(string name, string kitName, Vector3 center, Vector3 dir, float length, Vector3 inward, Transform parent)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(KitDir + kitName + ".fbx");
            if (fbx == null) return null;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = Vector3.zero;

            // 키트 충돌체는 쓰지 않는다 (늘린 메시 충돌체에 걸리지 않게)
            foreach (var col in go.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(col);
            var rends = go.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) { Object.DestroyImmediate(go); return null; }
            float tall = Bounds(rends).size.y;
            if (tall > 50f) go.transform.localScale *= 0.01f;          // cm 단위로 들어온 경우
            else if (tall < 0.05f) go.transform.localScale *= 100f;

            Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;   // 벽 두께 방향
            Quaternion bestRot = Quaternion.identity;
            float bestScore = float.NegativeInfinity;
            for (int k = 0; k < 4; k++)
            {
                var rot = Quaternion.Euler(0, 90f * k, 0);
                go.transform.rotation = rot;
                var bb = Bounds(rends);
                float along = Mathf.Abs(Vector3.Dot(bb.size, Abs(dir)));
                float thick = Mathf.Abs(Vector3.Dot(bb.size, Abs(side)));
                if (along < thick) continue;   // 길이 방향이 맞지 않음
                // 앞면 쪽으로 파이프가 튀어나와 있어서, 경계 상자 가운데가 기준점보다 앞쪽에 있다
                float front = Vector3.Dot(bb.center - go.transform.position, inward);
                if (front > bestScore) { bestScore = front; bestRot = rot; }
            }
            go.transform.rotation = bestRot;

            // 길이를 맞춘다 (높이와 두께는 그대로)
            var b = Bounds(rends);
            float curLen = Mathf.Abs(Vector3.Dot(b.size, Abs(dir)));
            if (curLen > 0.01f)
            {
                Vector3 localAxis = go.transform.InverseTransformDirection(dir);
                Vector3 s = go.transform.localScale;
                float f = length / curLen;
                int ax = Mathf.Abs(localAxis.x) > Mathf.Abs(localAxis.y)
                    ? (Mathf.Abs(localAxis.x) > Mathf.Abs(localAxis.z) ? 0 : 2)
                    : (Mathf.Abs(localAxis.y) > Mathf.Abs(localAxis.z) ? 1 : 2);
                s[ax] *= f;
                go.transform.localScale = s;
            }

            // 길이 방향 가운데와 바닥을 맞추고, 두께 방향은 기준점(벽 판 가운데)을 벽 선에 둔다
            b = Bounds(rends);
            Vector3 pos = go.transform.position;
            float alongOff = Vector3.Dot(center - b.center, dir);
            float sideOff = Vector3.Dot(center - pos, side);
            pos += dir * alongOff + side * sideOff;
            pos.y += center.y - b.min.y;
            go.transform.position = pos;
            SetStaticRecursive(go);
            return go;
        }

        static Bounds Bounds(Renderer[] rends)
        {
            var b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);
            return b;
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        /// <summary>키트 벽을 놓은 뒤, 같은 자리의 상자 벽은 충돌만 남기고 안 보이게 한다.</summary>
        static void HideBoxWalls(Transform parent, string prefix)
        {
            foreach (Transform t in parent)
            {
                if (!t.name.StartsWith(prefix)) continue;
                var r = t.GetComponent<MeshRenderer>();
                if (r != null) r.enabled = false;
            }
        }

        static void SetStaticRecursive(GameObject go)
        {
            go.isStatic = true;
            foreach (Transform t in go.transform) SetStaticRecursive(t.gameObject);
        }

        static void EnsureFolder(string parent, string child)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + child)) AssetDatabase.CreateFolder(parent, child);
        }

        static void AddSceneToBuildSettings(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == path);
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
