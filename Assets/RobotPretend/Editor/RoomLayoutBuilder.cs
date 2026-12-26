using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RobotPretend.EditorTools
{
    /// <summary>
    /// 맵 그림 19장을 보고 만든 방들을 한 씬에 세워 주는 도구.
    /// Unity 위쪽 메뉴: Robot Pretend > 3. 방 디자인 씬 만들기 (둘러보기)
    ///
    /// 방 데이터: Assets/RobotPretend/Data/Rooms/rooms.json
    ///   (Tools/Rooms/rooms_gen.py 로 다시 만들 수 있다. 숫자를 바꾸고 다시 실행 → 메뉴 다시 실행)
    /// 방은 실제 건물 위치(생산동 | 마당 | 물류동 | 관리동, B2 ~ 옥상)에 놓인다.
    /// 방 사이 복도는 아직 없어서, 둘러보기에서 Esc → 방 목록으로 순간이동한다.
    /// 챕터 1 프로토타입 씬(PrototypeSceneBuilder)과는 따로 있는 씬이라 서로 덮어쓰지 않는다.
    /// </summary>
    public static class RoomLayoutBuilder
    {
        const string Root = "Assets/RobotPretend";
        const string DataPath = Root + "/Data/Rooms/rooms.json";
        const string MatDir = Root + "/Generated/RoomMaterials";
        const string ScenePath = Root + "/Scenes/Factory_Rooms.unity";
        const string KitDir = Root + "/Art/Models/FactoryKit/";
        const string U07Path = Root + "/Art/Models/U07/U07.fbx";
        static GameObject s_U07;
        static System.Reflection.MethodInfo s_Fit;

        static readonly Dictionary<string, Material> s_Mats = new Dictionary<string, Material>();
        static readonly Dictionary<string, GameObject> s_Kit = new Dictionary<string, GameObject>();
        static Font s_Font;
        /// <summary>true = 게임 씬에 넣는 중 (둘러보기 전용 글자·표시·NPC·능력 문은 빼고 만든다).</summary>
        static bool s_Game;

        // ---------------------------------------------------------------- JSON 모양
        [Serializable] class RoomFile { public int version; public RoomData[] rooms; }

        [Serializable]
        class RoomData
        {
            public string id, name, floor, note;
            public int act;
            public float[] origin, size, fog, ambient, spawn;
            public bool outdoor, hidden;
            public Item[] items;
        }

        [Serializable]
        class Item
        {
            public string t, m, mat, axis, kind, label, name, group;
            public float[] p, s, r, c, stops;
            public float range, i, speed, dwell;
            public bool nocol;
        }

        // ---------------------------------------------------------------- 메뉴
        [MenuItem("Robot Pretend/3. 방 디자인 씬 만들기 (둘러보기)", priority = 20)]
        public static void BuildFromMenu()
        {
            if (!File.Exists(DataPath))
            {
                EditorUtility.DisplayDialog("방 데이터가 없어요", DataPath + " 파일이 필요해요.", "확인");
                return;
            }
            if (!EditorUtility.DisplayDialog("방 디자인 씬 만들기",
                    "맵 그림 19장으로 만든 방들을 Factory_Rooms 씬에 세워요.\n" +
                    "챕터 1 씬은 건드리지 않아요. 계속할까요?", "만들기", "취소"))
                return;
            Build();
        }

        [MenuItem("Robot Pretend/4. 방 디자인 씬 열기", priority = 21)]
        public static void OpenScene()
        {
            if (File.Exists(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
            else EditorUtility.DisplayDialog("씬이 없어요", "먼저 '3. 방 디자인 씬 만들기'를 실행하세요.", "확인");
        }

        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var file = JsonUtility.FromJson<RoomFile>(File.ReadAllText(DataPath));
            if (file == null || file.rooms == null || file.rooms.Length == 0)
            {
                EditorUtility.DisplayDialog("읽기 실패", "rooms.json 을 읽지 못했어요.", "확인");
                return;
            }

            EnsureFolder(Root, "Generated");
            EnsureFolder(Root + "/Generated", "RoomMaterials");
            EnsureFolder(Root, "Scenes");
            s_Mats.Clear();
            s_Kit.Clear();
            s_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            CreateMaterials();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildEnvironment();

            var level = new GameObject("Rooms").transform;
            RoomInfo first = null;
            try
            {
                for (int n = 0; n < file.rooms.Length; n++)
                {
                    var rd = file.rooms[n];
                    EditorUtility.DisplayProgressBar("방 만드는 중", rd.name, (float)n / file.rooms.Length);
                    var info = BuildRoom(rd, level);
                    if (first == null) first = info;
                }
            }
            finally { EditorUtility.ClearProgressBar(); }

            BuildWalker(first);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            EditorUtility.DisplayDialog("완료!",
                $"방 {file.rooms.Length}곳을 만들었어요.\n\n" +
                "▶ (Play)를 누르면 포드실에서 시작해요.\n" +
                "WASD 이동, Shift 달리기, Space 점프, 마우스로 둘러보기.\n" +
                "Esc를 누르면 방 목록이 나와요. 누르면 그 방으로 순간이동하고, 슈퍼점프도 켤 수 있어요.", "좋아요");
        }

        // ---------------------------------------------------------------- 게임 씬에 넣기
        /// <summary>
        /// 연결된 공장 전체(rooms.json의 모든 방, 복도, 계단실, 승강기)를 게임 씬의 parent 아래에 세운다.
        /// 둘러보기 전용인 방 이름 글자, 표시(마커), 임시 NPC, 둘러보기 플레이어는 넣지 않는다. 능력 문(TourGate)은 inGame으로 넣는다.
        /// 방마다 "Room_&lt;id&gt;" 물체가 방 바닥 한가운데에 생기고 RoomAnchor 가 붙는다.
        /// 돌려주는 값: id → RoomAnchor.
        /// </summary>
        public static Dictionary<string, RoomAnchor> BuildInto(Transform parent)
        {
            var result = new Dictionary<string, RoomAnchor>();
            if (!File.Exists(DataPath)) { Debug.LogError("[방 디자인] " + DataPath + " 파일이 없어요."); return result; }
            var file = JsonUtility.FromJson<RoomFile>(File.ReadAllText(DataPath));
            if (file == null || file.rooms == null) return result;

            EnsureFolder(Root, "Generated");
            EnsureFolder(Root + "/Generated", "RoomMaterials");
            s_Mats.Clear();
            s_Kit.Clear();
            s_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            CreateMaterials();

            var level = new GameObject("Factory").transform;
            level.SetParent(parent, false);
            s_Game = true;
            try
            {
                foreach (var rd in file.rooms)
                {
                    var a = BuildGameRoom(rd, level);
                    if (a != null) result[rd.id] = a;
                }
            }
            finally { s_Game = false; }
            Debug.Log($"[방 디자인] 게임 씬에 방 {result.Count}곳을 세웠어요.");
            return result;
        }

        static RoomAnchor BuildGameRoom(RoomData rd, Transform level)
        {
            var size = new Vector3(rd.size[0], rd.size[2], rd.size[1]);
            var root = new GameObject("Room_" + rd.id);
            root.transform.SetParent(level, false);
            root.transform.position = V(rd.origin) + new Vector3(size.x / 2f, 0f, size.z / 2f);
            var a = root.AddComponent<RoomAnchor>();
            a.id = rd.id;
            a.displayName = rd.name;
            a.floor = rd.floor;
            a.act = rd.act;
            a.size = size;
            a.passage = rd.hidden;

            // 방 안 물건 좌표는 모서리 기준이라, 담는 그릇을 모서리로 옮겨 둔다.
            var offset = new Vector3(-size.x / 2f, 0f, -size.z / 2f);
            var geo = new GameObject("Geometry").transform; geo.SetParent(root.transform, false); geo.localPosition = offset;
            var lights = new GameObject("Lights").transform; lights.SetParent(root.transform, false); lights.localPosition = offset;
            var marks = new GameObject("Moving").transform; marks.SetParent(root.transform, false); marks.localPosition = offset;
            if (rd.items != null)
                foreach (var it in rd.items)
                {
                    try { var g = Grouped(it, geo, lights, marks); BuildItem(it, g.geo, g.lights, g.marks); }
                    catch (Exception e) { Debug.LogWarning($"[방 디자인] {rd.id}: {it.t} 만들기 실패 - {e.Message}"); }
                }
            return a;
        }

        // ---------------------------------------------------------------- 머티리얼
        static void CreateMaterials()
        {
            void Lit(string n, float r, float g, float b, float sm = 0.2f, float me = 0f) => Save(n, MaterialUtil.CreateLit(new Color(r, g, b), sm, me));
            void Glow(string n, float r, float g, float b, float k) => Save(n, MaterialUtil.CreateEmissive(new Color(r, g, b), k));
            void Clear(string n, float r, float g, float b, float a) => Save(n, MaterialUtil.CreateTransparent(new Color(r, g, b), a));

            Lit("Concrete", 0.56f, 0.56f, 0.55f, 0.1f);
            Lit("ConcreteDark", 0.30f, 0.31f, 0.33f, 0.1f);
            Lit("OffWhite", 0.84f, 0.82f, 0.76f, 0.2f);
            // 넓게 칠한 노랑(문틀, 난간, 보)은 은률 님이 밋밋하다고 해서 어두운 금속으로 바꿨다 (2026-12-22).
            // 이름은 그대로 두어 rooms.json을 바꾸지 않는다. 노랑은 바닥 구멍의 낡은 경고 줄무늬(Hazard)에만 남긴다.
            Lit("Mustard", 0.27f, 0.28f, 0.30f, 0.42f, 0.55f);
            Lit("SafetyYellow", 0.20f, 0.21f, 0.23f, 0.5f, 0.65f);
            Lit("DarkSteel", 0.22f, 0.24f, 0.27f, 0.45f, 0.6f);
            Lit("Hazard", 1f, 1f, 1f, 0.25f);
            Lit("Grate", 0.33f, 0.35f, 0.38f, 0.4f, 0.5f);
            Lit("PipeGray", 0.58f, 0.61f, 0.65f, 0.45f, 0.4f);
            Lit("PipeWhite", 0.86f, 0.87f, 0.86f, 0.4f, 0.2f);
            Lit("PipeYellow", 0.52f, 0.44f, 0.28f, 0.35f, 0.35f); // 바랜 황토색
            Lit("Rust", 0.48f, 0.27f, 0.17f, 0.2f, 0.3f);
            Lit("Scrap", 0.40f, 0.42f, 0.44f, 0.5f, 0.7f);
            Lit("PaintSplat", 0.92f, 0.74f, 0.18f, 0.6f);
            Lit("Asphalt", 0.20f, 0.21f, 0.23f, 0.15f);
            Lit("Puddle", 0.10f, 0.12f, 0.16f, 0.95f);
            Lit("Wood", 0.62f, 0.45f, 0.28f, 0.15f);
            Lit("Rubber", 0.07f, 0.07f, 0.08f, 0.1f);
            Lit("CableRed", 0.55f, 0.10f, 0.08f, 0.2f);
            Lit("Cage", 0.30f, 0.30f, 0.32f, 0.5f, 0.6f);
            Lit("ContainerRed", 0.62f, 0.22f, 0.18f, 0.3f, 0.3f);
            Lit("ContainerTeal", 0.22f, 0.46f, 0.46f, 0.3f, 0.3f);
            Lit("ContainerYellow", 0.56f, 0.46f, 0.28f, 0.25f, 0.3f); // 바랜 황토색
            Lit("ContainerBlue", 0.24f, 0.32f, 0.46f, 0.3f, 0.3f);
            Lit("TarpGreen", 0.36f, 0.48f, 0.34f, 0.05f);
            Lit("TarpBlue", 0.30f, 0.42f, 0.56f, 0.05f);
            Lit("TarpBeige", 0.78f, 0.72f, 0.58f, 0.05f);
            Lit("IcePale", 0.82f, 0.90f, 0.93f, 0.5f);             // 밤 방 모델: 성에, 물통
            Lit("TagYellow", 0.865f, 0.715f, 0.35f, 0.25f);        // 밤 방 모델: 분류 꼬리표, U-07 예비 부품 (U-07 머스터드와 같은 색)
            Lit("Void", 0.01f, 0.01f, 0.01f, 0f);
            Lit("CoreSteel", 1f, 1f, 1f, 0.38f, 0.45f);            // 오르도 코어: 녹슨 철판 (아래에서 텍스처를 붙인다)
            Glow("LightPanel", 0.95f, 0.97f, 1f, 1.6f);
            Glow("CyanGlow", 0.2f, 0.92f, 1f, 2.4f);
            Glow("RedGlow", 1f, 0.12f, 0.08f, 2.6f);
            Glow("GreenGlow", 0.3f, 1f, 0.45f, 1.6f);
            Glow("Screen", 0.35f, 0.75f, 0.95f, 1.3f);
            Glow("Molten", 1f, 0.45f, 0.08f, 3.2f);
            Glow("FrostGlow", 0.8f, 0.93f, 0.97f, 0.5f);
            Glow("BulbGlow", 1f, 0.82f, 0.5f, 2.2f);
            Glow("CueYellow", 1f, 0.74f, 0.24f, 0.9f); // 점호 · 검사 발자리 앞 표시 (게임 신호 노랑, 은은하게)
            Clear("Glass", 0.70f, 0.85f, 0.95f, 0.22f);
            Clear("BlurGlass", 1f, 1f, 1f, 1f); // 수면 캡슐 앞 유리 전체를 흐리게 (아래에서 텍스처를 붙인다)
            Clear("FenceNet", 0.16f, 0.17f, 0.19f, 0.45f); // 옥상 · 마당 둘레 철망 (못 가는 곳)
            Clear("Coolant", 0.25f, 0.75f, 0.80f, 0.55f);
            Clear("LabelBack", 0.05f, 0.06f, 0.08f, 0.6f);
            // 경고 줄무늬: 채도를 낮춘 노랑 · 검정 사선에 벗겨진 자국과 때
            // ambientCG 경고 줄무늬(채도 낮춤)가 있으면 그것을, 없으면 직접 만든 줄무늬를 쓴다
            var fb = HeroLook.BlurGlass();
            if (fb != null && s_Mats.TryGetValue("BlurGlass", out var fm))
            {
                if (fm.HasProperty("_BaseMap")) fm.SetTexture("_BaseMap", fb);
                if (fm.HasProperty("_MainTex")) fm.SetTexture("_MainTex", fb);
                EditorUtility.SetDirty(fm);
            }
            var rs = AssetDatabase.LoadAssetAtPath<Texture2D>(CoreDir + "CoreSteel.png");
            if (rs != null && s_Mats.TryGetValue("CoreSteel", out var cm))
            {
                if (cm.HasProperty("_BaseMap")) cm.SetTexture("_BaseMap", rs);
                if (cm.HasProperty("_MainTex")) cm.SetTexture("_MainTex", rs);
                EditorUtility.SetDirty(cm);
            }
            var hz = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/RobotPretend/Art/Textures/AmbientCG/PaintedMetal016_Hazard.png") ?? HeroLook.HazardStripes();
            if (hz != null && s_Mats.TryGetValue("Hazard", out var hm))
            {
                if (hm.HasProperty("_BaseMap")) hm.SetTexture("_BaseMap", hz);
                if (hm.HasProperty("_MainTex")) hm.SetTexture("_MainTex", hz);
                EditorUtility.SetDirty(hm);
            }
        }

        static void Save(string name, Material m)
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

        static Material Mat(string name)
        {
            if (string.IsNullOrEmpty(name)) return s_Mats["Concrete"];
            return s_Mats.TryGetValue(name, out var m) ? m : s_Mats["Concrete"];
        }

        static Material MistMat(Color c)
        {
            string key = "Mist_" + ColorUtility.ToHtmlStringRGB(c);
            if (!s_Mats.ContainsKey(key)) Save(key, MaterialUtil.CreateTransparent(c, 0.10f));
            return s_Mats[key];
        }

        // ---------------------------------------------------------------- 빛, 분위기
        static void BuildEnvironment()
        {
            var moon = new GameObject("Moonlight");
            var l = moon.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = new Color(0.62f, 0.7f, 0.95f);
            l.intensity = 0.55f;
            l.shadows = LightShadows.Soft;
            moon.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.50f, 0.51f, 0.55f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.10f, 0.11f, 0.13f);
            RenderSettings.fogStartDistance = 25f;
            RenderSettings.fogEndDistance = 80f;
        }

        // ---------------------------------------------------------------- 방 하나
        static RoomInfo BuildRoom(RoomData rd, Transform level)
        {
            var root = new GameObject($"Room_{rd.id} ({rd.name})");
            root.transform.SetParent(level, false);
            root.transform.position = V(rd.origin);

            var info = root.AddComponent<RoomInfo>();
            info.roomId = rd.id;
            info.displayName = rd.name;
            info.act = rd.act;
            info.floorLabel = FloorLabel(rd.floor);
            info.note = rd.note;
            info.size = new Vector3(rd.size[0], rd.size[2], rd.size[1]);
            info.spawnLocal = rd.spawn != null && rd.spawn.Length == 3 ? V(rd.spawn) : new Vector3(1, 0.1f, 1);
            info.outdoor = rd.outdoor;
            info.showInList = !rd.hidden;
            if (rd.fog != null && rd.fog.Length >= 3) { info.hasFog = true; info.fogColor = new Color(rd.fog[0], rd.fog[1], rd.fog[2]); }
            if (rd.ambient != null && rd.ambient.Length >= 3) { info.hasAmbient = true; info.ambient = Color.Lerp(new Color(rd.ambient[0], rd.ambient[1], rd.ambient[2]), new Color(0.5f, 0.5f, 0.54f), 0.45f); }

            var geo = new GameObject("Geometry").transform; geo.SetParent(root.transform, false);
            var lights = new GameObject("Lights").transform; lights.SetParent(root.transform, false);
            var marks = new GameObject("Markers").transform; marks.SetParent(root.transform, false);

            if (rd.items != null)
                foreach (var it in rd.items)
                {
                    try { var g = Grouped(it, geo, lights, marks); BuildItem(it, g.geo, g.lights, g.marks); }
                    catch (Exception e) { Debug.LogWarning($"[방 디자인] {rd.id}: {it.t} 만들기 실패 - {e.Message}"); }
                }

            // 방 이름 판 (입구 쪽 바닥 위)
            if (!rd.hidden) Label(rd.name, info.spawnLocal + new Vector3(0, 2.6f, 1.2f), new Color(1f, 0.85f, 0.35f), root.transform, 0.22f);
            return info;
        }

        static string FloorLabel(string f) => f == "R" ? "옥상" : f == "T" ? "탑 꼭대기" : f;

        /// <summary>
        /// group이 있는 항목은 Geometry 아래 "Group_&lt;group&gt;" (처음엔 꺼 둠)에 모은다.
        /// 예: 숨은 기지의 "raid" = 챕터 8 끝 기지가 들킨 뒤 모습 (붉은 등, 쓰러진 가구). 코드가 켠다.
        /// </summary>
        static (Transform geo, Transform lights, Transform marks) Grouped(Item it, Transform geo, Transform lights, Transform marks)
        {
            if (string.IsNullOrEmpty(it.group)) return (geo, lights, marks);
            string n = "Group_" + it.group;
            var t = geo.Find(n);
            if (t == null) { t = new GameObject(n).transform; t.SetParent(geo, false); t.gameObject.SetActive(false); }
            return (t, t, t);
        }

        static void BuildItem(Item it, Transform geo, Transform lights, Transform marks)
        {
            switch (it.t)
            {
                case "box": Prim(PrimitiveType.Cube, it, geo); break;
                case "sphere": Prim(PrimitiveType.Sphere, it, geo); break;
                case "cyl": Prim(PrimitiveType.Cylinder, it, geo); break;
                case "kit": Kit(it, geo); break;
                case "model": Model(it, geo); break;
                case "light": MakeLight(it, lights); break;
                case "marker": if (!s_Game) Marker(it, marks); break;
                case "fx": Fx(it, geo); break;
                case "lift": Lift(it, marks); break;
                case "hide": Hide(it, geo); break;
                case "gate": Gate(it, s_Game ? geo : marks); break;
                case "npc": if (!s_Game) Npc(it, marks); break;
                case "sign": Sign(it, geo); break;
            }
        }

        static GameObject Prim(PrimitiveType type, Item it, Transform parent)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = string.IsNullOrEmpty(it.name) ? (it.mat ?? type.ToString()) : it.name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = V(it.p);
            Vector3 s = V(it.s);
            Quaternion rot = it.r != null && it.r.Length == 3 ? Quaternion.Euler(it.r[0], it.r[1], it.r[2]) : Quaternion.identity;

            if (type == PrimitiveType.Cylinder)
            {
                // 기본 원기둥: 지름 1, 높이 2. s = (지름, 높이, 지름)
                s = new Vector3(s.x, s.y * 0.5f, s.z);
                if (it.axis == "x") rot *= Quaternion.Euler(0, 0, 90);
                else if (it.axis == "z") rot *= Quaternion.Euler(90, 0, 0);
                // 납작한 원판도 맞게 부딪히도록 캡슐 대신 메시 충돌체
                Object.DestroyImmediate(go.GetComponent<Collider>());
                if (!it.nocol) go.AddComponent<MeshCollider>();
            }
            go.transform.localRotation = rot;
            go.transform.localScale = s;

            if (it.mat == "Invisible") Object.DestroyImmediate(go.GetComponent<MeshRenderer>());
            else go.GetComponent<MeshRenderer>().sharedMaterial = Mat(it.mat);
            if (it.nocol)
            {
                var col = go.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);
            }
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null && (it.mat == "Glass" || it.mat == "BlurGlass" || it.mat == "LightPanel" || it.mat == "Coolant" || (it.mat ?? "").EndsWith("Glow")))
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.isStatic = true;
            return go;
        }

        /// <summary>키트 FBX를 바닥 위치에 놓는다 (바닥에 붙이고 가운데 맞춤). 없으면 같은 크기의 상자.</summary>
        const string ModelDir = "Assets/RobotPretend/Art/Models/NightRooms/";
        const string CoreDir = "Assets/RobotPretend/Art/Models/OrdoCore/";

        /// <summary>
        /// 방 하나의 물건을 통째로 담은 모델 (Tools/NightRooms/export.py). p = 방문 가운데 바닥, r[1] = 안쪽을 보는 방향.
        /// 파일 안의 기준점(Mark_O 원점, Mark_R 오른쪽 1 m, Mark_F 안쪽 1 m)으로 크기와 방향을 맞춘다. 충돌체는 rooms.json의 Invisible 상자.
        /// </summary>
        static void Model(Item it, Transform parent)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + it.m + ".fbx")
                   ?? AssetDatabase.LoadAssetAtPath<GameObject>(CoreDir + it.m + ".fbx");
            if (fbx == null) { Debug.LogWarning("[방 디자인] 모델 없음: " + ModelDir + it.m + ".fbx"); return; }
            var go = Object.Instantiate(fbx);
            Transform mo = null, mr = null, mf = null;
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "Mark_O") mo = t;
                else if (t.name == "Mark_R") mr = t;
                else if (t.name == "Mark_F") mf = t;
            }
            if (mo == null || mr == null || mf == null)
            {
                Debug.LogWarning("[방 디자인] 기준점이 없는 모델: " + it.m);
                Object.DestroyImmediate(go);
                return;
            }
            var holder = new GameObject(string.IsNullOrEmpty(it.name) ? it.m : it.name).transform;
            holder.SetParent(parent, false);
            holder.localPosition = V(it.p);
            holder.localRotation = Quaternion.Euler(0, it.r != null && it.r.Length == 3 ? it.r[1] : 0f, 0);

            // 기준점의 오른쪽 · 안쪽이 holder의 오른쪽 · 앞과 겹치도록 돌리고, 원점을 맞춘다
            Vector3 right = mr.position - mo.position, fwd = mf.position - mo.position;
            go.transform.localScale *= 1f / Mathf.Max(1e-5f, right.magnitude);
            go.transform.rotation = holder.rotation * Quaternion.Inverse(Quaternion.LookRotation(fwd, Vector3.Cross(fwd, right))) * go.transform.rotation;
            go.transform.position += holder.position - mo.position;
            go.transform.SetParent(holder, true);
            Object.DestroyImmediate(mo.gameObject); Object.DestroyImmediate(mr.gameObject); Object.DestroyImmediate(mf.gameObject);

            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                r.name = "HL_" + it.m; // HeroLook이 여러 재질을 섞은 이 메시를 금속 하나로 보고 바꾸지 않게
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string n = mats[i] != null ? mats[i].name : "";
                    if (!s_Mats.ContainsKey(n)) Debug.LogWarning($"[방 디자인] {it.m}: 재질 '{n}'이 없어요.");
                    mats[i] = Mat(n);
                }
                r.sharedMaterials = mats;
            }
            SetStatic(holder.gameObject);
        }

        static void Kit(Item it, Transform parent)
        {
            if (!s_Kit.TryGetValue(it.m, out var fbx))
            {
                fbx = AssetDatabase.LoadAssetAtPath<GameObject>(KitDir + it.m + ".fbx");
                s_Kit[it.m] = fbx;
            }
            float yaw = it.r != null && it.r.Length == 3 ? it.r[1] : 0f;
            Vector3 floor = V(it.p);
            if (fbx != null)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
                go.name = it.m;
                // 직접 만든 키트 모델의 겨자색 부분도 어두운 금속으로 (위 Mustard와 같은 기준)
                foreach (var kr in go.GetComponentsInChildren<Renderer>())
                {
                    var km = kr.sharedMaterials; bool ch = false;
                    for (int i = 0; i < km.Length; i++)
                        if (km[i] != null && km[i].name.ToLowerInvariant().Contains("mustard")) { km[i] = Mat("Mustard"); ch = true; }
                    if (ch) kr.sharedMaterials = km;
                }
                go.transform.SetParent(parent, false);
                go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
                go.transform.localPosition = Vector3.zero;
                var rends = go.GetComponentsInChildren<Renderer>();
                if (rends.Length > 0)
                {
                    Bounds b = WorldBounds(rends);
                    float big = Mathf.Max(b.size.x, b.size.y, b.size.z);
                    if (big > 50f) go.transform.localScale *= 0.01f;
                    else if (big < 0.05f) go.transform.localScale *= 100f;
                    b = WorldBounds(rends);
                    Vector3 target = parent.TransformPoint(floor);
                    go.transform.position += target - new Vector3(b.center.x, b.min.y, b.center.z);
                    if (go.GetComponentInChildren<Collider>() == null)
                    {
                        b = WorldBounds(rends);
                        var bc = go.AddComponent<BoxCollider>();
                        bc.center = go.transform.InverseTransformPoint(b.center);
                        Vector3 ls = go.transform.InverseTransformVector(b.size);
                        bc.size = new Vector3(Mathf.Abs(ls.x), Mathf.Abs(ls.y), Mathf.Abs(ls.z));
                    }
                    SetStatic(go);
                    return;
                }
                Object.DestroyImmediate(go);
            }
            // 대신 상자
            Vector3 fb = it.s != null && it.s.Length == 3 ? V(it.s) : Vector3.one;
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = it.m + "_box";
            box.transform.SetParent(parent, false);
            box.transform.localPosition = floor + Vector3.up * fb.y * 0.5f;
            box.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            box.transform.localScale = fb;
            box.GetComponent<MeshRenderer>().sharedMaterial = Mat("DarkSteel");
            box.isStatic = true;
        }

        static Bounds WorldBounds(Renderer[] rends)
        {
            var b = rends[0].bounds;
            foreach (var r in rends) b.Encapsulate(r.bounds);
            return b;
        }

        static Light MakeLight(Item it, Transform parent)
        {
            var go = new GameObject(it.kind == "spot" ? "Spot" : "Lamp");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = V(it.p);
            var l = go.AddComponent<Light>();
            l.type = it.kind == "spot" ? LightType.Spot : LightType.Point;
            if (it.kind == "spot" && it.r != null && it.r.Length == 3) go.transform.localRotation = Quaternion.Euler(it.r[0], it.r[1], it.r[2]);
            l.color = it.c != null && it.c.Length >= 3 ? new Color(it.c[0], it.c[1], it.c[2]) : Color.white;
            l.range = it.range > 0 ? it.range : 10f;
            l.intensity = (it.i > 0 ? it.i : 1f) * 1.5f; // 물건 모양이 잘 보이게 조금 밝게
            l.shadows = LightShadows.None;
            return l;
        }

        // ---------------------------------------------------------------- 표시물
        static readonly string[] EarlyRooms = { "pods", "supply", "assembly", "storage", "catwalk", "paint" };

        static void Marker(Item it, Transform parent)
        {
            Vector3 p = V(it.p);
            float yaw = it.r != null && it.r.Length == 3 ? it.r[1] : 0f;
            var root = new GameObject($"Marker_{it.kind}");
            root.transform.SetParent(parent, false);
            root.transform.localPosition = p;
            root.transform.localRotation = Quaternion.Euler(0, yaw, 0);

            switch (it.kind)
            {
                case "camera":
                {
                    // 벽 받침 + 머리(좌우로 훑음) + 빨간 불빛 원뿔
                    Child(PrimitiveType.Cube, "Mount", root.transform, new Vector3(0, 0.15f, 0), new Vector3(0.15f, 0.3f, 0.15f), "DarkSteel");
                    var head = new GameObject("Head").transform;
                    head.SetParent(root.transform, false);
                    head.localRotation = Quaternion.Euler(28f, 0, 0);
                    Child(PrimitiveType.Cube, "Body", head, new Vector3(0, 0, 0.2f), new Vector3(0.3f, 0.28f, 0.55f), "OffWhite");
                    Child(PrimitiveType.Sphere, "Lens", head, new Vector3(0, 0, 0.5f), new Vector3(0.16f, 0.16f, 0.06f), "RedGlow");
                    var spot = new GameObject("ViewCone").AddComponent<Light>();
                    spot.transform.SetParent(head, false);
                    spot.transform.localPosition = new Vector3(0, 0, 0.55f);
                    spot.type = LightType.Spot;
                    spot.spotAngle = 45f;
                    spot.range = 14f;
                    spot.intensity = 1.6f;
                    spot.color = new Color(1f, 0.35f, 0.3f);
                    var sw = head.gameObject.AddComponent<TourSpin>();
                    sw.mode = TourSpin.Mode.Sweep; sw.amount = 35f; sw.speed = 0.35f; sw.phase = p.x * 0.37f;
                    // 앞쪽 챕터(1~3) 방의 장식 카메라는 챕터 4부터 (진짜 감시 카메라만 남긴다)
                    var room = parent.GetComponentInParent<RoomAnchor>();
                    if (room != null && System.Array.IndexOf(EarlyRooms, room.id) >= 0) root.AddComponent<LateFixture>().fromChapter = 4;
                    break;
                }
                case "searchlight":
                {
                    var head = new GameObject("Lamp").transform;
                    head.SetParent(root.transform, false);
                    head.localRotation = Quaternion.Euler(35f, 0, 0);
                    Child(PrimitiveType.Cylinder, "Housing", head, Vector3.zero, new Vector3(0.7f, 0.35f, 0.7f), "DarkSteel", new Vector3(90, 0, 0));
                    Child(PrimitiveType.Cylinder, "Glass", head, new Vector3(0, 0, 0.36f), new Vector3(0.6f, 0.02f, 0.6f), "BulbGlow", new Vector3(90, 0, 0));
                    var spot = new GameObject("Beam").AddComponent<Light>();
                    spot.transform.SetParent(head, false);
                    spot.transform.localPosition = new Vector3(0, 0, 0.4f);
                    spot.type = LightType.Spot; spot.spotAngle = 22f; spot.range = 40f; spot.intensity = 4f;
                    spot.color = new Color(1f, 0.93f, 0.75f);
                    var sw = head.gameObject.AddComponent<TourSpin>();
                    sw.mode = TourSpin.Mode.Sweep; sw.amount = 55f; sw.speed = 0.25f; sw.phase = p.z;
                    break;
                }
                case "drone":
                {
                    var body = new GameObject("Drone").transform;
                    body.SetParent(root.transform, false);
                    Child(PrimitiveType.Cube, "Body", body, Vector3.zero, new Vector3(0.55f, 0.18f, 0.55f), "DarkSteel");
                    foreach (var o in new[] { new Vector3(0.4f, 0.08f, 0.4f), new Vector3(-0.4f, 0.08f, 0.4f), new Vector3(0.4f, 0.08f, -0.4f), new Vector3(-0.4f, 0.08f, -0.4f) })
                        Child(PrimitiveType.Cylinder, "Rotor", body, o, new Vector3(0.36f, 0.01f, 0.36f), "PipeGray");
                    Child(PrimitiveType.Sphere, "Eye", body, new Vector3(0, -0.12f, 0), new Vector3(0.14f, 0.1f, 0.14f), "RedGlow");
                    if (p.y > 2f) // 날고 있는 드론만 빨간 빛을 아래로
                    {
                        var spot = new GameObject("ScanCone").AddComponent<Light>();
                        spot.transform.SetParent(body, false);
                        spot.transform.localPosition = new Vector3(0, -0.15f, 0);
                        spot.transform.localRotation = Quaternion.Euler(90, 0, 0);
                        spot.type = LightType.Spot; spot.spotAngle = 40f; spot.range = 12f; spot.intensity = 2.5f;
                        spot.color = new Color(1f, 0.15f, 0.1f);
                    }
                    var bob = body.gameObject.AddComponent<TourSpin>();
                    bob.mode = TourSpin.Mode.Bob; bob.amount = 0.15f; bob.speed = 0.8f; bob.phase = p.x;
                    break;
                }
                case "elevator":
                {
                    // 승강기 케이지: 위아래로 천천히 (B1 ~ 3F 사이)
                    var cage = new GameObject("LiftCage").transform;
                    cage.SetParent(root.transform, false);
                    cage.localPosition = new Vector3(0, -7f, 0);
                    Child(PrimitiveType.Cube, "Floor", cage, new Vector3(0, 0.05f, 0), new Vector3(3.2f, 0.1f, 3.2f), "Grate", null, true);
                    Child(PrimitiveType.Cube, "Roof", cage, new Vector3(0, 3.1f, 0), new Vector3(3.2f, 0.1f, 3.2f), "Mustard", null, true);
                    foreach (var o in new[] { new Vector3(1.55f, 1.55f, 1.55f), new Vector3(-1.55f, 1.55f, 1.55f), new Vector3(1.55f, 1.55f, -1.55f), new Vector3(-1.55f, 1.55f, -1.55f) })
                        Child(PrimitiveType.Cube, "Post", cage, o, new Vector3(0.12f, 3.1f, 0.12f), "Mustard");
                    Child(PrimitiveType.Cube, "Back", cage, new Vector3(0, 1.55f, 1.58f), new Vector3(3.1f, 3.0f, 0.05f), "Cage", null, true);
                    var lift = cage.gameObject.AddComponent<TourSpin>();
                    lift.mode = TourSpin.Mode.Elevator; lift.amount = 21f; lift.speed = 0.03f;
                    break;
                }
                case "mirror":
                {
                    // 튜토리얼 유리 패널 모양 (실제 반사는 챕터 씬의 Mirror가 한다)
                    Child(PrimitiveType.Cube, "Back", root.transform, new Vector3(0, 1.1f, -0.05f), new Vector3(1.3f, 2.2f, 0.08f), "DarkSteel", null, true);
                    Child(PrimitiveType.Cube, "Glass", root.transform, new Vector3(0, 1.15f, 0.0f), new Vector3(1.2f, 1.9f, 0.02f), "Screen");
                    Child(PrimitiveType.Cube, "FrameTop", root.transform, new Vector3(0, 2.22f, 0), new Vector3(1.36f, 0.08f, 0.1f), "Mustard");
                    break;
                }
                default:
                {
                    // 단서/음성 기록/연결 등: 바닥 원 + 빛나는 점
                    string mat = it.kind == "voicelog" ? "CyanGlow" : it.kind == "link" ? "Mustard" : it.kind == "ordo" ? "RedGlow" : it.kind == "secret" ? "Molten" : "GreenGlow";
                    if (it.kind != "ordo" && it.kind != "spawn")
                    {
                        if (p.y < 0.5f) Child(PrimitiveType.Cylinder, "Ring", root.transform, new Vector3(0, 0.02f - p.y, 0), new Vector3(0.7f, 0.01f, 0.7f), mat);
                        var dot = Child(PrimitiveType.Sphere, "Dot", root.transform, new Vector3(0, 0.6f, 0), new Vector3(0.18f, 0.18f, 0.18f), mat);
                        var bob = dot.AddComponent<TourSpin>(); bob.mode = TourSpin.Mode.Bob; bob.amount = 0.08f; bob.speed = 1.2f;
                    }
                    break;
                }
            }

            if (!string.IsNullOrEmpty(it.label) && it.kind != "camera")
            {
                Color c = it.kind == "voicelog" ? new Color(0.4f, 0.95f, 1f) : it.kind == "link" ? new Color(1f, 0.8f, 0.3f)
                    : it.kind == "clue" ? new Color(0.5f, 1f, 0.55f) : it.kind == "secret" ? new Color(1f, 0.55f, 0.25f) : new Color(0.92f, 0.92f, 0.9f);
                float y = it.kind == "elevator" ? -4f : 1.15f;
                Label(it.label, root.transform.localPosition + new Vector3(0, y, 0), c, parent, 0.09f);
            }
        }

        /// <summary>타고 다니는 승강기 케이지 (TourPlatform). p = 맨 아래 바닥 가운데, s = 케이지 크기.</summary>
        static void Lift(Item it, Transform parent)
        {
            Vector3 size = it.s != null && it.s.Length == 3 ? V(it.s) : new Vector3(3, 3, 3);
            var cage = new GameObject("LiftCage").transform;
            cage.SetParent(parent, false);
            cage.localPosition = V(it.p);
            float hx = size.x / 2, hz = size.z / 2;
            if (it.kind == "hoist")
            {
                // 손으로 만든 줄 도르래 판: 나무 판 + 네 귀퉁이 쇠줄 (기계 승강기로 안 보이게, 숨은 기지 출입구)
                Child(PrimitiveType.Cube, "Floor", cage, new Vector3(0, -0.06f, 0), new Vector3(size.x, 0.12f, size.z), "Wood", null, true);
                for (int k = 0; k < 4; k++)
                    Child(PrimitiveType.Cube, "Plank", cage, new Vector3(-hx + (k + 0.5f) * size.x / 4f, 0.005f, 0), new Vector3(size.x / 4f - 0.03f, 0.01f, size.z), k % 2 == 0 ? "Wood" : "Rust");
                foreach (var o in new[] { new Vector3(hx - 0.08f, 0, hz - 0.08f), new Vector3(-hx + 0.08f, 0, hz - 0.08f), new Vector3(hx - 0.08f, 0, -hz + 0.08f), new Vector3(-hx + 0.08f, 0, -hz + 0.08f) })
                    Child(PrimitiveType.Cube, "Chain", cage, o + Vector3.up * 1.8f, new Vector3(0.03f, 3.6f, 0.03f), "DarkSteel");
                var hp = cage.gameObject.AddComponent<TourPlatform>();
                if (it.stops != null && it.stops.Length >= 2) hp.stops = it.stops;
                hp.speed = it.speed > 0 ? it.speed : 1f;
                hp.dwell = it.dwell > 0 ? it.dwell : 6f;
                if (!s_Game && !string.IsNullOrEmpty(it.label)) Label(it.label, V(it.p) + new Vector3(0, 2.4f, -hz - 0.3f), new Color(1f, 0.8f, 0.3f), parent, 0.07f);
                return;
            }
            Child(PrimitiveType.Cube, "Floor", cage, new Vector3(0, -0.06f, 0), new Vector3(size.x, 0.12f, size.z), "Grate", null, true);
            Child(PrimitiveType.Cube, "Roof", cage, new Vector3(0, size.y, 0), new Vector3(size.x, 0.12f, size.z), "Mustard", null, true);
            foreach (var o in new[] { new Vector3(hx, 0, hz), new Vector3(-hx, 0, hz), new Vector3(hx, 0, -hz), new Vector3(-hx, 0, -hz) })
                Child(PrimitiveType.Cube, "Post", cage, o + Vector3.up * size.y / 2, new Vector3(0.12f, size.y, 0.12f), "Mustard");
            Child(PrimitiveType.Cube, "Back", cage, new Vector3(0, size.y / 2, hz), new Vector3(size.x, size.y, 0.05f), "Cage", null, true);
            Child(PrimitiveType.Cube, "SideL", cage, new Vector3(-hx, size.y / 2, 0), new Vector3(0.05f, size.y, size.z), "Cage", null, true);
            Child(PrimitiveType.Cube, "SideR", cage, new Vector3(hx, size.y / 2, 0), new Vector3(0.05f, size.y, size.z), "Cage", null, true);
            Child(PrimitiveType.Cube, "Rail", cage, new Vector3(0, 1.0f, -hz), new Vector3(size.x, 0.06f, 0.06f), "SafetyYellow");
            var lamp = new GameObject("CageLamp").AddComponent<Light>();
            lamp.transform.SetParent(cage, false);
            lamp.transform.localPosition = new Vector3(0, size.y - 0.4f, 0);
            lamp.range = 5f; lamp.intensity = 1f; lamp.color = new Color(1f, 0.85f, 0.6f);
            var plat = cage.gameObject.AddComponent<TourPlatform>();
            if (it.stops != null && it.stops.Length >= 2) plat.stops = it.stops;
            plat.speed = it.speed > 0 ? it.speed : 2f;
            plat.dwell = it.dwell > 0 ? it.dwell : 4f;
            if (!string.IsNullOrEmpty(it.label)) Label(it.label, V(it.p) + new Vector3(0, 2.4f, -hz - 0.3f), new Color(1f, 0.8f, 0.3f), parent, 0.07f);
        }

        /// <summary>능력 문 (TourGate). p = 가운데, s = 막는 크기.</summary>
        static void Gate(Item it, Transform parent)
        {
            Vector3 size = it.s != null && it.s.Length == 3 ? V(it.s) : new Vector3(0.3f, 2.4f, 1.4f);
            var root = new GameObject("Gate_" + it.kind);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = V(it.p) - Vector3.up * size.y / 2; // 바닥 기준
            var col = root.AddComponent<BoxCollider>();
            col.center = Vector3.up * size.y / 2;
            col.size = size;
            var g = root.AddComponent<TourGate>();
            g.blocker = col;
            g.height = size.y;
            g.inGame = s_Game;
            bool alongZ = size.z >= size.x;
            Vector3 panel = alongZ ? new Vector3(0.08f, size.y, size.z) : new Vector3(size.x, size.y, 0.08f);
            switch (it.kind)
            {
                case "dash":
                    g.need = TourGate.Need.Dash;
                    var sh = Child(PrimitiveType.Cube, "Shutter", root.transform, Vector3.up * size.y / 2, panel, "Mustard");
                    g.moving = sh.transform;
                    Child(PrimitiveType.Cube, "Stripe", sh.transform, new Vector3(0, -0.45f, 0), new Vector3(1.05f, 0.08f, 1.05f), "Hazard");
                    break;
                case "jam":
                {
                    g.need = TourGate.Need.Jam;
                    var lasers = new GameObject("Lasers");
                    lasers.transform.SetParent(root.transform, false);
                    for (int k = 0; k < 6; k++)
                    {
                        float y = 0.25f + k * (size.y - 0.4f) / 5f;
                        Child(PrimitiveType.Cube, "Laser", lasers.transform, new Vector3(0, y, 0), alongZ ? new Vector3(0.03f, 0.03f, size.z) : new Vector3(size.x, 0.03f, 0.03f), "RedGlow");
                    }
                    var l = new GameObject("Glow").AddComponent<Light>();
                    l.transform.SetParent(lasers.transform, false);
                    l.transform.localPosition = Vector3.up * size.y / 2; l.color = new Color(1f, 0.15f, 0.1f); l.range = 4f; l.intensity = 1.2f;
                    g.hideWhenOpen = new[] { lasers };
                    break;
                }
                case "locked":
                {
                    g.need = TourGate.Need.Locked;
                    var door = Child(PrimitiveType.Cube, "WhiteDoor", root.transform, Vector3.up * size.y / 2, panel, "LightPanel");
                    g.moving = door.transform;
                    Child(PrimitiveType.Cube, "LockStripe", door.transform, new Vector3(0, 0.1f, 0), alongZ ? new Vector3(1.4f, 0.03f, 0.9f) : new Vector3(0.9f, 0.03f, 1.4f), "RedGlow");
                    break;
                }
                case "scan":
                {
                    g.need = TourGate.Need.Scan;
                    float half = alongZ ? size.z / 2 : size.x / 2;
                    var a = Child(PrimitiveType.Cube, "FrameL", root.transform, alongZ ? new Vector3(0, size.y / 2, -half) : new Vector3(-half, size.y / 2, 0), new Vector3(0.25f, size.y, 0.25f), "Screen");
                    var b = Child(PrimitiveType.Cube, "FrameR", root.transform, alongZ ? new Vector3(0, size.y / 2, half) : new Vector3(half, size.y / 2, 0), new Vector3(0.25f, size.y, 0.25f), "Screen");
                    var c = Child(PrimitiveType.Cube, "FrameTop", root.transform, new Vector3(0, size.y, 0), alongZ ? new Vector3(0.25f, 0.25f, size.z) : new Vector3(size.x, 0.25f, 0.25f), "Screen");
                    var curtain = Child(PrimitiveType.Cube, "ScanCurtain", root.transform, Vector3.up * size.y / 2, alongZ ? new Vector3(0.02f, size.y, size.z) : new Vector3(size.x, size.y, 0.02f), "Glass");
                    g.tintRenderers = new Renderer[] { a.GetComponent<Renderer>(), b.GetComponent<Renderer>(), c.GetComponent<Renderer>() };
                    g.hideWhenOpen = new[] { curtain };
                    break;
                }
            }
            if (!s_Game && !string.IsNullOrEmpty(it.label)) Label(it.label, root.transform.localPosition + Vector3.up * (size.y + 0.4f), new Color(1f, 0.55f, 0.25f), parent, 0.08f);
        }

        /// <summary>
        /// 들어가 숨는 칸 (HideSpot). p = 바닥 가운데, r[1] = 앞(+Z)이 향하는 방향, s = 폭 · 높이 · 깊이, kind = locker/closet/stall/hatch.
        /// 이름에 Locker · Cabinet · Crate를 쓰지 않는다 (ArtPass가 팩 모델로 바꿔 버린다).
        /// </summary>
        static void Hide(Item it, Transform parent)
        {
            Vector3 sz = it.s != null && it.s.Length == 3 ? V(it.s) : new Vector3(0.85f, 2f, 0.6f);
            float w = sz.x, h = sz.y, d = sz.z, t = 0.05f;
            var root = new GameObject(string.IsNullOrEmpty(it.name) ? "HideSpot" : it.name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = V(it.p);
            root.transform.localRotation = Quaternion.Euler(0, it.r != null && it.r.Length == 3 ? it.r[1] : 0f, 0);
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0, h / 2, 0); col.size = sz;
            var hs = root.AddComponent<HideSpot>();
            hs.size = sz;
            string body = "OffWhite", trim = "DarkSteel";
            switch (it.kind)
            {
                case "closet": hs.kind = HideSpot.Kind.Closet; body = "PipeGray"; hs.capacity = 1; break;
                case "stall": hs.kind = HideSpot.Kind.Stall; body = "DarkSteel"; trim = "PipeGray"; break;
                case "hatch": hs.kind = HideSpot.Kind.Hatch; body = "DarkSteel"; trim = "Rust"; hs.crouch = true; break;
                default: hs.kind = HideSpot.Kind.Locker; break;
            }
            Transform R = root.transform;
            // 몸통: 뒤 · 옆 · 위 · 아래 판
            Child(PrimitiveType.Cube, "HS_Back", R, new Vector3(0, h / 2, -d / 2 + t / 2), new Vector3(w, h, t), body);
            Child(PrimitiveType.Cube, "HS_SideL", R, new Vector3(-w / 2 + t / 2, h / 2, 0), new Vector3(t, h, d), body);
            Child(PrimitiveType.Cube, "HS_SideR", R, new Vector3(w / 2 - t / 2, h / 2, 0), new Vector3(t, h, d), body);
            Child(PrimitiveType.Cube, "HS_Top", R, new Vector3(0, h - t / 2, 0), new Vector3(w + 0.04f, t, d + 0.04f), trim);
            Child(PrimitiveType.Cube, "HS_Base", R, new Vector3(0, 0.04f, 0), new Vector3(w + 0.02f, 0.08f, d + 0.02f), trim);
            // 문: 경첩(왼쪽 끝)을 축으로 도는 빈 물체 아래에 판
            var hinge = new GameObject("HideDoor").transform;
            hinge.SetParent(R, false);
            hinge.localPosition = new Vector3(-w / 2 + 0.03f, 0, d / 2 - 0.02f);
            float dw = w - 0.08f, dh = h - 0.14f;
            var panel = Child(PrimitiveType.Cube, "HS_DoorPanel", hinge, new Vector3(dw / 2 + 0.01f, 0.08f + dh / 2, 0), new Vector3(dw, dh, 0.035f), it.kind == "stall" ? "Glass" : body);
            hs.hinge = hinge;
            switch (it.kind)
            {
                case "hatch":
                    // 점검구: 격자 문 + 위로 지나가는 배관 두 줄
                    for (int k = 0; k < 4; k++)
                        Child(PrimitiveType.Cube, "HS_Grate", hinge, new Vector3(dw / 2, 0.25f + k * (dh - 0.2f) / 4f, 0.025f), new Vector3(dw * 0.9f, 0.04f, 0.02f), "BlackRubber");
                    for (int k = 0; k < 2; k++)
                        Child(PrimitiveType.Cylinder, "HS_Pipe", R, new Vector3(0, h + 0.12f + k * 0.22f, -d / 2 + 0.15f + k * 0.2f), new Vector3(0.14f, w / 2 + 0.4f, 0.14f), k == 0 ? "PipeGray" : "Rust", new Vector3(0, 0, 90));
                    Child(PrimitiveType.Cube, "HS_Plate", R, new Vector3(0, h - 0.12f, d / 2 + 0.005f), new Vector3(0.36f, 0.08f, 0.01f), "Mustard");
                    break;
                case "stall":
                    // 빈 충전 칸: 안쪽 꺼진 충전판 + 위 번호등(꺼짐)
                    Child(PrimitiveType.Cube, "HS_Pad", R, new Vector3(0, h * 0.55f, -d / 2 + 0.08f), new Vector3(w * 0.5f, h * 0.45f, 0.03f), "BlackRubber");
                    Child(PrimitiveType.Cube, "HS_NumberLamp", R, new Vector3(0, h + 0.08f, d / 2 - 0.05f), new Vector3(0.4f, 0.12f, 0.06f), "DarkSteel");
                    break;
                case "closet":
                    // 청소 도구함: 가운데 세로 이음 + 손잡이 + 아래 환기 틈
                    Child(PrimitiveType.Cube, "HS_Seam", hinge, new Vector3(dw / 2, 0.08f + dh / 2, 0.02f), new Vector3(0.015f, dh, 0.01f), "BlackRubber");
                    Child(PrimitiveType.Cube, "HS_Handle", hinge, new Vector3(dw / 2 - 0.08f, 1.05f, 0.03f), new Vector3(0.03f, 0.18f, 0.03f), "DarkSteel");
                    Child(PrimitiveType.Cube, "HS_Handle", hinge, new Vector3(dw / 2 + 0.08f, 1.05f, 0.03f), new Vector3(0.03f, 0.18f, 0.03f), "DarkSteel");
                    for (int k = 0; k < 3; k++)
                        Child(PrimitiveType.Cube, "HS_Vent", hinge, new Vector3(dw / 2, 0.22f + k * 0.06f, 0.02f), new Vector3(dw * 0.6f, 0.02f, 0.01f), "BlackRubber");
                    break;
                default:
                    // 사물함: 위쪽 환기 틈 + 손잡이 + 번호판
                    for (int k = 0; k < 4; k++)
                        Child(PrimitiveType.Cube, "HS_Vent", hinge, new Vector3(dw / 2, dh - 0.12f - k * 0.06f, 0.02f), new Vector3(dw * 0.55f, 0.02f, 0.01f), "BlackRubber");
                    Child(PrimitiveType.Cube, "HS_Handle", hinge, new Vector3(dw - 0.1f, 1.05f, 0.03f), new Vector3(0.03f, 0.2f, 0.03f), "DarkSteel");
                    Child(PrimitiveType.Cube, "HS_NumberPlate", hinge, new Vector3(dw / 2, dh - 0.45f, 0.02f), new Vector3(0.2f, 0.1f, 0.01f), "Mustard");
                    break;
            }
            // 숨을 수 있는 칸 표시는 화면의 로봇 시야 표시(코드 스레드)로 한다. 문틈 불빛은 뺐다 (은률 님).
            var inside = new GameObject("Inside").transform; inside.SetParent(R, false); inside.localPosition = new Vector3(0, 0.08f, 0);
            var exit = new GameObject("Exit").transform; exit.SetParent(R, false); exit.localPosition = new Vector3(0, 0, d / 2 + 0.7f);
            hs.inside = inside; hs.exit = exit;
        }

        /// <summary>작업 로봇 U-07 모델. kind: work(작업 동작) / stand / sleep(정지). 모델이 없으면 건너뛴다.</summary>
        static void Npc(Item it, Transform parent)
        {
            if (s_U07 == null) s_U07 = AssetDatabase.LoadAssetAtPath<GameObject>(U07Path);
            if (s_U07 == null) return;
            float yaw = it.r != null && it.r.Length == 3 ? it.r[1] : 0f;
            var root = new GameObject("Robot_" + (it.kind ?? "work"));
            root.transform.SetParent(parent, false);
            root.transform.localPosition = V(it.p);
            root.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(s_U07);
            model.name = "Model";
            model.transform.SetParent(root.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            foreach (var c in model.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
            // 키 1.8 m, 얼굴이 앞(+Z)을 보게: 챕터 1 빌더의 맞춤 함수를 그대로 쓴다
            if (s_Fit == null) s_Fit = typeof(PrototypeSceneBuilder).GetMethod("FitRobotModel", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            if (s_Fit != null) s_Fit.Invoke(null, new object[] { model.transform, 1.8f });
            var col = root.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0, 0.9f, 0); col.height = 1.8f; col.radius = 0.3f;
            var vis = root.AddComponent<RobotVisual>();
            vis.model = model.transform;
            vis.workingOverride = it.kind == "work";
            vis.frozen = it.kind == "sleep";
            if (!string.IsNullOrEmpty(it.label)) Label(it.label, V(it.p) + Vector3.up * 2.2f, new Color(0.92f, 0.92f, 0.9f), parent, 0.08f);
        }

        static void Fx(Item it, Transform parent)
        {
            if (it.kind != "mist") return;
            // 낮은 반투명 판 여러 장으로 만든 가짜 안개 (충돌 없음)
            Color c = it.c != null && it.c.Length >= 3 ? new Color(it.c[0], it.c[1], it.c[2]) : Color.gray;
            Vector3 p = V(it.p), s = V(it.s);
            var root = new GameObject("Mist").transform;
            root.SetParent(parent, false);
            for (int k = 0; k < 4; k++)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.DestroyImmediate(q.GetComponent<Collider>());
                q.name = "MistLayer";
                q.transform.SetParent(root, false);
                q.transform.localPosition = p + new Vector3(0, (k - 1.5f) * s.y * 0.25f, 0);
                q.transform.localScale = new Vector3(s.x * (1f - k * 0.08f), 0.02f, s.z * (1f - k * 0.08f));
                var mr = q.GetComponent<MeshRenderer>();
                mr.sharedMaterial = MistMat(c);
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        static GameObject Child(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, string mat, Vector3? euler = null, bool collider = false)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            if (euler.HasValue) go.transform.localRotation = Quaternion.Euler(euler.Value);
            if (!collider) Object.DestroyImmediate(go.GetComponent<Collider>());
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = Mat(mat);
            if (mat.EndsWith("Glow")) mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        /// <summary>늘 보이는 글자판 (번호판, 이름표, 방송 문구). 앞뒤 양면, 방향 고정, H 키와 상관없이 보인다.</summary>
        static void Sign(Item it, Transform parent)
        {
            if (string.IsNullOrEmpty(it.label)) return;
            float yaw = it.r != null && it.r.Length == 3 ? it.r[1] : 0f;
            float size = it.s != null && it.s.Length > 0 ? it.s[0] : 0.05f;
            Color color = it.c != null && it.c.Length >= 3 ? new Color(it.c[0], it.c[1], it.c[2]) : new Color(0.1f, 0.1f, 0.12f);
            var go = new GameObject("Sign_" + it.label);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = V(it.p);
            go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            // 한 장만 둔다. 글자 재질이 뒷면도 그려서 앞뒤 두 장이면 글자가 겹쳐 보였다.
            // 뒤에서 보면 SignFlip이 180도 돌려 어느 쪽에서든 바르게 읽힌다 (챕터 쪽 글자판과 같은 방식).
            var face = new GameObject("Face");
            face.transform.SetParent(go.transform, false);
            var tm = face.AddComponent<TextMesh>();
            tm.text = it.label;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.characterSize = size;
            tm.fontSize = 48;
            tm.color = color;
            if (s_Font != null)
            {
                tm.font = s_Font;
                face.GetComponent<MeshRenderer>().sharedMaterial = s_Font.material;
            }
            face.AddComponent<SignFlip>();
        }

        static void Label(string text, Vector3 localPos, Color color, Transform parent, float size)
        {
            if (s_Game) return; // 게임 씬에는 둘러보기 글자를 넣지 않는다
            // 앞뒤 두 장: 어느 쪽에서 봐도 글자가 뒤집혀 보이지 않는다 (Play 전 Scene 창에서도)
            var go = new GameObject("Label_" + text);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            for (int side = 0; side < 2; side++)
            {
                var face = new GameObject(side == 0 ? "Front" : "Back");
                face.transform.SetParent(go.transform, false);
                face.transform.localRotation = Quaternion.Euler(0, side * 180f, 0);
                var tm = face.AddComponent<TextMesh>();
                tm.text = Wrap(text, 18);
                tm.anchor = TextAnchor.MiddleCenter;
                tm.alignment = TextAlignment.Center;
                tm.characterSize = size;
                tm.fontSize = 48;
                tm.color = color;
                if (s_Font != null)
                {
                    tm.font = s_Font;
                    face.GetComponent<MeshRenderer>().sharedMaterial = s_Font.material;
                }
            }
            var bb = go.AddComponent<TourSpin>();
            bb.mode = TourSpin.Mode.Billboard;
        }

        static string Wrap(string s, int max)
        {
            if (s.Length <= max) return s;
            var parts = s.Split(' ');
            var sb = new System.Text.StringBuilder();
            int line = 0;
            foreach (var w in parts)
            {
                if (line > 0 && line + w.Length + 1 > max) { sb.Append('\n'); line = 0; }
                else if (line > 0) { sb.Append(' '); line++; }
                sb.Append(w); line += w.Length;
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- 둘러보는 사람
        static void BuildWalker(RoomInfo start)
        {
            var go = new GameObject("RoomTourWalker");
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0, 0.9f, 0); cc.stepOffset = 0.4f; cc.slopeLimit = 50f;
            go.transform.position = start != null ? start.SpawnWorld : Vector3.up;
            go.transform.rotation = Quaternion.Euler(0, 180, 0);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(go.transform, false);
            camGo.transform.localPosition = new Vector3(0, 1.6f, 0);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.10f, 0.11f, 0.13f);
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 200f;
            cam.fieldOfView = 75f;
            camGo.AddComponent<AudioListener>();

            var tour = go.AddComponent<RoomTour>();
            tour.viewCamera = cam;
        }

        // ---------------------------------------------------------------- 도우미
        static Vector3 V(float[] a) => a != null && a.Length >= 3 ? new Vector3(a[0], a[1], a[2]) : Vector3.zero;

        static void SetStatic(GameObject go)
        {
            go.isStatic = true;
            foreach (Transform t in go.transform) SetStatic(t.gameObject);
        }

        static void EnsureFolder(string parent, string child)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + child)) AssetDatabase.CreateFolder(parent, child);
        }
    }
}
