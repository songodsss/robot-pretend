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
    public static class PrototypeSceneBuilder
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
            BuildLevel();
            BuildMainFloor();
            BuildGameplay();
            ArtPass.Apply("ch1_hall", s_Level, Mat); // 팩 모델 아트 패스 (Art/Packs가 있을 때만, 맵 스레드 담당)
            ArtPass.DressCh1Rest(s_Level, Mat);
            BuildHideout();
            BuildChapter2();
            BuildChapter3();
            BuildChapter4();
            BuildChapter5();
            BuildChapter6();
            BuildChapter7();
            BuildChapter8();
            BuildChapter9();
            BuildChapter10();
            ArtPass.AutoDressChapters(s_Level, Mat); // 챕터 2~10 상자 벽 · 바닥 · 천장에 팩 판 (맵 스레드 담당)
            BuildAct2TestBay();
            BuildOrdoEye(s_Level);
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

        static void BuildLevel()
        {
            var L = s_Level;

            // 바닥
            Box("Floor_Hall", new Vector3(0, -0.1f, 0), new Vector3(28, 0.2f, 20), "Concrete", L);
            Box("Floor_Storage", new Vector3(20, -0.1f, 0), new Vector3(12, 0.2f, 12), "Concrete", L);
            Box("Floor_Maintenance", new Vector3(31, -0.1f, 0), new Vector3(10, 0.2f, 10), "FloorDark", L);

            // 벽: 충돌은 보이지 않는 상자가 맡고, 겉모습은 공장 키트 벽 조각(wall_straight, wall_doorway)
            bool kit = AssetDatabase.LoadAssetAtPath<GameObject>(KitDir + "wall_straight.fbx") != null;

            // 홀 벽 (동쪽 벽 가운데에 창고 문)
            Box("Wall_N", new Vector3(0, WallH / 2, 10), new Vector3(28 + WallT, WallH, WallT), "OffWhite", L);
            // 남쪽 벽은 관측창: 아래층 메인 조립 플로어의 로봇 무리가 내려다보인다 (BuildMainFloor)
            BuildSouthWindow(L);
            Box("Wall_W", new Vector3(-14, WallH / 2, 0), new Vector3(WallT, WallH, 20), "OffWhite", L);
            Box("Wall_E_N", new Vector3(14, WallH / 2, 5.7f), new Vector3(WallT, WallH, 8.6f), "OffWhite", L);
            Box("Wall_E_S", new Vector3(14, WallH / 2, -5.7f), new Vector3(WallT, WallH, 8.6f), "OffWhite", L);
            Box("Wall_E_Lintel", new Vector3(14, (WallH + DoorH) / 2, 0), new Vector3(WallT, WallH - DoorH, 2.8f), "OffWhite", L);
            if (kit)
            {
                KitWallRun("Kit_Hall_N", new Vector3(-14, 0, 10), new Vector3(14, 0, 10), Vector3.back, L);
                KitWallRun("Kit_Hall_W", new Vector3(-14, 0, -10), new Vector3(-14, 0, 10), Vector3.right, L);
                KitWallWithDoor("Kit_Hall_E", new Vector3(14, 0, -10), new Vector3(14, 0, 10), Vector3.left, L);
                HideBoxWalls(L, "Wall_");
            }
            else
            {
                Box("Door_Frame_N", new Vector3(14, 1.35f, 1.45f), new Vector3(0.5f, 2.7f, 0.15f), "Mustard", L);
                Box("Door_Frame_S", new Vector3(14, 1.35f, -1.45f), new Vector3(0.5f, 2.7f, 0.15f), "Mustard", L);
                // 벽 아래 머스터드 띠 (1막 색)
                Box("Trim_N", new Vector3(0, 0.25f, 9.8f), new Vector3(28, 0.5f, 0.1f), "Mustard", L, false);
                Box("Trim_S", new Vector3(0, 0.25f, -9.8f), new Vector3(28, 0.5f, 0.1f), "Mustard", L, false);
                Box("Trim_W", new Vector3(-13.8f, 0.25f, 0), new Vector3(0.1f, 0.5f, 20), "Mustard", L, false);
            }

            // ---- 구역 B: 부품 창고 통로 (x 14~26). 회전 CCTV가 처음 나오는 곳 ----
            Box("Store_Wall_N", new Vector3(20, WallH / 2, 6), new Vector3(12 + WallT, WallH, WallT), "OffWhite", L);
            Box("Store_Wall_S", new Vector3(20, WallH / 2, -6), new Vector3(12 + WallT, WallH, WallT), "OffWhite", L);
            Box("Store_Wall_E_N", new Vector3(26, WallH / 2, 3.7f), new Vector3(WallT, WallH, 4.6f), "OffWhite", L);
            Box("Store_Wall_E_S", new Vector3(26, WallH / 2, -3.7f), new Vector3(WallT, WallH, 4.6f), "OffWhite", L);
            Box("Store_Wall_E_Lintel", new Vector3(26, (WallH + DoorH) / 2, 0), new Vector3(WallT, WallH - DoorH, 2.8f), "OffWhite", L);
            if (kit)
            {
                KitWallRun("Kit_Store_N", new Vector3(14, 0, 6), new Vector3(26, 0, 6), Vector3.back, L);
                KitWallRun("Kit_Store_S", new Vector3(14, 0, -6), new Vector3(26, 0, -6), Vector3.forward, L);
                KitWallWithDoor("Kit_Store_E", new Vector3(26, 0, -6), new Vector3(26, 0, 6), Vector3.left, L);
                HideBoxWalls(L, "Store_Wall_");
            }
            else
            {
                Box("Store_Door_N", new Vector3(26, 1.35f, 1.45f), new Vector3(0.5f, 2.7f, 0.15f), "Mustard", L);
                Box("Store_Door_S", new Vector3(26, 1.35f, -1.45f), new Vector3(0.5f, 2.7f, 0.15f), "Mustard", L);
                Box("Store_Trim_N", new Vector3(20, 0.25f, 5.8f), new Vector3(12, 0.5f, 0.1f), "Mustard", L, false);
                Box("Store_Trim_S", new Vector3(20, 0.25f, -5.8f), new Vector3(12, 0.5f, 0.1f), "Mustard", L, false);
            }
            // 선반 4개: 가운데 통로는 카메라가 훑고, 선반 뒤 틈은 숨을 곳
            Shelf(new Vector3(17.5f, 0, 3.6f), L);
            Shelf(new Vector3(22.5f, 0, 3.6f), L);
            Shelf(new Vector3(17.5f, 0, -3.6f), L);
            Shelf(new Vector3(22.5f, 0, -3.6f), L);
            KitProp("crate_stack", new Vector3(24.6f, 0, -4.8f), 0f, new Vector3(1.8f, 1.8f, 1.8f), L);
            KitProp("crate_single", new Vector3(15.4f, 0, -4.9f), 20f, new Vector3(1f, 1f, 1f), L);

            // ---- 구역 C: 정비실 (x 26~36). 챕터 1의 목적지 ----
            Box("Maint_Wall_N", new Vector3(31, WallH / 2, 5), new Vector3(10 + WallT, WallH, WallT), "OffWhite", L);
            Box("Maint_Wall_S", new Vector3(31, WallH / 2, -5), new Vector3(10 + WallT, WallH, WallT), "OffWhite", L);
            Box("Maint_Wall_E", new Vector3(36, WallH / 2, 0), new Vector3(WallT, WallH, 10), "OffWhite", L);
            if (kit)
            {
                KitWallRun("Kit_Maint_N", new Vector3(26, 0, 5), new Vector3(36, 0, 5), Vector3.back, L);
                KitWallRun("Kit_Maint_S", new Vector3(26, 0, -5), new Vector3(36, 0, -5), Vector3.forward, L);
                KitWallRun("Kit_Maint_E", new Vector3(36, 0, -5), new Vector3(36, 0, 5), Vector3.left, L);
                HideBoxWalls(L, "Maint_Wall_");
            }

            // 가운데 통로 안전선
            Box("Stripe_N", new Vector3(-1, 0.01f, 1.6f), new Vector3(24, 0.02f, 0.12f), "SafetyYellow", L, false);
            Box("Stripe_S", new Vector3(-1, 0.01f, -1.6f), new Vector3(24, 0.02f, 0.12f), "SafetyYellow", L, false);

            // 컨베이어 두 줄 (끊김 없이 이어진다. 건너려면 기본 점프로 넘는다)
            foreach (float z in new[] { 4.6f, -4.6f })
                Conveyor(new Vector3(-0.5f, 0, z), 21f, L);

            // 기둥 (숨을 곳)
            foreach (var p in new[] { new Vector3(-3, 0, 7.6f), new Vector3(5, 0, 7.6f), new Vector3(-3, 0, -7.6f), new Vector3(5, 0, -7.6f) })
                Box("Pillar", p + Vector3.up * WallH / 2, new Vector3(0.8f, WallH, 0.8f), "DarkSteel", L);

            // 북쪽: 상자 더미 (작은 부품 하나가 뒤에 숨어 있다)
            KitProp("crate_stack", new Vector3(-8.4f, 0, 7.4f), 0f, new Vector3(1.8f, 1.8f, 1.8f), L);
            KitProp("crate_stack", new Vector3(-6f, 0, 7.4f), 90f, new Vector3(1.8f, 1.8f, 1.8f), L);
            KitProp("crate_stack", new Vector3(1, 0, 8.4f), 0f, new Vector3(1.8f, 1.8f, 1.8f), L);
            KitProp("crate_single", new Vector3(9, 0, 8.6f), 15f, new Vector3(1f, 1f, 1f), L);
            KitProp("crate_single", new Vector3(10.2f, 0, 8.4f), -10f, new Vector3(1f, 1f, 1f), L);

            // 남쪽: 창고 구역
            KitProp("crate_stack", new Vector3(-6, 0, -8.4f), 0f, new Vector3(1.8f, 1.8f, 1.8f), L);
            KitProp("crate_single", new Vector3(8, 0, -8.6f), 30f, new Vector3(1f, 1f, 1f), L);
            KitProp("crate_stack", new Vector3(11.2f, 0, -7.2f), 0f, new Vector3(1.8f, 1.8f, 1.8f), L);

            // 정비실 소품
            KitProp("workbench", new Vector3(30, 0, -4.1f), 180f, new Vector3(2f, 1f, 0.9f), L);
            KitProp("workbench", new Vector3(34.8f, 0, 2.5f), -90f, new Vector3(2f, 1f, 0.9f), L);
            KitProp("vent_grate", new Vector3(28, 0, 4.4f), 0f, new Vector3(1.2f, 0.1f, 1.2f), L);

            // 수용 케이지 (홀 북서쪽 구석). 창살 사이로 안팎이 보인다.
            BuildCage(L);

            // 튜토리얼 거울: 시작 위치 근처 통로의 반사 유리
            BuildMirror(new Vector3(-7f, 0, 0f), L);

            // 천장 조명 (1막: 차가운 흰빛). 매달린 등 패널이 빛나고, 그 아래에 점광원
            var white = new Color(0.94f, 0.97f, 1f);
            foreach (float x in new[] { -10.5f, -3.5f, 3.5f, 10.5f })
                foreach (float z in new[] { -6.5f, 0f, 6.5f })
                    CeilingLamp("HallLamp", new Vector3(x, 4.3f, z), white, 10.5f, 1.25f, L);
            // 작업대 줄 위 머스터드 작업등 (1막 포인트 색)
            foreach (float z in new[] { 2.3f, -2.3f })
                PointLight("TaskLight", new Vector3(-3f, 2.6f, z), new Color(1f, 0.78f, 0.4f), 6f, 0.6f, L);

            // 창고: 조금 어둡고 따뜻한 빛, 한 등은 낡아서 가끔 깜빡인다 (숨어 다니는 구간)
            CeilingLamp("StoreLamp_W", new Vector3(17, 4.1f, 0), new Color(1f, 0.88f, 0.68f), 8.5f, 0.95f, L);
            var flicker = CeilingLamp("StoreLamp_E", new Vector3(23, 4.1f, 0), new Color(1f, 0.88f, 0.68f), 8.5f, 0.95f, L);
            flicker.gameObject.AddComponent<LightFlicker>();

            // 정비실: 하얀 빛 + 음성 기록 쪽 청록색 (목적지가 눈에 띄게)
            CeilingLamp("MaintLamp", new Vector3(31, 4.1f, 0), white, 9.5f, 1.2f, L);
            PointLight("MaintAccent", new Vector3(30, 2.2f, -3.2f), new Color(0.3f, 0.9f, 1f), 5f, 0.9f, L);

            Sign("조립 라인 A", new Vector3(-13.8f, 3.4f, 5), 90f, new Color(0.15f, 0.15f, 0.15f), L);
            Sign("부품 창고 →", new Vector3(13.8f, 3.4f, -3f), -90f, new Color(0.15f, 0.15f, 0.15f), L);
            Sign("정비실 →", new Vector3(25.8f, 3.4f, -2.6f), -90f, new Color(0.15f, 0.15f, 0.15f), L);
        }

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

        static void BuildGameplay()
        {
            var L = s_Level;

            // ---- 작업대 (남쪽 줄 z=-3.2 / 북쪽 줄 z=+3.2) ----
            float[] xs = { -9, -5, -1, 3, 7 };
            foreach (float x in xs)
            {
                MakeWorkstation(new Vector3(x, 0, -3.2f), 180f, L); // 남쪽 작업대: 남쪽(-z)을 보고 일한다
                MakeWorkstation(new Vector3(x, 0, 3.2f), 0f, L);
            }

            // ---- 시작 위치 (작업대 앞) ----
            Spawn(0, new Vector3(-5, 0, -2.2f), 180f);
            Spawn(1, new Vector3(-5, 0, 2.2f), 0f);
            Spawn(2, new Vector3(-1, 0, -2.2f), 180f);
            Spawn(3, new Vector3(-1, 0, 2.2f), 0f);

            // ---- NPC 작업 로봇 (플레이어와 똑같이 생겼다) ----
            var photoNpc = Npc("NPC_Worker_1", new Vector3(-9, 0, -2.2f), 180f, NpcWorker.Job.Work);
            Npc("NPC_Worker_2", new Vector3(3, 0, -2.2f), 180f, NpcWorker.Job.Work);
            Npc("NPC_Worker_3", new Vector3(7, 0, -2.2f), 180f, NpcWorker.Job.Work);
            Npc("NPC_Worker_4", new Vector3(-9, 0, 2.2f), 0f, NpcWorker.Job.Work);
            var murmurNpc = Npc("NPC_Worker_5", new Vector3(3, 0, 2.2f), 0f, NpcWorker.Job.Work);
            // 습관이 있는 로봇 = 원래 사람이었던 로봇. 습관이 없는 로봇은 처음부터 기계 (말투 시험이 깐깐)
            Habit(murmurNpc, NpcHabit.Kind.NameMurmur); // "...민지야" (단서 ch1_b_murmur와 같은 로봇)
            var photo = Habit(photoNpc, NpcHabit.Kind.Photo, "ch1_h_photo", "사진을 보는 로봇");
            photo.place = "조립 라인 A · 남쪽 작업대";
            photo.lines = new[]
            {
                "(이 로봇은 가끔 손바닥을 들여다본다. 손바닥 안쪽에 작은 사진 한 장이 끼워져 있다.)",
                "(바닷가에서 웃는 가족 사진. 뒷면에 '박정호, 우리 아빠 최고'라고 적혀 있다.)",
                "(로봇은 사진을 다시 감추고 작업으로 돌아간다. 작업 효율 98%.)",
            };
            var carrier1 = Npc("NPC_Carrier_1", new Vector3(-11, 0, 1.05f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(carrier1, new Vector3(-11, 0, 1.05f), new Vector3(11, 0, 1.05f));
            var carrier2 = Npc("NPC_Carrier_2", new Vector3(11, 0, -1.05f), -90f, NpcWorker.Job.Carry);
            SetCarryPath(carrier2, new Vector3(11, 0, -1.05f), new Vector3(-11, 0, -1.05f));
            // 정비실까지 부품을 나르는 로봇 2대 (홀 → 창고 문 → 정비실 문). 플레이어 혼자만 정비실로 가면 수상해 보여서
            var maintRunner1 = Npc("NPC_MaintRunner_1", new Vector3(2, 0, 0.45f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(maintRunner1, new Vector3(2, 0, 0.45f), new Vector3(29.5f, 0, 0.45f));
            var maintRunner2 = Npc("NPC_MaintRunner_2", new Vector3(24, 0, -0.45f), -90f, NpcWorker.Job.Carry);
            SetCarryPath(maintRunner2, new Vector3(29.5f, 0, -0.45f), new Vector3(4, 0, -0.45f));
            // 정비실 안에서 일하는 로봇 1대 (조립대 옆 정비 작업)
            Npc("NPC_MaintWorker", new Vector3(34.6f, 0, -3.4f), -90f, NpcWorker.Job.Work);

            // ---- 충전소 ----
            ChargingStation(new Vector3(-12.6f, 0, -7.8f), 90f);
            ChargingStation(new Vector3(35.2f, 0, -3.8f), -90f);

            // ---- 감시 카메라 3대 ----
            // ---- 감시 카메라: 난이도 단계 ----
            // 구역 A (튜토리얼 직후): 고정 카메라 1대, 불량 의심이 절반 속도로 오른다
            SecurityCam("Camera_A_Fixed", new Vector3(-13.6f, 3.8f, 0f), 90f, 0f, sweeping: false, multiplier: 0.5f);
            // 구역 B (챕터 중반): 고개를 돌리는 회전 카메라 첫 등장
            SecurityCam("Camera_B_Sweep", new Vector3(25.6f, 3.8f, 4.2f), -110f, 0f, sweeping: true, multiplier: 1f, sweep: 90f);
            // (2막부터: 카메라 대수 증가 + 드론 경비)

            // ---- 조립대 (탈출구) + 음성 기록: 정비실 ----
            var exitGo = new GameObject("ExitZone_AssemblyBay");
            exitGo.transform.position = new Vector3(32.5f, 0, 0.5f);
            exitGo.transform.rotation = Quaternion.Euler(0, -90f, 0);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.size = new Vector3(4f, 3f, 4f);
            Box("AssemblyPlate", exitGo.transform.position + Vector3.up * 0.01f, new Vector3(4f, 0.02f, 4f), "GreenGlow", exitGo.transform, false);
            Box("AssemblyFrame", exitGo.transform.position + new Vector3(2.1f, 1.5f, 0), new Vector3(0.2f, 3f, 4f), "DarkSteel", exitGo.transform);
            Sign("탈출 장치 조립대", exitGo.transform.position + new Vector3(1.9f, 2.6f, 0), -90f, new Color(0.2f, 0.9f, 0.4f), exitGo.transform);

            // ---- 정비 해치: 조립이 끝나면 덮개가 밀려 열린다. 들어가면 챕터 1 클리어 ----
            var hatchGo = new GameObject("Ch1_MaintHatch");
            hatchGo.transform.SetParent(L, false);
            hatchGo.transform.position = new Vector3(29.5f, 0f, 2.2f);
            var hatch = hatchGo.AddComponent<Ch1Hatch>();
            Box("Hatch_Hole", hatchGo.transform.position + new Vector3(0, 0.012f, 0), new Vector3(1.6f, 0.01f, 1.6f), "BlackRubber", hatchGo.transform, false);
            Box("Hatch_Rim_N", hatchGo.transform.position + new Vector3(0, 0.03f, 0.85f), new Vector3(1.8f, 0.06f, 0.1f), "SafetyYellow", hatchGo.transform, false);
            Box("Hatch_Rim_S", hatchGo.transform.position + new Vector3(0, 0.03f, -0.85f), new Vector3(1.8f, 0.06f, 0.1f), "SafetyYellow", hatchGo.transform, false);
            Box("Hatch_Rim_E", hatchGo.transform.position + new Vector3(0.85f, 0.03f, 0), new Vector3(0.1f, 0.06f, 1.8f), "SafetyYellow", hatchGo.transform, false);
            Box("Hatch_Rim_W", hatchGo.transform.position + new Vector3(-0.85f, 0.03f, 0), new Vector3(0.1f, 0.06f, 1.8f), "SafetyYellow", hatchGo.transform, false);
            for (int r = 0; r < 3; r++) // 아래로 내려가는 사다리 가로대 (구멍 안쪽으로 살짝 보이게)
                Box("Hatch_Rung_" + r, hatchGo.transform.position + new Vector3(0, 0.0f - r * 0.001f, -0.5f + r * 0.35f), new Vector3(0.9f, 0.005f, 0.05f), "DarkSteel", hatchGo.transform, false);
            var lid = Box("Hatch_Lid", hatchGo.transform.position + new Vector3(0, 0.05f, 0), new Vector3(1.6f, 0.06f, 1.6f), "DarkSteel", hatchGo.transform, false);
            hatch.lid = lid.transform;
            hatch.glow = PointLight("Hatch_Glow", hatchGo.transform.position + Vector3.up * 0.6f, new Color(0.3f, 1f, 0.5f), 4f, 2f, hatchGo.transform);
            hatch.glow.enabled = false;
            Sign("정비 해치 · 잠김", hatchGo.transform.position + new Vector3(-0.95f, 1.2f, 0), 90f, new Color(1f, 0.8f, 0.2f), hatchGo.transform);

            var logGo = new GameObject("VoiceLog_01");
            logGo.transform.position = new Vector3(30, 1.05f, -4.1f);
            logGo.AddComponent<VoiceLog>().unlocks = Ability.Run; // 첫 기록: 질주 해제 (점프는 다음 챕터 기록에서)
            Box("Recorder", logGo.transform.position + new Vector3(0, 0.08f, 0), new Vector3(0.3f, 0.16f, 0.2f), "DarkSteel", logGo.transform, false);
            Box("RecorderLight", logGo.transform.position + new Vector3(0.08f, 0.17f, 0.05f), new Vector3(0.06f, 0.03f, 0.06f), "CyanGlow", logGo.transform, false);
            PointLight("RecorderGlow", logGo.transform.position + Vector3.up * 0.4f, new Color(0.3f, 0.9f, 1f), 3f, 1.5f, logGo.transform);

            BuildClues(L);
        }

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

        static void BuildChapter2()
        {
            var L = new GameObject("Chapter2").transform;
            L.gameObject.AddComponent<ChapterVisibility>().chapter = 2; // 최적화: 다른 챕터일 땐 안 그린다
            L.SetParent(s_Level, false);
            const float hx = 22f, hz = 12f;

            // ---- 바닥, 벽, 천장 ----
            Box("C2_Floor_Storage", C2(-11, -0.1f, 0), new Vector3(22, 0.2f, 24), "Concrete", L);
            Box("C2_Floor_Paint", C2(11, -0.1f, 0), new Vector3(22, 0.2f, 24), "FloorDark", L);
            Box("C2_Wall_N", C2(0, WallH / 2, hz), new Vector3(hx * 2 + WallT, WallH, WallT), "OffWhite", L);
            Box("C2_Wall_S", C2(0, WallH / 2, -hz), new Vector3(hx * 2 + WallT, WallH, WallT), "OffWhite", L);
            Box("C2_Wall_W", C2(-hx, WallH / 2, 0), new Vector3(WallT, WallH, hz * 2), "OffWhite", L);
            Box("C2_Wall_E", C2(hx, WallH / 2, 0), new Vector3(WallT, WallH, hz * 2), "OffWhite", L);
            // 가운데 벽 (보관실 | 도장 부스), 문은 z -2..2
            Box("C2_Wall_Mid_N", C2(0, WallH / 2, 7f), new Vector3(WallT, WallH, 10f), "OffWhite", L);
            Box("C2_Wall_Mid_S", C2(0, WallH / 2, -7f), new Vector3(WallT, WallH, 10f), "OffWhite", L);
            Box("C2_Door_Top", C2(0, WallH - 0.5f, 0), new Vector3(WallT, 1f, 4f), "Mustard", L);
            Box("C2_Ceiling", C2(0, WallH + 0.1f, 0), new Vector3(hx * 2, 0.2f, hz * 2), "DarkSteel", L, false);
            Sign("부품 보관실", C2(-0.25f, 3.2f, 3.2f), -90f, new Color(1f, 0.85f, 0.35f), L);
            Sign("도장 부스", C2(0.25f, 3.2f, 3.2f), 90f, new Color(1f, 0.85f, 0.35f), L);

            // ---- 조명: 보관실은 흰 빛, 도장 부스는 노란 빛 ----
            for (int i = 0; i < 3; i++)
            {
                CeilingLamp($"C2_Lamp_S{i}", C2(-18 + i * 7, 4.1f, -6), new Color(0.95f, 0.97f, 1f), 12f, 1.6f, L);
                CeilingLamp($"C2_Lamp_N{i}", C2(-18 + i * 7, 4.1f, 6), new Color(0.95f, 0.97f, 1f), 12f, 1.4f, L);
                CeilingLamp($"C2_Lamp_P{i}", C2(5 + i * 6, 4.1f, 0), new Color(1f, 0.88f, 0.6f), 12f, 1.6f, L);
            }

            // ---- 부품 보관실: 분류대 (남쪽 벽), 선반 미로, 고층 선반 ----
            float[] benchX = { -20f, -17f, -14f, -11f, -8f, -5f };
            foreach (float x in benchX) MakeWorkstation(C2(x, 0, -10.6f), 180f, L);
            Spawn(0, C2(-20, 0, -9.6f), 180f, 2);
            Spawn(1, C2(-14, 0, -9.6f), 180f, 2);
            Spawn(2, C2(-8, 0, -9.6f), 180f, 2);
            Spawn(3, C2(-5, 0, -9.6f), 180f, 2);

            Vector3[] shelves =
            {
                C2(-14, 0, -4.5f), C2(-10, 0, -4.5f), C2(-6, 0, -4.5f),
                C2(-18, 0, 1f), C2(-10, 0, 1f), C2(-6, 0, 1f),
                C2(-14, 0, 5.5f), C2(-6, 0, 5.5f),
            };
            foreach (var s in shelves) Shelf(s, L);

            // 고층 선반: 위에 서보 모터가 있다. 높이 뛰기(음성 기록 #3)가 있어야 올라간다
            Box("C2_HighShelf", C2(-18, 1.3f, 9.5f), new Vector3(4f, 2.6f, 3f), "DarkSteel", L);
            Box("C2_HighShelf_Edge", C2(-18, 2.62f, 8f), new Vector3(4.02f, 0.06f, 0.06f), "SafetyYellow", L, false);
            Sign("고층 보관 · 지게차 전용", C2(-18, 3.3f, 7.95f), 180f, new Color(1f, 0.85f, 0.35f), L);

            Npc("C2_NPC_Sorter_1", C2(-17, 0, -9.6f), 180f, NpcWorker.Job.Work);
            var tapNpc = Npc("C2_NPC_Sorter_2", C2(-11, 0, -9.6f), 180f, NpcWorker.Job.Work);
            var tap = Habit(tapNpc, NpcHabit.Kind.Tap, "ch2_d_tap", "손가락으로 박자를 치는 로봇");
            tap.chapter = 2;
            tap.place = "부품 보관실 · 분류대";
            tap.lines = new[]
            {
                "(분류대 위를 손가락으로 톡톡 친다. 피아노 치듯이.)",
                "(분류대에 긁힌 글자: '목요일 7시 학원. 지각하면 혼남.')",
                "(K를 눌러 톡톡톡 두드리면, 사람이었던 로봇은 똑같이 대답한다.)",
            };
            var carrier = Npc("C2_NPC_Carrier", C2(-20, 0, -7.5f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(carrier, C2(-20, 0, -7.5f), C2(-2, 0, -7.5f));
            ChargingStation(C2(-21.4f, 0, 3.5f), 90f);

            // 정비 로봇 U-01: 직접 돕지 않고, 버릇만 남아 있다 (벽 세 번 두드리기)
            var u01 = Npc("C2_U01_Maintenance", C2(-9, 0, 10.6f), 180f, NpcWorker.Job.Carry);
            SetCarryPath(u01, C2(-12, 0, 10.6f), C2(-3, 0, 10.6f));
            var u01Visual = u01.GetComponent<RobotVisual>();
            u01Visual.applyTint = true;
            u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
            u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);

            // 점호 대기선 + 스캔 빔 (분류대 앞 통로)
            var roll = new GameObject("C2_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = C2(-11, 0, -7.5f);
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = 2;
            rz.size = new Vector3(19f, 3f, 2.4f);
            Box("C2_RollLine_N", C2(-11, 0.01f, -6.3f), new Vector3(19f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            Box("C2_RollLine_S", C2(-11, 0.01f, -8.7f), new Vector3(19f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            Sign("점호 대기선", C2(-21.8f, 1.6f, -7.5f), 90f, new Color(1f, 0.85f, 0.2f), roll.transform);
            var beam = new GameObject("C2_ScanBeam");
            beam.transform.SetParent(L, false);
            beam.transform.position = C2(-20, 0, -7.5f);
            Box("Beam", C2(-20, 1.5f, -7.5f), new Vector3(0.08f, 3f, 2.6f), "RedGlow", beam.transform, false);
            PointLight("BeamLight", C2(-20, 2f, -7.5f), new Color(1f, 0.15f, 0.1f), 6f, 2.5f, beam.transform);
            var sb = beam.AddComponent<ScanBeam>();
            sb.chapter = 2;
            sb.fromX = Ch2.x - 20f;
            sb.toX = Ch2.x - 2f;

            // 수용 케이지 (보관실 서쪽 벽)
            BuildCage(L, new Vector3(-8f, 0f, Ch2.z - 11.2f), 2);

            // 감시 카메라: 보관실 고정 1 + 회전 1
            SecurityCam("C2_Camera_Storage_Fixed", C2(-21.6f, 3.8f, -3f), 90f, 0f, sweeping: false);
            SecurityCam("C2_Camera_Storage_Sweep", C2(-1f, 3.8f, -11.6f), 0f, 3f, sweeping: true, multiplier: 1f, sweep: 80f);

            // ---- 도장 부스: 컨베이어, 도장 팔, 안개, 화물 승강기 ----
            Conveyor(C2(11, 0, 0), 14f, L);
            for (int i = 0; i < 3; i++)
            {
                float x = 6f + i * 5f;
                Box($"C2_PaintArm_Base{i}", C2(x, 1.2f, 1.6f), new Vector3(0.5f, 2.4f, 0.5f), "DarkSteel", L);
                Box($"C2_PaintArm{i}", C2(x, 2.5f, 0.9f), new Vector3(0.25f, 0.25f, 1.6f), "Mustard", L, false);
                Box($"C2_PaintNozzle{i}", C2(x, 2.3f, 0.15f), new Vector3(0.18f, 0.35f, 0.18f), "PaintBurnt", L, false);
            }
            // 칠해진 차체 몇 개 (컨베이어 위)
            for (int i = 0; i < 3; i++)
                Box($"C2_Painted{i}", C2(6f + i * 5f, 1.25f, 0), new Vector3(1.4f, 0.7f, 0.9f), i == 1 ? "PaintBurnt" : "Mustard", L, false);

            var mistGo = new GameObject("C2_PaintMist");
            mistGo.transform.SetParent(L, false);
            mistGo.transform.position = C2(11, 0, -2f);
            var mist = mistGo.AddComponent<PaintMist>();
            mist.size = new Vector3(16f, 3f, 18f);
            var mistVisuals = new List<Renderer>();
            for (int i = 0; i < 3; i++)
            {
                var m = Box($"Mist{i}", C2(11, 1.2f + i * 0.4f, -2f), new Vector3(16f - i * 1.5f, 2.4f - i * 0.6f, 18f - i * 1.5f), "MistYellow", mistGo.transform, false);
                mistVisuals.Add(m.GetComponent<Renderer>());
            }
            mist.visuals = mistVisuals.ToArray();
            mist.warnLight = PointLight("C2_MistWarn", C2(11, 3.6f, -2f), new Color(1f, 0.8f, 0.3f), 14f, 2.2f, mistGo.transform);
            Sign("도장 중 · 안개 주의", C2(21.8f, 2.8f, -2f), -90f, new Color(1f, 0.8f, 0.3f), L);

            SecurityCam("C2_Camera_Paint_Sweep", C2(11f, 3.8f, 11.6f), 180f, 0f, sweeping: true, multiplier: 1.2f, sweep: 100f);
            SecurityCam("C2_Camera_Paint_Fixed", C2(21.6f, 3.8f, 4f), -90f, 0f, sweeping: false);

            // 화물 승강기 (탈출구): 남동쪽 구석, 도장 안개 안
            var exitGo = new GameObject("C2_ExitZone_FreightLift");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = C2(19.5f, 0, -9.5f);
            exitGo.transform.rotation = Quaternion.Euler(0, -90f, 0);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = 2;
            exit.size = new Vector3(4f, 3f, 4f);
            Box("LiftPlate", C2(19.5f, 0.01f, -9.5f), new Vector3(4f, 0.02f, 4f), "GreenGlow", exitGo.transform, false);
            Box("LiftFrame_E", C2(21.6f, 1.5f, -9.5f), new Vector3(0.2f, 3f, 4f), "DarkSteel", exitGo.transform);
            Box("LiftFrame_Top", C2(19.5f, 3.1f, -9.5f), new Vector3(4.2f, 0.2f, 4.2f), "SafetyYellow", exitGo.transform, false);
            Sign("화물 승강기", C2(21.45f, 2.6f, -9.5f), -90f, new Color(0.2f, 0.9f, 0.4f), exitGo.transform);

            // ---- 음성 기록 #3 (높이 뛰기) : 보관실 안쪽 선반 사이 ----
            var logGo = new GameObject("VoiceLog_03");
            logGo.transform.SetParent(L, false);
            logGo.transform.position = C2(-3f, 0.95f, 9.4f);
            var log3 = logGo.AddComponent<VoiceLog>();
            log3.chapter = 2;
            log3.title = "음성 기록 #3";
            log3.voiceFile = "ch2_log3";
            log3.unlocks = Ability.Jump;
            log3.lines = new[]
            {
                "(톡, 톡, 톡)",
                "보관실까지 왔구나. 여긴 사람 손이 닿지 않는 높이에 부품을 쌓아 둬.",
                "다리 제한을 하나 더 풀게. 이제 높이 뛸 수 있어.",
                "도장 안개가 뿜어질 때는 카메라가 앞을 못 봐. 그때 움직여.",
                "...그리고 정비 로봇을 조심해. 아니, 조심하지 않아도 돼. 그 애는... 아무것도 못 해.",
            };
            Box("Log3_Stand", C2(-3f, 0.4f, 9.4f), new Vector3(0.7f, 0.8f, 0.6f), "Mustard", logGo.transform);
            Box("Recorder", logGo.transform.position + new Vector3(0, 0.08f, 0), new Vector3(0.3f, 0.16f, 0.2f), "DarkSteel", logGo.transform, false);
            Box("RecorderLight", logGo.transform.position + new Vector3(0.08f, 0.17f, 0.05f), new Vector3(0.06f, 0.03f, 0.06f), "CyanGlow", logGo.transform, false);
            PointLight("RecorderGlow", logGo.transform.position + Vector3.up * 0.4f, new Color(0.3f, 0.9f, 1f), 3f, 1.5f, logGo.transform);

            // ---- 챕터 2 단서 ----
            var label = Clue("ch2_a_label", "선반의 폐기 라벨", true, ClueTrigger.Mode.Interact, C2(-10f, 1.2f, 1.55f), 1.8f);
            label.chapter = 2;
            label.place = "부품 보관실 · 가운데 선반";
            label.lines = new[]
            {
                "(상자 라벨) \"U-07 개조 전 소지품 · 폐기 예정\"",
                "(안에는 사원증 반쪽. 이름 칸은 긁혀 있고, 얼굴 사진만 남아 있다.)",
            };
            Box("LabelBox", C2(-10f, 1.05f, 1.6f), new Vector3(0.6f, 0.4f, 0.4f), "OffWhite", label.transform, false);

            var hand = Clue("ch2_b_handprint", "도장 부스 벽의 손자국", false, ClueTrigger.Mode.Look, C2(21.8f, 1.4f, 7.5f), 1f);
            hand.chapter = 2;
            hand.place = "도장 부스 · 동쪽 벽";
            hand.lookDistance = 7f;
            hand.lookAngle = 12f;
            hand.lookSeconds = 2.5f;
            hand.lines = new[] { "(도장 안개에 찍힌 사람 손바닥 자국. 로봇 손은 이렇게 생기지 않았다.)" };
            Box("Handprint", C2(21.82f, 1.4f, 7.5f), new Vector3(0.02f, 0.22f, 0.16f), "PaintBurnt", hand.transform, false);

            var knock = Clue("ch2_c_u01", "정비 로봇의 버릇", true, ClueTrigger.Mode.Proximity, C2(-7.5f, 1f, 10.6f), 4.5f);
            knock.chapter = 2;
            knock.place = "부품 보관실 · 북쪽 벽";
            knock.requireStill = true;
            knock.stillSeconds = 1.5f;
            knock.sound = ClueTrigger.Sound.Knocks;
            knock.lines = new[]
            {
                "(정비 로봇 U-01이 지나가다 멈춰서 벽을 두드린다. 톡, 톡, 톡.)",
                "(음성 기록 앞에서 들리던 바로 그 박자다.)",
            };

            // ---- 부품 3개 ----
            MakePart("C2_Part_Servo", "서보 모터", false, C2(-18f, 2.6f, 9.8f), PartShape.Gear, 2);   // 고층 선반 위
            MakePart("C2_Part_Nozzle", "정밀 노즐", false, C2(20f, 0, 10f), PartShape.Coil, 2);      // 도장 부스 북동쪽 구석
            MakePart("C2_Part_Fan", "냉각 팬", true, C2(-2.5f, 0, -2.8f), PartShape.Battery, 2);    // 보관실 문 앞 (둘이 들기)

            // ---- 경비 로봇 (챕터 2) ----
            Vector3[] pts =
            {
                C2(-4, 0, -7.5f), C2(-20, 0, -7.5f), C2(-20, 0, -1.75f), C2(-2, 0, -1.75f),
                C2(4, 0, -9.5f), C2(18, 0, -6f), C2(18, 0, 9.5f), C2(4, 0, 9.5f), C2(-2, 0, -1.75f),
            };
            BuildGuard("GuardRobot_Ch2", 2, C2(3f, 0, -10.5f), 0f, pts, C2(0, 1f, 0), new Vector3(48f, 8f, 28f));
        }

        // =====================================================================
        // 챕터 3 · 감독관의 통로 (z = 130). 1막 마무리.
        // 높이 3층: 바닥(감시받음) / 2.5 m 캣워크 / 6 m 천장 길(슈퍼점프로만, 카메라가 못 봄)
        // 기록 #3-B = 슈퍼점프 (캣워크 서쪽 끝 사다리 위). 부품 3개 → 남동쪽 비상 승강기(숨은 기지행)
        // =====================================================================

        static readonly Vector3 Ch3 = new Vector3(0f, 0f, 130f);
        static Vector3 C3(float x, float y, float z) => Ch3 + new Vector3(x, y, z);

        static void BuildChapter3()
        {
            const int ch = 3;
            var L = new GameObject("Chapter3").transform;
            L.gameObject.AddComponent<ChapterVisibility>().chapter = 3; // 최적화: 다른 챕터일 땐 안 그린다
            L.SetParent(s_Level, false);
            const float hx = 20f, hz = 14f, H = 8f, walk = 2.5f, beamTop = 6.2f;

            // ---- 바닥, 벽, 천장 ----
            Box("C3_Floor", C3(0, -0.1f, 0), new Vector3(hx * 2, 0.2f, hz * 2), "Concrete", L);
            Box("C3_Wall_N", C3(0, H / 2, hz), new Vector3(hx * 2 + WallT, H, WallT), "OffWhite", L);
            Box("C3_Wall_S", C3(0, H / 2, -hz), new Vector3(hx * 2 + WallT, H, WallT), "OffWhite", L);
            Box("C3_Wall_W", C3(-hx, H / 2, 0), new Vector3(WallT, H, hz * 2), "OffWhite", L);
            Box("C3_Wall_E", C3(hx, H / 2, 0), new Vector3(WallT, H, hz * 2), "OffWhite", L);
            Box("C3_Ceiling", C3(0, H + 0.1f, 0), new Vector3(hx * 2, 0.2f, hz * 2), "DarkSteel", L, false);
            for (int i = 0; i < 4; i++)
            {
                CeilingLamp($"C3_Lamp_A{i}", C3(-15 + i * 10, 7.6f, -9), new Color(0.95f, 0.97f, 1f), 14f, 1.7f, L);
                CeilingLamp($"C3_Lamp_B{i}", C3(-15 + i * 10, 7.6f, 9), new Color(0.95f, 0.97f, 1f), 14f, 1.5f, L);
            }

            // ---- 바닥: 조립 라인 두 줄, 시작 위치, NPC ----
            float[] xs = { -10f, -6f, -2f, 2f, 6f };
            foreach (float x in xs)
            {
                MakeWorkstation(C3(x, 0, -3.2f), 180f, L);
                MakeWorkstation(C3(x, 0, 3.2f), 0f, L);
            }
            Conveyor(C3(-2, 0, -4.6f), 14f, L);
            Conveyor(C3(-2, 0, 4.6f), 14f, L);
            Spawn(0, C3(-6, 0, -2.2f), 180f, ch);
            Spawn(1, C3(-6, 0, 2.2f), 0f, ch);
            Spawn(2, C3(2, 0, -2.2f), 180f, ch);
            Spawn(3, C3(2, 0, 2.2f), 0f, ch);
            Npc("C3_NPC_1", C3(-10, 0, -2.2f), 180f, NpcWorker.Job.Work);
            Npc("C3_NPC_2", C3(6, 0, -2.2f), 180f, NpcWorker.Job.Work);
            var skyNpc = Npc("C3_NPC_3", C3(-2, 0, 2.2f), 0f, NpcWorker.Job.Work);
            var sky = Habit(skyNpc, NpcHabit.Kind.SkyLook, "ch3_d_sky", "천장을 올려다보는 로봇");
            sky.chapter = 3;
            sky.place = "감독관의 통로 · 바닥 작업대";
            sky.lines = new[]
            {
                "(작업하다 말고 천장을 한참 올려다본다. 천장 너머 하늘을 보는 것 같다.)",
                "(어깨 장갑에 지워지지 않은 공군 부대 마크가 남아 있다.)",
                "(…천장 길 위에 무언가 있다는 걸, 이 로봇은 알고 있었던 걸까.)",
            };
            var carrier = Npc("C3_NPC_Carrier", C3(-14, 0, 0), 90f, NpcWorker.Job.Carry);
            SetCarryPath(carrier, C3(-14, 0, 0), C3(12, 0, 0));
            ChargingStation(C3(-19.4f, 0, -6f), 90f);

            // 점호 대기선 + 스캔 빔 (가운데 통로)
            var roll = new GameObject("C3_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = C3(-2, 0, 0);
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = ch;
            rz.size = new Vector3(22f, 3f, 3f);
            Box("C3_RollLine_N", C3(-2, 0.01f, 1.5f), new Vector3(22f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            Box("C3_RollLine_S", C3(-2, 0.01f, -1.5f), new Vector3(22f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            var beam = new GameObject("C3_ScanBeam");
            beam.transform.SetParent(L, false);
            beam.transform.position = C3(-13, 0, 0);
            Box("Beam", C3(-13, 1.5f, 0), new Vector3(0.08f, 3f, 3.2f), "RedGlow", beam.transform, false);
            PointLight("BeamLight", C3(-13, 2f, 0), new Color(1f, 0.15f, 0.1f), 6f, 2.5f, beam.transform);
            var sb = beam.AddComponent<ScanBeam>();
            sb.chapter = ch;
            sb.fromX = Ch3.x - 13f;
            sb.toX = Ch3.x + 9f;

            // ---- 캣워크 (2.5 m): 네 벽을 도는 길 + 가운데 다리 ----
            Box("C3_Cat_N", C3(0, walk - 0.1f, hz - 1f), new Vector3(hx * 2, 0.2f, 2f), "DarkSteel", L);
            Box("C3_Cat_S", C3(0, walk - 0.1f, -hz + 1f), new Vector3(hx * 2, 0.2f, 2f), "DarkSteel", L);
            Box("C3_Cat_W", C3(-hx + 1f, walk - 0.1f, 0), new Vector3(2f, 0.2f, hz * 2), "DarkSteel", L);
            Box("C3_Cat_E", C3(hx - 1f, walk - 0.1f, 0), new Vector3(2f, 0.2f, hz * 2), "DarkSteel", L);
            Box("C3_Cat_Bridge", C3(12f, walk - 0.1f, 0), new Vector3(2f, 0.2f, hz * 2 - 4f), "DarkSteel", L);
            // 난간 (보이기만, 막지 않음)
            Box("C3_Rail_N", C3(0, walk + 1f, hz - 2f), new Vector3(hx * 2 - 4f, 0.06f, 0.06f), "Mustard", L, false);
            Box("C3_Rail_S", C3(0, walk + 1f, -hz + 2f), new Vector3(hx * 2 - 4f, 0.06f, 0.06f), "Mustard", L, false);
            Box("C3_Rail_W", C3(-hx + 2f, walk + 1f, 0), new Vector3(0.06f, 0.06f, hz * 2 - 4f), "Mustard", L, false);
            Box("C3_Rail_E", C3(hx - 2f, walk + 1f, 0), new Vector3(0.06f, 0.06f, hz * 2 - 4f), "Mustard", L, false);
            Sign("감독관 캣워크", C3(-hx + 0.2f, walk + 2.2f, -4f), 90f, new Color(1f, 0.85f, 0.35f), L);

            // 계단: 바닥 → 서쪽 캣워크 (z -8 → 0)
            for (int i = 0; i < 10; i++)
            {
                float h = (i + 1) * 0.25f;
                Box($"C3_Stair{i}", C3(-17f, h / 2f, -8f + i * 0.8f), new Vector3(2f, h, 0.8f), "DarkSteel", L);
            }

            // 사다리(가파른 발판) → 정비 발판 (4.6 m): 기록 #3-B
            for (int i = 0; i < 5; i++)
            {
                float h = walk + (i + 1) * 0.42f;
                Box($"C3_Ladder{i}", C3(-17.8f + i * 0.4f, h - 0.05f, 9.2f), new Vector3(0.4f, 0.1f, 1.2f), "SafetyYellow", L);
            }
            Box("C3_Ladder_RailL", C3(-16.8f, walk + 1.2f, 8.55f), new Vector3(2.2f, 0.05f, 0.05f), "DarkSteel", L, false);
            Box("C3_Ladder_RailR", C3(-16.8f, walk + 1.2f, 9.85f), new Vector3(2.2f, 0.05f, 0.05f), "DarkSteel", L, false);
            Box("C3_MaintDeck", C3(-15f, 4.5f, 9.2f), new Vector3(2.4f, 0.2f, 2.4f), "DarkSteel", L);

            var logGo = new GameObject("VoiceLog_03B");
            logGo.transform.SetParent(L, false);
            logGo.transform.position = C3(-14.6f, 4.6f + 0.95f, 9.6f);
            var log = logGo.AddComponent<VoiceLog>();
            log.chapter = ch;
            log.title = "음성 기록 #3-B";
            log.voiceFile = "ch3_log3b";
            log.unlocks = Ability.SuperJump;
            log.lines = new[]
            {
                "(톡, 톡, 톡)",
                "높은 데까지 잘 올라왔어. 감독관들은 위를 안 봐. 카메라도 아래만 보지.",
                "다리 제한을 마지막으로 풀게. 달리다가 뛰어 봐. 천장까지 닿을 거야.",
                "천장 배관을 따라가면 감시가 없는 길이 있어. 내가... 예전에 쓰던 길이야.",
                "여기까지 왔으면 이제 기지로 내려가. 다음은 더 어두운 곳이야.",
            };
            Box("Log3B_Stand", C3(-14.6f, 4.6f + 0.4f, 9.6f), new Vector3(0.7f, 0.8f, 0.6f), "Mustard", logGo.transform);
            Box("Recorder", logGo.transform.position + new Vector3(0, 0.08f, 0), new Vector3(0.3f, 0.16f, 0.2f), "DarkSteel", logGo.transform, false);
            Box("RecorderLight", logGo.transform.position + new Vector3(0.08f, 0.17f, 0.05f), new Vector3(0.06f, 0.03f, 0.06f), "CyanGlow", logGo.transform, false);
            PointLight("RecorderGlow", logGo.transform.position + Vector3.up * 0.4f, new Color(0.3f, 0.9f, 1f), 3f, 1.5f, logGo.transform);

            // ---- 천장 길 (6.2 m): 배관 두 줄 + 동쪽으로 꺾이는 한 줄. 슈퍼점프로만 ----
            Box("C3_Beam_A", C3(0, beamTop - 0.15f, -6f), new Vector3(36f, 0.3f, 0.8f), "Copper", L);
            Box("C3_Beam_B", C3(0, beamTop - 0.15f, 0f), new Vector3(36f, 0.3f, 0.8f), "Copper", L);
            Box("C3_Beam_C", C3(10f, beamTop - 0.15f, -6f), new Vector3(0.8f, 0.3f, 12f), "Copper", L);
            Box("C3_PipeShelf", C3(17f, beamTop - 0.15f, 0f), new Vector3(2f, 0.3f, 2f), "DarkSteel", L);
            for (int i = 0; i < 6; i++)
                Box($"C3_BeamHanger{i}", C3(-15 + i * 6, beamTop + 0.9f, -3f), new Vector3(0.05f, 1.8f, 0.05f), "DarkSteel", L, false);

            // ---- 감독관 부스 (북쪽 캣워크 가운데) ----
            Box("C3_Booth_Back", C3(0, walk + 1.3f, hz - 0.25f), new Vector3(4f, 2.6f, 0.2f), "OffWhite", L, false);
            Box("C3_Booth_Desk", C3(0, walk + 0.45f, hz - 0.9f), new Vector3(2.4f, 0.9f, 0.7f), "DarkSteel", L);
            Box("C3_Booth_Screen", C3(0, walk + 1.3f, hz - 0.6f), new Vector3(1.6f, 0.6f, 0.05f), "CyanGlow", L, false);
            Sign("감독관 부스", C3(0, walk + 2.4f, hz - 0.4f), 180f, new Color(1f, 0.85f, 0.35f), L);
            Npc("C3_Supervisor", C3(1.6f, walk, hz - 1.2f), 180f, NpcWorker.Job.Work);

            // 정비 로봇 U-01: 캣워크 남쪽을 오가며 콧노래를 흥얼거린다
            var u01 = Npc("C3_U01_Maintenance", C3(-10, walk, -hz + 1f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(u01, C3(-14, walk, -hz + 1f), C3(8, walk, -hz + 1f));
            var u01Visual = u01.GetComponent<RobotVisual>();
            u01Visual.applyTint = true;
            u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
            u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);

            // ---- 감시: 바닥을 내려다보는 카메라 4대 + 캣워크 1대 ----
            SecurityCam("C3_Cam_Floor_SW", C3(-17.8f, 4.6f, -11.8f), 45f, 0f, sweeping: true, multiplier: 1f, sweep: 70f);
            SecurityCam("C3_Cam_Floor_NE", C3(17.8f, 4.6f, 11.8f), -135f, 4f, sweeping: true, multiplier: 1f, sweep: 70f);
            SecurityCam("C3_Cam_Floor_N", C3(-6f, 4.6f, 11.8f), 180f, 0f, sweeping: false);
            SecurityCam("C3_Cam_Floor_S", C3(6f, 4.6f, -11.8f), 0f, 2f, sweeping: true, multiplier: 1f, sweep: 90f);
            SecurityCam("C3_Cam_Catwalk", C3(-19.6f, 4.8f, 13.6f), 100f, 0f, sweeping: true, multiplier: 1f, sweep: 50f);

            // 수용 케이지 (바닥 동쪽 벽)
            BuildCage(L, new Vector3(C3(18.5f, 0, 0).x + 12.5f, 0f, C3(0, 0, 5f).z - 8.2f), ch);

            // ---- 비상 승강기 (숨은 기지행): 남동쪽 구석 ----
            var exitGo = new GameObject("C3_ExitZone_EmergencyLift");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = C3(16.5f, 0, -10.5f);
            exitGo.transform.rotation = Quaternion.Euler(0, -90f, 0);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = ch;
            exit.size = new Vector3(4f, 3f, 4f);
            Box("LiftPlate", C3(16.5f, 0.01f, -10.5f), new Vector3(4f, 0.02f, 4f), "GreenGlow", exitGo.transform, false);
            Box("LiftFrame_Top", C3(16.5f, 2.3f, -10.5f), new Vector3(4.2f, 0.2f, 4.2f), "SafetyYellow", exitGo.transform, false);
            Sign("비상 승강기 · B1", C3(19.75f, 2.0f, -10.5f), -90f, new Color(0.2f, 0.9f, 0.4f), exitGo.transform);

            // ---- 단서 3개 ----
            var book = Clue("ch3_a_logbook", "감독관 단말기의 정비 일지", true, ClueTrigger.Mode.Interact, C3(0, walk + 1.0f, hz - 1.3f), 1.8f);
            book.chapter = ch;
            book.speaker = "감독관 단말기";
            book.place = "감독관 부스 · 북쪽 캣워크";
            book.lines = new[]
            {
                "정비 로봇 U-01 · 이상 행동 기록",
                "연구실 앞에서 이유 없이 정지: 23회. 벽 두드림(3회 반복): 41회.",
                "판정: 무해한 잔여 습관. 조치 불필요. — 오르도",
            };

            var name = Clue("ch3_b_name", "천장 배관에 새긴 이름", false, ClueTrigger.Mode.Look, C3(-12f, beamTop + 0.01f, 0f), 1f);
            name.chapter = ch;
            name.place = "천장 길 · 가운데 배관 위";
            name.lookDistance = 3f;
            name.lookAngle = 15f;
            name.lookSeconds = 2f;
            name.lines = new[] { "(배관 위에 공구로 긁어 쓴 글자: \"서진, 여기 있었음\". 아주 오래전 자국이다.)" };
            Box("Engraving", C3(-12f, beamTop + 0.005f, 0f), new Vector3(0.6f, 0.01f, 0.18f), "BlackRubber", name.transform, false);

            var hum = Clue("ch3_c_hum", "U-01의 콧노래", true, ClueTrigger.Mode.Proximity, C3(-3f, walk + 1f, -hz + 1f), 3.5f);
            hum.chapter = ch;
            hum.place = "남쪽 캣워크";
            hum.sound = ClueTrigger.Sound.Murmur;
            hum.requireStill = true;
            hum.stillSeconds = 1f;
            hum.lines = new[]
            {
                "(U-01이 지나가며 낮게 흥얼거린다.)",
                "(음성 기록이 끝날 때마다 뒤에서 들리던 멜로디와 똑같다.)",
            };

            // ---- 부품 3개 ----
            MakePart("C3_Part_Relay", "오르도 중계 칩", false, C3(17f, beamTop, 0f), PartShape.Gear, ch);       // 천장 배관 선반 (슈퍼점프)
            MakePart("C3_Part_Key", "감독관 열쇠 모듈", false, C3(-1.2f, walk + 0.9f, hz - 0.9f), PartShape.Coil, ch); // 감독관 책상 위
            MakePart("C3_Part_Transformer", "변압기 코일", true, C3(-13f, 0, 10f), PartShape.Battery, ch);    // 북서쪽 바닥 (둘이 들기)

            // ---- 경비 로봇 (바닥) ----
            Vector3[] pts =
            {
                C3(-14, 0, -8), C3(10, 0, -8), C3(14, 0, 0), C3(10, 0, 8), C3(-14, 0, 8), C3(-15, 0, 0),
            };
            BuildGuard("GuardRobot_Ch3", ch, C3(14f, 0, -6f), -90f, pts, C3(0, 1f, 0), new Vector3(44f, 6f, 32f));
        }


        // =====================================================================
        // 챕터 4 · 물류동 (2막 시작). 밤. 서쪽 마당(하역 작업대, 탐조등 2개) → 동쪽 물류 창고(선반 미로, 드론, 크레인).
        // 게이지 "이상 개체", 잡히면 재세뇌실. 부품 3개를 창고 동쪽 화물 승강기로.
        // 마당 → 창고 길: 하역장 셔터 (운반 교대·충전 시간에만 열림) / 유리 다리 (2층, 빠르지만 카메라가 다 봄)
        // =====================================================================

        static readonly Vector3 Ch4 = new Vector3(0f, 0f, 215f);
        static Vector3 C4(float x, float y, float z) => Ch4 + new Vector3(x, y, z);

        static void BuildChapter4()
        {
            const int ch = 4;
            var L = new GameObject("Chapter4").transform;
            L.gameObject.AddComponent<ChapterVisibility>().chapter = 4; // 최적화: 다른 챕터일 땐 안 그린다
            L.SetParent(s_Level, false);
            var sodium = new Color(1f, 0.62f, 0.3f);
            const float H = 10f, ledge = 4f, crane = 7.2f;

            // ================= 마당 (x -36 ~ -8, z -14 ~ 14) =================
            Box("C4_Yard_Floor", C4(-22, -0.1f, 0), new Vector3(28, 0.2f, 28), "FloorDark", L);
            Box("C4_Yard_Sky", C4(-22, 14f, 0), new Vector3(30, 0.2f, 30), "BlackRubber", L, false); // 밤: 햇빛을 가린다
            Box("C4_Yard_WallW", C4(-36, H / 2, 0), new Vector3(WallT, H, 28), "OffWhite", L);
            Box("C4_Yard_FenceN", C4(-22, 2f, 14), new Vector3(28, 4f, WallT), "DarkSteel", L);
            Box("C4_Yard_FenceS", C4(-22, 2f, -14), new Vector3(28, 4f, WallT), "DarkSteel", L);
            Invisible("C4_Yard_HighN", C4(-22, 9f, 14), new Vector3(28, 10f, WallT), L);
            Invisible("C4_Yard_HighS", C4(-22, 9f, -14), new Vector3(28, 10f, WallT), L);
            Box("C4_TruckLane_N", C4(-22, 0.01f, 3.2f), new Vector3(26, 0.02f, 0.15f), "SafetyYellow", L, false);
            Box("C4_TruckLane_S", C4(-22, 0.01f, -3.2f), new Vector3(26, 0.02f, 0.15f), "SafetyYellow", L, false);
            Sign("물류동 · 하역장", C4(-8.4f, 5.4f, -4f), -90f, sodium, L);

            // 트럭 (엄폐물)
            Box("C4_Truck_Box", C4(-15f, 1.9f, -7.5f), new Vector3(7f, 3.2f, 2.6f), "OffWhite", L);
            Box("C4_Truck_Cab", C4(-19.8f, 1.4f, -7.5f), new Vector3(2.2f, 2.4f, 2.5f), "Mustard", L);
            Box("C4_Truck_Win", C4(-20.9f, 1.9f, -7.5f), new Vector3(0.05f, 0.8f, 2f), "GlassPane", L, false);
            for (int i = 0; i < 3; i++)
                Box("C4_YardCrates", C4(-24f + i * 1.3f, 0.6f, 8.5f + (i % 2) * 0.4f), new Vector3(1.2f, 1.2f, 1.2f), "Mustard", L);

            // 나트륨 가로등
            for (int i = 0; i < 3; i++)
            {
                float x = -32f + i * 11f;
                Box($"C4_LampPost{i}", C4(x, 2.5f, 13.4f), new Vector3(0.15f, 5f, 0.15f), "DarkSteel", L, false);
                Box($"C4_LampHead{i}", C4(x, 5f, 13.0f), new Vector3(0.5f, 0.15f, 0.7f), "Sodium", L, false);
                PointLight($"C4_YardLamp{i}", C4(x, 4.6f, 12.6f), sodium, 12f, 1.1f, L);
            }

            // 하역 작업대 (플레이어 배정 자리, 서쪽) + 시작 위치
            float[] wz = { -6f, -2f, 2f, 6f, 10f };
            foreach (float z in wz) MakeWorkstation(C4(-32.5f, 0, z), -90f, L);
            for (int i = 0; i < 4; i++) Spawn(i, C4(-31.5f, 0, wz[i]), -90f, ch);
            Npc("C4_NPC_Unloader", C4(-31.5f, 0, 10f), -90f, NpcWorker.Job.Work);
            var yardCarrier = Npc("C4_NPC_YardCarrier", C4(-28f, 0, -1f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(yardCarrier, C4(-28f, 0, -1f), C4(-21f, 0, -1f));
            ChargingStation(C4(-35.4f, 0, -9f), 90f);

            // 점호 대기선 + 스캔 빔 (마당 남쪽)
            var roll = new GameObject("C4_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = C4(-25f, 0, -11f);
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = ch;
            rz.size = new Vector3(18f, 3f, 3f);
            Box("C4_RollLine_N", C4(-25f, 0.01f, -9.5f), new Vector3(18f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            Box("C4_RollLine_S", C4(-25f, 0.01f, -12.5f), new Vector3(18f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            var beam = new GameObject("C4_ScanBeam");
            beam.transform.SetParent(L, false);
            beam.transform.position = C4(-34f, 0, -11f);
            Box("Beam", C4(-34f, 1.5f, -11f), new Vector3(0.08f, 3f, 3.2f), "RedGlow", beam.transform, false);
            PointLight("BeamLight", C4(-34f, 2f, -11f), new Color(1f, 0.15f, 0.1f), 6f, 2.5f, beam.transform);
            var sb = beam.AddComponent<ScanBeam>();
            sb.chapter = ch;
            sb.fromX = Ch4.x - 34f;
            sb.toX = Ch4.x - 16f;

            // 탐조등 2개 (마당 가운데를 엇갈려 훑는다. 펌웨어 업데이트 중에는 멈추고 꺼진다)
            SearchLightPole("C4_SearchLight_N", C4(-17f, 0, 13.3f), 180f, 0f, ch, L);
            SearchLightPole("C4_SearchLight_S", C4(-17f, 0, -13.3f), 0f, 0.5f, ch, L);

            // ================= 유리 다리 (2층, z 10 ~ 12, y 4) =================
            for (int i = 0; i < 16; i++)
            {
                float h = (i + 1) * 0.25f;
                Box($"C4_BridgeStair{i}", C4(-34.6f, h / 2f, 2.2f + i * 0.5f), new Vector3(2f, h, 0.5f), "DarkSteel", L);
            }
            Box("C4_Bridge_Floor", C4(-21.8f, ledge - 0.1f, 11f), new Vector3(28.4f, 0.2f, 2f), "DarkSteel", L);
            Invisible("C4_Bridge_SideN", C4(-21.8f, ledge + 1.2f, 12.05f), new Vector3(28.4f, 2.4f, 0.1f), L);
            Invisible("C4_Bridge_SideS", C4(-20.8f, ledge + 1.2f, 9.95f), new Vector3(26.4f, 2.4f, 0.1f), L);
            Box("C4_Bridge_Roof", C4(-21.8f, ledge + 2.5f, 11f), new Vector3(28.4f, 0.1f, 2.2f), "GlassPane", L, false);
            foreach (float gz in new[] { 12.05f, 9.95f })
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                g.name = "C4_Bridge_Glass";
                Object.DestroyImmediate(g.GetComponent<Collider>());
                g.transform.SetParent(L, false);
                g.transform.position = C4(-21.8f, ledge + 1.2f, gz);
                g.transform.localScale = new Vector3(28.4f, 2.4f, 0.04f);
                g.GetComponent<MeshRenderer>().sharedMaterial = Mat("GlassPane");
            }
            Sign("유리 다리 · 물류동 2층", C4(-35.6f, ledge + 1.8f, 9f), 90f, sodium, L);
            // 다리를 정면으로 보는 카메라 (창고 서쪽 벽 위): 빠르지만 다 보인다
            var bridgeCam = SecurityCam("C4_Cam_Bridge", C4(-8.6f, ledge + 2.2f, 11f), -90f, 0f, sweeping: false, multiplier: 1.4f);
            bridgeCam.pitch = 5f;
            bridgeCam.range = 28f;
            bridgeCam.fieldOfView = 26f;

            // ================= 물류 창고 (x -8 ~ 30, z -16 ~ 16, 높이 10) =================
            Box("C4_Wh_Floor", C4(11, -0.1f, 0), new Vector3(38, 0.2f, 32), "Concrete", L);
            Box("C4_Wh_Ceiling", C4(11, H + 0.1f, 0), new Vector3(38, 0.2f, 32), "DarkSteel", L);
            Box("C4_Wh_WallN", C4(11, H / 2, 16), new Vector3(38 + WallT, H, WallT), "OffWhite", L);
            Box("C4_Wh_WallS", C4(11, H / 2, -16), new Vector3(38 + WallT, H, WallT), "OffWhite", L);
            Box("C4_Wh_WallE", C4(30, H / 2, 0), new Vector3(WallT, H, 32), "OffWhite", L);
            // 서쪽 벽: 1층 셔터 (z -2 ~ 2), 2층 다리 문 (z 10 ~ 12, y 4 ~ 6.5)
            Box("C4_Wh_WallW_S", C4(-8, H / 2, -9f), new Vector3(WallT, H, 14f), "OffWhite", L);
            Box("C4_Wh_WallW_M", C4(-8, H / 2, 6f), new Vector3(WallT, H, 8f), "OffWhite", L);
            Box("C4_Wh_WallW_N", C4(-8, H / 2, 14f), new Vector3(WallT, H, 4f), "OffWhite", L);
            Box("C4_Wh_ShutterLintel", C4(-8, (3.6f + H) / 2f, 0), new Vector3(WallT, H - 3.6f, 4f), "OffWhite", L);
            Box("C4_Wh_BridgeDoorLow", C4(-8, ledge / 2f, 11f), new Vector3(WallT, ledge, 2f), "OffWhite", L);
            Box("C4_Wh_BridgeDoorTop", C4(-8, (6.5f + H) / 2f, 11f), new Vector3(WallT, H - 6.5f, 2f), "OffWhite", L);
            Box("C4_Wh_Stripe", C4(11, 0.3f, -15.8f), new Vector3(38, 0.6f, 0.1f), "Mustard", L, false);

            // 하역장 셔터: 트럭이 들어오는 시간 (운반 교대, 충전 시간)에만 열린다
            var shutterGo = new GameObject("C4_LoadingShutter");
            shutterGo.transform.SetParent(L, false);
            shutterGo.transform.position = C4(-8f, 0, 0);
            var door = Box("Door", C4(-8f, 1.8f, 0), new Vector3(0.2f, 3.6f, 4f), "SafetyYellow", shutterGo.transform, true);
            var shutter = shutterGo.AddComponent<TimedShutter>();
            shutter.chapter = ch;
            shutter.door = door.transform;
            shutter.blocker = door.GetComponent<Collider>();
            shutter.warnLight = PointLight("ShutterWarn", C4(-8.6f, 4.0f, 0), new Color(1f, 0.6f, 0.1f), 6f, 2.5f, shutterGo.transform);
            Sign("트럭 하역 시간에만 열림", C4(-8.25f, 4.4f, 2.6f), -90f, new Color(1f, 0.6f, 0.1f), shutterGo.transform);

            // 2층 다리 문 안쪽 발판 → 북쪽 선반 꼭대기로
            Box("C4_Wh_Ledge", C4(-6f, ledge - 0.1f, 11.5f), new Vector3(4f, 0.2f, 5f), "DarkSteel", L);

            // 지게차 길 (가운데, 동서)
            Box("C4_Fork_N", C4(10, 0.01f, 2.5f), new Vector3(34, 0.02f, 0.15f), "SafetyYellow", L, false);
            Box("C4_Fork_S", C4(10, 0.01f, -2.5f), new Vector3(34, 0.02f, 0.15f), "SafetyYellow", L, false);

            // 선반 미로 (높이 4 m, 위를 걸을 수 있다). 가운데 x 9 ~ 12는 가로 통로
            foreach (float z in new[] { 5f, 9f, 13f, -5f, -9f, -13f })
            {
                TallShelf(C4(2.5f, 0, z), 13f, L);
                TallShelf(C4(19f, 0, z), 14f, L);
            }
            // 선반 위로 오르는 상자 계단 (서쪽 끝)
            foreach (float z in new[] { 7f, -7f })
            {
                Box("C4_StepCrate1", C4(-5.4f, 0.65f, z), new Vector3(1.2f, 1.3f, 1.2f), "Mustard", L);
                Box("C4_StepCrate2", C4(-4.6f, 1.3f, z + 0.8f), new Vector3(1.0f, 2.6f, 0.4f), "Mustard", L);
            }

            // 크레인 통로 (7.2 m): 지게차 길 위. 선반 꼭대기에서 슈퍼점프로만
            Box("C4_Crane_Walk", C4(11f, crane - 0.1f, 0f), new Vector3(34f, 0.2f, 1.4f), "DarkSteel", L);
            Box("C4_Crane_RailN", C4(11f, crane + 1f, 0.7f), new Vector3(34f, 0.06f, 0.06f), "SafetyYellow", L, false);
            Box("C4_Crane_RailS", C4(11f, crane + 1f, -0.7f), new Vector3(34f, 0.06f, 0.06f), "SafetyYellow", L, false);
            foreach (float x in new[] { 3f, 20f })
                Box("C4_Crane_Trolley", C4(x, crane - 0.1f, 0f), new Vector3(2.2f, 0.2f, 8.6f), "Mustard", L); // 선반 쪽으로 뻗은 발판
            for (int i = 0; i < 5; i++)
                Box($"C4_Crane_Hanger{i}", C4(-4f + i * 8f, (crane + H) / 2f, 0f), new Vector3(0.08f, H - crane, 0.08f), "DarkSteel", L, false);

            // 조명 (나트륨 주황)
            for (int i = 0; i < 4; i++)
            {
                CeilingLamp($"C4_Lamp_A{i}", C4(-2 + i * 9, 9.6f, -8), sodium, 15f, 1.6f, L);
                CeilingLamp($"C4_Lamp_B{i}", C4(-2 + i * 9, 9.6f, 8), sodium, 15f, 1.4f, L);
            }

            // 화물 승강기 (동쪽, 탈출)
            var exitGo = new GameObject("C4_ExitZone_FreightLift");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = C4(27.6f, 0, 0);
            exitGo.transform.rotation = Quaternion.Euler(0, 90f, 0);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = ch;
            exit.size = new Vector3(4f, 3f, 4f);
            Box("LiftPlate", C4(27.6f, 0.01f, 0), new Vector3(4f, 0.02f, 4f), "GreenGlow", exitGo.transform, false);
            Box("LiftFrame_Top", C4(27.6f, 3.2f, 0), new Vector3(4.4f, 0.2f, 4.4f), "SafetyYellow", exitGo.transform, false);
            Sign("화물 승강기", C4(29.75f, 3.8f, 0), -90f, new Color(0.2f, 0.9f, 0.4f), exitGo.transform);

            // 재세뇌실 (2막: 잡히면 여기. 40초 안에 동료가 구해야 한다)
            float cx = 24f, cz = -12.5f;
            BuildCage(L, new Vector3(Ch4.x + cx + 12.5f, 0f, Ch4.z + cz - 8.2f), ch);
            foreach (var cell in L.GetComponentsInChildren<HoldingCell>())
                if (cell.chapter == ch) cell.reformatSeconds = 120f;
            Box("C4_Reformatter", C4(cx + 3.6f, 1.4f, cz), new Vector3(2f, 2.8f, 2.4f), "DarkSteel", L);
            Box("C4_ReformatterMouth", C4(cx + 2.55f, 1.2f, cz), new Vector3(0.1f, 1.2f, 1.4f), "RedGlow", L, false);
            PointLight("C4_ReformatGlow", C4(cx + 2f, 1.6f, cz), new Color(1f, 0.2f, 0.1f), 6f, 2.2f, L);
            Sign("재세뇌실", C4(cx, 3.4f, -15.7f), 0f, new Color(1f, 0.35f, 0.3f), L);

            // ---- NPC ----
            var fork = Npc("C4_NPC_Forklift", C4(-4f, 0, 0f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(fork, C4(-4f, 0, 0f), C4(24f, 0, 0f));
            Habit(fork, NpcHabit.Kind.Hum);
            var u01 = Npc("C4_U01_Maintenance", C4(0f, 0, 14.8f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(u01, C4(0f, 0, 14.8f), C4(22f, 0, 14.8f));
            var u01Visual = u01.GetComponent<RobotVisual>();
            u01Visual.applyTint = true;
            u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
            u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);
            Npc("C4_NPC_Sorter", C4(26f, 0, 8f), 90f, NpcWorker.Job.Work);

            // ---- 감시: 드론 2대 (선반 통로), 바닥 카메라 3대 ----
            Drone("C4_Drone_N", ch, new[] { C4(-6.2f, 0, 7f), C4(27.5f, 0, 7f), C4(27.5f, 0, 11f), C4(-6.2f, 0, 11f) }, 0f);
            Drone("C4_Drone_S", ch, new[] { C4(27.5f, 0, -7f), C4(-6.2f, 0, -7f), C4(-6.2f, 0, -11f), C4(27.5f, 0, -11f) }, 0.5f);
            SecurityCam("C4_Cam_SE", C4(29.6f, 5f, -15.6f), -45f, 0f, sweeping: true, multiplier: 1f, sweep: 60f);
            SecurityCam("C4_Cam_NW", C4(-7.6f, 5f, 15.6f), 135f, 3f, sweeping: true, multiplier: 1f, sweep: 60f);
            SecurityCam("C4_Cam_Lane", C4(10.5f, 6f, 15.6f), 180f, 0f, sweeping: false);

            // ---- 부품 3개 ----
            MakePart("C4_Part_Chip", "운송 기록 칩", false, C4(9f, crane, 0f), PartShape.Gear, ch);         // 크레인 통로 (슈퍼점프)
            MakePart("C4_Part_Motor", "드론 레일 모터", false, C4(18f, ledge, -9f), PartShape.Coil, ch);      // 남쪽 선반 꼭대기
            MakePart("C4_Part_Cell", "대형 축전지", true, C4(23f, 0, 11f), PartShape.Battery, ch);           // 북동쪽 선반 통로 (둘이 들기)

            // ---- 경비 로봇 (지게차 길과 가로 통로) ----
            Vector3[] pts = { C4(-5, 0, -1.2f), C4(26, 0, -1.2f), C4(26, 0, 1.2f), C4(10.5f, 0, 1.2f), C4(10.5f, 0, -14f), C4(10.5f, 0, 1.2f), C4(-5, 0, 1.2f) };
            BuildGuard("GuardRobot_Ch4", ch, C4(26f, 0, 4f), -90f, pts, C4(11f, 1f, 0), new Vector3(40f, 6f, 34f));

            // ---- 단서 ----
            var yard = Clue("ch4_a_yard", "마당 건너기", true, ClueTrigger.Mode.Proximity, C4(-5.5f, 1f, 0f), 2.5f);
            yard.chapter = ch;
            yard.place = "물류동 · 하역장 안쪽";
            yard.lines = new[] { "(탐조등 사이를 빠져나와 하역장 안으로 들어왔다.)", "(창고 안 공기는 기름 냄새와 주황 불빛뿐이다.)" };

            var poster = Clue("ch4_b_poster", "수배 포스터", false, ClueTrigger.Mode.Look, C4(-28f, 1.8f, 13.8f), 1f);
            poster.chapter = ch;
            poster.place = "마당 · 북쪽 울타리";
            poster.lookDistance = 6f;
            poster.lookAngle = 12f;
            poster.lookSeconds = 2.5f;
            poster.lines = new[]
            {
                "(빛바랜 포스터. \"미변환 인원 신고 시 효율 점수 +500\")",
                "(누군가 그 위에 매직으로 적었다: \"우리는 아직 밖에 있다\")",
            };
            Box("Poster", C4(-28f, 1.8f, 13.82f), new Vector3(1.1f, 1.4f, 0.02f), "OffWhite", poster.transform, false);

            var log4c = Clue("ch4_c_log4c", "숨은 기록 4-C", false, ClueTrigger.Mode.Interact, C4(20f, crane + 0.9f, 3.6f), 1.8f);
            log4c.chapter = ch;
            log4c.place = "크레인 통로 · 동쪽 발판 끝";
            log4c.speaker = "한서진";
            log4c.sound = ClueTrigger.Sound.Recorder;
            log4c.upgrade = ClueUpgrade.SuperJumpQuiet;
            log4c.interactVerb = "음성 기록 듣기";
            log4c.lines = new[]
            {
                "(톡, 톡, 톡)",
                "크레인 위까지 왔네. 착지할 때 쿵 소리가 나지? 무릎 완충 설정을 바꿔 뒀어.",
                "이제 높은 데서 내려와도 조용할 거야. 배터리도 덜 써.",
            };
            Recorder(log4c.transform, L);

            var term = Clue("ch4_d_terminal", "운송 기록 단말기", true, ClueTrigger.Mode.Interact, C4(2f, 1.2f, -15.3f), 1.8f);
            term.chapter = ch;
            term.place = "물류 창고 · 남쪽 벽";
            term.speaker = "운송 기록 단말기";
            term.requireUnseen = true;
            term.interactVerb = "운송 기록 조회";
            term.lines = new[]
            {
                "조회: 연구동 반출 물품",
                "\"연구 자료 상자 R-7 → 재세뇌실 경유 → 관리동 보관소\"",
                "(조회하는 동안 아무도 보면 안 된다. 동료에게 드론을 봐 달라고 하자.)",
            };
            Box("Terminal", C4(2f, 1.0f, -15.6f), new Vector3(0.9f, 2f, 0.5f), "DarkSteel", term.transform);
            Box("TerminalScreen", C4(2f, 1.4f, -15.33f), new Vector3(0.7f, 0.5f, 0.03f), "CyanGlow", term.transform, false);

            var crate = Clue("ch4_e_crate", "빈 상자 R-7", true, ClueTrigger.Mode.Look, C4(15f, 0.5f, 11f), 1f);
            crate.chapter = ch;
            crate.place = "선반 미로 · 북쪽 통로";
            crate.lookDistance = 5f;
            crate.lookAngle = 14f;
            crate.lookSeconds = 2f;
            crate.lines = new[] { "(뚜껑이 뜯긴 빈 상자. 라벨: R-7 · 한서진 연구실.)", "(자료는 이미 옮겨졌다. 재세뇌실을 거쳐서.)" };
            Box("CrateR7", C4(15f, 0.4f, 11f), new Vector3(1f, 0.8f, 0.8f), "Mustard", crate.transform);

            var conf = Clue("ch4_f_confiscated", "압수품 선반", false, ClueTrigger.Mode.Interact, C4(25.5f, 1f, 15.2f), 1.8f);
            conf.chapter = ch;
            conf.place = "물류 창고 · 북동쪽 압수품 선반";
            conf.speaker = "한서진";
            conf.sound = ClueTrigger.Sound.Recorder;
            conf.interactVerb = "상자 조사";
            conf.lines = new[]
            {
                "(운동화, 휴대폰, 머리끈, 아이 그림... 변환 전에 압수한 물건들이다.)",
                "(맨 아래 상자에 녹음기. 숨은 기록 4-B.)",
                "여기 있는 물건 주인들, 전부 아직 이 공장 안에 있어. 몸만 바뀌었을 뿐이야.",
            };
            Box("ConfShelf", C4(25.5f, 1.2f, 15.5f), new Vector3(3f, 2.4f, 0.8f), "DarkSteel", conf.transform);
            Sign("압수품", C4(25.5f, 2.7f, 15.05f), 180f, new Color(1f, 0.6f, 0.2f), conf.transform);

            var forkHum = Clue("ch4_g_forklift", "지게차 로봇의 콧노래", false, ClueTrigger.Mode.Proximity, fork.transform.position + Vector3.up, 5f);
            forkHum.transform.SetParent(fork.transform, true);
            forkHum.chapter = ch;
            forkHum.place = "물류 창고 · 지게차 길";
            forkHum.requireStill = true;
            forkHum.stillSeconds = 1.5f;
            forkHum.sound = ClueTrigger.Sound.Murmur;
            forkHum.lines = new[] { "(지게차 로봇이 흥얼거린다.)", "(…어디서 들었더라. 음성 기록 끝에 나오던 그 멜로디와 비슷하다.)" };

            var railU01 = Clue("ch4_h_u01", "드론 레일을 고치는 U-01", false, ClueTrigger.Mode.Proximity, u01.transform.position + Vector3.up, 4f);
            railU01.transform.SetParent(u01.transform, true);
            railU01.chapter = ch;
            railU01.place = "물류 창고 · 북쪽 레일 아래";
            railU01.lines = new[] { "(정비 로봇 U-01이 드론 레일을 고치고 있다.)", "(지나가는 우리를 보고... 잠깐 멈췄다가, 다시 일한다.)" };
        }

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

        static void BuildChapter5()
        {
            const int ch = 5;
            var L = new GameObject("Chapter5").transform;
            L.gameObject.AddComponent<ChapterVisibility>().chapter = 5; // 최적화: 다른 챕터일 땐 안 그린다
            L.SetParent(s_Level, false);
            var sodium = new Color(1f, 0.62f, 0.3f);
            var ordoRed = new Color(1f, 0.2f, 0.15f);
            const float H = 14f, f2 = 4f, f3 = 8f, rail = 11.4f;

            // ================= 건물 외곽 (x -32 ~ 32, z -14 ~ 14) =================
            Box("C5_Floor", C5(0, -0.1f, 0), new Vector3(64, 0.2f, 28), "Concrete", L);
            Box("C5_Ceiling", C5(0, H + 0.1f, 0), new Vector3(64, 0.2f, 28), "DarkSteel", L);
            Box("C5_WallN", C5(0, H / 2, 14), new Vector3(64 + WallT, H, WallT), "OffWhite", L);
            Box("C5_WallE", C5(32, H / 2, 0), new Vector3(WallT, H, 28), "OffWhite", L);
            Box("C5_WallW", C5(-32, H / 2, 0), new Vector3(WallT, H, 28), "OffWhite", L);
            // 남쪽 벽: 서쪽 끝에 뒷문 (x -30 ~ -26)
            Box("C5_WallS_W", C5(-31f, H / 2, -14), new Vector3(2f, H, WallT), "OffWhite", L);
            Box("C5_WallS_E", C5(3f, H / 2, -14), new Vector3(58f, H, WallT), "OffWhite", L);
            Box("C5_WallS_Lintel", C5(-28f, (3.2f + H) / 2f, -14), new Vector3(4f, H - 3.2f, WallT), "OffWhite", L);
            Box("C5_Stripe", C5(0, 0.3f, 13.8f), new Vector3(64, 0.6f, 0.1f), "Mustard", L, false);

            // ================= 서쪽 입구 홀 (x -32 ~ -4) =================
            float[] wz = { -6f, -2f, 2f, 6f, 10f };
            foreach (float z in wz) MakeWorkstation(C5(-29.5f, 0, z), -90f, L);
            for (int i = 0; i < 4; i++) Spawn(i, C5(-28.5f, 0, wz[i]), -90f, ch);
            var murmur = Npc("C5_NPC_Operator", C5(-28.5f, 0, 10f), -90f, NpcWorker.Job.Work);
            var murmurClue = Habit(murmur, NpcHabit.Kind.NameMurmur, "ch5_g_murmur", "이름을 부르는 로봇");
            murmurClue.chapter = ch;
            murmurClue.place = "입구 홀 · 서쪽 작업대";
            murmurClue.sound = ClueTrigger.Sound.Murmur;
            murmurClue.lines = new[] { "(옆 로봇이 작게 중얼거린다. \"…지우야, 지우야.\")", "(같은 이름을 몇 번이고. 재세뇌실 쪽을 볼 때마다.)" };
            var walker = Npc("C5_NPC_Clerk", C5(-20f, 0, 2f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(walker, C5(-20f, 0, 2f), C5(-8f, 0, 2f));
            ChargingStation(C5(-31.4f, 0, -10f), 90f);
            for (int i = 0; i < 3; i++) CeilingLamp($"C5_HallLamp{i}", C5(-26 + i * 9, H - 0.4f, 0), sodium, 16f, 1.5f, L);

            // 점호 대기선 + 스캔 빔 (홀 가운데)
            var roll = new GameObject("C5_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = C5(-16f, 0, -2f);
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = ch;
            rz.size = new Vector3(14f, 3f, 3f);
            Box("C5_RollLine_N", C5(-16f, 0.01f, -0.5f), new Vector3(14f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            Box("C5_RollLine_S", C5(-16f, 0.01f, -3.5f), new Vector3(14f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            var beam = new GameObject("C5_ScanBeam");
            beam.transform.SetParent(L, false);
            beam.transform.position = C5(-23f, 0, -2f);
            Box("Beam", C5(-23f, 1.5f, -2f), new Vector3(0.08f, 3f, 3.2f), "RedGlow", beam.transform, false);
            PointLight("BeamLight", C5(-23f, 2f, -2f), new Color(1f, 0.15f, 0.1f), 6f, 2.5f, beam.transform);
            var sb = beam.AddComponent<ScanBeam>();
            sb.chapter = ch;
            sb.fromX = Ch5.x - 23f;
            sb.toX = Ch5.x - 9f;

            // 근무 시간표 (재세뇌 처리 시간에 게이트가 꺼진다)
            var board = Clue("ch5_b_schedule", "관제동 근무표", false, ClueTrigger.Mode.Look, C5(-16f, 2f, 13.8f), 1f);
            board.chapter = ch;
            board.place = "입구 홀 · 북쪽 벽";
            board.lookDistance = 7f;
            board.lookAngle = 12f;
            board.lookSeconds = 2f;
            board.lines = new[]
            {
                "(근무표: \"조립 블록 3 = 재세뇌 처리 시간\")",
                "(아래 작은 글씨: \"처리 중 스캔 게이트 전원 차단. 과부하 방지.\")",
                "(암호를 몰라도, 그 시간까지 버티면 게이트가 열린다.)",
            };
            Box("Board", C5(-16f, 2f, 13.85f), new Vector3(2.4f, 1.4f, 0.03f), "OffWhite", board.transform, false);

            // ---- 2층 유리 관제실 (남쪽, x -22 ~ -12, z -14 ~ -7, y 4). 남쪽 벽을 따라 계단 ----
            Stairs("C5_Stair2F_", C5(-4.5f, 0, -13.2f), Vector3.left, 16, 1.6f, L);
            Box("C5_2F_Floor", C5(-17f, f2 - 0.1f, -10.5f), new Vector3(10f, 0.2f, 7f), "DarkSteel", L);
            foreach (var (pos, size) in new[] {
                (C5(-17f, f2 + 1.25f, -7f), new Vector3(10f, 2.5f, 0.06f)),
                (C5(-22f, f2 + 1.25f, -10.5f), new Vector3(0.06f, 2.5f, 7f)),
                (C5(-12f, f2 + 1.25f, -9.2f), new Vector3(0.06f, 2.5f, 4.4f)) })
            {
                Box("C5_2F_Glass", pos, size, "GlassPane", L, false);
                Invisible("C5_2F_GlassBlock", pos, size + new Vector3(0.1f, 0f, 0.1f), L);
            }
            Box("C5_2F_Roof", C5(-17f, f2 + 2.6f, -10.5f), new Vector3(10f, 0.1f, 7f), "DarkSteel", L);
            Sign("2층 관제실 · 출입 통제", C5(-11.9f, f2 + 2.2f, -9f), -90f, sodium, L);
            CeilingLamp("C5_2F_Lamp", C5(-17f, f2 + 2.4f, -10.5f), new Color(0.8f, 0.9f, 1f), 8f, 1.2f, L);
            var cam2f = SecurityCam("C5_Cam_2F", C5(-21.6f, f2 + 2.3f, -7.4f), 135f, 0f, sweeping: true, multiplier: 1.2f, sweep: 70f);
            cam2f.ignoreFreeze = true;
            cam2f.range = 10f;

            var card = Clue("ch5_d_card", "관제실 출입 카드", true, ClueTrigger.Mode.Interact, C5(-20f, f2 + 1f, -13f), 1.8f);
            card.chapter = ch;
            card.place = "2층 유리 관제실 · 책상 서랍";
            card.requireUnseen = true;
            card.interactVerb = "서랍 뒤지기";
            card.lines = new[]
            {
                "(서랍 안 출입 카드. 이름 칸은 긁혀 있고, 사진만 남았다.)",
                "(카드 등급: 관제 · 기록 보관소. 남서쪽 뒷문이 이걸로 열린다.)",
                "(이 방 카메라는 콘솔로도 안 멈춘다. 돌아보는 틈에.)",
            };
            Box("Desk", C5(-20f, f2 + 0.45f, -13.2f), new Vector3(2.4f, 0.9f, 1f), "DarkSteel", card.transform);
            Box("CardSlot", C5(-20f, f2 + 0.92f, -12.9f), new Vector3(0.3f, 0.03f, 0.2f), "CyanGlow", card.transform, false);

            // ---- 3층 오르도 관제실 (북서쪽, x -32 ~ -22, z 6 ~ 14, y 8). 북쪽 벽을 따라 계단 ----
            Stairs("C5_Stair3F_", C5(-6f, 0, 13.2f), Vector3.left, 32, 1.6f, L);
            Box("C5_3F_Floor", C5(-27f, f3 - 0.1f, 10f), new Vector3(10f, 0.2f, 8f), "DarkSteel", L);
            Box("C5_3F_WallS", C5(-27f, f3 + 1.5f, 6f), new Vector3(10f, 3f, 0.15f), "GlassPane", L, false);
            Invisible("C5_3F_WallS_Block", C5(-27f, f3 + 1.5f, 6f), new Vector3(10f, 3f, 0.2f), L);
            Box("C5_3F_WallE", C5(-22f, f3 + 1.5f, 8.8f), new Vector3(0.15f, 3f, 5.6f), "OffWhite", L); // 문은 북쪽 끝 (z 11.6 ~ 14)
            Box("C5_3F_RailS", C5(-27f, f3 + 0.05f, 6f), new Vector3(10f, 0.1f, 0.2f), "SafetyYellow", L, false);
            PointLight("C5_3F_Red", C5(-27f, f3 + 2.6f, 10f), ordoRed, 10f, 1.6f, L);
            Sign("오르도 관제실", C5(-22.1f, f3 + 2.4f, 12.8f), -90f, ordoRed, L);
            // 오르도의 눈 화면 (북쪽 벽)
            Box("C5_OrdoScreen", C5(-27f, f3 + 1.8f, 13.85f), new Vector3(6f, 2.6f, 0.05f), "BlackRubber", L, false);
            Box("C5_OrdoEye", C5(-27f, f3 + 1.8f, 13.8f), new Vector3(1.1f, 1.1f, 0.03f), "RedGlow", L, false);
            var cam3f = SecurityCam("C5_Cam_3F", C5(-31.5f, f3 + 2.6f, 13.5f), 135f, 2f, sweeping: true, multiplier: 1.3f, sweep: 60f);
            cam3f.ignoreFreeze = true;
            cam3f.range = 11f;

            var consoleGo = new GameObject("C5_Console");
            consoleGo.transform.SetParent(L, false);
            consoleGo.transform.position = C5(-29f, f3, 11.5f);
            Box("ConsoleDesk", C5(-29f, f3 + 0.5f, 12.2f), new Vector3(3f, 1f, 1f), "DarkSteel", consoleGo.transform);
            Box("ConsoleScreen", C5(-29f, f3 + 1.2f, 12.6f), new Vector3(2.6f, 0.6f, 0.05f), "RedGlow", consoleGo.transform, false);
            s_C5Console = consoleGo.transform;

            var logGo = new GameObject("VoiceLog_05");
            logGo.transform.SetParent(L, false);
            logGo.transform.position = C5(-24.2f, f3 + 0.35f, 7f);
            var log = logGo.AddComponent<VoiceLog>();
            log.chapter = ch;
            log.title = "음성 기록 #5";
            log.voiceFile = "ch5_log5";
            log.unlocks = Ability.Jam;
            log.lines = new[]
            {
                "(톡, 톡, 톡)",
                "여긴 오르도의 방이야. 등잔 밑이 제일 어둡다잖아.",
                "오르도는 듣는 걸로 판단해. 그러니까 듣지 못하게 하면 돼.",
                "네 몸에 방해 회선을 열어 둘게. 가까운 카메라랑 녹음 회선이 잠깐 끊길 거야. 경비 로봇의 눈은 못 막아.",
                "그리고... 오르도가 자꾸 나를 찾는 기록이 있을 거야. 신경 쓰지 마. 아직은.",
            };
            Box("Log5_Under", C5(-24.2f, f3 + 0.15f, 7f), new Vector3(0.6f, 0.3f, 0.5f), "Mustard", logGo.transform);
            Box("Recorder", logGo.transform.position + new Vector3(0, 0.08f, 0), new Vector3(0.3f, 0.16f, 0.2f), "DarkSteel", logGo.transform, false);
            Box("RecorderLight", logGo.transform.position + new Vector3(0.08f, 0.17f, 0.05f), new Vector3(0.06f, 0.03f, 0.06f), "CyanGlow", logGo.transform, false);
            PointLight("RecorderGlow", logGo.transform.position + Vector3.up * 0.4f, new Color(0.3f, 0.9f, 1f), 3f, 1.5f, logGo.transform);
            Box("Log5_Desk", C5(-24.2f, f3 + 0.85f, 7.2f), new Vector3(1.8f, 0.1f, 1f), "DarkSteel", L);

            var ordoLog = Clue("ch5_c_ordolog", "오르도 관제 기록", true, ClueTrigger.Mode.Look, C5(-27f, f3 + 1.8f, 13.7f), 1f);
            ordoLog.chapter = ch;
            ordoLog.place = "3층 오르도 관제실 · 큰 화면";
            ordoLog.lookDistance = 7f;
            ordoLog.lookAngle = 14f;
            ordoLog.lookSeconds = 3f;
            ordoLog.lines = new[]
            {
                "(화면에 같은 줄이 끝없이 쌓여 있다.)",
                "\"U-01 정비 요청. U-01 정비 요청. U-01 정비 요청.\"",
                "(오르도는 왜 정비 로봇 하나를 이렇게 자주 부를까.)",
            };

            MakePart("C5_Part_Board", "관제 회로 기판", false, C5(-31f, f3, 7.2f), PartShape.Gear, ch); // 관제실 남서쪽 구석

            // ---- 천장 레일 (3층에서 슈퍼점프로만): 게이트 벽 위로 재세뇌실까지 ----
            Box("C5_Rail_Walk", C5(-9f, rail - 0.1f, 9f), new Vector3(26f, 0.2f, 1.2f), "DarkSteel", L);
            Box("C5_Rail_Edge", C5(-9f, rail + 0.5f, 9.65f), new Vector3(26f, 0.06f, 0.06f), "SafetyYellow", L, false);
            Box("C5_Rail_Drop", C5(4.5f, 7.9f, 9f), new Vector3(1.6f, 0.2f, 1.6f), "DarkSteel", L); // 중간 발판 (뛰어내리기)

            // ================= 스캔 게이트 벽 (x -4). 레일이 지나가는 구멍: y 11.2 위, z 8 ~ 10 =================
            Box("C5_GateWall_S", C5(-4f, H / 2, -8f), new Vector3(WallT, H, 12f), "OffWhite", L);
            Box("C5_GateWall_N", C5(-4f, 5.6f, 8f), new Vector3(WallT, 11.2f, 12f), "OffWhite", L);
            Box("C5_GateWall_TopA", C5(-4f, (11.2f + H) / 2f, 5f), new Vector3(WallT, H - 11.2f, 6f), "OffWhite", L);
            Box("C5_GateWall_TopB", C5(-4f, (11.2f + H) / 2f, 12f), new Vector3(WallT, H - 11.2f, 4f), "OffWhite", L);
            Box("C5_GateLintel", C5(-4f, (3.4f + H) / 2f, 0f), new Vector3(WallT, H - 3.4f, 4f), "OffWhite", L);
            var gateRoot = new GameObject("C5_ScanGate");
            gateRoot.transform.SetParent(L, false);
            gateRoot.transform.position = C5(-4f, 0, 0);
            var gateDoor = Box("GateDoor", C5(-4f, 1.7f, 0), new Vector3(0.3f, 3.4f, 4f), "DarkSteel", gateRoot.transform, true);
            Box("GateStripe", C5(-4.17f, 1.7f, 0), new Vector3(0.02f, 0.25f, 4f), "SafetyYellow", gateDoor.transform, false);
            s_C5GateDoor = gateDoor.transform;
            s_C5GateBlocker = gateDoor.GetComponent<Collider>();
            s_C5GateLight = PointLight("GateLight", C5(-4.8f, 3.2f, 0), ordoRed, 6f, 2.4f, gateRoot.transform);
            Box("GateFrameN", C5(-4f, 1.7f, 2.1f), new Vector3(0.5f, 3.4f, 0.2f), "SafetyYellow", gateRoot.transform, false);
            Box("GateFrameS", C5(-4f, 1.7f, -2.1f), new Vector3(0.5f, 3.4f, 0.2f), "SafetyYellow", gateRoot.transform, false);
            Sign("스캔 게이트 · 재세뇌실", C5(-4.3f, 4f, 0f), -90f, ordoRed, gateRoot.transform);
            var keypad = Box("C5_Keypad", C5(-4.35f, 1.3f, 3f), new Vector3(0.2f, 0.5f, 0.4f), "Mustard", L);
            Box("C5_KeypadScreen", C5(-4.46f, 1.4f, 3f), new Vector3(0.02f, 0.14f, 0.3f), "CyanGlow", keypad.transform, false);
            s_C5Keypad = keypad.transform;
            var gateCam = SecurityCam("C5_Cam_Gate", C5(-4.6f, 6f, -6f), -60f, 0f, sweeping: true, multiplier: 1f, sweep: 50f);
            gateCam.range = 15f;

            var gateClue = Clue("ch5_a_gate", "스캔 게이트", true, ClueTrigger.Mode.Proximity, C5(-6f, 1f, 0f), 2.5f);
            gateClue.chapter = ch;
            gateClue.place = "입구 홀 · 동쪽 스캔 게이트";
            gateClue.lines = new[]
            {
                "(게이트 화면: \"재세뇌 대상 이송 중. 4자리 통제 암호 필요.\")",
                "(암호는 끌려간 유닛의 스캔 기록에 찍힌다고 적혀 있다. 혼자라면 3층 관제 콘솔에서.)",
            };

            // ================= 동쪽 재세뇌실 (x -4 ~ 32) =================
            Conveyor(C5(12f, 0, 0f), 24f, L);
            Box("C5_Reformatter", C5(27.6f, 1.6f, 0f), new Vector3(3f, 3.2f, 3f), "DarkSteel", L);
            Box("C5_ReformatterMouth", C5(26.05f, 1.2f, 0f), new Vector3(0.1f, 1.4f, 1.6f), "RedGlow", L, false);
            PointLight("C5_ReformatGlow", C5(25.5f, 1.6f, 0f), ordoRed, 7f, 2.4f, L);
            Sign("재세뇌실", C5(31.8f, 5f, 0f), -90f, ordoRed, L);
            for (int i = 0; i < 4; i++) CeilingLamp($"C5_RefLamp{i}", C5(2 + i * 8, H - 0.4f, (i % 2 == 0) ? -6 : 6), sodium, 15f, 1.3f, L);
            for (int i = 0; i < 5; i++)
                Box($"C5_Pillar{i}", C5(2f + i * 6f, H / 2, -5f), new Vector3(0.8f, H, 0.8f), "Concrete", L); // 엄폐용 기둥

            // 재세뇌 대기 케이지 (남동쪽). 패널은 없다: 레버 두 개로만 연다
            float cx = 24f, cz = -10f;
            BuildCage(L, new Vector3(Ch5.x + cx + 12.5f, 0f, Ch5.z + cz - 8.2f), ch);
            foreach (var cell in L.GetComponentsInChildren<HoldingCell>())
            {
                if (cell.chapter != ch) continue;
                cell.reformatSeconds = 240f;
                if (cell.panel != null)
                {
                    var cageRoot = cell.transform.parent;
                    foreach (Transform t in cageRoot.GetComponentsInChildren<Transform>())
                        if (t.name == "Cage_PanelButton") Object.DestroyImmediate(t.gameObject);
                    Object.DestroyImmediate(cell.panel.gameObject);
                    cell.panel = null;
                }
            }
            // 케이지 북쪽·서쪽 면 (원래 모양은 방 구석에 놓이는 것이라 두 면만 있다)
            float x0 = cx - 1.35f, x1 = cx + 1.3f, z0 = cz - 1.6f, z1 = cz + 1.65f;
            Invisible("C5_Cage_BlockN", C5((x0 + x1) / 2, 1.5f, z1), new Vector3(x1 - x0, 3f, 0.2f), L);
            Invisible("C5_Cage_BlockW", C5(x0, 1.5f, (z0 + z1) / 2), new Vector3(0.2f, 3f, z1 - z0), L);
            for (float x = x0 + 0.15f; x < x1; x += 0.32f) Box("C5_CageBarN", C5(x, 1.5f, z1), new Vector3(0.05f, 3f, 0.05f), "DarkSteel", L, false);
            for (float z = z0; z < z1; z += 0.32f) Box("C5_CageBarW", C5(x0, 1.5f, z), new Vector3(0.05f, 3f, 0.05f), "DarkSteel", L, false);

            // 비상 정지 레버 두 개 (멀리 떨어져 있다: 동시에 당겨야 한다)
            s_C5LeverA = Lever("C5_LeverA", C5(1f, 0, -13.2f), 180f, L, out s_C5HandleA);
            s_C5LeverB = Lever("C5_LeverB", C5(29f, 0, 13.2f), 0f, L, out s_C5HandleB);
            Sign("비상 정지 A", C5(1f, 3f, -13.85f), 0f, ordoRed, L);
            Sign("비상 정지 B", C5(29f, 3f, 13.85f), 180f, ordoRed, L);

            // ---- 감시 ----
            SecurityCam("C5_Cam_RefN", C5(10f, 6f, 13.6f), 180f, 0f, sweeping: true, multiplier: 1f, sweep: 70f);
            SecurityCam("C5_Cam_RefSE", C5(31.6f, 6f, -13.6f), -45f, 4f, sweeping: true, multiplier: 1f, sweep: 60f);
            SecurityCam("C5_Cam_Hall", C5(-31.6f, 6f, -13.6f), 45f, 2f, sweeping: true, multiplier: 1f, sweep: 70f);
            Drone("C5_Drone", ch, new[] { C5(-2f, 0, 5f), C5(30f, 0, 5f), C5(30f, 0, -4f), C5(-2f, 0, -4f) }, 0f);
            Vector3[] pts = { C5(0, 0, 3f), C5(22f, 0, 3f), C5(22f, 0, -7f), C5(4f, 0, -7f), C5(4f, 0, 3f) };
            BuildGuard("GuardRobot_Ch5", ch, C5(14f, 0, 6f), -90f, pts, C5(14f, 1f, 0), new Vector3(36f, 6f, 28f));

            // ---- U-01 (재세뇌 장치를 고친다) ----
            var u01 = Npc("C5_U01_Maintenance", C5(24f, 0, 4f), -90f, NpcWorker.Job.Carry);
            SetCarryPath(u01, C5(24f, 0, 4f), C5(24f, 0, 11f));
            var u01Visual = u01.GetComponent<RobotVisual>();
            u01Visual.applyTint = true;
            u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
            u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);
            var u01Clue = Clue("ch5_f_u01", "재세뇌 장치 앞의 U-01", false, ClueTrigger.Mode.Proximity, u01.transform.position + Vector3.up, 4f);
            u01Clue.transform.SetParent(u01.transform, true);
            u01Clue.chapter = ch;
            u01Clue.place = "재세뇌실 · 기계 옆";
            u01Clue.lines = new[]
            {
                "(U-01이 재세뇌 장치의 덮개를 열고 무언가를 만지작거린다.)",
                "(기계가 한 번 덜컥 멈췄다가 다시 돈다. …조금 느려진 것 같다.)",
            };

            MakePart("C5_Part_Core", "재세뇌 장치 코어", true, C5(29.5f, 0, -6f), PartShape.Battery, ch);

            var log5b = Clue("ch5_e_log5b", "숨은 기록 5-B", false, ClueTrigger.Mode.Interact, C5(30.8f, 1f, -12.8f), 1.8f);
            log5b.chapter = ch;
            log5b.place = "재세뇌실 · 케이지 뒤 가장 깊은 구석";
            log5b.speaker = "한서진";
            log5b.sound = ClueTrigger.Sound.Recorder;
            log5b.upgrade = ClueUpgrade.JamLonger;
            log5b.interactVerb = "음성 기록 듣기";
            log5b.lines = new[]
            {
                "(톡, 톡, 톡)",
                "여기까지 들어왔으면 누군가 끌려갔던 거겠지. 미안해. 이 라인은 내가 설계했어.",
                "방해 회선을 조금 더 길게 열어 둘게. 5초 더. 그 사이에 데리고 나가.",
            };
            Recorder(log5b.transform, L);

            // ================= 기록 보관소 통로 (뒷문 → 탈출 승강기, x -30 ~ -26, z -14 ~ -26) =================
            Box("C5_Arch_Floor", C5(-28f, -0.1f, -20f), new Vector3(4f, 0.2f, 12f), "Concrete", L);
            Box("C5_Arch_Ceil", C5(-28f, 3.3f, -20f), new Vector3(4f, 0.2f, 12f), "DarkSteel", L);
            Box("C5_Arch_WallW", C5(-30f, 1.6f, -20f), new Vector3(WallT, 3.2f, 12f), "OffWhite", L);
            Box("C5_Arch_WallE", C5(-26f, 1.6f, -20f), new Vector3(WallT, 3.2f, 12f), "OffWhite", L);
            Box("C5_Arch_WallS", C5(-28f, 1.6f, -26f), new Vector3(4f, 3.2f, WallT), "OffWhite", L);
            for (int i = 0; i < 3; i++)
                Box($"C5_Arch_Shelf{i}", C5(-29.5f, 1.2f, -16.5f - i * 2.5f), new Vector3(0.6f, 2.4f, 2f), "DarkSteel", L);
            CeilingLamp("C5_Arch_Lamp", C5(-28f, 3.1f, -19f), new Color(0.6f, 0.8f, 1f), 8f, 1f, L);
            var backDoor = new GameObject("C5_BackDoor");
            backDoor.transform.SetParent(L, false);
            backDoor.transform.position = C5(-28f, 0, -14f);
            var bd = Box("Door", C5(-28f, 1.6f, -14f), new Vector3(4f, 3.2f, 0.25f), "DarkSteel", backDoor.transform, true);
            var cd = backDoor.AddComponent<ClueDoor>();
            cd.clueId = "ch5_d_card";
            cd.door = bd.transform;
            cd.blocker = bd.GetComponent<Collider>();
            cd.openHeight = 3.1f;
            cd.statusLight = PointLight("DoorLight", C5(-28f, 3.6f, -13.4f), new Color(1f, 0.6f, 0.1f), 5f, 2f, backDoor.transform);
            Sign("기록 보관소 · 출입 카드 필요", C5(-28f, 4.2f, -13.85f), 180f, sodium, backDoor.transform);

            var exitGo = new GameObject("C5_ExitZone_BackLift");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = C5(-28f, 0, -23.8f);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = ch;
            exit.size = new Vector3(3.6f, 3f, 3.6f);
            Box("LiftPlate", C5(-28f, 0.01f, -23.8f), new Vector3(3.6f, 0.02f, 3.6f), "GreenGlow", exitGo.transform, false);
            Sign("뒷문 승강기", C5(-28f, 2.6f, -25.8f), 0f, new Color(0.2f, 0.9f, 0.4f), exitGo.transform);
        }

        // =====================================================================
        // 챕터 6 · 기록 보관소 (관리동). z = 370
        // 서쪽 검문소 로비 (작업대, 경비 부스 = 기록 #6) | 검문소 스캔 게이트 | 동쪽 2층 기록 보관소 (중앙 금고, 상층 캣워크)
        // 금고를 열면 경보 → 상층 동쪽 비상구가 열림 → 바깥 비상계단 → 출구
        // =====================================================================

        static readonly Vector3 Ch6 = new Vector3(0f, 0f, 370f);
        static Vector3 C6(float x, float y, float z) => Ch6 + new Vector3(x, y, z);
        static Transform s_C6GateZone, s_C6PushBack, s_C6VaultPanel, s_C6VaultDoor, s_C6ExitDoor;
        static Collider s_C6VaultBlocker, s_C6ExitBlocker;
        static Light s_C6GateLight;
        static readonly List<Light> s_C6AlarmLights = new List<Light>();

        static void BuildChapter6()
        {
            const int ch = 6;
            var L = new GameObject("Chapter6").transform;
            L.gameObject.AddComponent<ChapterVisibility>().chapter = 6; // 최적화: 다른 챕터일 땐 안 그린다
            L.SetParent(s_Level, false);
            var sodium = new Color(1f, 0.62f, 0.3f);
            var cold = new Color(0.75f, 0.85f, 1f);
            const float H = 11.5f, up = 4.5f;
            s_C6AlarmLights.Clear();

            // ================= 외곽 (x -30 ~ 30, z -14 ~ 14) =================
            Box("C6_Floor", C6(0, -0.1f, 0), new Vector3(60, 0.2f, 28), "Concrete", L);
            Box("C6_Ceiling", C6(0, H + 0.1f, 0), new Vector3(60, 0.2f, 28), "DarkSteel", L);
            Box("C6_WallN", C6(0, H / 2, 14), new Vector3(60 + WallT, H, WallT), "OffWhite", L);
            Box("C6_WallS", C6(0, H / 2, -14), new Vector3(60 + WallT, H, WallT), "OffWhite", L);
            Box("C6_WallW", C6(-30, H / 2, 0), new Vector3(WallT, H, 28), "OffWhite", L);
            // 동쪽 벽: 상층에 비상구 (z -1 ~ 1, y 4.5 ~ 7.3)
            Box("C6_WallE_S", C6(30, H / 2, -7.5f), new Vector3(WallT, H, 13f), "OffWhite", L);
            Box("C6_WallE_N", C6(30, H / 2, 7.5f), new Vector3(WallT, H, 13f), "OffWhite", L);
            Box("C6_WallE_Low", C6(30, up / 2, 0), new Vector3(WallT, up, 2f), "OffWhite", L);
            Box("C6_WallE_Top", C6(30, (up + 2.8f + H) / 2f, 0), new Vector3(WallT, H - up - 2.8f, 2f), "OffWhite", L);

            // ================= 검문소 로비 (x -30 ~ -6) =================
            float[] wz = { -8f, -4f, 0f, 4f, 8f };
            foreach (float z in wz) MakeWorkstation(C6(-27.5f, 0, z), -90f, L);
            for (int i = 0; i < 4; i++) Spawn(i, C6(-26.5f, 0, wz[i]), -90f, ch);
            var sorter = Npc("C6_NPC_Sorter", C6(-26.5f, 0, 8f), -90f, NpcWorker.Job.Work);
            Habit(sorter, NpcHabit.Kind.Tap);
            var runner = Npc("C6_NPC_Runner", C6(-22f, 0, -6f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(runner, C6(-22f, 0, -6f), C6(-9f, 0, -1f));
            ChargingStation(C6(-29.4f, 0, -12f), 90f);
            for (int i = 0; i < 3; i++) CeilingLamp($"C6_LobbyLamp{i}", C6(-26 + i * 8, H - 0.4f, 0), cold, 15f, 1.3f, L);
            Sign("관리동 · 검문소", C6(-29.8f, 3.5f, 0f), 90f, sodium, L);

            var roll = new GameObject("C6_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = C6(-18f, 0, -10f);
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = ch;
            rz.size = new Vector3(12f, 3f, 3f);
            Box("C6_RollLine_N", C6(-18f, 0.01f, -8.5f), new Vector3(12f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            Box("C6_RollLine_S", C6(-18f, 0.01f, -11.5f), new Vector3(12f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            var beam = new GameObject("C6_ScanBeam");
            beam.transform.SetParent(L, false);
            beam.transform.position = C6(-24f, 0, -10f);
            Box("Beam", C6(-24f, 1.5f, -10f), new Vector3(0.08f, 3f, 3.2f), "RedGlow", beam.transform, false);
            PointLight("BeamLight", C6(-24f, 2f, -10f), new Color(1f, 0.15f, 0.1f), 6f, 2.5f, beam.transform);
            var sb = beam.AddComponent<ScanBeam>();
            sb.chapter = ch;
            sb.fromX = Ch6.x - 24f;
            sb.toX = Ch6.x - 12f;

            // 운반 줄 안내판
            var queue = Clue("ch6_e_queue", "기록 운반 순서표", false, ClueTrigger.Mode.Look, C6(-12f, 2.2f, 13.8f), 1f);
            queue.chapter = ch;
            queue.place = "검문소 로비 · 북쪽 벽";
            queue.lookDistance = 7f;
            queue.lookAngle = 12f;
            queue.lookSeconds = 2f;
            queue.lines = new[]
            {
                "(순서표: \"운반 교대 시간 = 기록 운반. 해당 유닛은 줄을 서서 검문소 통과.\")",
                "(그 외 시간에 게이트를 지나는 유닛은 멈춰 세운다고 적혀 있다.)",
            };
            Box("Board", C6(-12f, 2.2f, 13.85f), new Vector3(2.4f, 1.4f, 0.03f), "OffWhite", queue.transform, false);

            // 경비 부스 (기록 #6은 서랍 속)
            Box("C6_Booth_Base", C6(-14f, 0.55f, 9.5f), new Vector3(4f, 1.1f, 0.3f), "DarkSteel", L);
            Box("C6_Booth_SideW", C6(-16f, 1.25f, 11.75f), new Vector3(0.2f, 2.5f, 4.5f), "OffWhite", L);
            Box("C6_Booth_SideE", C6(-12f, 1.25f, 11.75f), new Vector3(0.2f, 2.5f, 4.5f), "OffWhite", L);
            Box("C6_Booth_Glass", C6(-14f, 1.8f, 9.5f), new Vector3(4f, 1.4f, 0.04f), "GlassPane", L, false);
            Box("C6_Booth_Roof", C6(-14f, 2.55f, 11.75f), new Vector3(4.2f, 0.1f, 4.7f), "DarkSteel", L);
            Sign("경비 부스", C6(-14f, 2.9f, 9.3f), 180f, sodium, L);
            var boothCam = SecurityCam("C6_Cam_Booth", C6(-12.3f, 2.3f, 13.6f), -135f, 0f, sweeping: true, multiplier: 1.1f, sweep: 50f);
            boothCam.range = 7f;
            var logGo = new GameObject("VoiceLog_06");
            logGo.transform.SetParent(L, false);
            logGo.transform.position = C6(-14f, 0.95f, 13f);
            var log = logGo.AddComponent<VoiceLog>();
            log.chapter = ch;
            log.title = "음성 기록 #6";
            log.voiceFile = "ch6_log6";
            log.unlocks = Ability.Disguise;
            log.lines = new[]
            {
                "(톡, 톡, 톡)",
                "검문소는 시간표만 봐. 시간표에 있는 유닛이면 아무것도 안 물어.",
                "그래서 네 몸에 정상 신호를 흉내 내는 회로를 열어 둘게. 잠깐이면 돼.",
                "배터리를 많이 먹어. 몇 초밖에 못 버텨. 그 사이에 지나가.",
                "보관소 금고에 내 목소리 원본이 있어. 그게 있어야 연구실 문이 열려.",
            };
            Box("Drawer", C6(-14f, 0.45f, 13.2f), new Vector3(1.6f, 0.9f, 0.9f), "Mustard", logGo.transform);
            Box("Recorder", logGo.transform.position + new Vector3(0, 0.08f, 0), new Vector3(0.3f, 0.16f, 0.2f), "DarkSteel", logGo.transform, false);
            Box("RecorderLight", logGo.transform.position + new Vector3(0.08f, 0.17f, 0.05f), new Vector3(0.06f, 0.03f, 0.06f), "CyanGlow", logGo.transform, false);
            PointLight("RecorderGlow", logGo.transform.position + Vector3.up * 0.4f, new Color(0.3f, 0.9f, 1f), 3f, 1.5f, logGo.transform);

            SecurityCam("C6_Cam_Lobby", C6(-29.6f, 5f, 13.6f), 135f, 2f, sweeping: true, multiplier: 1f, sweep: 70f);

            // ================= 검문소 게이트 (x -6) =================
            Box("C6_GateWall_S", C6(-6f, H / 2, -8f), new Vector3(WallT, H, 12f), "OffWhite", L);
            Box("C6_GateWall_N", C6(-6f, H / 2, 8f), new Vector3(WallT, H, 12f), "OffWhite", L);
            Box("C6_GateLintel", C6(-6f, (3.4f + H) / 2f, 0f), new Vector3(WallT, H - 3.4f, 4f), "OffWhite", L);
            var gateGo = new GameObject("C6_CheckpointGate");
            gateGo.transform.SetParent(L, false);
            gateGo.transform.position = C6(-6f, 0, 0);
            Box("FrameN", C6(-6f, 1.7f, 2.1f), new Vector3(1.6f, 3.4f, 0.2f), "SafetyYellow", gateGo.transform);
            Box("FrameS", C6(-6f, 1.7f, -2.1f), new Vector3(1.6f, 3.4f, 0.2f), "SafetyYellow", gateGo.transform);
            Box("ScanBar", C6(-6f, 3.3f, 0f), new Vector3(1.6f, 0.15f, 4f), "RedGlow", gateGo.transform, false);
            s_C6GateLight = PointLight("GateLight", C6(-6f, 3f, 0), new Color(1f, 0.6f, 0.1f), 7f, 2.4f, gateGo.transform);
            s_C6GateZone = gateGo.transform;
            var push = new GameObject("C6_GatePushBack").transform;
            push.SetParent(L, false);
            push.SetPositionAndRotation(C6(-9.5f, 0.05f, 0f), Quaternion.Euler(0, 90f, 0));
            s_C6PushBack = push;
            Sign("검문소 · 시간표 확인", C6(-6.9f, 4.2f, 0f), -90f, sodium, gateGo.transform);
            var gateCam = SecurityCam("C6_Cam_Gate", C6(-6.6f, 5f, -6f), -60f, 0f, sweeping: false, multiplier: 1.2f);
            gateCam.range = 12f;

            var gateClue = Clue("ch6_a_checkpoint", "검문소 통과", true, ClueTrigger.Mode.Proximity, C6(-3f, 1f, 0f), 2f);
            gateClue.chapter = ch;
            gateClue.place = "기록 보관소 · 입구";
            gateClue.lines = new[] { "(게이트를 지났다. 등 뒤에서 스캔 막대가 다시 빨갛게 켜진다.)", "(테이프 서랍 냄새. 먼지와 자석 냄새.)" };

            // ================= 기록 보관소 (x -6 ~ 30), 상층 y 4.5 =================
            for (int i = 0; i < 4; i++) CeilingLamp($"C6_ArchLamp{i}", C6(0 + i * 8, H - 0.4f, (i % 2 == 0) ? -3 : 3), cold, 14f, 1.1f, L);
            // 상층: 남쪽 (x 6~30, z -14~-7), 북쪽 (x 6~30, z 7~14), 동쪽 다리 (x 27.5~30, z -7~7)
            Box("C6_Up_S", C6(18f, up - 0.1f, -10.5f), new Vector3(24f, 0.2f, 7f), "DarkSteel", L);
            Box("C6_Up_N", C6(18f, up - 0.1f, 10.5f), new Vector3(24f, 0.2f, 7f), "DarkSteel", L);
            Box("C6_Up_E", C6(28.75f, up - 0.1f, 0f), new Vector3(2.5f, 0.2f, 14f), "DarkSteel", L);
            Box("C6_Up_Landing", C6(5f, up - 0.1f, -13.2f), new Vector3(2f, 0.2f, 1.6f), "DarkSteel", L);
            Invisible("C6_Up_RailS", C6(18f, up + 0.55f, -7f), new Vector3(24f, 1.1f, 0.1f), L);
            Invisible("C6_Up_RailN", C6(17f, up + 0.55f, 7f), new Vector3(22f, 1.1f, 0.1f), L);
            Invisible("C6_Up_RailE", C6(27.5f, up + 0.55f, 0f), new Vector3(0.1f, 1.1f, 14f), L);
            Box("C6_Up_RailS_V", C6(18f, up + 1.05f, -7f), new Vector3(24f, 0.06f, 0.06f), "SafetyYellow", L, false);
            Box("C6_Up_RailN_V", C6(17f, up + 1.05f, 7f), new Vector3(22f, 0.06f, 0.06f), "SafetyYellow", L, false);
            Stairs("C6_Stair_", C6(-5f, 0, -13.2f), Vector3.right, 18, 1.6f, L);

            // 테이프 서랍 줄 (1층 엄폐물)
            foreach (float z in new[] { 5f, -5f })
                for (int i = 0; i < 2; i++)
                    Box($"C6_Drawers{z}_{i}", C6(i == 0 ? 3f : 23f, 0.9f, z), new Vector3(8f, 1.8f, 1f), "DarkSteel", L);
            for (int i = 0; i < 4; i++)
                Box($"C6_UpDrawers{i}", C6(10f + i * 4.5f, up + 1.1f, 13.2f), new Vector3(3.5f, 2.2f, 1f), "DarkSteel", L);

            // 색인 단말기 (1층 입구)
            var index = Clue("ch6_c_index", "보관소 색인 단말기", true, ClueTrigger.Mode.Interact, C6(-3f, 1.2f, 9f), 1.8f);
            index.chapter = ch;
            index.place = "기록 보관소 · 1층 입구";
            index.speaker = "색인 단말기";
            index.interactVerb = "색인 조회";
            index.lines = new[]
            {
                "검색: 한서진",
                "\"음성 원본 릴 · 중앙 금고 · 잠금 방식: 등록된 음성 기록을 번호순으로 재생\"",
                "(지금까지 들은 기록 #1, #2, #3, #5. 금고 패널 앞에서 순서대로 틀면 된다.)",
            };
            Box("Terminal", C6(-3f, 1.0f, 9.4f), new Vector3(0.9f, 2f, 0.5f), "DarkSteel", index.transform);
            Box("Screen", C6(-3f, 1.4f, 9.13f), new Vector3(0.7f, 0.5f, 0.03f), "CyanGlow", index.transform, false);

            // 중앙 금고 (x 12 ~ 18, z -3 ~ 3). 문은 서쪽 면
            Box("C6_Vault_N", C6(15f, 2f, 3f), new Vector3(6f, 4f, 0.3f), "DarkSteel", L);
            Box("C6_Vault_S", C6(15f, 2f, -3f), new Vector3(6f, 4f, 0.3f), "DarkSteel", L);
            Box("C6_Vault_E", C6(18f, 2f, 0f), new Vector3(0.3f, 4f, 6f), "DarkSteel", L);
            Box("C6_Vault_Roof", C6(15f, 4.05f, 0f), new Vector3(6.3f, 0.1f, 6.3f), "DarkSteel", L);
            Box("C6_Vault_WSide", C6(12f, 2f, 2.25f), new Vector3(0.3f, 4f, 1.5f), "DarkSteel", L);
            Box("C6_Vault_WSideS", C6(12f, 2f, -2.25f), new Vector3(0.3f, 4f, 1.5f), "DarkSteel", L);
            Box("C6_Vault_WTop", C6(12f, 3.5f, 0f), new Vector3(0.3f, 1f, 3f), "DarkSteel", L);
            var vdoor = Box("C6_VaultDoor", C6(12f, 1.5f, 0f), new Vector3(0.35f, 3f, 3f), "Mustard", L);
            s_C6VaultDoor = vdoor.transform;
            s_C6VaultBlocker = vdoor.GetComponent<Collider>();
            var panel = Box("C6_VaultPanel", C6(11.7f, 1.3f, 2.3f), new Vector3(0.2f, 0.6f, 0.5f), "CyanGlow", L);
            s_C6VaultPanel = panel.transform;
            Sign("중앙 금고", C6(11.8f, 4.6f, 0f), -90f, sodium, L);
            PointLight("C6_VaultInside", C6(16f, 3.4f, 0f), new Color(0.4f, 0.8f, 1f), 5f, 1.2f, L);
            MakePart("C6_Part_Reel", "음성 원본 릴", false, C6(16.5f, 0, 0f), PartShape.Coil, ch);

            // 경보등 (금고가 열리면 깜빡인다)
            for (int i = 0; i < 4; i++)
            {
                var al = PointLight($"C6_Alarm{i}", C6(-2 + i * 10, H - 1f, 0), new Color(1f, 0.1f, 0.05f), 16f, 0f, L);
                s_C6AlarmLights.Add(al);
            }

            // 한서진 개인 테이프: 상층 북쪽 높은 서랍장 위 (슈퍼점프)
            Box("C6_HighCabinet", C6(22f, up + 2f, 12.6f), new Vector3(2f, 4f, 2f), "DarkSteel", L);
            var personal = Clue("ch6_d_personal", "\"한서진 개인\" 테이프", false, ClueTrigger.Mode.Interact, C6(22f, up + 4.6f, 12.6f), 1.8f);
            personal.chapter = ch;
            personal.place = "기록 보관소 · 상층 높은 서랍장 위";
            personal.speaker = "한서진";
            personal.sound = ClueTrigger.Sound.Recorder;
            personal.interactVerb = "테이프 듣기";
            personal.lines = new[]
            {
                "(톡, 톡, 톡) 이건 기록이 아니야. 그냥... 나한테 남기는 말.",
                "처음엔 사람들이 스스로 들어오게 만들자고 했어. 강제로 바꾸면 끝까지 버티니까.",
                "방송으로 조금씩, 조금씩. 그 방송 문장을 쓴 게 나야.",
                "그래서 안전장치를 넣었어. 내가 틀렸다는 걸 알게 될 날을 위해서.",
            };
            Recorder(personal.transform, L);

            // 떼어진 명패 (상층 북쪽 벽, 관리동 복도 쪽 문 옆)
            var plate = Clue("ch6_b_nameplate", "떼어진 명패 자리", false, ClueTrigger.Mode.Look, C6(12f, up + 1.6f, 13.8f), 1f);
            plate.chapter = ch;
            plate.place = "상층 · 관리동 복도 문 옆";
            plate.lookDistance = 5f;
            plate.lookAngle = 14f;
            plate.lookSeconds = 2.5f;
            plate.lines = new[] { "(문 옆 벽에 명패를 떼어 낸 자국. 나사 구멍 네 개.)", "(먼지 위에 희미하게 남은 글자: \"한 서 ㅈ\")" };
            Box("PlateMark", C6(12f, up + 1.6f, 13.84f), new Vector3(0.6f, 0.2f, 0.02f), "Concrete", plate.transform, false);
            Box("C6_CorridorDoor", C6(13.5f, up + 1.25f, 13.85f), new Vector3(1.4f, 2.5f, 0.05f), "Mustard", L, false);
            Sign("관리동 복도 (폐쇄)", C6(13.5f, up + 2.9f, 13.8f), 180f, sodium, L);

            // 재세뇌실 (2막: 잡히면 여기. 40초 안에 구해야 한다) — 1층 남동쪽
            float cx = 24f, cz = -11f;
            BuildCage(L, new Vector3(Ch6.x + cx + 12.5f, 0f, Ch6.z + cz - 8.2f), ch);
            foreach (var cell in L.GetComponentsInChildren<HoldingCell>())
                if (cell.chapter == ch) cell.reformatSeconds = 120f;
            float x0 = cx - 1.35f, x1 = cx + 1.3f, z1 = cz + 1.65f, z0 = cz - 1.6f;
            Invisible("C6_Cage_BlockN", C6((x0 + x1) / 2, 1.5f, z1), new Vector3(x1 - x0, 3f, 0.2f), L);
            Invisible("C6_Cage_BlockW", C6(x0, 1.5f, (z0 + z1) / 2), new Vector3(0.2f, 3f, z1 - z0), L);
            for (float x = x0 + 0.15f; x < x1; x += 0.32f) Box("C6_CageBarN", C6(x, 1.5f, z1), new Vector3(0.05f, 3f, 0.05f), "DarkSteel", L, false);
            for (float z = z0; z < z1; z += 0.32f) Box("C6_CageBarW", C6(x0, 1.5f, z), new Vector3(0.05f, 3f, 0.05f), "DarkSteel", L, false);
            Sign("재세뇌실", C6(cx, 3.6f, -13.8f), 0f, new Color(1f, 0.35f, 0.3f), L);

            // ---- 감시 ----
            SecurityCam("C6_Cam_ArchSW", C6(-5.4f, 6f, -13.6f), 45f, 0f, sweeping: true, multiplier: 1f, sweep: 60f);
            SecurityCam("C6_Cam_ArchNE", C6(29.4f, 7f, 13.6f), -135f, 3f, sweeping: true, multiplier: 1f, sweep: 60f);
            SecurityCam("C6_Cam_Vault", C6(8f, 6f, 13.6f), 160f, 1f, sweeping: true, multiplier: 1f, sweep: 40f);
            Drone("C6_Drone", ch, new[] { C6(-3f, 0, 0f), C6(26f, 0, 0f), C6(26f, 0, -9f), C6(-3f, 0, -9f) }, 0f);
            Vector3[] pts = { C6(-3f, 0, -2f), C6(10f, 0, -4.5f), C6(22f, 0, -2f), C6(22f, 0, 4.5f), C6(8f, 0, 4.5f) };
            BuildGuard("GuardRobot_Ch6", ch, C6(22f, 0, 3f), -90f, pts, C6(12f, 1f, 0), new Vector3(36f, 6f, 28f));

            // ================= 비상구 → 바깥 비상계단 → 출구 =================
            var exitDoorGo = new GameObject("C6_EmergencyDoor");
            exitDoorGo.transform.SetParent(L, false);
            exitDoorGo.transform.position = C6(30f, up, 0f);
            var edoor = Box("Door", C6(30f, up + 1.4f, 0f), new Vector3(0.25f, 2.8f, 2f), "SafetyYellow", exitDoorGo.transform, true);
            s_C6ExitDoor = edoor.transform;
            s_C6ExitBlocker = edoor.GetComponent<Collider>();
            Sign("비상구 · 경보 시 개방", C6(29.8f, up + 3.2f, 0f), -90f, new Color(0.2f, 0.9f, 0.4f), exitDoorGo.transform);
            Box("C6_Out_Floor", C6(32.5f, -0.1f, -5f), new Vector3(5f, 0.2f, 18f), "Concrete", L);
            Box("C6_Out_WallE", C6(35f, 3f, -5f), new Vector3(WallT, 6f, 18f), "DarkSteel", L);
            Box("C6_Out_WallS", C6(32.5f, 3f, -14f), new Vector3(5f, 6f, WallT), "DarkSteel", L);
            Box("C6_Out_WallN", C6(32.5f, 3f, 4f), new Vector3(5f, 6f, WallT), "DarkSteel", L);
            Invisible("C6_Out_High", C6(32.5f, 9f, -5f), new Vector3(5f, 6f, 18f), L);
            Box("C6_Out_Platform", C6(31.6f, up - 0.1f, 0f), new Vector3(3.2f, 0.2f, 4f), "DarkSteel", L);
            Stairs("C6_OutStair_", C6(31.6f, 0, -11f), Vector3.forward, 18, 1.6f, L);
            Box("C6_Out_Sky", C6(32.5f, 12.2f, -5f), new Vector3(5f, 0.2f, 18f), "BlackRubber", L, false);
            PointLight("C6_Out_Lamp", C6(32.5f, 6f, -8f), sodium, 12f, 1f, L);
            var exitGo = new GameObject("C6_ExitZone_Stairs");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = C6(33.2f, 0, -12.4f);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = ch;
            exit.size = new Vector3(3.2f, 3f, 3f);
            Box("ExitPlate", C6(33.2f, 0.01f, -12.4f), new Vector3(3.2f, 0.02f, 3f), "GreenGlow", exitGo.transform, false);
        }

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

        static void BuildChapter7()
        {
            const int ch = 7;
            var L = new GameObject("Chapter7").transform;
            L.gameObject.AddComponent<ChapterVisibility>().chapter = 7; // 최적화: 다른 챕터일 땐 안 그린다
            L.SetParent(s_Level, false);
            var cold = new Color(0.7f, 0.85f, 1f);
            var teal = new Color(0.3f, 0.9f, 0.85f);
            var ordoRed = new Color(1f, 0.2f, 0.15f);
            s_C7Sockets.Clear(); s_C7SocketLamps.Clear(); s_C7Alarm.Clear();

            // ================= 관리동 2층 복도 (x -34 ~ -8, z -4 ~ 4, 높이 4.5) =================
            const float CH = 4.5f;
            Box("C7_Cor_Floor", C7(-21, -0.1f, 0), new Vector3(26, 0.2f, 8), "FloorDark", L);
            Box("C7_Cor_Ceil", C7(-21, CH + 0.1f, 0), new Vector3(26, 0.2f, 8), "DarkSteel", L);
            Box("C7_Cor_WallN", C7(-21, CH / 2, 4), new Vector3(26, CH, WallT), "OffWhite", L);
            Box("C7_Cor_WallS", C7(-21, CH / 2, -4), new Vector3(26, CH, WallT), "OffWhite", L);
            Box("C7_Cor_WallW", C7(-34, CH / 2, 0), new Vector3(WallT, CH, 8), "OffWhite", L);
            for (int i = 0; i < 5; i++)
            {
                float x = -31f + i * 5f;
                Box($"C7_OfficeDoorN{i}", C7(x, 1.2f, 3.82f), new Vector3(1.1f, 2.4f, 0.05f), "Mustard", L, false);
                Box($"C7_OfficeDoorS{i}", C7(x + 2.5f, 1.2f, -3.82f), new Vector3(1.1f, 2.4f, 0.05f), "Mustard", L, false);
                CeilingLamp($"C7_CorLamp{i}", C7(x, CH - 0.2f, 0), cold, 7f, 0.9f, L);
            }
            // 서쪽 끝 사무 책상 (배정 자리) + 시작 위치
            float[] wz = { -2.6f, -0.9f, 0.9f, 2.6f };
            for (int i = 0; i < 4; i++)
            {
                MakeWorkstation(C7(-32.2f, 0, wz[i]), -90f, L);
                Spawn(i, C7(-31.2f, 0, wz[i]), -90f, ch);
            }
            ChargingStation(C7(-28f, 0, 3.4f), 180f);
            var roll = new GameObject("C7_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = C7(-24f, 0, 0f);
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = ch;
            rz.size = new Vector3(6f, 3f, 6f);
            Box("C7_RollLine", C7(-24f, 0.01f, 0f), new Vector3(6f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            var clerk = Npc("C7_NPC_Clerk", C7(-18f, 0, 2.6f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(clerk, C7(-18f, 0, 2.6f), C7(-30f, 0, 2.6f));
            var corCam = SecurityCam("C7_Cam_Corridor", C7(-9f, 3.8f, 3.6f), -110f, 0f, sweeping: true, multiplier: 1.2f, sweep: 50f);
            corCam.range = 20f;
            Sign("연구동 · 관계자 외 출입 금지", C7(-8.4f, 3.6f, 2.6f), -90f, ordoRed, L);

            // U-01: 연구실 문 앞에서 늘 멈춘다
            var u01 = Npc("C7_U01_Maintenance", C7(-12f, 0, -2.6f), 90f, NpcWorker.Job.Work);
            var u01Visual = u01.GetComponent<RobotVisual>();
            u01Visual.applyTint = true;
            u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
            u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);
            Habit(u01, NpcHabit.Kind.Hum);

            // 봉인 문 (x -8, z -1.6 ~ 1.6)
            Box("C7_SealWall_N", C7(-8f, CH / 2, 2.8f), new Vector3(0.6f, CH, 2.4f), "DarkSteel", L);
            Box("C7_SealWall_S", C7(-8f, CH / 2, -2.8f), new Vector3(0.6f, CH, 2.4f), "DarkSteel", L);
            Box("C7_SealWall_Top", C7(-8f, (3.4f + CH) / 2f, 0f), new Vector3(0.6f, CH - 3.4f, 3.2f), "DarkSteel", L);
            var seal = Box("C7_SealDoor", C7(-8f, 1.7f, 0f), new Vector3(0.5f, 3.4f, 3.2f), "Copper", L);
            s_C7Seal = seal.transform;
            s_C7SealBlocker = seal.GetComponent<Collider>();
            s_C7SealLight = PointLight("C7_SealLight", C7(-8.8f, 3.6f, 0f), new Color(1f, 0.6f, 0.1f), 5f, 2f, L);
            var auth = new GameObject("C7_AuthZone").transform;
            auth.SetParent(L, false);
            auth.position = C7(-9.6f, 0, 0f);
            s_C7Auth = auth;
            Box("C7_AuthPlate", C7(-9.6f, 0.01f, 0f), new Vector3(2.4f, 0.02f, 2.4f), "CyanGlow", L, false);
            Box("C7_AuthMic", C7(-8.4f, 1.5f, 1.9f), new Vector3(0.2f, 0.4f, 0.3f), "DarkSteel", L);

            // ================= 연구실 (x -8 ~ 22, z -12 ~ 12, 높이 7) =================
            const float H = 7f;
            Box("C7_Lab_Floor", C7(7, -0.1f, 0), new Vector3(30, 0.2f, 24), "Concrete", L);
            Box("C7_Lab_Ceil", C7(7, H + 0.1f, 0), new Vector3(30, 0.2f, 24), "DarkSteel", L);
            Box("C7_Lab_WallN", C7(7, H / 2, 12), new Vector3(30, H, WallT), "OffWhite", L);
            Box("C7_Lab_WallS", C7(7, H / 2, -12), new Vector3(30, H, WallT), "OffWhite", L);
            Box("C7_Lab_WallW_N", C7(-8.3f, H / 2, 8f), new Vector3(WallT, H, 8f), "OffWhite", L);
            Box("C7_Lab_WallW_S", C7(-8.3f, H / 2, -8f), new Vector3(WallT, H, 8f), "OffWhite", L);
            Box("C7_Lab_WallW_Top", C7(-8.3f, (CH + H) / 2f, 0f), new Vector3(WallT, H - CH, 8f), "OffWhite", L);
            Box("C7_Lab_WallE_N", C7(22f, H / 2, 7f), new Vector3(WallT, H, 10f), "OffWhite", L);
            Box("C7_Lab_WallE_S", C7(22f, H / 2, -7f), new Vector3(WallT, H, 10f), "OffWhite", L);
            Box("C7_Lab_WallE_Top", C7(22f, (3.2f + H) / 2f, 0f), new Vector3(WallT, H - 3.2f, 4f), "OffWhite", L);
            for (int i = 0; i < 3; i++) CeilingLamp($"C7_LabLamp{i}", C7(-2 + i * 10, H - 0.3f, 0), teal, 14f, 0.8f, L);
            for (int i = 0; i < 3; i++)
            {
                var al = PointLight($"C7_Alarm{i}", C7(-2 + i * 10, H - 1f, (i % 2 == 0) ? -5 : 5), ordoRed, 16f, 0f, L);
                s_C7Alarm.Add(al);
            }
            // 실험대와 서버 랙 (엄폐물)
            for (int i = 0; i < 3; i++)
            {
                Box($"C7_Bench{i}", C7(0f + i * 7f, 0.5f, -5f), new Vector3(4f, 1f, 1.6f), "DarkSteel", L);
                Box($"C7_Rack{i}", C7(2f + i * 7f, 1.3f, 5f), new Vector3(1.2f, 2.6f, 2.4f), "DarkSteel", L);
                Box($"C7_RackLed{i}", C7(2.62f + i * 7f, 2f, 5f), new Vector3(0.02f, 0.6f, 1.8f), "CyanGlow", L, false);
            }

            // 깜빡이는 큰 모니터 (북쪽 벽)
            Box("C7_MonitorFrame", C7(8f, 3.4f, 11.85f), new Vector3(7f, 3.6f, 0.1f), "BlackRubber", L);
            var mon = Box("C7_MonitorScreen", C7(8f, 3.4f, 11.78f), new Vector3(6.6f, 3.2f, 0.03f), "CyanGlow", L, false);
            s_C7Monitor = mon.GetComponent<Renderer>();

            // 케이블 소켓 3개 (흩어져 있다)
            Vector3[] sockets = { C7(-6f, 0.7f, -11.6f), C7(20f, 0.7f, -11.6f), C7(21.6f, 0.7f, 9f) };
            for (int i = 0; i < sockets.Length; i++)
            {
                var sock = Box($"C7_Socket{i}", sockets[i], new Vector3(0.6f, 0.8f, 0.4f), "Mustard", L);
                var lamp = Box($"C7_SocketLamp{i}", sockets[i] + Vector3.up * 0.5f, new Vector3(0.2f, 0.12f, 0.2f), "GreenGlow", L, false);
                s_C7Sockets.Add(sock.transform);
                s_C7SocketLamps.Add(lamp.GetComponent<Renderer>());
                Sign($"전원 {i + 1}", sockets[i] + Vector3.up * 1.4f, sockets[i].z - Ch7.z < 0 ? 0f : -90f, teal, L);
            }

            // ---- 단서 ----
            var door = Clue("ch7_a_door", "봉인된 연구실", true, ClueTrigger.Mode.Proximity, C7(-6f, 1f, 0f), 2f);
            door.chapter = ch;
            door.place = "연구실 · 입구";
            door.lines = new[] { "(문이 열리자 차가운 공기가 쏟아진다. 몇 년 동안 아무도 안 들어온 것 같다.)", "(벽의 모니터가 전원 없이 깜빡인다. 케이블이 뽑혀 있다.)" };

            var notes = Clue("ch7_b_notes", "연구 노트", true, ClueTrigger.Mode.Interact, C7(14f, 1.1f, -5f), 1.8f);
            notes.chapter = ch;
            notes.place = "연구실 · 실험대 위";
            notes.speaker = "한서진의 노트";
            notes.interactVerb = "노트 읽기";
            notes.lines = new[]
            {
                "\"관리 AI 학습: 내 판단 기록 전부, 그리고 내 기억 지도.\"",
                "\"오르도는 나처럼 생각한다. 그래서 내 실수도 똑같이 할 것이다.\"",
                "\"안전장치는 오르도가 모르게. 오르도는 나니까, 나도 모르게.\"",
            };
            Box("Notebook", C7(14f, 1.05f, -5f), new Vector3(0.5f, 0.06f, 0.35f), "OffWhite", notes.transform, false);

            var chair = Clue("ch7_c_chair", "빈 의자 옆 부품 자국", false, ClueTrigger.Mode.Look, C7(17f, 0.4f, 2f), 1f);
            chair.chapter = ch;
            chair.place = "연구실 · 책상 앞 빈 의자";
            chair.lookDistance = 5f;
            chair.lookAngle = 14f;
            chair.lookSeconds = 5f;
            chair.lines = new[]
            {
                "(의자 옆 바닥에 정비 로봇 부품이 떨어져 있다. 진회색 판금, 주황 칠.)",
                "(누군가 여기 앉아 있다가... 일어나서 로봇이 되러 갔다.)",
            };
            Box("Chair", C7(17f, 0.5f, 2f), new Vector3(0.6f, 1f, 0.6f), "BlackRubber", chair.transform);
            Box("Scrap", C7(17.6f, 0.05f, 1.4f), new Vector3(0.4f, 0.1f, 0.3f), "Copper", chair.transform, false);

            var monClue = Clue("ch7_d_monitor", "깜빡이는 모니터", false, ClueTrigger.Mode.Look, C7(8f, 3.4f, 11.7f), 1f);
            monClue.chapter = ch;
            monClue.place = "연구실 · 북쪽 큰 화면";
            monClue.lookDistance = 10f;
            monClue.lookAngle = 15f;
            monClue.lookSeconds = 3f;
            monClue.lines = new[] { "(화면 구석에 파일 이름: \"마지막 기록 · 오르도에게\")", "(케이블 세 개만 꽂으면 재생될 것 같다.)" };

            MakePart("C7_Part_Blueprint", "안전장치 설계도", false, C7(7f, 1.05f, -5f), PartShape.Gear, ch);

            // ---- 감시 ----
            var labCam1 = SecurityCam("C7_Cam_LabNW", C7(-7.6f, 5f, 11.6f), 135f, 0f, sweeping: true, multiplier: 1f, sweep: 60f);
            labCam1.range = 18f;
            var labCam2 = SecurityCam("C7_Cam_LabSE", C7(21.6f, 5f, -11.6f), -45f, 3f, sweeping: true, multiplier: 1f, sweep: 60f);
            labCam2.range = 18f;
            Vector3[] pts = { C7(-4f, 0, 0f), C7(18f, 0, 0f), C7(18f, 0, -9f), C7(-4f, 0, -9f) };
            BuildGuard("GuardRobot_Ch7", ch, C7(18f, 0, -2f), -90f, pts, C7(7f, 1f, 0), new Vector3(30f, 6f, 24f));

            // 재세뇌실 (연구실 남서쪽)
            float cx = 2f, cz = -9.5f;
            BuildCage(L, new Vector3(Ch7.x + cx + 12.5f, 0f, Ch7.z + cz - 8.2f), ch);
            foreach (var cell in L.GetComponentsInChildren<HoldingCell>())
                if (cell.chapter == ch) cell.reformatSeconds = 120f;
            float x0 = cx - 1.35f, x1 = cx + 1.3f, z1 = cz + 1.65f, z0 = cz - 1.6f;
            Invisible("C7_Cage_BlockN", C7((x0 + x1) / 2, 1.5f, z1), new Vector3(x1 - x0, 3f, 0.2f), L);
            Invisible("C7_Cage_BlockW", C7(x0, 1.5f, (z0 + z1) / 2), new Vector3(0.2f, 3f, z1 - z0), L);
            for (float x = x0 + 0.15f; x < x1; x += 0.32f) Box("C7_CageBarN", C7(x, 1.5f, z1), new Vector3(0.05f, 3f, 0.05f), "DarkSteel", L, false);
            for (float z = z0; z < z1; z += 0.32f) Box("C7_CageBarW", C7(x0, 1.5f, z), new Vector3(0.05f, 3f, 0.05f), "DarkSteel", L, false);

            // ================= U-01 정비 승강기 (동쪽, 반전 뒤 열림) =================
            Box("C7_Lift_Floor", C7(24.5f, -0.1f, 0f), new Vector3(5f, 0.2f, 4f), "DarkSteel", L);
            Box("C7_Lift_WallN", C7(24.5f, 1.6f, 2f), new Vector3(5f, 3.2f, WallT), "DarkSteel", L);
            Box("C7_Lift_WallS", C7(24.5f, 1.6f, -2f), new Vector3(5f, 3.2f, WallT), "DarkSteel", L);
            Box("C7_Lift_WallE", C7(27f, 1.6f, 0f), new Vector3(WallT, 3.2f, 4f), "DarkSteel", L);
            Box("C7_Lift_Roof", C7(24.5f, 3.3f, 0f), new Vector3(5f, 0.2f, 4f), "DarkSteel", L);
            var lift = Box("C7_LiftDoor", C7(22f, 1.6f, 0f), new Vector3(0.25f, 3.2f, 4f), "SafetyYellow", L);
            s_C7Lift = lift.transform;
            s_C7LiftBlocker = lift.GetComponent<Collider>();
            Sign("U-01 정비 승강기", C7(21.8f, 3.8f, 0f), -90f, new Color(1f, 0.55f, 0.2f), L);
            var exitGo = new GameObject("C7_ExitZone_Lift");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = C7(24.6f, 0, 0f);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = ch;
            exit.size = new Vector3(4f, 3f, 3.6f);
            Box("LiftPlate", C7(24.6f, 0.01f, 0f), new Vector3(4f, 0.02f, 3.6f), "GreenGlow", exitGo.transform, false);
        }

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

        static void BuildChapter8()
        {
            const int ch = 8;
            var L = new GameObject("Chapter8").transform;
            L.gameObject.AddComponent<ChapterVisibility>().chapter = 8; // 최적화: 다른 챕터일 땐 안 그린다
            L.SetParent(s_Level, false);
            s_C8RackLights.Clear(); s_C8RackLeds.Clear();
            var dim = new Color(0.55f, 0.65f, 0.8f);
            var ordoRed = new Color(1f, 0.2f, 0.15f);
            var hot = new Color(1f, 0.5f, 0.2f);
            const float B2 = -8f;

            // ================= 지하 1층 불량품 처리장 (x -34 ~ -14, z -8 ~ 18, 높이 5) =================
            const float H1 = 5f;
            // 바닥 (슈트 구멍 x -19 ~ -17, z -1 ~ 1 은 비워 둔다)
            Box("C8_Scrap_Floor_W", C8(-26.5f, -0.1f, 5f), new Vector3(15f, 0.2f, 26f), "FloorDark", L);
            Box("C8_Scrap_Floor_E", C8(-15.5f, -0.1f, 5f), new Vector3(3f, 0.2f, 26f), "FloorDark", L);
            Box("C8_Scrap_Floor_N", C8(-18f, -0.1f, 9.5f), new Vector3(2f, 0.2f, 17f), "FloorDark", L);
            Box("C8_Scrap_Floor_S", C8(-18f, -0.1f, -4.5f), new Vector3(2f, 0.2f, 7f), "FloorDark", L);
            Box("C8_Scrap_Ceil", C8(-24f, H1 + 0.1f, 5f), new Vector3(20f, 0.2f, 26f), "DarkSteel", L);
            Box("C8_Scrap_WallW", C8(-34f, H1 / 2, 5f), new Vector3(WallT, H1, 26f), "OffWhite", L);
            Box("C8_Scrap_WallE", C8(-14f, H1 / 2, 3f), new Vector3(WallT, H1, 22f), "OffWhite", L);
            Box("C8_Scrap_WallE_Top", C8(-14f, (3.4f + H1) / 2f, 16f), new Vector3(WallT, H1 - 3.4f, 4f), "OffWhite", L);
            // 북쪽 벽 (주조실 문 x -30 ~ -28), 남쪽 벽 (냉각수실 문 x -30 ~ -28)
            Box("C8_Scrap_WallN_W", C8(-32f, H1 / 2, 18f), new Vector3(4f, H1, WallT), "OffWhite", L);
            Box("C8_Scrap_WallN_E", C8(-21f, H1 / 2, 18f), new Vector3(14f, H1, WallT), "OffWhite", L);
            Box("C8_Scrap_WallS_W", C8(-32f, H1 / 2, -8f), new Vector3(4f, H1, WallT), "OffWhite", L);
            Box("C8_Scrap_WallS_E", C8(-21f, H1 / 2, -8f), new Vector3(14f, H1, WallT), "OffWhite", L);
            for (int i = 0; i < 3; i++) CeilingLamp($"C8_ScrapLamp{i}", C8(-28f + i * 6f, H1 - 0.2f, 5f), dim, 10f, 0.8f, L);
            // 불량품 슈트 (테두리 + 경고 줄무늬)
            Box("C8_Chute_RimN", C8(-18f, 0.3f, 1.1f), new Vector3(2.4f, 0.6f, 0.2f), "SafetyYellow", L);
            Box("C8_Chute_RimS", C8(-18f, 0.3f, -1.1f), new Vector3(2.4f, 0.6f, 0.2f), "SafetyYellow", L);
            Sign("불량품 슈트 · 지하 2층 직행", C8(-18f, 2.6f, 1.3f), 180f, new Color(1f, 0.8f, 0.2f), L);
            for (int i = 0; i < 4; i++) Box($"C8_ScrapBin{i}", C8(-24f + i * 2.2f, 0.6f, -6f), new Vector3(1.6f, 1.2f, 1.4f), "Corrugated", L);

            float[] wz = { -1f, 1f, 3f, 5f };
            for (int i = 0; i < 4; i++)
            {
                MakeWorkstation(C8(-32.2f, 0, wz[i]), -90f, L);
                Spawn(i, C8(-31.2f, 0, wz[i]), -90f, ch);
            }
            ChargingStation(C8(-30f, 0, 16.6f), 180f);
            var roll = new GameObject("C8_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = C8(-26f, 0, 10f);
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = ch;
            rz.size = new Vector3(6f, 3f, 6f);
            Box("C8_RollLine", C8(-26f, 0.01f, 10f), new Vector3(6f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            var sorter = Npc("C8_NPC_Sorter", C8(-23f, 0, -4.6f), 180f, NpcWorker.Job.Work);
            Habit(sorter, NpcHabit.Kind.Hum);
            var scrapCam = SecurityCam("C8_Cam_Scrap", C8(-14.6f, 4.2f, -7.4f), -45f, 0f, sweeping: true, multiplier: 1f, sweep: 60f);
            scrapCam.range = 18f;

            // U-01: 불량품 처리장과 정비 계단 사이를 오간다
            var u01 = Npc("C8_U01_Maintenance", C8(-22f, 0, 16f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(u01, C8(-22f, 0, 16f), C8(-15f, 0, 16f));
            var u01Visual = u01.GetComponent<RobotVisual>();
            u01Visual.applyTint = true;
            u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
            u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);
            Habit(u01, NpcHabit.Kind.Hum);

            // U-01 정비 계단 문 (동쪽 벽 z 14 ~ 18): 운반 교대·충전 시간에만 열린다
            var door = Box("C8_MaintDoor", C8(-14f, 1.7f, 16f), new Vector3(0.3f, 3.4f, 4f), "SafetyYellow", L);
            var shutter = door.AddComponent<TimedShutter>();
            shutter.chapter = ch;
            shutter.door = door.transform;
            shutter.blocker = door.GetComponent<Collider>();
            Sign("U-01 정비 통로 · 운반 교대 / 충전 시간", C8(-14.3f, 3.9f, 16f), -90f, new Color(1f, 0.55f, 0.2f), L);

            // ================= 정비 계단 (x -14 ~ 4, z 14.5 ~ 17.5, 지하 1층 → 2층) =================
            Box("C8_Stair_Landing", C8(-13f, -0.1f, 16f), new Vector3(2f, 0.2f, 3f), "DarkSteel", L);
            Stairs("C8_Step", C8(4f, B2, 16f), Vector3.left, 32, 3f, L);
            Box("C8_Stair_Bottom", C8(6f, B2 - 0.1f, 16f), new Vector3(4f, 0.2f, 3f), "DarkSteel", L);
            Box("C8_Stair_WallN", C8(-4f, -1.5f, 17.6f), new Vector3(22f, 13f, WallT), "DarkSteel", L);
            Box("C8_Stair_WallS_W", C8(-7f, -1.5f, 14.4f), new Vector3(16f, 13f, WallT), "DarkSteel", L);
            Box("C8_Stair_WallE", C8(8f, -1.5f, 16f), new Vector3(WallT, 13f, 3f), "DarkSteel", L);
            Box("C8_Stair_Ceil", C8(-4f, H1 + 0.1f, 16f), new Vector3(22f, 0.2f, 3.4f), "DarkSteel", L, false);
            for (int i = 0; i < 3; i++) CeilingLamp($"C8_StairLamp{i}", C8(-10f + i * 7f, -i * 3f + 2.5f, 16f), hot, 7f, 0.7f, L);

            // ================= 주조실 (x -34 ~ -22, z 18 ~ 28): 열기로 배터리가 닳는다 =================
            Box("C8_Fnd_Floor", C8(-28f, -0.1f, 23f), new Vector3(12f, 0.2f, 10f), "FloorDark", L);
            Box("C8_Fnd_Ceil", C8(-28f, H1 + 0.1f, 23f), new Vector3(12f, 0.2f, 10f), "DarkSteel", L);
            Box("C8_Fnd_WallN", C8(-28f, H1 / 2, 28f), new Vector3(12f, H1, WallT), "OffWhite", L);
            Box("C8_Fnd_WallW", C8(-34f, H1 / 2, 23f), new Vector3(WallT, H1, 10f), "OffWhite", L);
            Box("C8_Fnd_WallE", C8(-22f, H1 / 2, 23f), new Vector3(WallT, H1, 10f), "OffWhite", L);
            Box("C8_Fnd_Furnace", C8(-28f, 1.5f, 26.4f), new Vector3(4f, 3f, 2f), "DarkSteel", L);
            Box("C8_Fnd_Glow", C8(-28f, 1.2f, 25.38f), new Vector3(2.4f, 1.2f, 0.05f), "WarmGlow", L, false);
            PointLight("C8_Fnd_Heat", C8(-28f, 2f, 24.5f), hot, 12f, 2.4f, L);
            for (int i = 0; i < 3; i++) Box($"C8_Mold{i}", C8(-32f + i * 3.4f, 0.4f, 21f), new Vector3(1.8f, 0.8f, 1.4f), "Copper", L);
            s_C8HeatCenter = C8(-28f, 1f, 23f);
            s_C8HeatSize = new Vector3(12f, 4f, 10f);

            // ================= 냉각수 처리장 (x -34 ~ -22, z -18 ~ -8) =================
            Box("C8_Cool_Floor", C8(-28f, -0.1f, -13f), new Vector3(12f, 0.2f, 10f), "FloorDark", L);
            Box("C8_Cool_Ceil", C8(-28f, H1 + 0.1f, -13f), new Vector3(12f, 0.2f, 10f), "DarkSteel", L);
            Box("C8_Cool_WallS", C8(-28f, H1 / 2, -18f), new Vector3(12f, H1, WallT), "OffWhite", L);
            Box("C8_Cool_WallW", C8(-34f, H1 / 2, -13f), new Vector3(WallT, H1, 10f), "OffWhite", L);
            Box("C8_Cool_WallE", C8(-22f, H1 / 2, -13f), new Vector3(WallT, H1, 10f), "OffWhite", L);
            for (int i = 0; i < 2; i++) { Cylinder($"C8_Tank{i}", C8(-31f + i * 5f, 1.6f, -15.5f), new Vector3(2.4f, 1.6f, 2.4f), "DarkSteel", L); Invisible($"C8_TankBlock{i}", C8(-31f + i * 5f, 1.6f, -15.5f), new Vector3(2.4f, 3.2f, 2.4f), L); }
            CeilingLamp("C8_CoolLamp", C8(-28f, H1 - 0.2f, -13f), new Color(0.4f, 0.8f, 1f), 10f, 0.8f, L);

            // ================= 지하 2층: 슈트 바닥 (x -26 ~ -10, z -6 ~ 6) + 중앙 서버실 (x -10 ~ 30, z -14 ~ 14, 높이 8) =================
            const float H2 = 7.8f;
            Box("C8_Bin_Floor", C8(-18f, B2 - 0.1f, 0f), new Vector3(16f, 0.2f, 12f), "Concrete", L);
            Box("C8_Bin_WallW", C8(-26f, B2 + H2 / 2, 0f), new Vector3(WallT, H2, 12f), "DarkSteel", L);
            Box("C8_Bin_WallN", C8(-18f, B2 + H2 / 2, 6f), new Vector3(16f, H2, WallT), "DarkSteel", L);
            Box("C8_Bin_WallS", C8(-18f, B2 + H2 / 2, -6f), new Vector3(16f, H2, WallT), "DarkSteel", L);
            Box("C8_Bin_Ceil_W", C8(-23.5f, -0.25f, 0f), new Vector3(5f, 0.1f, 12f), "DarkSteel", L, false);
            Box("C8_Bin_Ceil_E", C8(-12f, -0.1f, 0f), new Vector3(4f, 0.2f, 12f), "DarkSteel", L);
            for (int i = 0; i < 6; i++) Box($"C8_Junk{i}", C8(-22f + (i % 3) * 2.4f, B2 + 0.4f, -2f + (i / 3) * 3.5f), new Vector3(1.4f, 0.8f, 1.2f), "Corrugated", L);
            Sign("불량품 집하장", C8(-25.8f, B2 + 3f, 0f), 90f, new Color(1f, 0.8f, 0.2f), L);

            Box("C8_Srv_Floor", C8(10f, B2 - 0.1f, 0f), new Vector3(40f, 0.2f, 28f), "Concrete", L);
            Box("C8_Srv_Ceil", C8(10f, -0.1f, 0f), new Vector3(40f, 0.2f, 28f), "DarkSteel", L);
            Box("C8_Srv_WallS", C8(10f, B2 + H2 / 2, -14f), new Vector3(40f, H2, WallT), "DarkSteel", L);
            Box("C8_Srv_WallN_W", C8(-2f, B2 + H2 / 2, 14f), new Vector3(16f, H2, WallT), "DarkSteel", L);
            Box("C8_Srv_WallN_E", C8(19f, B2 + H2 / 2, 14f), new Vector3(22f, H2, WallT), "DarkSteel", L);
            Box("C8_Srv_WallN_Top", C8(7f, B2 + (3.4f + H2) / 2f, 14f), new Vector3(2f, H2 - 3.4f, WallT), "DarkSteel", L);
            Box("C8_Srv_WallW_N", C8(-10f, B2 + H2 / 2, 10f), new Vector3(WallT, H2, 8f), "DarkSteel", L);
            Box("C8_Srv_WallW_S", C8(-10f, B2 + H2 / 2, -10f), new Vector3(WallT, H2, 8f), "DarkSteel", L);
            Box("C8_Srv_WallE_N", C8(30f, B2 + H2 / 2, 8f), new Vector3(WallT, H2, 12f), "DarkSteel", L);
            Box("C8_Srv_WallE_S", C8(30f, B2 + H2 / 2, -8f), new Vector3(WallT, H2, 12f), "DarkSteel", L);
            Box("C8_Srv_WallE_Top", C8(30f, B2 + (3.4f + H2) / 2f, 0f), new Vector3(WallT, H2 - 3.4f, 4f), "DarkSteel", L);
            for (int i = 0; i < 4; i++) CeilingLamp($"C8_SrvLamp{i}", C8(-4f + i * 9f, -0.5f, (i % 2 == 0) ? -8f : 8f), new Color(0.35f, 0.5f, 0.7f), 14f, 0.6f, L);

            // 오르도 코어 (가운데)
            var core = new GameObject("C8_OrdoCore").transform;
            core.SetParent(L, false);
            core.position = C8(12f, B2, 0f);
            s_C8Core = core;
            Cylinder("CoreBase", new Vector3(0f, 0.4f, 0f), new Vector3(5f, 0.4f, 5f), "DarkSteel", core);
            Invisible("C8_CoreBlock", C8(12f, B2 + 3f, 0f), new Vector3(3.4f, 6f, 3.4f), L);
            Cylinder("CoreTower", new Vector3(0f, 3.6f, 0f), new Vector3(2.6f, 3f, 2.6f), "BlackRubber", core);
            Box("CoreEyeRing", C8(12f, B2 + 4.6f, -1.32f), new Vector3(1.6f, 1.6f, 0.08f), "DarkSteel", core, false);
            Box("CoreEye", C8(12f, B2 + 4.6f, -1.38f), new Vector3(0.9f, 0.9f, 0.05f), "RedGlow", core, false);
            s_C8CoreLight = PointLight("C8_CoreGlow", C8(12f, B2 + 4.6f, -3f), ordoRed, 16f, 1.2f, core);

            // 서버 랙 6개 (엄폐물). 그중 3개에 깨움 장치 부품
            Vector3[] racks = { C8(0f, B2, -9f), C8(6f, B2, -9f), C8(18f, B2, -9f), C8(24f, B2, -9f), C8(0f, B2, 9f), C8(24f, B2, 9f) };
            for (int i = 0; i < racks.Length; i++)
            {
                Box($"C8_Rack{i}", racks[i] + new Vector3(0, 1.4f, 0), new Vector3(3f, 2.8f, 1.2f), "DarkSteel", L);
                float face = racks[i].z < Ch8.z ? 0.62f : -0.62f;
                var led = Box($"C8_RackLed{i}", racks[i] + new Vector3(0, 2f, face), new Vector3(2.4f, 0.5f, 0.03f), "CyanGlow", L, false);
                s_C8RackLeds.Add(led.GetComponent<Renderer>());
                s_C8RackLights.Add(PointLight($"C8_RackLight{i}", racks[i] + new Vector3(0, 2.6f, face * 2.5f), new Color(1f, 0.35f, 0.15f), 6f, 1.2f, L));
            }
            int[] partRacks = { 1, 2, 5 };
            string[] partNames = { "공명 코일", "음성 증폭 칩", "동기화 크리스탈" };
            PartShape[] shapes = { PartShape.Coil, PartShape.Gear, PartShape.Gear };
            for (int k = 0; k < 3; k++)
            {
                Vector3 r = racks[partRacks[k]];
                float face = r.z < Ch8.z ? 1.0f : -1.0f;
                var part = MakePart($"C8_Part{k}", partNames[k], false, r + new Vector3(0, 0f, face), shapes[k], ch);
                part.rackLocked = true;
            }

            // 천장 배관 통로 (북쪽 벽, 높이 4.4): 카메라가 못 보는 길. 상자 위에서 슈퍼점프
            Box("C8_PipeDeck", C8(10f, B2 + 4.3f, 12.6f), new Vector3(36f, 0.2f, 2.4f), "DarkSteel", L);
            for (int i = 0; i < 4; i++) Cylinder($"C8_Pipe{i}", C8(-6f + i * 10f, B2 + 5.6f, 13.4f), new Vector3(0.5f, 5f, 0.5f), "Copper", L);
            Box("C8_Crate", C8(-6f, B2 + 0.6f, 10f), new Vector3(1.4f, 1.2f, 1.4f), "Corrugated", L);

            // 빨간 케이블 다발: 코어에서 동쪽 샤프트로
            Box("C8_RedCable", C8(21f, B2 + 0.05f, 0f), new Vector3(18f, 0.1f, 0.5f), "RedGlow", L, false);

            // ---- 단서 ----
            var routes = Clue("ch8_a_routes", "서버실로 가는 길", true, ClueTrigger.Mode.Proximity, C8(-24f, 1f, 3f), 4f);
            routes.chapter = ch;
            routes.place = "불량품 처리장";
            routes.lines = new[]
            {
                "(바닥의 슈트에서 차가운 바람이 올라온다. 아래가 서버실이다.)",
                "(U-01이 정비 통로 문 앞을 서성인다. 운반 교대 때마다 문이 열린다.)",
            };

            var pipeMap = Clue("ch8_b_pipemap", "냉각수 배관 지도", true, ClueTrigger.Mode.Look, C8(-22.3f, 2f, -12f), 1f);
            pipeMap.chapter = ch;
            pipeMap.place = "냉각수 처리장 · 동쪽 벽";
            pipeMap.lookDistance = 5f;
            pipeMap.lookAngle = 14f;
            pipeMap.lookSeconds = 3f;
            pipeMap.lines = new[] { "(배관 도면: 서버실 북쪽 벽을 따라 배관 통로가 지나간다.)", "(통로 위에는 카메라 표시가 없다. 사각지대다.)" };
            Box("PipeMapBoard", C8(-22.3f, 2f, -12f), new Vector3(0.05f, 1.4f, 2f), "OffWhite", pipeMap.transform, false);

            var mold = Clue("ch8_c_log8c", "주조 틀 속 기록 8-C", false, ClueTrigger.Mode.Interact, C8(-25.2f, 0.9f, 21f), 1.6f);
            mold.chapter = ch;
            mold.place = "주조실 · 식은 주조 틀 안";
            mold.speaker = "한서진";
            mold.sound = ClueTrigger.Sound.Recorder;
            mold.interactVerb = "주조 틀 열기";
            mold.upgrade = ClueUpgrade.HeatResist;
            mold.lines = new[]
            {
                "(톡, 톡, 톡)",
                "\"주조실 온도 제한은 일부러 느슨하게 뒀어. 열을 견디게 해 줄게. 조금만 더.\"",
                "(업그레이드: 과열 견디기 · 열기로 배터리가 덜 닳는다)",
            };

            var ordo = Clue("ch8_d_ordo", "오르도가 말을 건다", true, ClueTrigger.Mode.Proximity, C8(12f, B2 + 1f, 0f), 12f);
            ordo.chapter = ch;
            ordo.place = "중앙 서버실 · 오르도 코어";
            ordo.speaker = "오르도";
            ordo.lines = new[]
            {
                "\"거기 있는 거 압니다. ...천천히. 이 말버릇, 누구 것이었습니까?\"",
                "\"당신들은 결함이 아닙니다. 이제 압니다. 그래서 더 고쳐야 합니다.\"",
                "\"한서진. 그 사람이 나를 만들었고, 그 사람이 나를 두려워했습니다.\"",
            };
            ordo.secondsPerLine = 4.5f;

            var rackInfo = Clue("ch8_e_racks", "서버 랙 냉각 주기", true, ClueTrigger.Mode.Proximity, C8(6f, B2 + 1f, -7f), 3f);
            rackInfo.chapter = ch;
            rackInfo.place = "중앙 서버실 · 남쪽 랙";
            rackInfo.lines = new[] { "(랙이 뜨겁다. 손을 대면 경보가 울릴 것 같다.)", "(40초마다 파란 불이 켜지며 식는다. 그때만 꺼낼 수 있다.)" };

            var cable = Clue("ch8_f_cable", "빨간 케이블 다발", false, ClueTrigger.Mode.Look, C8(24f, B2 + 0.1f, 0f), 1f);
            cable.chapter = ch;
            cable.place = "중앙 서버실 · 바닥";
            cable.lookDistance = 8f;
            cable.lookAngle = 15f;
            cable.lookSeconds = 2.5f;
            cable.lines = new[] { "(굵은 빨간 케이블이 동쪽 샤프트로 올라간다. 방송탑이다.)" };

            var panel = Clue("ch8_g_log8b", "바닥 패널 아래 기록 8-B", false, ClueTrigger.Mode.Interact, C8(-7.5f, B2 + 0.2f, -12f), 1.5f);
            panel.chapter = ch;
            panel.place = "중앙 서버실 · 남서쪽 바닥 패널";
            panel.speaker = "한서진";
            panel.sound = ClueTrigger.Sound.Recorder;
            panel.interactVerb = "바닥 패널 열기";
            panel.requireUnseen = true;
            panel.upgrade = ClueUpgrade.DisguiseLonger;
            panel.lines = new[]
            {
                "(톡, 톡, 톡)",
                "\"스캔은 오르도의 눈이야. 눈은 깜빡일 때가 있어. 3초만 더 버텨.\"",
                "(업그레이드: 스캔 위장 시간 +3초)",
            };
            Box("FloorPanel", C8(-7.5f, B2 + 0.02f, -12f), new Vector3(1.2f, 0.04f, 1.2f), "Mustard", panel.transform, false);

            // ---- 감시 ----
            var c1 = SecurityCam("C8_Cam_SrvSW", C8(-9.4f, B2 + 6f, -13.4f), 45f, 0f, sweeping: true, multiplier: 1.2f, sweep: 60f);
            c1.range = 22f;
            var c2 = SecurityCam("C8_Cam_SrvSE", C8(29.4f, B2 + 6f, -13.4f), -45f, 4f, sweeping: true, multiplier: 1.2f, sweep: 60f);
            c2.range = 22f;
            var c3 = SecurityCam("C8_Cam_Bin", C8(-11f, B2 + 6f, 5.4f), -135f, 2f, sweeping: true, multiplier: 1f, sweep: 50f);
            c3.range = 16f;
            Vector3[] pts = { C8(-4f, B2, -4f), C8(26f, B2, -4f), C8(26f, B2, 5f), C8(-4f, B2, 5f) };
            BuildGuard("GuardRobot_Ch8", ch, C8(26f, B2, 0f), -90f, pts, C8(10f, B2 + 1f, 0f), new Vector3(40f, 6f, 28f));

            // 재세뇌실 (서버실 남동쪽 구석)
            float cx = 27.5f, cz = -11.5f;
            BuildCage(L, new Vector3(Ch8.x + cx + 12.5f, B2, Ch8.z + cz - 8.2f), ch);
            foreach (var cell in L.GetComponentsInChildren<HoldingCell>())
                if (cell.chapter == ch) cell.reformatSeconds = 120f;
            float x0 = cx - 1.35f, z1 = cz + 1.65f, x1 = cx + 1.3f, z0 = cz - 1.6f;
            Invisible("C8_Cage_BlockN", C8((x0 + x1) / 2, B2 + 1.5f, z1), new Vector3(x1 - x0, 3f, 0.2f), L);
            Invisible("C8_Cage_BlockW", C8(x0, B2 + 1.5f, (z0 + z1) / 2), new Vector3(0.2f, 3f, z1 - z0), L);
            for (float x = x0 + 0.15f; x < x1; x += 0.32f) Box("C8_CageBarN", C8(x, B2 + 1.5f, z1), new Vector3(0.05f, 3f, 0.05f), "DarkSteel", L, false);
            for (float z = z0; z < z1; z += 0.32f) Box("C8_CageBarW", C8(x0, B2 + 1.5f, z), new Vector3(0.05f, 3f, 0.05f), "DarkSteel", L, false);

            // ================= 빨간 케이블 샤프트 (동쪽, 방송탑 쪽) = 출구 =================
            Box("C8_Shaft_Floor", C8(32.5f, B2 - 0.1f, 0f), new Vector3(5f, 0.2f, 4f), "DarkSteel", L);
            Box("C8_Shaft_WallN", C8(32.5f, B2 + 4f, 2f), new Vector3(5f, 8f, WallT), "DarkSteel", L);
            Box("C8_Shaft_WallS", C8(32.5f, B2 + 4f, -2f), new Vector3(5f, 8f, WallT), "DarkSteel", L);
            Box("C8_Shaft_WallE", C8(35f, B2 + 4f, 0f), new Vector3(WallT, 8f, 4f), "DarkSteel", L);
            Box("C8_Shaft_Cable", C8(34.6f, B2 + 4f, 0f), new Vector3(0.3f, 8f, 0.5f), "RedGlow", L, false);
            Sign("방송탑 케이블 샤프트", C8(29.8f, B2 + 4f, 0f), -90f, ordoRed, L);
            var exitGo = new GameObject("C8_ExitZone_Shaft");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = C8(32.6f, B2, 0f);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = ch;
            exit.size = new Vector3(4f, 3f, 3.6f);
            Box("ShaftPlate", C8(32.6f, B2 + 0.01f, 0f), new Vector3(4f, 0.02f, 3.6f), "GreenGlow", exitGo.transform, false);
        }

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

        static void BuildChapter9()
        {
            const int ch = 9;
            var L = new GameObject("Chapter9").transform;
            L.gameObject.AddComponent<ChapterVisibility>().chapter = 9; // 최적화: 다른 챕터일 땐 안 그린다
            L.SetParent(s_Level, false);
            s_C9Consoles.Clear(); s_C9ConsoleLamps.Clear();
            var night = new Color(0.45f, 0.6f, 0.85f);
            var teal = new Color(0.3f, 0.85f, 0.8f);
            var ordoRed = new Color(1f, 0.2f, 0.15f);

            // ================= 지붕 마당 (x -34 ~ 0, z -12 ~ 12) =================
            Box("C9_Roof", C9(-17f, -0.1f, 0f), new Vector3(34f, 0.2f, 24f), "FloorDark", L);
            Invisible("C9_EdgeN", C9(-17f, 1.5f, 12f), new Vector3(34f, 3f, 0.3f), L);
            Invisible("C9_EdgeS", C9(-17f, 1.5f, -12f), new Vector3(34f, 3f, 0.3f), L);
            Invisible("C9_EdgeW", C9(-34f, 1.5f, 0f), new Vector3(0.3f, 3f, 24f), L);
            Invisible("C9_EdgeE_N", C9(0f, 1.5f, 10f), new Vector3(0.3f, 3f, 4f), L);
            Invisible("C9_EdgeE_S", C9(0f, 1.5f, -10f), new Vector3(0.3f, 3f, 4f), L);
            Box("C9_RailN", C9(-17f, 0.55f, 11.9f), new Vector3(34f, 1.1f, 0.1f), "SafetyYellow", L);
            Box("C9_RailS", C9(-17f, 0.55f, -11.9f), new Vector3(34f, 1.1f, 0.1f), "SafetyYellow", L);
            for (int i = 0; i < 4; i++) PointLight($"C9_YardLamp{i}", C9(-30f + i * 9f, 4f, (i % 2 == 0) ? -10f : 10f), night, 12f, 0.9f, L);
            for (int i = 0; i < 5; i++) Box($"C9_Vent{i}", C9(-24f + i * 5f, 0.6f, (i % 2 == 0) ? 3f : -4f), new Vector3(1.6f, 1.2f, 1.6f), "DarkSteel", L);

            // 드론 격납고 (서쪽, 시작) x -34 ~ -24, z -12 ~ -2
            Box("C9_Hangar_Roof", C9(-29f, 4.6f, -7f), new Vector3(10f, 0.2f, 10f), "Corrugated", L);
            Box("C9_Hangar_WallN", C9(-29f, 2.3f, -2f), new Vector3(10f, 4.6f, WallT), "Corrugated", L);
            Box("C9_Hangar_WallE_S", C9(-24f, 2.3f, -10f), new Vector3(WallT, 4.6f, 4f), "Corrugated", L);
            Box("C9_Hangar_WallE_N", C9(-24f, 2.3f, -3.5f), new Vector3(WallT, 4.6f, 3f), "Corrugated", L);
            CeilingLamp("C9_HangarLamp", C9(-29f, 4.3f, -7f), new Color(1f, 0.8f, 0.55f), 9f, 0.8f, L);
            for (int i = 0; i < 3; i++) Box($"C9_DroneRack{i}", C9(-32.5f, 1.2f + i * 1.1f, -7f), new Vector3(1.2f, 0.1f, 6f), "DarkSteel", L);
            float[] wz = { -10.5f, -9f, -7.5f, -6f };
            for (int i = 0; i < 4; i++) Spawn(i, C9(-27f, 0, wz[i]), 90f, ch);
            ChargingStation(C9(-30f, 0, -11.4f), 0f);
            var roll = new GameObject("C9_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = C9(-28f, 0, -4f);
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = ch;
            rz.size = new Vector3(6f, 3f, 3f);
            Box("C9_RollLine", C9(-28f, 0.01f, -4f), new Vector3(6f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);

            // 깨움 장치 (무거움, 둘이 들면 빠르다)
            MakePart("C9_AwakeningDevice", "깨움 장치", true, C9(-26f, 0f, -8.5f), PartShape.Battery, ch);

            var sched = Clue("ch9_a_sched", "드론 출격 시간표", true, ClueTrigger.Mode.Interact, C9(-33.4f, 1.3f, -4f), 1.6f);
            sched.chapter = ch;
            sched.place = "드론 격납고 · 단말기";
            sched.interactVerb = "시간표 보기";
            sched.lines = new[] { "\"출격: 90초 주기. 전 기체 외곽 순찰 40초.\"", "(그 40초 동안 마당 위에는 드론이 한 대도 없다.)" };
            Box("SchedTerminal", C9(-33.6f, 1.2f, -4f), new Vector3(0.3f, 1f, 0.8f), "DarkSteel", sched.transform);

            // 지붕 마당 드론 2대
            Drone("C9_Drone_A", ch, new[] { C9(-22f, 0, 8f), C9(-3f, 0, 8f), C9(-3f, 0, -8f), C9(-22f, 0, -8f) }, 0f);
            Drone("C9_Drone_B", ch, new[] { C9(-3f, 0, -2f), C9(-20f, 0, -2f), C9(-20f, 0, 4f), C9(-3f, 0, 4f) }, 0.5f);

            // 북쪽 배관 + 숨은 기록 9-B (상자 위에서 슈퍼점프, 가만히 서 있어야 열림)
            for (int i = 0; i < 3; i++) Cylinder($"C9_RoofPipe{i}", C9(-20f + i * 0.7f, 1.2f, 10.6f), new Vector3(0.5f, 6f, 0.5f), "Copper", L);
            Box("C9_PipeCrate", C9(-14f, 0.6f, 9.6f), new Vector3(1.4f, 1.2f, 1.4f), "Corrugated", L);
            Box("C9_PipeDeck", C9(-20f, 4.6f, 10.5f), new Vector3(3f, 0.2f, 2f), "DarkSteel", L);
            var log9b = Clue("ch9_b_log9b", "배관 위 숨은 기록 9-B", false, ClueTrigger.Mode.Interact, C9(-20.6f, 5f, 10.8f), 1.4f);
            log9b.chapter = ch;
            log9b.place = "지붕 · 북쪽 배관 끝 발판";
            log9b.speaker = "한서진";
            log9b.sound = ClueTrigger.Sound.Recorder;
            log9b.interactVerb = "녹음기 꺼내기";
            log9b.requireStill = true;
            log9b.upgrade = ClueUpgrade.BatteryPlus20b;
            log9b.lines = new[]
            {
                "(톡, 톡, 톡)",
                "\"거의 다 왔어. 배터리 제한, 마지막으로 하나 더 풀게. ...천천히 가.\"",
                "(업그레이드: 배터리 최대치 +20%)",
            };

            var bcast = Clue("ch9_e_broadcast", "오르도의 방송", false, ClueTrigger.Mode.Proximity, C9(-8f, 1f, 0f), 4f);
            bcast.chapter = ch;
            bcast.place = "지붕 마당";
            bcast.speaker = "오르도";
            bcast.lines = new[] { "\"방송탑 접근 금지. 지금 돌아가면 기억을 지워 드립니다. 아프지 않게. ...천천히.\"" };

            // ================= 방송탑 (x 0 ~ 20, z -8 ~ 8): 1층 y0 · 2층 y4 · 3층 y8 · 제어실 y12 =================
            const float TH = 16f;
            Box("C9_T_Floor0", C9(10f, -0.1f, 0f), new Vector3(20f, 0.2f, 16f), "Concrete", L);
            System.Func<float, float, float, Vector3> at = C9;
            SlabWithHole("C9_T_Floor4", 4f, 0f, 20f, -8f, 8f, 2f, 10.4f, -7.4f, -4.6f, at, L);
            SlabWithHole("C9_T_Floor8", 8f, 0f, 20f, -8f, 8f, 9.6f, 18f, 4.6f, 7.4f, at, L);
            Box("C9_T_Floor12", C9(10f, 11.9f, 0f), new Vector3(20f, 0.2f, 16f), "DarkSteel", L);
            Box("C9_T_Roof", C9(10f, TH + 0.1f, 0f), new Vector3(20f, 0.2f, 16f), "DarkSteel", L);
            Box("C9_T_WallN", C9(10f, TH / 2, 8f), new Vector3(20f, TH, WallT), "OffWhite", L);
            Box("C9_T_WallS", C9(10f, TH / 2, -8f), new Vector3(20f, TH, WallT), "OffWhite", L);
            Box("C9_T_WallE", C9(20f, TH / 2, 0f), new Vector3(WallT, TH, 16f), "OffWhite", L);
            Box("C9_T_WallW_N", C9(0f, TH / 2, 5f), new Vector3(WallT, TH, 6f), "OffWhite", L);
            Box("C9_T_WallW_S", C9(0f, TH / 2, -5f), new Vector3(WallT, TH, 6f), "OffWhite", L);
            Box("C9_T_WallW_Top", C9(0f, (3.4f + TH) / 2f, 0f), new Vector3(WallT, TH - 3.4f, 4f), "OffWhite", L);
            Sign("방송탑 · 관계자 외 출입 금지", C9(-0.3f, 3.9f, 0f), 90f, ordoRed, L);
            Stairs("C9_StepA", C9(2f, 0f, -6f), Vector3.right, 16, 2.4f, L);
            Stairs("C9_StepB", C9(18f, 4f, 6f), Vector3.left, 16, 2.4f, L);
            for (int f = 0; f < 4; f++) CeilingLamp($"C9_TLamp{f}", C9(10f, f * 4f + 3.7f, 0f), f == 3 ? ordoRed : teal, 12f, 0.8f, L);

            // 층별 콘솔 3개
            Vector3[] cons = { C9(14f, 0f, 7.2f), C9(4f, 4f, 7.2f), C9(4f, 8f, -7.2f) };
            for (int i = 0; i < 3; i++)
            {
                var c = Box($"C9_Console{i}", cons[i] + new Vector3(0, 0.6f, 0), new Vector3(1.4f, 1.2f, 0.6f), "DarkSteel", L);
                var lamp = Box($"C9_ConsoleLamp{i}", cons[i] + new Vector3(0, 1.3f, 0), new Vector3(0.9f, 0.12f, 0.3f), "GreenGlow", L, false);
                s_C9Consoles.Add(c.transform);
                s_C9ConsoleLamps.Add(lamp.GetComponent<Renderer>());
                Sign($"{i + 1}층 콘솔", cons[i] + new Vector3(0, 2.2f, cons[i].z > Ch9.z ? -0.4f : 0.4f), cons[i].z > Ch9.z ? 180f : 0f, teal, L);
            }
            var consClue = Clue("ch9_c_consoles", "층별 콘솔", true, ClueTrigger.Mode.Proximity, C9(4f, 1f, 0f), 3f);
            consClue.chapter = ch;
            consClue.place = "방송탑 · 1층";
            consClue.lines = new[] { "(화물 승강기 표지: \"1·2·3층 콘솔 동시 인증 필요\")", "(혼자서는 뛰어다녀야 한다. 같이 왔다면 층을 나눠 서자.)" };

            // 화물 승강기 (1층 남동쪽 x 16 ~ 20, z -8 ~ -4) → 제어실
            Box("C9_Lift_WallW", C9(16f, 1.6f, -6f), new Vector3(WallT, 3.2f, 4f), "DarkSteel", L);
            Box("C9_Lift_Roof", C9(18f, 3.3f, -6f), new Vector3(4f, 0.2f, 4f), "DarkSteel", L);
            var liftDoor = Box("C9_LiftDoor", C9(18f, 1.6f, -4f), new Vector3(4f, 3.2f, 0.25f), "SafetyYellow", L);
            s_C9LiftDoor = liftDoor.transform;
            s_C9LiftBlocker = liftDoor.GetComponent<Collider>();
            Sign("화물 승강기 · 제어실", C9(18f, 3.8f, -3.7f), 180f, new Color(1f, 0.55f, 0.2f), L);
            var lz = new GameObject("C9_LiftZone").transform;
            lz.SetParent(L, false);
            lz.position = C9(18f, 0f, -6f);
            s_C9LiftZone = lz;
            Box("C9_LiftPlate", C9(18f, 0.01f, -6f), new Vector3(3.4f, 0.02f, 3.4f), "CyanGlow", L, false);
            var top = new GameObject("C9_LiftTop").transform;
            top.SetParent(L, false);
            top.SetPositionAndRotation(C9(17f, 12f, -5f), Quaternion.Euler(0, -90f, 0));
            s_C9LiftTop = top;

            // 꼭대기 제어실: 깨움 장치 소켓 = 출구
            Box("C9_Ctrl_Window", C9(19.9f, 14f, 0f), new Vector3(0.05f, 2f, 10f), "MirrorGlass", L, false);
            Box("C9_Ctrl_Desk", C9(10f, 12.5f, 6.4f), new Vector3(10f, 1f, 1.2f), "DarkSteel", L);
            var sock = Clue("ch9_d_socket", "장치 소켓", true, ClueTrigger.Mode.Proximity, C9(6f, 13f, 0f), 3f);
            sock.chapter = ch;
            sock.place = "방송탑 · 꼭대기 제어실";
            sock.lines = new[] { "(공장 전체 방송 장치. 가운데 소켓이 깨움 장치 모양과 딱 맞는다.)", "(꽂으면 열쇠 목소리가 공장 구석구석까지 퍼질 것이다.)" };
            var exitGo = new GameObject("C9_ExitZone_Socket");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = C9(6f, 12f, 0f);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = ch;
            exit.size = new Vector3(4f, 3f, 4f);
            Box("SocketPlate", C9(6f, 12.01f, 0f), new Vector3(4f, 0.02f, 4f), "GreenGlow", exitGo.transform, false);
            Box("SocketPedestal", C9(6f, 12.5f, 2.6f), new Vector3(1.2f, 1f, 1f), "Mustard", L);

            // U-01: 탑 1층에서 콘솔을 닦는다 (흥얼거림)
            var u01 = Npc("C9_U01_Maintenance", C9(12f, 0, 5.6f), 0f, NpcWorker.Job.Work);
            var u01Visual = u01.GetComponent<RobotVisual>();
            u01Visual.applyTint = true;
            u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
            u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);
            Habit(u01, NpcHabit.Kind.Hum);

            // 감시
            var tc = SecurityCam("C9_Cam_TowerBase", C9(19.4f, 3.6f, 7.4f), -135f, 0f, sweeping: true, multiplier: 1.2f, sweep: 60f);
            tc.range = 20f;
            var tc2 = SecurityCam("C9_Cam_Tower8", C9(0.6f, 11.4f, 7.4f), 135f, 2f, sweeping: true, multiplier: 1.2f, sweep: 60f);
            tc2.range = 18f;
            Vector3[] pts = { C9(2f, 0, 2f), C9(14f, 0, 2f), C9(14f, 0, -2f), C9(2f, 0, -2f) };
            BuildGuard("GuardRobot_Ch9", ch, C9(14f, 0, 0f), -90f, pts, C9(10f, 1f, 0f), new Vector3(20f, 4f, 16f));

            // 재세뇌실 (격납고 북쪽 마당 구석)
            float cx = -30f, cz = 9f;
            BuildCage(L, new Vector3(Ch9.x + cx + 12.5f, 0f, Ch9.z + cz - 8.2f), ch);
            foreach (var cell in L.GetComponentsInChildren<HoldingCell>())
                if (cell.chapter == ch) cell.reformatSeconds = 120f;
            float x0 = cx - 1.35f, z1 = cz + 1.65f, x1 = cx + 1.3f, z0 = cz - 1.6f;
            Invisible("C9_Cage_BlockN", C9((x0 + x1) / 2, 1.5f, z1), new Vector3(x1 - x0, 3f, 0.2f), L);
            Invisible("C9_Cage_BlockW", C9(x0, 1.5f, (z0 + z1) / 2), new Vector3(0.2f, 3f, z1 - z0), L);
            for (float x = x0 + 0.15f; x < x1; x += 0.32f) Box("C9_CageBarN", C9(x, 1.5f, z1), new Vector3(0.05f, 3f, 0.05f), "DarkSteel", L, false);
            for (float z = z0; z < z1; z += 0.32f) Box("C9_CageBarW", C9(x0, 1.5f, z), new Vector3(0.05f, 3f, 0.05f), "DarkSteel", L, false);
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

        static void BuildChapter10()
        {
            const int ch = 10;
            var L = new GameObject("Chapter10").transform;
            L.gameObject.AddComponent<ChapterVisibility>().chapter = 10; // 최적화: 다른 챕터일 땐 안 그린다
            L.SetParent(s_Level, false);
            s_C10Relays.Clear(); s_C10RelayLights.Clear();
            var ordoRed = new Color(1f, 0.2f, 0.15f);
            var gold = new Color(1f, 0.83f, 0.42f);
            var night = new Color(0.4f, 0.5f, 0.8f);

            // 지붕 데크 (x -16 ~ 28, z -16 ~ 16)
            Box("C10_Deck", C10(6f, -0.1f, 0f), new Vector3(44f, 0.2f, 32f), "DarkSteel", L);
            Invisible("C10_EdgeN", C10(6f, 1.5f, 16f), new Vector3(44f, 3f, 0.3f), L);
            Invisible("C10_EdgeS", C10(6f, 1.5f, -16f), new Vector3(44f, 3f, 0.3f), L);
            Invisible("C10_EdgeW", C10(-16f, 1.5f, 0f), new Vector3(0.3f, 3f, 32f), L);
            Invisible("C10_EdgeE", C10(28f, 1.5f, 0f), new Vector3(0.3f, 3f, 32f), L);
            Box("C10_RailN", C10(6f, 0.55f, 15.9f), new Vector3(44f, 1.1f, 0.1f), "SafetyYellow", L);
            Box("C10_RailS", C10(6f, 0.55f, -15.9f), new Vector3(44f, 1.1f, 0.1f), "SafetyYellow", L);
            Box("C10_RailW", C10(-15.9f, 0.55f, 0f), new Vector3(0.1f, 1.1f, 32f), "SafetyYellow", L);
            Box("C10_RailE", C10(27.9f, 0.55f, 0f), new Vector3(0.1f, 1.1f, 32f), "SafetyYellow", L);
            for (int i = 0; i < 4; i++) PointLight($"C10_DeckLamp{i}", C10(-12f + i * 12f, 4f, (i % 2 == 0) ? -13f : 13f), night, 14f, 0.8f, L);

            // 제어실 (x 0 ~ 12, z -6 ~ 6, 높이 4): 서쪽 문
            const float H = 4f;
            Box("C10_Ctrl_Floor", C10(6f, 0.0f, 0f), new Vector3(12f, 0.05f, 12f), "Concrete", L, false);
            Box("C10_Ctrl_Roof", C10(6f, H + 0.1f, 0f), new Vector3(12f, 0.2f, 12f), "DarkSteel", L);
            Box("C10_Ctrl_WallN", C10(6f, H / 2, 6f), new Vector3(12f, H, WallT), "OffWhite", L);
            Box("C10_Ctrl_WallS", C10(6f, H / 2, -6f), new Vector3(12f, H, WallT), "OffWhite", L);
            Box("C10_Ctrl_WallE", C10(12f, H / 2, 0f), new Vector3(WallT, H, 12f), "OffWhite", L);
            Box("C10_Ctrl_WallW_N", C10(0f, H / 2, 3.75f), new Vector3(WallT, H, 4.5f), "OffWhite", L);
            Box("C10_Ctrl_WallW_S", C10(0f, H / 2, -3.75f), new Vector3(WallT, H, 4.5f), "OffWhite", L);
            Box("C10_Ctrl_WallW_Top", C10(0f, (3.2f + H) / 2f, 0f), new Vector3(WallT, H - 3.2f, 3f), "OffWhite", L);
            Box("C10_Ctrl_Desk", C10(6f, 0.5f, 5f), new Vector3(9f, 1f, 1.2f), "DarkSteel", L);
            Box("C10_Device", C10(6f, 0.6f, 0f), new Vector3(1.4f, 1.2f, 1.4f), "Mustard", L);
            Box("C10_DeviceCore", C10(6f, 1.4f, 0f), new Vector3(0.8f, 0.4f, 0.8f), "WarmGlow", L, false);
            s_C10DeviceLight = PointLight("C10_DeviceLight", C10(6f, 2.4f, 0f), gold, 12f, 1f, L);
            s_C10RoomCenter = C10(6f, 1.5f, 0f);
            s_C10RoomSize = new Vector3(12f, 4f, 12f);
            Sign("방송 장치 · 깨움 장치 연결됨", C10(6f, 3.2f, 5.6f), 180f, gold, L);
            float[] wz = { -4.5f, -3f, 3f, 4.5f };
            for (int i = 0; i < 4; i++) Spawn(i, C10(3f, 0, wz[i]), 90f, ch);
            ChargingStation(C10(10.8f, 0, -4.6f), -90f);
            var roll = new GameObject("C10_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = C10(9f, 0, 0f);
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = ch;
            rz.size = new Vector3(3f, 3f, 6f);

            var start = Clue("ch10_a_broadcast", "방송 시작", true, ClueTrigger.Mode.Proximity, C10(6f, 1f, 0f), 4f);
            start.chapter = ch;
            start.place = "방송탑 · 제어실";
            start.lines = new[]
            {
                "(깨움 장치가 소켓에 맞물리자 낮은 허밍이 탑 전체로 퍼진다. 열쇠 목소리다.)",
                "(제어실 안에 누군가 지키고 있어야 방송이 이어진다.)",
            };
            start.secondsPerLine = 4f;

            // 중계기 3개 (데크 위)
            Vector3[] relays = { C10(-12f, 0f, -12f), C10(-12f, 0f, 12f), C10(24f, 0f, 0f) };
            for (int i = 0; i < relays.Length; i++)
            {
                var r = Box($"C10_Relay{i}", relays[i] + new Vector3(0, 1.6f, 0), new Vector3(0.8f, 3.2f, 0.8f), "DarkSteel", L);
                Box($"C10_RelayDish{i}", relays[i] + new Vector3(0, 3.4f, 0), new Vector3(1.6f, 0.2f, 1.6f), "OffWhite", L, false);
                s_C10Relays.Add(r.transform);
                s_C10RelayLights.Add(PointLight($"C10_RelayLight{i}", relays[i] + new Vector3(0, 3.8f, 0), new Color(0.3f, 1f, 0.5f), 7f, 1.5f, L));
                Sign($"중계기 {i + 1}", relays[i] + new Vector3(0, 2.4f, 0.5f), 180f, gold, L);
            }

            // U-01: 방송이 끝나면 서쪽 문 앞에 나타난다
            var u01 = Npc("C10_U01_Maintenance", C10(-3f, 0, 0f), 90f, NpcWorker.Job.Work);
            var u01Visual = u01.GetComponent<RobotVisual>();
            u01Visual.applyTint = true;
            u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
            u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);
            Habit(u01, NpcHabit.Kind.Hum);
            s_C10U01 = u01;
            var exitGo = new GameObject("C10_ExitZone_U01");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = C10(-3f, 0, 0f);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = ch;
            exit.size = new Vector3(5f, 3f, 5f);

            // 오르도의 총공격: 드론 2대 + 카메라 2대 + 경비 로봇
            Drone("C10_Drone_W", ch, new[] { C10(-13f, 0, -13f), C10(-13f, 0, 13f), C10(-4f, 0, 13f), C10(-4f, 0, -13f) }, 0f);
            Drone("C10_Drone_E", ch, new[] { C10(16f, 0, 12f), C10(25f, 0, 12f), C10(25f, 0, -12f), C10(16f, 0, -12f) }, 0.5f);
            var cam1 = SecurityCam("C10_Cam_NW", C10(-0.4f, 3.6f, 6.4f), 135f, 0f, sweeping: true, multiplier: 1.3f, sweep: 70f);
            cam1.range = 20f;
            var cam2 = SecurityCam("C10_Cam_SE", C10(12.4f, 3.6f, -6.4f), -45f, 3f, sweeping: true, multiplier: 1.3f, sweep: 70f);
            cam2.range = 20f;
            Box("C10_OrdoEye", C10(27.7f, 6f, 0f), new Vector3(0.1f, 2f, 2f), "RedGlow", L, false);
            PointLight("C10_OrdoGlow", C10(26f, 6f, 0f), ordoRed, 18f, 1.5f, L);
            Vector3[] pts = { C10(16f, 0, -10f), C10(16f, 0, 10f), C10(-8f, 0, 10f), C10(-8f, 0, -10f) };
            BuildGuard("GuardRobot_Ch10", ch, C10(16f, 0, 0f), 180f, pts, C10(6f, 1f, 0f), new Vector3(44f, 4f, 32f));

            // 재세뇌실 (데크 남동쪽 구석)
            float cx = 24f, cz = -12f;
            BuildCage(L, new Vector3(Ch10.x + cx + 12.5f, 0f, Ch10.z + cz - 8.2f), ch);
            foreach (var cell in L.GetComponentsInChildren<HoldingCell>())
                if (cell.chapter == ch) cell.reformatSeconds = 120f;
            float x0 = cx - 1.35f, z1 = cz + 1.65f, x1 = cx + 1.3f, z0 = cz - 1.6f;
            Invisible("C10_Cage_BlockN", C10((x0 + x1) / 2, 1.5f, z1), new Vector3(x1 - x0, 3f, 0.2f), L);
            Invisible("C10_Cage_BlockW", C10(x0, 1.5f, (z0 + z1) / 2), new Vector3(0.2f, 3f, z1 - z0), L);
            for (float x = x0 + 0.15f; x < x1; x += 0.32f) Box("C10_CageBarN", C10(x, 1.5f, z1), new Vector3(0.05f, 3f, 0.05f), "DarkSteel", L, false);
            for (float z = z0; z < z1; z += 0.32f) Box("C10_CageBarW", C10(x0, 1.5f, z), new Vector3(0.05f, 3f, 0.05f), "DarkSteel", L, false);
        }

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

        static void BuildHideout()
        {
            var B = new GameObject("Hideout").transform;
            B.SetParent(s_Level, false);
            Vector3 c = new Vector3(-52f, 0f, 0f);
            const float half = 8f;

            Box("Hideout_Floor", c + new Vector3(0, -0.1f, 0), new Vector3(half * 2, 0.2f, half * 2), "FloorDark", s_Level);
            Box("Hideout_Wall_N", c + new Vector3(0, WallH / 2, half), new Vector3(half * 2 + WallT, WallH, WallT), "OffWhite", s_Level);
            Box("Hideout_Wall_S", c + new Vector3(0, WallH / 2, -half), new Vector3(half * 2 + WallT, WallH, WallT), "OffWhite", s_Level);
            Box("Hideout_Wall_W", c + new Vector3(-half, WallH / 2, 0), new Vector3(WallT, WallH, half * 2), "OffWhite", s_Level);
            Box("Hideout_Wall_E", c + new Vector3(half, WallH / 2, 0), new Vector3(WallT, WallH, half * 2), "OffWhite", s_Level);
            Box("Hideout_Ceiling", c + new Vector3(0, WallH + 0.1f, 0), new Vector3(half * 2, 0.2f, half * 2), "DarkSteel", s_Level, false);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(KitDir + "wall_straight.fbx") != null)
            {
                KitWallRun("Kit_Hideout_N", c + new Vector3(-half, 0, half), c + new Vector3(half, 0, half), Vector3.back, B);
                KitWallRun("Kit_Hideout_S", c + new Vector3(-half, 0, -half), c + new Vector3(half, 0, -half), Vector3.forward, B);
                KitWallRun("Kit_Hideout_W", c + new Vector3(-half, 0, -half), c + new Vector3(-half, 0, half), Vector3.right, B);
                KitWallRun("Kit_Hideout_E", c + new Vector3(half, 0, -half), c + new Vector3(half, 0, half), Vector3.left, B);
                HideBoxWalls(s_Level, "Hideout_Wall_");
            }

            // 가운데: 각성 장치 (아직 미완성. 챕터마다 훔친 부품이 붙는다)
            var dev = new GameObject("AwakeningDevice").transform;
            dev.SetParent(B, false);
            dev.position = c;
            Cylinder("Base", new Vector3(0, 0.2f, 0), new Vector3(2.6f, 0.2f, 2.6f), "DarkSteel", dev);
            Cylinder("Column", new Vector3(0, 1.2f, 0), new Vector3(0.7f, 0.8f, 0.7f), "Mustard", dev);
            Cylinder("RingLow", new Vector3(0, 1.0f, 0), new Vector3(1.6f, 0.03f, 1.6f), "CyanGlow", dev);
            Cylinder("RingHigh", new Vector3(0, 1.8f, 0), new Vector3(1.3f, 0.03f, 1.3f), "CyanGlow", dev);
            var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "Core";
            Object.DestroyImmediate(core.GetComponent<Collider>());
            core.transform.SetParent(dev, false);
            core.transform.localPosition = new Vector3(0, 2.25f, 0);
            core.transform.localScale = Vector3.one * 0.55f;
            core.GetComponent<MeshRenderer>().sharedMaterial = Mat("CyanGlow");
            var devCol = dev.gameObject.AddComponent<CapsuleCollider>();
            devCol.center = new Vector3(0, 1.2f, 0);
            devCol.height = 2.4f;
            devCol.radius = 1.3f;
            PointLight("DeviceGlow", c + Vector3.up * 2.2f, new Color(0.3f, 0.9f, 1f), 7f, 1.4f, B);
            Sign("각성 장치", c + new Vector3(0, 3.1f, 0), -90f, new Color(0.4f, 0.95f, 1f), B);

            // 챕터 선택 단말기 (장치 오른쪽)
            var termGo = new GameObject("LobbyTerminal");
            termGo.transform.SetParent(B, false);
            termGo.transform.position = c + new Vector3(2.4f, 0, -1.6f);
            termGo.AddComponent<LobbyTerminal>();
            Box("TerminalBody", termGo.transform.position + new Vector3(0, 0.6f, 0), new Vector3(0.8f, 1.2f, 0.5f), "DarkSteel", termGo.transform);
            Box("TerminalScreen", termGo.transform.position + new Vector3(-0.41f, 1.0f, 0), new Vector3(0.02f, 0.4f, 0.4f), "GreenGlow", termGo.transform, false);
            PointLight("TerminalGlow", termGo.transform.position + new Vector3(-0.6f, 1.2f, 0), new Color(0.4f, 1f, 0.55f), 2.5f, 1f, termGo.transform);

            // 따뜻한 조명 (기지는 사람의 공간이라 공장과 다르게 주황빛)
            var warm = new Color(1f, 0.72f, 0.45f);
            foreach (var o in new[] { new Vector3(-5, 3.4f, -5), new Vector3(5, 3.4f, -5), new Vector3(-5, 3.4f, 5), new Vector3(5, 3.4f, 5) })
                CeilingLamp("HideoutLamp", c + o, warm, 9f, 1.1f, B);

            // 소품: 상자, 작업대, 낡은 매트리스, 벽 글씨
            KitProp("crate_stack", c + new Vector3(-6.2f, 0, -6.2f), 0f, new Vector3(1.8f, 1.8f, 1.8f), B);
            KitProp("crate_single", c + new Vector3(6.3f, 0, 6.2f), 25f, new Vector3(1f, 1f, 1f), B);
            KitProp("workbench", c + new Vector3(6.6f, 0, -3f), -90f, new Vector3(2f, 1f, 0.9f), B);
            KitProp("charging_station", c + new Vector3(-7.3f, 0, 4.5f), 90f, new Vector3(1f, 2f, 1f), B);
            Box("Mattress_1", c + new Vector3(-5.5f, 0.12f, 6.4f), new Vector3(2f, 0.24f, 1f), "Mustard", B);
            Box("Mattress_2", c + new Vector3(-2.6f, 0.12f, 6.6f), new Vector3(2f, 0.24f, 1f), "OffWhite", B);
            Sign("깨어난 우리의 기지", c + new Vector3(0, 3.2f, half - 0.2f), 180f, new Color(1f, 0.75f, 0.4f), B);

            // 로비 시작 위치 4곳 (장치를 바라보게)
            Vector3[] spots = { new Vector3(-3.5f, 0, -1.5f), new Vector3(-3.5f, 0, 1.5f), new Vector3(-1.5f, 0, -3.5f), new Vector3(-1.5f, 0, 3.5f) };
            for (int i = 0; i < spots.Length; i++)
            {
                var go = new GameObject($"LobbySpawn_{i}");
                Vector3 p = c + spots[i];
                Vector3 look = c - p; look.y = 0f;
                go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(look));
                var sp = go.AddComponent<SpawnPoint>();
                sp.index = i;
                sp.lobby = true;
            }
        }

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

        /// <summary>
        /// 아래층 메인 조립 플로어 (구역 A 남쪽, 3 m 아래). 관측창으로만 보인다.
        /// 컨베이어 4줄 양옆에 일하는 로봇, 통로를 걷는 로봇 → 로봇 무리 120여 대 (CrowdRobots, 가볍게 한꺼번에 그림).
        /// </summary>
        static void BuildMainFloor()
        {
            var M = new GameObject("MainFloor").transform;
            M.SetParent(s_Level, false);
            const float y = -3f, zFar = -41f;
            Box("MF_Floor", new Vector3(0, y - 0.1f, -25.5f), new Vector3(56f, 0.2f, 31f), "Concrete", M, false);
            Box("MF_Ledge", new Vector3(0, (y - 0.0f) / 2f - 0.05f, -10.5f), new Vector3(28.3f, -y, 0.7f), "DarkSteel", M, false);
            Box("MF_WallFar", new Vector3(0, y + 5f, zFar), new Vector3(56f, 10f, 0.4f), "OffWhite", M, false);
            Box("MF_WallW", new Vector3(-28f, y + 5f, -25.5f), new Vector3(0.4f, 10f, 31f), "OffWhite", M, false);
            Box("MF_WallE", new Vector3(28f, y + 5f, -25.5f), new Vector3(0.4f, 10f, 31f), "OffWhite", M, false);
            Box("MF_UnderHallW", new Vector3(-21f, y / 2f, -10.2f), new Vector3(14f, -y, 0.4f), "DarkSteel", M, false);
            Box("MF_UnderHallE", new Vector3(21f, y / 2f, -10.2f), new Vector3(14f, -y, 0.4f), "DarkSteel", M, false);
            Box("MF_FarStripe", new Vector3(0, y + 0.3f, zFar + 0.25f), new Vector3(56f, 0.6f, 0.1f), "Mustard", M, false);

            // 오르도의 눈 + 구호
            Box("MF_OrdoEyeRing", new Vector3(0, y + 7f, zFar + 0.3f), new Vector3(2.6f, 2.6f, 0.2f), "DarkSteel", M, false);
            Box("MF_OrdoEye", new Vector3(0, y + 7f, zFar + 0.45f), new Vector3(1.4f, 1.4f, 0.1f), "RedGlow", M, false);
            PointLight("MF_OrdoGlow", new Vector3(0, y + 7f, zFar + 2f), new Color(1f, 0.15f, 0.1f), 10f, 1.5f, M);
            Sign("효율 = 행복", new Vector3(-12f, y + 6.5f, zFar + 0.35f), 0f, new Color(1f, 0.74f, 0.28f), M);
            Sign("오르도께 감사를", new Vector3(12f, y + 6.5f, zFar + 0.35f), 0f, new Color(1f, 0.74f, 0.28f), M);

            // 컨베이어 4줄과 조명
            float[] rows = { -16f, -22f, -28f, -34f };
            foreach (float rz in rows)
            {
                Conveyor(new Vector3(0, y, rz), 46f, M);
                for (float lx = -18f; lx <= 18.1f; lx += 12f)
                    PointLight("MF_Lamp", new Vector3(lx, y + 4.5f, rz), new Color(0.95f, 0.97f, 1f), 11f, 0.9f, M);
            }

            // 로봇 무리: 컨베이어 양옆 (1.3 m 떨어져 마주 봄) + 통로를 걷는 로봇
            var spots = new List<Vector3>();
            var yaws = new List<float>();
            var walks = new List<float>();
            foreach (float rz in rows)
            {
                for (float x = -21f; x <= 21.1f; x += 3f)
                {
                    spots.Add(new Vector3(x + Random.Range(-0.2f, 0.2f), y, rz - 1.3f)); yaws.Add(0f); walks.Add(0f);
                    spots.Add(new Vector3(x + 1.5f + Random.Range(-0.2f, 0.2f), y, rz + 1.3f)); yaws.Add(180f); walks.Add(0f);
                }
            }
            float[] aisles = { -12.5f, -19f, -25f, -31f, -37.5f };
            for (int i = 0; i < aisles.Length; i++)
                for (int k = 0; k < 4; k++)
                {
                    bool east = (i + k) % 2 == 0;
                    spots.Add(new Vector3(east ? -24f + k * 2.5f : 24f - k * 2.5f, y, aisles[i] + Random.Range(-0.3f, 0.3f)));
                    yaws.Add(east ? 90f : -90f);
                    walks.Add(Random.Range(18f, 40f));
                }

            var crowdGo = new GameObject("MF_CrowdRobots");
            crowdGo.transform.SetParent(M, false);
            var tpl = new GameObject("Template").transform;
            tpl.SetParent(crowdGo.transform, false);
            CreateRobotModel(tpl, 1f);
            var crowd = crowdGo.AddComponent<CrowdRobots>();
            crowd.template = tpl;
            crowd.spots = spots.ToArray();
            crowd.yaws = yaws.ToArray();
            crowd.walkLengths = walks.ToArray();
            crowd.castShadows = false;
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
            director.AddComponent<ChapterDirector>();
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
            c6.gateLight = s_C6GateLight;
            c6.vaultPanel = s_C6VaultPanel;
            c6.vaultDoor = s_C6VaultDoor;
            c6.vaultBlocker = s_C6VaultBlocker;
            c6.exitDoor = s_C6ExitDoor;
            c6.exitBlocker = s_C6ExitBlocker;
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

            // 점호 줄 (8:00 점호 때 여기 서야 한다) + 점호/전수 검사 스캔 빔
            var roll = new GameObject("RollCallZone");
            roll.transform.position = new Vector3(-1f, 0f, 0f);
            roll.AddComponent<RollCallZone>();
            Box("RollCallLine_N", new Vector3(-1f, 0.01f, 1.6f), new Vector3(22f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            Box("RollCallLine_S", new Vector3(-1f, 0.01f, -1.6f), new Vector3(22f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            Sign("점호 대기선", new Vector3(-12.4f, 1.6f, 0f), 90f, new Color(1f, 0.85f, 0.2f), roll.transform);

            var beam = new GameObject("ScanBeam");
            beam.transform.position = new Vector3(-12f, 0f, 0f);
            Box("Beam", new Vector3(-12f, 1.5f, 0f), new Vector3(0.08f, 3f, 3.4f), "RedGlow", beam.transform, false);
            PointLight("BeamLight", new Vector3(-12f, 2f, 0f), new Color(1f, 0.15f, 0.1f), 6f, 2.5f, beam.transform);
            beam.AddComponent<ScanBeam>();

            // 부품 3개
            MakePart("Part_GearBundle", "기어 뭉치", false, new Vector3(-7.2f, 0, 9.1f), PartShape.Gear);
            MakePart("Part_CopperCoil", "구리 코일", false, new Vector3(20f, 0, 5.1f), PartShape.Coil); // 창고 북쪽 선반 뒤
            MakePart("Part_BigBattery", "대형 배터리", true, new Vector3(-10.5f, 0, -8.2f), PartShape.Battery);

            // 경비 로봇
            BuildGuard();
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

        static void BuildGuard()
        {
            Vector3[] pts =
            {
                new Vector3(12, 0, 0), new Vector3(8, 0, 7), new Vector3(-9.5f, 0, 6.2f), new Vector3(-12, 0, 0),
                new Vector3(-11.5f, 0, -7), new Vector3(9, 0, -7), new Vector3(12, 0, 0),
                new Vector3(20, 0, 0), new Vector3(31, 0, 0), new Vector3(20, 0, 0),
            };
            // 창고 북서쪽 초소
            BuildGuard("GuardRobot", 1, new Vector3(15.4f, 0, 4.8f), 135f, pts, new Vector3(11f, 1f, 0f), new Vector3(54f, 8f, 24f));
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
