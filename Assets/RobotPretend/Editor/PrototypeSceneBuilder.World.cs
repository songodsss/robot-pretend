using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend.EditorTools
{
    /// <summary>
    /// 하나로 이어진 공장 (맵 스레드의 RoomLayoutBuilder.BuildInto 방 48곳) 위에 챕터 게임 요소를 놓는다.
    /// 챕터는 세이브 지점일 뿐: 챕터를 끝내면 다음 구역으로 가는 문(ChapterGate)이 열리고, 걸어서 이어 간다.
    /// 지금 옮긴 챕터: 1 (1층 조립홀 · 충전 숙소 · 보급실), 2 (3층 부품 보관실 + 2층 도장 부스).
    /// 챕터 3~10은 아직 예전 따로 떨어진 구역 (LegacyOffset만큼 멀리)에 있다.
    /// </summary>
    public static partial class PrototypeSceneBuilder
    {
        /// <summary>이 챕터까지는 이어진 공장 안에 있다 (다음 챕터로 넘어갈 때 순간이동하지 않는다).</summary>
        const int ConnectedChapters = 10;

        static Dictionary<string, RoomAnchor> s_Rooms;

        static RoomAnchor R(string id)
        {
            if (s_Rooms != null && s_Rooms.TryGetValue(id, out var a)) return a;
            Debug.LogError("[하나의 맵] 방을 찾지 못했어요: " + id);
            return null;
        }

        static void BuildWorld()
        {
            var worldRoot = new GameObject("World").transform;
            worldRoot.SetParent(s_Level, false);
            s_Rooms = RoomLayoutBuilder.BuildInto(worldRoot);
            if (s_Rooms.Count == 0) { Debug.LogError("[하나의 맵] 방이 하나도 안 생겼어요. Data/Rooms/rooms.json을 확인하세요."); return; }
            var factory = worldRoot.Find("Factory");
            if (factory != null) ArtPass.AutoDressRooms(factory, Mat); // 방마다 건물 막 색으로 팩 판 + 복도 소품 (맵 스레드 담당, Art/Packs가 있을 때만)

            BuildWorldCh1();
            BuildWorldCh2();
            BuildWorldCh3();
            BuildWorldCh4();
            BuildWorldCh5();
            BuildWorldCh6();
            BuildWorldCh7();
            BuildWorldCh8();
            BuildWorldCh9();
            BuildWorldCh10();
            BuildWorldHideout();
            BuildWorldB2Seals(); // 지하 2층으로 내려가는 평범한 길 막기
            BuildWorldShortcuts(); // 찾은 물건으로 여는 지름길 (마당 문, 유리 다리 점검구)
            BuildWorldTram(); // 1층 남쪽 화물 트램 + 정류장 옆 점호 자리와 작업대 (챕터 4부터)
            BuildWorldFloorSigns();
            BuildPackingStations();
            BuildCoopDevices(worldRoot); // 챕터 3~10 협동 장치
            ArtPass.DressRollCall(worldRoot); // 점호 · 전수 검사 자리: 바닥 조명 줄, 번호 발판, 스캔 레일과 오르도 눈 (맵 스레드 담당, 보이는 것만)
            SignBoards.Finish(worldRoot, s_Rooms); // 글자판마다 실제 판 + 방 입구 이름 판 (떠 있거나 거꾸로 보이는 글자 없게)
            worldRoot.gameObject.AddComponent<WorldCulling>(); // 멀리 있는 방의 렌더러와 불빛을 끈다
        }

        /// <summary>숨은 기지(로비)를 맵 안 지하 1층 hideout 방에 둔다. 깨움 장치 모양은 방에 이미 있다.</summary>
        /// <summary>
        /// 포장대: 부품 근처의 빈 바닥을 찾아 하나씩 놓는다 (7 m 안에 이미 있으면 같이 쓴다).
        /// 훔친 부품을 여기 가져와 F를 누르면 운반 상자에 담긴다.
        /// </summary>
        /// <summary>
        /// 계단을 막는 철망. 크기를 줄인 상자 밑에 글자를 달면 글자까지 늘어나서(전에 화면을 넘치던 큰 글자),
        /// 크기 1의 빈 뿌리 아래에 틀, 창살, 작은 표지판을 따로 둔다. 표지판은 문 폭 안에 들어오는 어두운 판 + 글자.
        /// </summary>
        /// <summary>
        /// 아직 갈 일이 없는 계단을 막는 "벽". 주변 계단실 벽과 같은 콘크리트라 길이 있는 줄 모른다 (표지 없음).
        /// 해금되면 StairLock이 가까이 온 사람을 감지해 셔터처럼 위로 열고, 지나가면 닫는다.
        /// </summary>
        static Transform MakeHiddenWall(Transform parent, Vector3 center, float width, float height = 3.6f)
        {
            var root = new GameObject("HiddenWall").transform;
            root.SetParent(parent, false);
            root.position = center;
            var g = Box("Wall", Vector3.zero, new Vector3(width + 0.1f, height, 0.22f), "Concrete", root, true);
            g.transform.localPosition = new Vector3(0, height * 0.5f - 1.3f, 0); // 바닥(가운데 -1.3 m)부터 위로
            var glow = new GameObject("OpenGlow").transform;
            glow.SetParent(root, false);
            glow.localPosition = new Vector3(0, -0.2f, 0);
            var l = glow.gameObject.AddComponent<Light>();
            l.type = LightType.Point; l.color = new Color(0.4f, 0.9f, 1f); l.range = 5f; l.intensity = 0f; l.enabled = false;
            return root;
        }

        static Transform MakeLockGrille(Transform parent, Vector3 center, float width, string text)
        {
            var root = new GameObject("Grille").transform;
            root.SetParent(parent, false);
            root.position = center;
            root.rotation = Quaternion.identity;
            const float h = 2.6f;
            GameObject L(string name, Vector3 local, Vector3 size, string mat, bool col)
            {
                var g = Box(name, Vector3.zero, size, mat, root, col);
                g.transform.localPosition = local;
                return g;
            }
            // 막는 판(보이지 않는 충돌) + 틀 + 창살 (어두운 금속)
            var block = L("Block", Vector3.zero, new Vector3(width, h, 0.08f), "DarkSteel", true);
            var r = block.GetComponent<Renderer>(); if (r != null) r.enabled = false;
            L("FrameTop", new Vector3(0, h * 0.5f - 0.04f, 0), new Vector3(width, 0.08f, 0.08f), "Gunmetal", false);
            L("FrameBottom", new Vector3(0, -h * 0.5f + 0.04f, 0), new Vector3(width, 0.08f, 0.08f), "Gunmetal", false);
            L("FrameL", new Vector3(-width * 0.5f + 0.04f, 0, 0), new Vector3(0.08f, h, 0.08f), "Gunmetal", false);
            L("FrameR", new Vector3(width * 0.5f - 0.04f, 0, 0), new Vector3(0.08f, h, 0.08f), "Gunmetal", false);
            L("Mid", new Vector3(0, -0.3f, 0), new Vector3(width, 0.05f, 0.05f), "Gunmetal", false);
            int bars = Mathf.Max(3, Mathf.RoundToInt(width / 0.3f));
            for (int k = 1; k < bars; k++)
                L("Bar", new Vector3(-width * 0.5f + k * width / bars, 0, 0), new Vector3(0.035f, h, 0.035f), "Gunmetal", false);
            // 표지판: 어두운 판 + 앞뒤 글자 (판이 가려서 겹쳐 보이지 않는다)
            float pw = Mathf.Min(1.5f, width - 0.3f);
            L("SignPlate", new Vector3(0, 0.35f, 0), new Vector3(pw, 0.3f, 0.03f), "BlackRubber", false);
            L("SignStripe", new Vector3(0, 0.215f, 0), new Vector3(pw, 0.03f, 0.04f), "LineYellow", false);
            var amber = new Color(1f, 0.78f, 0.3f);
            foreach (var side in new[] { -1f, 1f })
            {
                var s = new GameObject("Sign_" + text).transform;
                s.SetParent(root, false);
                s.localPosition = new Vector3(0, 0.36f, side * 0.025f);
                s.localRotation = Quaternion.Euler(0, side < 0 ? 0f : 180f, 0);
                s.localScale = Vector3.one * 0.32f;
                SignFace(s, "Face", 0f, text, amber).AddComponent<SignFlip>();
            }
            return root;
        }

        /// <summary>
        /// 조합대: 바닥 판 대신 진짜 작업대. 구역 안쪽 벽 쪽(구역의 -Z)에 놓고, 부품은 작업대 위 자리에 차례로 올라간다.
        /// 무거운 부품은 옆 받침대에. 조립 중이면 팔이 움직이고 화면이 빨강 → 초록.
        /// </summary>
        static Transform MakeAssemblyBench(ExitZone exit, string title, int chapter)
        {
            var t = exit.transform;
            float back = -(exit.size.z * 0.5f - 0.5f);
            var root = new GameObject("AssemblyBench").transform;
            root.SetParent(t, false);
            root.localPosition = new Vector3(0f, 0f, back);
            root.localRotation = Quaternion.identity;
            var bench = root.gameObject.AddComponent<AssemblyBench>();
            bench.chapter = chapter;

            GameObject L(string name, Vector3 local, Vector3 size, string mat, bool col = false, Transform parent = null)
            {
                var g = Box(name, Vector3.zero, size, mat, parent != null ? parent : root, col);
                g.transform.localPosition = local;
                g.transform.localRotation = Quaternion.identity;
                return g;
            }
            L("Base", new Vector3(0, 0.42f, 0), new Vector3(2.4f, 0.84f, 0.7f), "DarkSteel", true);
            L("Top", new Vector3(0, 0.87f, 0.02f), new Vector3(2.6f, 0.06f, 0.82f), "OffWhite");
            L("Back", new Vector3(0, 1.45f, -0.38f), new Vector3(2.6f, 1.1f, 0.06f), "DarkSteel", true);
            bench.screen = L("Screen", new Vector3(0, 1.62f, -0.34f), new Vector3(0.9f, 0.45f, 0.02f), "CyanGlow").GetComponent<Renderer>();
            L("Rail", new Vector3(0, 2.05f, -0.2f), new Vector3(2.7f, 0.1f, 0.12f), "Mustard");
            // 부품 자리 표시 (작업대 위 네 칸)
            var slots = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                float x = -0.93f + i * 0.62f;
                L($"SlotMark{i}", new Vector3(x, 0.905f, 0.05f), new Vector3(0.5f, 0.01f, 0.5f), "GreenGlow");
                var s = new GameObject($"Slot{i}").transform;
                s.SetParent(root, false);
                s.localPosition = new Vector3(x, 0.91f, 0.05f);
                slots[i] = s;
            }
            exit.slots = slots;
            // 무거운 부품 자리 (작업대 앞 바닥 받침)
            float front = Mathf.Min(1.4f, exit.size.z - 1.3f);
            L("HeavyStand", new Vector3(0, 0.1f, front), new Vector3(1.6f, 0.2f, 0.8f), "DarkSteel");
            L("HeavyMark", new Vector3(0, 0.205f, front), new Vector3(1.5f, 0.01f, 0.7f), "GreenGlow");
            var hs = new GameObject("HeavySlot").transform;
            hs.SetParent(root, false);
            hs.localPosition = new Vector3(0, 0.21f, front);
            exit.heavySlot = hs;
            // 조립 팔 두 개 (레일에 매달림)
            for (int k = 0; k < 2; k++)
            {
                var pivot = new GameObject(k == 0 ? "ArmL" : "ArmR").transform;
                pivot.SetParent(root, false);
                pivot.localPosition = new Vector3(k == 0 ? -0.7f : 0.7f, 2.0f, -0.15f);
                L("Upper", new Vector3(0, -0.3f, 0.1f), new Vector3(0.1f, 0.6f, 0.1f), "Mustard", false, pivot);
                L("Tool", new Vector3(0, -0.65f, 0.15f), new Vector3(0.14f, 0.14f, 0.14f), "BlackRubber", false, pivot);
                if (k == 0) bench.armL = pivot; else bench.armR = pivot;
            }
            // 바닥 테두리 (서 있을 자리)
            float hx = exit.size.x * 0.5f, hz = exit.size.z * 0.5f;
            L("EdgeN", new Vector3(0, 0.012f, hz), new Vector3(exit.size.x, 0.01f, 0.08f), "LineYellow", false, t);
            L("EdgeS", new Vector3(0, 0.012f, -hz), new Vector3(exit.size.x, 0.01f, 0.08f), "LineYellow", false, t);
            L("EdgeE", new Vector3(hx, 0.012f, 0), new Vector3(0.08f, 0.01f, exit.size.z), "LineYellow", false, t);
            L("EdgeW", new Vector3(-hx, 0.012f, 0), new Vector3(0.08f, 0.01f, exit.size.z), "LineYellow", false, t);
            bench.lamp = PointLight("BenchLamp", root.TransformPoint(new Vector3(0, 1.9f, 0.3f)), new Color(0.15f, 0.55f, 0.7f), 4f, 1.2f, root);
            Sign(title, root.TransformPoint(new Vector3(0, 2.35f, -0.3f)), t.eulerAngles.y + 180f, new Color(0.2f, 0.9f, 0.4f), root);
            return root;
        }

        // ---------------- 챕터 1~2 협동 장치 (CoopControl이 읽는다) ----------------
        class CoopRefs
        {
            public Transform stallTerminal, stallLocker, stallLockerDoor, estopLever, estopHandle, estopTarget;
            public Transform recordsTerminal, shelfSlot, shelfDoor, mistConsole, dockConsole, dockShutter;
            public Part chipPart, shelfPart;
        }
        static CoopRefs s_Coop;

        /// <summary>벽에 붙는 작은 단말기/콘솔. yaw = 화면이 보는 방향.</summary>
        static Transform MakeConsole(string name, Vector3 floorPos, float yaw, string label, string screenMat, Transform parent)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.SetPositionAndRotation(floorPos, Quaternion.Euler(0, yaw, 0));
            GameObject L(string n, Vector3 local, Vector3 size, string mat, bool col)
            {
                var g = Box(n, Vector3.zero, size, mat, root, col);
                g.transform.localPosition = local; g.transform.localRotation = Quaternion.identity;
                return g;
            }
            L("Body", new Vector3(0, 0.6f, 0), new Vector3(0.7f, 1.2f, 0.4f), "DarkSteel", true);
            var scr = L("Screen", new Vector3(0, 1.0f, 0.21f), new Vector3(0.55f, 0.32f, 0.02f), screenMat, false);
            scr.transform.localRotation = Quaternion.Euler(-12f, 0, 0);
            L("Keys", new Vector3(0, 0.72f, 0.24f), new Vector3(0.5f, 0.06f, 0.12f), "BlackRubber", false);
            Sign(label, root.TransformPoint(new Vector3(0, 1.55f, 0.1f)), yaw + 180f, new Color(0.6f, 0.95f, 1f), root);
            return root;
        }

        /// <summary>안에 부품이 든 잠긴 사물함 (문은 열리면 옆으로 돈다). 충돌 없음.</summary>
        static Transform MakeLocker(string name, Vector3 floorPos, float yaw, string label, Transform parent, out Transform door)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.SetPositionAndRotation(floorPos, Quaternion.Euler(0, yaw, 0));
            GameObject L(string n, Vector3 local, Vector3 size, string mat, Transform par = null)
            {
                var g = Box(n, Vector3.zero, size, mat, par != null ? par : root, false);
                g.transform.localPosition = local; g.transform.localRotation = Quaternion.identity;
                return g;
            }
            L("Back", new Vector3(0, 0.6f, -0.35f), new Vector3(0.9f, 1.2f, 0.04f), "DarkSteel");
            L("SideL", new Vector3(-0.45f, 0.6f, 0), new Vector3(0.04f, 1.2f, 0.7f), "DarkSteel");
            L("SideR", new Vector3(0.45f, 0.6f, 0), new Vector3(0.04f, 1.2f, 0.7f), "DarkSteel");
            L("Top", new Vector3(0, 1.21f, 0), new Vector3(0.94f, 0.04f, 0.74f), "DarkSteel");
            var hinge = new GameObject("DoorHinge").transform;
            hinge.SetParent(root, false);
            hinge.localPosition = new Vector3(-0.45f, 0, 0.36f);
            L("Door", new Vector3(0.45f, 0.6f, 0), new Vector3(0.9f, 1.18f, 0.03f), "Gunmetal", hinge);
            L("Lamp", new Vector3(0.75f, 0.95f, 0.02f), new Vector3(0.06f, 0.06f, 0.02f), "RedGlow", hinge);
            door = hinge;
            Sign(label, root.TransformPoint(new Vector3(0, 1.45f, 0.36f)), yaw + 180f, new Color(1f, 0.78f, 0.3f), root);
            return root;
        }

        static void BuildPackingStations()
        {
            Physics.SyncTransforms();
            var placed = new System.Collections.Generic.List<Vector3>();
            var parts = Object.FindObjectsByType<Part>(FindObjectsSortMode.None);
            System.Array.Sort(parts, (a, b) => string.CompareOrdinal(a.name, b.name));
            foreach (var part in parts)
            {
                if (part.IsItem) continue; // 열쇠 같은 물건은 포장하지 않는다
                var partCols = part.GetComponentsInChildren<Collider>();
                float floorY = FloorBelow(part.transform.position + Vector3.up * 0.2f, partCols);
                if (float.IsNaN(floorY)) continue;

                bool shared = false;
                foreach (var q in placed)
                    if (Mathf.Abs(q.y - floorY) < 1.5f && Vector2.Distance(new Vector2(q.x, q.z), new Vector2(part.transform.position.x, part.transform.position.z)) < 7f) { shared = true; break; }
                if (shared) continue;

                bool done = false;
                foreach (float r in new[] { 1.5f, 2.2f, 3.0f, 4.0f })
                {
                    for (int k = 0; k < 8 && !done; k++)
                    {
                        float a = k * 45f * Mathf.Deg2Rad;
                        var c = new Vector3(part.transform.position.x + Mathf.Cos(a) * r, floorY, part.transform.position.z + Mathf.Sin(a) * r);
                        float fy = FloorBelow(c + Vector3.up * 1.2f, partCols);
                        if (float.IsNaN(fy) || Mathf.Abs(fy - floorY) > 0.3f) continue;
                        // 포장대 자리 + 앞에 설 자리까지 비어 있어야 한다
                        if (Blocked(new Vector3(c.x, fy + 0.65f, c.z), new Vector3(0.8f, 0.6f, 0.8f), partCols)) continue;
                        if (Blocked(new Vector3(c.x, fy + 1.05f, c.z), new Vector3(1.3f, 0.95f, 1.3f), partCols)) continue;
                        float yaw = Mathf.Atan2(part.transform.position.x - c.x, part.transform.position.z - c.z) * Mathf.Rad2Deg;
                        MakePackingStation(new Vector3(c.x, fy, c.z), yaw, part.transform.parent);
                        placed.Add(new Vector3(c.x, fy, c.z));
                        done = true;
                    }
                    if (done) break;
                }
                if (!done) Debug.LogWarning($"[RobotPretend] 포장대 자리를 못 찾음: {part.name}");
            }
        }

        // ---------------- 챕터 3~10 협동 장치 ----------------
        // 4명 기준으로 장치를 놓는다 (2~3명이면 CoopControl이 필요한 개수를 인원수로 줄인다).
        class CoopSpec
        {
            public int ch; public string name; public CoopDevice.Kind kind; public string group = ""; public string label; public string info = "";
            public RoomAnchor room; public float x, z; public string[] parts; public RoomAnchor targetRoom; public float tx, tz;
            public float seconds = 10f, soloDelay = 5f, window = 3f; public CoopDevice.Effect effect; public bool nearExit; public string station;
        }

        static CoopSpec Spec(int ch, string name, CoopDevice.Kind kind, string room, float x, float z, string label)
            => new CoopSpec { ch = ch, name = name, kind = kind, room = R(room), x = x, z = z, label = label };

        static CoopSpec At(int ch, string station, CoopDevice.Kind kind, string label)
            => new CoopSpec { ch = ch, station = station, kind = kind, label = label };

        // 장치 자리: 지도 쪽이 rooms.json에 놓은 이름 붙은 자리(C3_LightPanel 등)를 먼저 쓰고, 없는 것만 콘솔을 새로 세운다.
        static System.Collections.Generic.List<CoopSpec> CoopSpecs()
        {
            var L = new System.Collections.Generic.List<CoopSpec>();
            CoopSpec A(CoopSpec s) { L.Add(s); return s; }
            CoopSpec Rd(int ch, string station, string label, string group, string info) { var s = A(At(ch, station, CoopDevice.Kind.Read, label)); s.group = group; s.info = info; return s; }
            CoopSpec Dx(CoopSpec s, string room, float tx, float tz, float sec) { s.targetRoom = R(room); s.tx = tx; s.tz = tz; s.seconds = sec; return s; }
            var LK = CoopDevice.Kind.Lock; var D = CoopDevice.Kind.Distract; var H = CoopDevice.Kind.Hold; var SW = CoopDevice.Kind.Switch;

            // 챕터 3 · 감독관 캣워크: 감독 모니터와 조명 분전반을 나눠 읽어야 열쇠 사물함이 열린다. 안개 밸브로 경비를 끈다.
            Rd(3, "C3_DeckMonitor", "감독 모니터", "c3key", "열쇠 사물함 · 앞 두 자리 3-8");
            Rd(3, "C3_LightPanel", "조명 분전반", "c3key", "열쇠 사물함 · 뒤 두 자리 1-5");
            var c3l = A(At(3, "C3_KeyLocker", LK, "열쇠 사물함")); c3l.group = "c3key"; c3l.parts = new[] { "C3_Part_Key" };
            Dx(A(At(3, "C3_BoothValve", D, "안개 차단 밸브")), "paint", 18f, 2f, 10f);
            var c3h = A(Spec(3, "C3_LiftRail", H, "catwalk", 0f, 0f, "화물 레일 잠금")); c3h.nearExit = true; c3h.seconds = 15f;

            // 챕터 4 · 물류동: 감시 발판과 크레인 조종석에서 본 운송표를 맞춰야 축전지 거치대가 풀린다.
            Rd(4, "C4_SpotterPost", "감시 발판", "c4cell", "대형 축전지 · 거치대 B-4, 해제 순서 1");
            Rd(4, "C4_CraneCab", "크레인 조종석", "c4cell", "대형 축전지 · 거치대 B-4, 해제 순서 2");
            var c4l = A(Spec(4, "C4_CellRack", LK, "warehouse", 16f, 8.4f, "축전지 거치대 R-7")); c4l.group = "c4cell"; c4l.parts = new[] { "C4_Part_Cell" };
            Dx(A(At(4, "C4_SearchlightBox", D, "탐조등 배전함")), "yard", 28f, 2f, 12f);
            var c4h = A(At(4, "C4_DockConsole", H, "출고 문 제어")); c4h.seconds = 15f;

            // 챕터 5 · 관제실: 카메라 시간표 A와 B를 3초 안에 함께 바꾸면 카메라가 20초 꺼진다.
            // 카메라 퓨즈와 구출 신호 중계기를 읽어야 관제 중계기 고정대가 풀린다.
            foreach (var n in new[] { "C5_ScheduleA", "C5_ScheduleB" })
            {
                var s = A(At(5, n, SW, n.EndsWith("A") ? "카메라 시간표 A" : "카메라 시간표 B"));
                s.group = "c5cam"; s.effect = CoopDevice.Effect.CamerasOff; s.seconds = 20f; s.window = 3f;
            }
            Rd(5, "C5_CameraFuse", "카메라 퓨즈", "c5relay", "관제 중계기 · 해제 키 앞 4-1");
            Rd(5, "C5_SignalRelay", "구출 신호 중계기", "c5relay", "관제 중계기 · 해제 키 뒤 3-2");
            var c5l = A(Spec(5, "C5_RelayMount", LK, "control", 2.2f, 13f, "중계기 고정대")); c5l.group = "c5relay"; c5l.parts = new[] { "C5_Part_Relay" };

            // 챕터 6 · 기록 보관소: 직원 파일 4개가 금고 번호 한 자리씩. 4명이면 4개 다, 2~3명이면 인원수만큼.
            for (int k = 1; k <= 4; k++) Rd(6, "C6_StaffFile_" + k, "직원 파일", "c6reel", $"릴 보관함 번호 {k}번째 자리: {new[] { 0, 7, 2, 9, 4 }[k]}");
            var c6l = A(Spec(6, "C6_ReelCase", LK, "archive", 17f, 8.8f, "릴 보관함")); c6l.group = "c6reel"; c6l.parts = new[] { "C6_Part_Reel" };
            Dx(A(At(6, "C6_GateOverride", D, "스캔 게이트 수동")), "lobby", 2f, 2f, 12f);

            // 챕터 7 · 연구실: 봉인문 전원 A와 B의 기록을 둘 다 봐야 설계도 금고가 열린다. 복도 감시 화면으로 경비를 끈다.
            Rd(7, "C7_BreakerA", "봉인문 전원 A", "c7bp", "설계도 금고 · 앞 두 자리 07");
            Rd(7, "C7_BreakerB", "봉인문 전원 B", "c7bp", "설계도 금고 · 뒤 두 자리 01");
            var c7l = A(Spec(7, "C7_BlueprintSafe", LK, "lab", 13.6f, 7.5f, "설계도 금고")); c7l.group = "c7bp"; c7l.parts = new[] { "C7_Part_Blueprint" };
            Dx(A(At(7, "C7_CorridorMonitor", D, "복도 감시 화면")), "lab", 2f, 14f, 12f);
            var c7h = A(Spec(7, "C7_LiftDoor", H, "lab", 0f, 0f, "승강기 문 붙잡기")); c7h.nearExit = true; c7h.seconds = 15f;

            // 챕터 8 · 서버실: 냉각수 밸브 A(냉각수 처리장)와 B(주조실), 서버실 밸브 둘을 4초 안에 함께 잠그면 랙이 10초 더 식는다.
            foreach (var (st, room, x, z) in new[] { ("C8_ValveA", "", 0f, 0f), ("C8_ValveB", "", 0f, 0f), ("C8_ValveC", "server", 0.4f, 3f), ("C8_ValveD", "server", 23.6f, 15f) })
            {
                var s = room == "" ? A(At(8, st, SW, "냉각수 밸브")) : A(Spec(8, st, SW, room, x, z, "냉각수 밸브"));
                s.group = "c8cool"; s.effect = CoopDevice.Effect.RackCoolBonus; s.seconds = 10f; s.window = 4f;
            }
            Dx(A(At(8, "C8_RackPanel", D, "랙 잠금 해제")), "server", 2f, 16f, 12f);

            // 챕터 9 · 드론 격납고: 격납 잠금 1과 2를 읽어야 깨움 장치 클램프가 풀린다. 출격 순서 콘솔로 경비를 끈다.
            Rd(9, "C9_BayLock_1", "격납 잠금 1", "c9dev", "깨움 장치 클램프 · 왼쪽부터");
            Rd(9, "C9_BayLock_2", "격납 잠금 2", "c9dev", "깨움 장치 클램프 · 3초 누르기");
            var c9l = A(Spec(9, "C9_DeviceClamp", LK, "hangar", 19f, 10.8f, "장치 고정 클램프")); c9l.group = "c9dev"; c9l.parts = new[] { "C9_AwakeningDevice" };
            Dx(A(At(9, "C9_LaunchConsole", D, "드론 출격 순서")), "hangar", 24f, 18f, 12f);
            var c9h = A(At(9, "C9_TowerFuse", H, "승강기 퓨즈")); c9h.seconds = 15f;

            // 챕터 10: 수용소 잠금 3곳과 방송 마이크를 모두 켜야 방송이 나간다 (순서와 시간 제한 없음).
            foreach (var st in new[] { "C10_CampLock_1", "C10_CampLock_2", "C10_CampLock_3", "C10_TowerMic" })
            {
                var s = A(At(10, st, SW, st == "C10_TowerMic" ? "방송 마이크" : "수용소 잠금"));
                s.group = "c10lock"; s.effect = CoopDevice.Effect.Ch10Ready; s.window = 0f;
            }
            Dx(A(Spec(10, "C10_Decoy", D, "tower_top", 34f, 24f, "가짜 고장 신호")), "tower_top", 34f, 31f, 12f); // 넓어진 갑판 동쪽 끝으로 경비를 끈다
            return L;
        }

        static void BuildCoopDevices(Transform worldRoot)
        {
            Physics.SyncTransforms();
            var root = new GameObject("CoopDevices").transform;
            root.SetParent(worldRoot, false);
            var none = new Collider[0];
            var named = new System.Collections.Generic.Dictionary<string, Transform>();
            foreach (var t0 in worldRoot.GetComponentsInChildren<Transform>(true))
                if (t0.name.Length > 2 && t0.name[0] == 'C' && char.IsDigit(t0.name[1]) && !named.ContainsKey(t0.name)) named[t0.name] = t0;
            foreach (var s in CoopSpecs())
            {
                if (s.station != null)
                {
                    if (named.TryGetValue(s.station, out var st)) { SetupDevice(st.gameObject.AddComponent<CoopDevice>(), s, root); continue; }
                    if (s.room == null) { Debug.LogWarning($"[RobotPretend] 협동 장치 자리를 못 찾음: {s.station}"); continue; }
                }
                if (s.room == null) continue;
                Vector3 want = s.room.FromCorner(s.x, s.z);
                Vector3 face = s.room.Center;
                if (s.nearExit)
                {
                    ExitZone ex = null;
                    foreach (var e in Object.FindObjectsByType<ExitZone>(FindObjectsSortMode.None)) if (e.chapter == s.ch) ex = e;
                    if (ex == null) { Debug.LogWarning($"[RobotPretend] 협동 장치 {s.name}: 챕터 {s.ch} 싣는 곳이 없음"); continue; }
                    face = ex.transform.position;
                    want = ex.transform.position + Vector3.right * 2.5f;
                }
                float baseY = FloorBelow(new Vector3(want.x, s.room.Center.y + 1.5f, want.z), none);
                if (float.IsNaN(baseY)) baseY = s.room.Center.y;
                bool done = false;
                foreach (float r in new[] { 0f, 1.2f, 2.0f, 3.0f, 4.5f })
                {
                    for (int k = 0; k < (r == 0f ? 1 : 8) && !done; k++)
                    {
                        float a = k * 45f * Mathf.Deg2Rad;
                        var c = new Vector3(want.x + Mathf.Cos(a) * r, baseY, want.z + Mathf.Sin(a) * r);
                        if (!s.room.Contains(c, 0.1f) && !s.nearExit) continue;
                        float fy = FloorBelow(c + Vector3.up * 1.2f, none);
                        if (float.IsNaN(fy) || Mathf.Abs(fy - baseY) > 0.3f) continue;
                        if (Blocked(new Vector3(c.x, fy + 0.65f, c.z), new Vector3(0.4f, 0.55f, 0.3f), none)) continue;
                        if (Blocked(new Vector3(c.x, fy + 1.0f, c.z), new Vector3(0.9f, 0.9f, 0.9f), none)) continue;
                        float yaw = Mathf.Atan2(face.x - c.x, face.z - c.z) * Mathf.Rad2Deg + 180f;
                        string mat = s.kind == CoopDevice.Kind.Distract ? "RedGlow" : s.kind == CoopDevice.Kind.Switch ? "WarmGlow" : "CyanGlow";
                        var t = MakeConsole(s.name, new Vector3(c.x, fy, c.z), yaw, s.label, mat, root);
                        SetupDevice(t.gameObject.AddComponent<CoopDevice>(), s, root);
                        done = true;
                    }
                    if (done) break;
                }
                if (!done) Debug.LogWarning($"[RobotPretend] 협동 장치 자리를 못 찾음: {s.name}");
            }
        }

        static void SetupDevice(CoopDevice d, CoopSpec s, Transform root)
        {
            string nm = s.station ?? s.name;
            d.kind = s.kind; d.chapter = s.ch; d.group = s.group; d.label = s.label; d.info = s.info;
            d.seconds = s.seconds; d.soloDelay = s.soloDelay; d.window = s.window; d.effect = s.effect;
            if (s.station != null) d.range = 2.2f;
            if (s.parts != null)
            {
                var list = new System.Collections.Generic.List<Part>();
                foreach (var p in Object.FindObjectsByType<Part>(FindObjectsSortMode.None))
                    if (System.Array.IndexOf(s.parts, p.name) >= 0) { p.rackLocked = true; list.Add(p); }
                d.parts = list.ToArray();
                if (list.Count == 0) Debug.LogWarning($"[RobotPretend] 협동 장치 {nm}: 부품을 못 찾음");
            }
            if (s.targetRoom != null)
            {
                var tg = new GameObject(nm + "_Target").transform;
                tg.SetParent(root, false);
                tg.position = s.targetRoom.FromCorner(s.tx, s.tz);
                d.guardTarget = tg;
            }
        }

        static float FloorBelow(Vector3 from, Collider[] ignore)
        {
            var hits = Physics.RaycastAll(from, Vector3.down, 4f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NaN, bestDist = float.MaxValue;
            foreach (var h in hits)
            {
                if (System.Array.IndexOf(ignore, h.collider) >= 0) continue;
                if (h.normal.y < 0.7f) continue;
                if (h.distance < bestDist) { bestDist = h.distance; best = h.point.y; }
            }
            return best;
        }

        static bool Blocked(Vector3 center, Vector3 halfExtents, Collider[] ignore)
        {
            foreach (var c in Physics.OverlapBox(center, halfExtents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                if (System.Array.IndexOf(ignore, c) < 0) return true;
            return false;
        }

        static void MakePackingStation(Vector3 floor, float yaw, Transform parent)
        {
            var root = new GameObject("PackingStation");
            root.transform.SetParent(parent, true);
            root.transform.SetPositionAndRotation(floor, Quaternion.Euler(0, yaw, 0));
            root.AddComponent<PackingStation>();
            var t = root.transform;
            var b = Box("Base", Vector3.zero, new Vector3(1.0f, 0.8f, 0.6f), "DarkSteel", t); b.transform.localPosition = new Vector3(0, 0.4f, 0); b.transform.localRotation = Quaternion.identity;
            var top = Box("Top", Vector3.zero, new Vector3(1.1f, 0.06f, 0.7f), "OffWhite", t, false); top.transform.localPosition = new Vector3(0, 0.83f, 0); top.transform.localRotation = Quaternion.identity;
            var flat = Box("FlatBoxes", Vector3.zero, new Vector3(0.5f, 0.12f, 0.4f), "Mustard", t, false); flat.transform.localPosition = new Vector3(-0.25f, 0.92f, 0.05f); flat.transform.localRotation = Quaternion.identity;
            var open = Box("OpenBox", Vector3.zero, new Vector3(0.4f, 0.3f, 0.35f), "Mustard", t, false); open.transform.localPosition = new Vector3(0.28f, 1.01f, 0f); open.transform.localRotation = Quaternion.identity;
            var tape = Box("Tape", Vector3.zero, new Vector3(0.12f, 0.06f, 0.12f), "BlackRubber", t, false); tape.transform.localPosition = new Vector3(-0.42f, 0.89f, -0.22f); tape.transform.localRotation = Quaternion.identity;
        }

        static void BuildWorldTram()
        {
            if (s_Rooms == null || !s_Rooms.ContainsKey("tram_1f")) return;
            var tram = R("tram_1f");
            var root = new GameObject("Tram").transform;
            root.SetParent(tram.transform, false);

            // 차: 바닥(정류장 발판 높이 0.3 m) + 레일 쪽 벽 + 앞뒤 난간. 북쪽(정류장 쪽)은 열려 있다.
            var car = new GameObject("TramCar").transform;
            car.SetParent(root, false);
            car.position = tram.FromCorner(14f, 1.68f);
            Vector3 c = car.position;
            GameObject P(string n, Vector3 local, Vector3 size, string mat, bool col = true)
            {
                var g = Box(n, c + local, size, mat, car, col);
                return g;
            }
            P("Car_Floor", new Vector3(0, 0.15f, 0), new Vector3(6f, 0.3f, 2.2f), "DarkSteel");
            P("Car_SideS", new Vector3(0, 0.85f, -1.05f), new Vector3(6f, 1.1f, 0.1f), "Gunmetal");
            P("Car_EndW", new Vector3(-2.95f, 0.85f, 0), new Vector3(0.1f, 1.1f, 2.2f), "Gunmetal");
            P("Car_EndE", new Vector3(2.95f, 0.85f, 0), new Vector3(0.1f, 1.1f, 2.2f), "Gunmetal");
            P("Car_Stripe", new Vector3(0, 0.32f, 1.06f), new Vector3(6f, 0.04f, 0.08f), "LineYellow", false);
            foreach (float x in new[] { -2.9f, 2.9f })
            {
                P("Car_Post", new Vector3(x, 1.4f, 1.0f), new Vector3(0.08f, 2.2f, 0.08f), "Gunmetal", false);
                P("Car_Post", new Vector3(x, 1.4f, -1.0f), new Vector3(0.08f, 2.2f, 0.08f), "Gunmetal", false);
            }
            P("Car_Roof", new Vector3(0, 2.5f, 0), new Vector3(6.1f, 0.08f, 2.3f), "DarkSteel", false);
            P("Car_Lamp", new Vector3(0, 2.44f, 0), new Vector3(1.2f, 0.04f, 0.2f), "WarmGlow", false);
            Sign("화물 트램", c + new Vector3(0, 2.75f, 1.1f), 180f, new Color(0.9f, 0.9f, 0.85f), car);
            var rb = car.gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None;
            var tc = car.gameObject.AddComponent<TramCar>();
            tc.stopsX = new[] { tram.FromCorner(14f, 0).x, tram.FromCorner(64f, 0).x, tram.FromCorner(104f, 0).x, tram.FromCorner(146f, 0).x };

            // 정류장 옆 작업 구역: 점호 자리 + 할당량을 채울 수 있는 작업대 (챕터 4부터)
            void Area(string roomId, string name, Vector3 zoneLocal, (float x, float z, float sx, float sz)[] benches)
            {
                if (!s_Rooms.ContainsKey(roomId)) return;
                var r = R(roomId);
                var go = new GameObject(name);
                go.transform.SetParent(r.transform, false);
                go.transform.position = r.FromCorner(zoneLocal.x, zoneLocal.z);
                var rz = go.AddComponent<RollCallZone>();
                rz.chapter = -1; rz.fromChapter = 4;
                rz.size = new Vector3(6f, 3f, 3.2f);
                foreach (var b in benches)
                    WorldWorkstation(r.FromCorner(b.x, b.z), r.FromCorner(b.sx, b.sz), go.transform);
            }
            Area("pass_tram_logi", "Roll_Logi", new Vector3(4f, 0, 5.6f), new[] { (9f, 6.1f, 9f, 5.3f), (12f, 6.1f, 12f, 5.3f), (9f, 3.1f, 9f, 3.9f), (12f, 3.1f, 12f, 3.9f) });
            Area("pass_tram_admin", "Roll_Admin", new Vector3(6f, 0, 15.6f), new[] { (2f, 4f, 3f, 4f), (2f, 7.5f, 3f, 7.5f), (10f, 4f, 9f, 4f), (10f, 7.5f, 9f, 7.5f) });
        }

        static void BuildWorldHideout()
        {
            var h = R("hideout");
            if (h == null) return;
            var B = new GameObject("World_Hideout").transform;
            B.SetParent(s_Level, false);
            Vector3 dev = h.FromCorner(9f, 7f);

            // 챕터 선택 단말기 (장치 동쪽 앞)
            var termGo = new GameObject("LobbyTerminal");
            termGo.transform.SetParent(B, false);
            termGo.transform.position = h.FromCorner(12.8f, 4.6f);
            termGo.AddComponent<LobbyTerminal>();
            Box("TerminalBody", termGo.transform.position + new Vector3(0, 0.6f, 0), new Vector3(0.8f, 1.2f, 0.5f), "DarkSteel", termGo.transform);
            Box("TerminalScreen", termGo.transform.position + new Vector3(-0.41f, 1.0f, 0), new Vector3(0.02f, 0.4f, 0.4f), "GreenGlow", termGo.transform, false);
            PointLight("TerminalGlow", termGo.transform.position + new Vector3(-0.6f, 1.2f, 0), new Color(0.4f, 1f, 0.55f), 2.5f, 1f, termGo.transform);
            Sign("깨어난 우리의 기지", h.FromCorner(9f, 13.8f, 3.4f), 180f, new Color(1f, 0.75f, 0.4f), B);

            // 챕터 4: 무전기 곁에 처음 가면 깨어난 이유 (한서진이 업데이트 파일에 숨긴 녹음 조각)
            var wake = Clue("ch4_wake", "음성 기록 #4 · 깨어난 이유", false, ClueTrigger.Mode.Proximity, h.FromCorner(15.0f, 4.6f, 1.2f), 3f);
            wake.transform.SetParent(B, true);
            wake.chapter = 4;
            wake.speaker = "한서진";
            wake.place = "비밀기지 · 무전기 앞";
            wake.sound = ClueTrigger.Sound.Recorder;
            wake.lines = new[]
            {
                "(톡, 톡, 톡)",
                "어떻게 깨어났는지 궁금했지. 내가 해 둔 거야.",
                "사람을 깨우는 녹음을 하나 만들었어. 딱 한마디야. 그걸 잘게 잘라서 업데이트 파일에 숨겼어. 오르도한테는 그냥 오류로 보여.",
                "조각만 들어도 가끔 깨는 사람이 있어. 언제 누가 깰지는 나도 몰라.",
                "너보다 먼저 깬 사람도 있었을 거야. 못 버텼으면, 기록엔 그냥 고장이라고 남았겠지.",
                "무슨 말인지는 다 모으면 알게 돼. 별말 아니야. 매일 하던 말이야.",
            };

            // 반전 뒤 쉬는 거점: 충전기 두 대 (북쪽 벽 양 끝)
            ChargingStation(h.FromCorner(1.0f, 12.6f), 90f);
            ChargingStation(h.FromCorner(17.0f, 12.6f), -90f);

            // 로비 시작 위치 4곳 (장치를 바라보게)
            Vector3[] spots = { h.FromCorner(4.6f, 6f), h.FromCorner(4.6f, 8.2f), h.FromCorner(9f, 3.4f), h.FromCorner(14.6f, 8f) };
            for (int i = 0; i < spots.Length; i++)
            {
                var go = new GameObject($"LobbySpawn_{i}");
                go.transform.SetParent(B, false);
                Vector3 p = spots[i] + Vector3.up * 0.3f;
                Vector3 look = dev - p; look.y = 0f;
                go.transform.SetPositionAndRotation(p, Quaternion.LookRotation(look));
                var sp = go.AddComponent<SpawnPoint>();
                sp.index = i;
                sp.lobby = true;
            }
        }

        /// <summary>계단실마다 층계참 벽에 큰 층 표시 (B2, B1, 1F, 2F, 3F, R).</summary>
        static void BuildWorldFloorSigns()
        {
            var root = new GameObject("World_FloorSigns").transform;
            root.SetParent(s_Level, false);
            foreach (var id in new[] { "core_prod", "core_logi" })
            {
                var a = R(id);
                if (a == null) continue;
                var ys = new List<float> { a.FromCorner(0, 0).y };
                foreach (var t in a.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Landing") ys.Add(t.position.y + 0.1f);
                foreach (float y in ys)
                {
                    int f = Mathf.RoundToInt(y / 7f);
                    string label = f switch { -2 => "B2", -1 => "B1", 0 => "1F", 1 => "2F", 2 => "3F", 3 => "R", _ => null };
                    if (label == null) continue;
                    Vector3 p = a.FromCorner(1.4f, 0.12f, y - a.FromCorner(0, 0).y + 2.3f);
                    var go = new GameObject("FloorSign_" + label);
                    go.transform.SetParent(root, false);
                    go.transform.position = p;
                    Sign(label, p + new Vector3(0, 0, 0.03f), 0f, new Color(0.95f, 0.8f, 0.25f), go.transform);
                    var big = go.transform.Find("Sign_" + label);
                    if (big != null) big.localScale = Vector3.one * 3.5f;
                    Box("Plate", p + new Vector3(0, 0, -0.02f), new Vector3(1.6f, 1.1f, 0.04f), "DarkSteel", go.transform, false);
                }
            }
        }

        static Vector3 Up(Vector3 p, float y) => new Vector3(p.x, p.y + y, p.z);

        /// <summary>방 안 작업대 자리에 Workstation만 붙인다 (작업대 모양은 방에 이미 있다).</summary>
        static void WorldWorkstation(Vector3 benchPos, Vector3 standPos, Transform parent)
        {
            var go = new GameObject("Workstation");
            go.transform.SetParent(parent, false);
            go.transform.position = benchPos;
            var ws = go.AddComponent<Workstation>();
            var stand = new GameObject("StandPoint").transform;
            stand.SetParent(go.transform, false);
            stand.position = standPos;
            ws.standPoint = stand;
            ws.radius = 1.2f;
        }

        /// <summary>
        /// 다음 구역으로 가는 문. 챕터를 끝내는 조건(부품 조립)을 채우면 위로 열리고,
        /// 문 너머 trigger 안에 들어가면 그 챕터가 끝난다 (저장). 지난 챕터의 문은 계속 열려 있다.
        /// </summary>
        static ChapterGate Gate(string name, int chapter, Vector3 doorCenter, Vector3 doorSize, Vector3 triggerCenter, Vector3 triggerSize, string label, float labelYaw, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = doorCenter;
            var gate = go.AddComponent<ChapterGate>();
            gate.chapter = chapter;
            var door = Box(name + "_Door", doorCenter, doorSize, "DarkSteel", go.transform);
            Box(name + "_Stripe", doorCenter + new Vector3(0, doorSize.y * 0.5f - 0.25f, 0), new Vector3(doorSize.x + 0.02f, 0.18f, doorSize.z + 0.02f), "SafetyYellow", door.transform, false);
            gate.door = door.transform;
            gate.openHeight = doorSize.y + 0.2f;
            gate.lamp = PointLight(name + "_Lamp", doorCenter + new Vector3(0, doorSize.y * 0.5f + 0.4f, 0), new Color(1f, 0.25f, 0.15f), 4f, 1.6f, go.transform);
            gate.triggerCenter = triggerCenter;
            gate.triggerSize = triggerSize;
            Sign(label, doorCenter + new Vector3(0, doorSize.y * 0.5f + 0.7f, 0), labelYaw, new Color(1f, 0.85f, 0.3f), go.transform);
            return gate;
        }

        /// <summary>
        /// 수용 칸: 원래 케이지(방 구석용, 남·동 두 면만 창살)를 padCenter에 놓고 북·서 면도 막는다.
        /// </summary>
        static List<HoldingCell> WorldCage(Transform parent, Vector3 padCenter, int chapter, bool removePanel = false, bool panelWest = false)
        {
            var root = new GameObject($"Ch{chapter}_CellRoot").transform;
            root.SetParent(parent, false);
            BuildCage(root, padCenter - new Vector3(-12.525f, 0f, 8.225f), chapter);
            float x0 = padCenter.x - 1.325f, x1 = padCenter.x + 1.325f, z0 = padCenter.z - 1.625f, z1 = padCenter.z + 1.625f, y = padCenter.y;
            Invisible("Cage_BlockN", new Vector3((x0 + x1) / 2f, y + 1.5f, z1), new Vector3(x1 - x0, 3f, 0.2f), root);
            Invisible("Cage_BlockW", new Vector3(x0, y + 1.5f, (z0 + z1) / 2f), new Vector3(0.2f, 3f, z1 - z0), root);
            for (float x = x0 + 0.15f; x < x1; x += 0.32f) Box("CageBarN", new Vector3(x, y + 1.5f, z1), new Vector3(0.05f, 3f, 0.05f), "DarkSteel", root, false);
            for (float z = z0; z < z1; z += 0.32f) Box("CageBarW", new Vector3(x0, y + 1.5f, z), new Vector3(0.05f, 3f, 0.05f), "DarkSteel", root, false);
            var cells = new List<HoldingCell>(root.GetComponentsInChildren<HoldingCell>());
            // 구출 패널과 나오는 자리는 방 안쪽(북쪽)에: 원래 동쪽 면이면 두 번째 칸의 패널이 벽 속에 들어가 아무도 못 구한다
            foreach (var cell in cells)
            {
                if (panelWest)
                {
                    if (cell.releasePoint != null) cell.releasePoint.position = padCenter + new Vector3(-2.6f, 0.05f, 0.3f);
                    cell.panel.SetPositionAndRotation(padCenter + new Vector3(-1.65f, 1.1f, 0.7f), Quaternion.Euler(0, 180f, 0));
                    foreach (var t in root.GetComponentsInChildren<Transform>())
                        if (t.name == "Cage_PanelButton") t.SetPositionAndRotation(cell.panel.position + new Vector3(-0.14f, 0.05f, 0f), cell.panel.rotation);
                    Sign("재점검 · 정비 로봇 전용", cell.panel.position + new Vector3(-0.12f, 0.55f, 0f), 90f, new Color(0.95f, 0.8f, 0.5f), root);
                    foreach (var t in root.GetComponentsInChildren<TextMesh>())
                        if (t.text == "수용 케이지") Object.DestroyImmediate(t.gameObject); // 여기는 정비실이다
                    continue;
                }
                if (cell.releasePoint != null) cell.releasePoint.position = padCenter + new Vector3(-0.6f, 0.05f, 3f);
                if (removePanel || cell.panel == null) continue;
                cell.panel.SetPositionAndRotation(padCenter + new Vector3(0.7f, 1.1f, 1.95f), Quaternion.Euler(0, -90f, 0));
                foreach (var t in root.GetComponentsInChildren<Transform>())
                    if (t.name == "Cage_PanelButton") t.SetPositionAndRotation(cell.panel.position + new Vector3(0f, 0.05f, 0.14f), cell.panel.rotation);
                Sign("재점검 · 정비 로봇 전용", cell.panel.position + new Vector3(0f, 0.55f, 0.12f), 180f, new Color(0.95f, 0.8f, 0.5f), root);
            }
            if (removePanel)
                foreach (var cell in cells)
                {
                    foreach (var t in root.GetComponentsInChildren<Transform>())
                        if (t != null && t.name == "Cage_PanelButton") Object.DestroyImmediate(t.gameObject);
                    if (cell.panel != null) { Object.DestroyImmediate(cell.panel.gameObject); cell.panel = null; }
                }
            return cells;
        }

        /// <summary>정비실의 재점검 칸: 제어판과 나오는 자리가 서쪽(정비대 쪽)에 있다. 방은 rooms_gen.py의 repair_rooms.</summary>
        static HoldingCell MaintenanceCell(Transform parent, Vector3 padCenter, int chapter, string place)
        {
            HoldingCell result = null;
            foreach (var cell in WorldCage(parent, padCenter, chapter, panelWest: true))
            {
                cell.beforeTwist = true;
                cell.place = place;
                result = cell;
            }
            return result;
        }

        /// <summary>벽에 붙은 작업 단말기 (전수 검사 때 서 있어야 하는 작업 자리). standPos = 서는 곳.</summary>
        static void WallConsole(Vector3 wallPos, Vector3 standPos, Transform parent)
        {
            var go = new GameObject("WallConsole");
            go.transform.SetParent(parent, false);
            go.transform.position = wallPos;
            Box("ConsoleBody", wallPos + new Vector3(0, 1.0f, 0), new Vector3(0.5f, 1.2f, 0.5f), "DarkSteel", go.transform);
            Box("ConsoleScreen", Vector3.Lerp(wallPos, standPos, 0.35f) + new Vector3(0, 1.35f, 0), new Vector3(0.3f, 0.25f, 0.3f), "CyanGlow", go.transform, false);
            WorldWorkstation(wallPos, standPos, go.transform);
        }

        static void WorldVoiceRecorder(Transform logRoot, Vector3 pos, bool stand)
        {
            if (stand) Box("RecorderStand", pos + new Vector3(0, -0.55f, 0), new Vector3(0.7f, 0.8f, 0.6f), "Mustard", logRoot);
            Box("Recorder", pos + new Vector3(0, 0.08f, 0), new Vector3(0.3f, 0.16f, 0.2f), "DarkSteel", logRoot, false);
            Box("RecorderLight", pos + new Vector3(0.08f, 0.17f, 0.05f), new Vector3(0.06f, 0.03f, 0.06f), "CyanGlow", logRoot, false);
            PointLight("RecorderGlow", pos + Vector3.up * 0.4f, new Color(0.3f, 0.9f, 1f), 3f, 1.5f, logRoot);
        }

        /// <summary>움직이지 않는(또는 통로를 걷는) 값싼 로봇 무리.</summary>
        static void WorldCrowd(string name, List<Vector3> spots, List<float> yaws, List<float> walks, Transform parent)
        {
            if (spots.Count == 0) return;
            var crowdGo = new GameObject(name);
            crowdGo.transform.SetParent(parent, false);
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

        // =====================================================================
        // 챕터 1 · 1층 조립홀 → 충전 숙소 → 보급실. 끝나면 1층 복도 서쪽 끝 계단실 문이 열린다.
        // =====================================================================

        static void BuildWorldCh1()
        {
            var asm = R("assembly"); var pods = R("pods"); var sup = R("supply"); var core = R("core_prod");
            if (asm == null || pods == null || sup == null || core == null) return;
            var L = new GameObject("World_Ch1").transform;
            L.SetParent(s_Level, false);

            // ---- 작업대: 1번 라인 (작업대 z 3.4 / 6.6, 서는 자리 z 2.4 / 7.6) ----
            foreach (float x in new[] { 8f, 12f, 16f, 20f })
            {
                WorldWorkstation(asm.FromCorner(x, 3.4f), asm.FromCorner(x + 0.6f, 2.4f), L);
                WorldWorkstation(asm.FromCorner(x, 6.6f), asm.FromCorner(x + 0.6f, 7.6f), L);
            }
            Spawn(0, asm.FromCorner(8.6f, 2.4f), 0f);
            Spawn(1, asm.FromCorner(12.6f, 2.4f), 0f);
            Spawn(2, asm.FromCorner(8.6f, 7.6f), 180f);
            Spawn(3, asm.FromCorner(12.6f, 7.6f), 180f);

            // ---- 같이 일하는 로봇 (말을 걸고, 습관이 있다) ----
            var photoNpc = Npc("NPC_Worker_1", asm.FromCorner(4.6f, 2.4f), 0f, NpcWorker.Job.Work);
            Npc("NPC_Worker_2", asm.FromCorner(16.6f, 2.4f), 0f, NpcWorker.Job.Work);
            Npc("NPC_Worker_3", asm.FromCorner(20.6f, 2.4f), 0f, NpcWorker.Job.Work);
            Npc("NPC_Worker_4", asm.FromCorner(4.6f, 7.6f), 180f, NpcWorker.Job.Work);
            var murmurNpc = Npc("NPC_Worker_5", asm.FromCorner(16.6f, 7.6f), 180f, NpcWorker.Job.Work);
            Npc("NPC_Worker_6", asm.FromCorner(24.6f, 7.6f), 180f, NpcWorker.Job.Work);
            Npc("NPC_Worker_7", asm.FromCorner(8.6f, 7.9f), 0f, NpcWorker.Job.Work);
            Npc("NPC_Worker_8", asm.FromCorner(12.6f, 13.1f), 180f, NpcWorker.Job.Work);
            Habit(murmurNpc, NpcHabit.Kind.NameMurmur);
            var photo = Habit(photoNpc, NpcHabit.Kind.Photo, "ch1_h_photo", "사진을 보는 로봇");
            photo.place = "조립홀 · 1번 라인 서쪽 작업대";
            photo.lines = new[]
            {
                "(이 로봇은 가끔 손바닥을 들여다본다. 손바닥 안쪽에 작은 사진 한 장이 끼워져 있다.)",
                "(바닷가에서 웃는 가족 사진. 뒷면에 '박정호, 우리 아빠 최고'라고 적혀 있다.)",
                "(로봇은 사진을 다시 감추고 작업으로 돌아간다. 작업 효율 98%.)",
            };

            // 나머지 작업 자리 + 북쪽 빈터를 걷는 무리 (값싼 인스턴스 로봇)
            var spots = new List<Vector3>(); var yaws = new List<float>(); var walks = new List<float>();
            float[] rowZ = { 13.4f, 18.6f }; float[] rowYaw = { 0f, 180f };
            for (int r = 0; r < rowZ.Length; r++)
                for (float x = 4.6f; x <= 24.7f; x += 4f) { spots.Add(asm.FromCorner(x, rowZ[r])); yaws.Add(rowYaw[r]); walks.Add(0f); }
            foreach (float x in new[] { 4.6f, 16.6f, 20.6f, 24.6f }) { spots.Add(asm.FromCorner(x, 13.1f)); yaws.Add(180f); walks.Add(0f); }
            foreach (float x in new[] { 12.6f, 16.6f, 20.6f, 24.6f }) { spots.Add(asm.FromCorner(x, 7.9f)); yaws.Add(0f); walks.Add(0f); }
            for (int k = 0; k < 8; k++)
            {
                bool east = k % 2 == 0;
                spots.Add(asm.FromCorner(east ? 3f + k : 25f - k, 21.5f + (k % 4) * 1.6f)); yaws.Add(east ? 90f : -90f); walks.Add(Random.Range(12f, 20f));
            }
            WorldCrowd("Ch1_AssemblyCrowd", spots, yaws, walks, L);

            // 충전 숙소: 칸마다 잠든 로봇 (U-07 칸만 비어 있다)
            var sleep = new List<Vector3>(); var sYaw = new List<float>(); var sWalk = new List<float>();
            for (float z = 12.6f; z <= 28.1f; z += 1.1f)
            {
                if (Mathf.Abs(z - 19.2f) < 0.3f) continue;
                if (Random.value < 0.75f) { sleep.Add(pods.FromCorner(0.6f, z, 0.1f)); sYaw.Add(90f); sWalk.Add(0f); }
            }
            // 가운데 벽 양쪽 칸: 칸 뒷벽을 등지고 통로 쪽을 본다 (반대로 서면 손이 벽을 뚫고 나왔다)
            foreach (var (x, yaw) in new[] { (6.6f, 90f), (11.4f, 270f) })
                for (float z = 13.7f; z <= 27.0f; z += 3.3f) { sleep.Add(pods.FromCorner(x, z, 0.1f)); sYaw.Add(yaw); sWalk.Add(0f); }
            WorldCrowd("Ch1_DormSleepers", sleep, sYaw, sWalk, L);

            // 나르는 로봇: 조립홀 통로, 1층 복도, 조립홀 → 숙소
            var c1 = Npc("NPC_Carrier_1", asm.FromCorner(2f, 1.1f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(c1, asm.FromCorner(2f, 1.1f), asm.FromCorner(26f, 1.1f));
            var hall = R("hall_prod_1f");
            if (hall != null)
            {
                var c2 = Npc("NPC_Carrier_2", hall.FromCorner(46f, 2.0f), -90f, NpcWorker.Job.Carry);
                SetCarryPath(c2, hall.FromCorner(46f, 2.0f), hall.FromCorner(2f, 2.0f));
            }
            var c3 = Npc("NPC_Runner_Dorm", asm.FromCorner(24f, 6f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(c3, asm.FromCorner(24f, 6f), pods.FromCorner(8f, 6f));
            var c4 = Npc("NPC_Runner_Supply", pods.FromCorner(9f, 26f), 0f, NpcWorker.Job.Carry);
            SetCarryPath(c4, pods.FromCorner(9f, 8f), sup.FromCorner(7f, 6f));
            Npc("NPC_SupplyClerk", sup.FromCorner(7.6f, 10.5f), 0f, NpcWorker.Job.Work);

            // ---- 충전소 ----
            ChargingStation(asm.FromCorner(0.7f, 23f), 90f);
            ChargingStation(pods.FromCorner(16f, 0.7f), 0f);

            // ---- 감시 카메라: 조립홀 고정(절반 속도) → 숙소 · 보급실 회전 ----
            SecurityCam("Camera_A_Fixed", asm.FromCorner(0.4f, 0.4f, 5.8f), 45f, 0f, sweeping: false, multiplier: 0.5f);
            SecurityCam("Camera_A_North", asm.FromCorner(27.3f, 29.6f, 5.8f), -135f, 0f, sweeping: true, multiplier: 0.7f, sweep: 70f);
            // 앞쪽 챕터(1~3)는 카메라를 줄인다 (은률 2026-12-23): 숙소 · 보급실 카메라는 챕터 4부터
            SecurityCam("Camera_B_Dorm", pods.FromCorner(23.6f, 0.4f, 5.3f), -45f, 2f, sweeping: true, multiplier: 1f, sweep: 90f).fromChapter = 4;
            SecurityCam("Camera_C_Supply", sup.FromCorner(2.6f, 12.7f, 4.3f), 135f, 0f, sweeping: true, multiplier: 1f, sweep: 70f).fromChapter = 4;

            // ---- 튜토리얼 거울: 조립홀 동쪽, 충전 숙소로 드나드는 문 바로 옆 점검 거울 (작업대에서 숙소·보급실로 가는 길, 서쪽을 본다) ----
            BuildMirror(asm.FromCorner(27.35f, 2.4f), L, 180f);
            Sign("출입 전 외관 점검", asm.FromCorner(27.3f, 2.4f, 2.6f), -90f, new Color(0.9f, 0.9f, 0.85f), L);

            // ---- 점호 대기선 + 스캔 빔: 조립홀 북쪽 빈터 ----
            var roll = new GameObject("RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = asm.FromCorner(14f, 21.2f);
            roll.AddComponent<RollCallZone>();
            Box("RollCallLine_N", asm.FromCorner(14f, 22.8f, 0.01f), new Vector3(22f, 0.02f, 0.12f), "LineYellow", roll.transform, false);
            Box("RollCallLine_S", asm.FromCorner(14f, 19.6f, 0.01f), new Vector3(22f, 0.02f, 0.12f), "LineYellow", roll.transform, false);
            Sign("점호 대기선", asm.FromCorner(2.4f, 21.2f, 1.6f), 90f, new Color(1f, 0.85f, 0.2f), roll.transform);
            var beam = new GameObject("ScanBeam");
            beam.transform.SetParent(L, false);
            beam.transform.position = asm.FromCorner(2.8f, 21.2f);
            Box("Beam", asm.FromCorner(2.8f, 21.2f, 1.5f), new Vector3(0.08f, 3f, 3.4f), "RedGlow", beam.transform, false);
            PointLight("BeamLight", asm.FromCorner(2.8f, 21.2f, 2f), new Color(1f, 0.15f, 0.1f), 6f, 2.5f, beam.transform);
            var sb1 = beam.AddComponent<ScanBeam>();
            sb1.fromX = asm.FromCorner(3f, 0f).x;
            sb1.toX = asm.FromCorner(25f, 0f).x;

            // ---- 부품 3개: 조립홀 북동쪽 상자 뒤 · 보급실 기름통 옆 · 숙소 남쪽 충전기 옆(무거움) ----
            KitProp("crate_stack", asm.FromCorner(24.2f, 27.6f), 0f, new Vector3(1.8f, 1.8f, 1.8f), L);
            KitProp("crate_stack", asm.FromCorner(24.2f, 25.6f), 90f, new Vector3(1.8f, 1.8f, 1.8f), L);
            // 출입 해킹기 부품 4개: 회로 기판 · 신호 안테나 · 카드 판독 칩 · 전원 셀(무거움)
            MakePart("Part_CircuitBoard", "회로 기판", false, asm.FromCorner(26.4f, 27.4f), PartShape.Board);
            MakePart("Part_Antenna", "신호 안테나", false, sup.FromCorner(1.2f, 2.0f), PartShape.Antenna);
            var chip = MakePart("Part_ReaderChip", "카드 판독 칩", false, pods.FromCorner(22.6f, 28.6f, 0.3f), PartShape.Chip);
            chip.rackLocked = true; // 숙소 47번 칸 사물함 안. 보급실 단말기에서 번호를 본 사람이 연다

            // ---- 협동 장치: 칩 칸 번호 단말기, 47번 칸 사물함, 조립 라인 끝 비상 정지 레버 ----
            s_Coop = new CoopRefs { chipPart = chip };
            s_Coop.stallLocker = MakeLocker("C1_StallLocker", pods.FromCorner(22.6f, 28.6f), 180f, "47", L, out s_Coop.stallLockerDoor);
            s_Coop.stallTerminal = MakeConsole("C1_StallTerminal", sup.FromCorner(0.35f, 9.5f), 90f, "오르도 재고 화면", "RedGlow", L);
            {
                var lever = new GameObject("C1_EStopLever").transform;
                lever.SetParent(L, false);
                lever.SetPositionAndRotation(asm.FromCorner(0.5f, 5f), Quaternion.Euler(0, 90f, 0));
                var post = Box("Post", Vector3.zero, new Vector3(0.35f, 1.1f, 0.25f), "DarkSteel", lever, true);
                post.transform.localPosition = new Vector3(0, 0.55f, 0);
                var plate = Box("Plate", Vector3.zero, new Vector3(0.36f, 0.3f, 0.02f), "RedGlow", lever, false);
                plate.transform.localPosition = new Vector3(0, 1.0f, 0.14f);
                var handle = new GameObject("Handle").transform;
                handle.SetParent(lever, false);
                handle.localPosition = new Vector3(0, 0.85f, 0.14f);
                var bar = Box("Bar", Vector3.zero, new Vector3(0.06f, 0.5f, 0.06f), "Gunmetal", handle, false);
                bar.transform.localPosition = new Vector3(0, 0.25f, 0);
                var knob = Box("Knob", Vector3.zero, new Vector3(0.12f, 0.12f, 0.12f), "RedGlow", handle, false);
                knob.transform.localPosition = new Vector3(0, 0.5f, 0);
                s_Coop.estopLever = lever;
                s_Coop.estopHandle = handle;
                var target = new GameObject("C1_EStopTarget").transform;
                target.SetParent(L, false);
                target.position = asm.FromCorner(3f, 5f);
                s_Coop.estopTarget = target;
            }
            MakePart("Part_PowerCell", "전원 셀", true, pods.FromCorner(19f, 2.2f), PartShape.Battery);

            // ---- 탈출 장치 조립대: 보급실 동쪽 ----
            var exitGo = new GameObject("ExitZone_AssemblyBay");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = sup.FromCorner(13f, 6.5f);
            exitGo.transform.rotation = Quaternion.Euler(0, -90f, 0);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.size = new Vector3(3.4f, 3f, 3.4f);
            MakeAssemblyBench(exit, "출입 해킹기 조립대", 1);

            // ---- 계단실 문 (1층 복도 서쪽 끝): 조립이 끝나면 열린다. 계단실 안으로 들어가면 챕터 1 끝 ----
            // 계단실 1층 문은 동쪽 벽 (계단실 안쪽 좌표 x 4.4~4.7, z 0.1~2.3, 1층 = 안쪽 y 14)
            var stairGate = Gate("Ch1_StairGate", 1, core.FromCorner(4.55f, 1.2f, 15.5f), new Vector3(0.25f, 3f, 2.3f),
                core.FromCorner(2.2f, 1.2f, 15.2f), new Vector3(3.6f, 2.6f, 2.2f), "계단실 · 잠김", -90f, L);
            // 문 옆 (복도 쪽) 카드 리더: 보급실에서 조립한 출입 해킹기를 꽂아야 열린다
            var reader = new GameObject("Ch1_CardReader").transform;
            reader.SetParent(stairGate.transform, false);
            reader.position = core.FromCorner(4.82f, 2.9f, 15.3f);
            Box("ReaderBody", reader.position, new Vector3(0.12f, 0.5f, 0.32f), "DarkSteel", reader, false);
            Box("ReaderSlot", reader.position + new Vector3(0.07f, 0.08f, 0f), new Vector3(0.02f, 0.04f, 0.2f), "BlackRubber", reader, false);
            Box("ReaderLed", reader.position + new Vector3(0.07f, -0.14f, 0f), new Vector3(0.02f, 0.06f, 0.06f), "RedGlow", reader, false);
            var inserted = Box("HackerInserted", reader.position + new Vector3(0.14f, 0.12f, 0f), new Vector3(0.14f, 0.18f, 0.12f), "Mustard", reader, false);
            Box("HackerLight", inserted.transform.position + new Vector3(0.075f, 0.03f, 0f), new Vector3(0.01f, 0.04f, 0.08f), "GreenGlow", inserted.transform, false);
            inserted.SetActive(false);
            stairGate.keyReader = reader;
            stairGate.keyInsertedVisual = inserted;
            Sign("← 계단실", hall != null ? hall.FromCorner(6f, 3.6f, 2.6f) : core.FromCorner(6f, 1.2f, 16f), 180f, new Color(0.15f, 0.15f, 0.15f), L);

            // ---- 음성 기록 #1 (질주): 보급실 기름 카운터 위 ----
            var logGo = new GameObject("VoiceLog_01");
            logGo.transform.SetParent(L, false);
            logGo.transform.position = sup.FromCorner(12.6f, 11.9f, 1.05f);
            logGo.AddComponent<VoiceLog>().unlocks = Ability.Run;
            WorldVoiceRecorder(logGo.transform, logGo.transform.position, false);

            // ---- 음성 기록 #2 (대시): 챕터 1을 마치고 계단을 올라가다 1층과 2층 사이 층계참에서 듣는다 ----
            var log2 = Clue("ch2_e_log2", "음성 기록 #2", true, ClueTrigger.Mode.Interact, core.FromCorner(3.8f, 9.5f, 18.45f), 1.8f);
            log2.chapter = 2;
            log2.place = "계단실 · 1층과 2층 사이 층계참";
            log2.requireVoiceLog1 = true;
            log2.speaker = "한서진";
            log2.sound = ClueTrigger.Sound.Recorder;
            log2.unlocks = Ability.Dash;
            log2.interactVerb = "듣기";
            log2.lines = new[]
            {
                "(톡, 톡, 톡)",
                "난 계단을 싫어해. 2층 갈 때도 승강기를 탔어. 그래서 여기 뒀고.",
                "그 몸은 원래 빨라. 묶어 둔 건 오르도야. 도망갈까 봐.",
                "이번 암호는 운동회 신호야. 준비, ...땅. 이제 한 번에 튀어 나갈 수 있어. 보이는 데서 쓰면 바로 끌려가.",
                "다음 건 3층 보관실에 있어.",
            };
            Box("Log2_Stand", core.FromCorner(3.8f, 9.5f, 17.9f), new Vector3(0.7f, 0.8f, 0.6f), "Mustard", log2.transform);
            Recorder(log2.transform, L);

            // ---- 1막에는 계단 아래층(지하)으로 내려가는 길이 철망으로 막혀 있다 ----
            var lockGo = new GameObject("StairLock_ProdDown");
            lockGo.transform.SetParent(L, false);
            lockGo.transform.position = core.FromCorner(3.4f, 2.6f, 15.3f);
            var grille = MakeHiddenWall(lockGo.transform, core.FromCorner(3.4f, 2.6f, 15.3f), 2.2f);
            var sl = lockGo.AddComponent<StairLock>();
            sl.grille = grille;
            sl.openFromChapter = 4;
            sl.openAfterHatchOf = 3; // 챕터 3 끝: 배관 통로(지하 1층)로 내려갈 수 있게
            sl.openWhenDetained = false; // 1막에는 정비실이 1층에 있어 지하로 구하러 갈 일이 없다

            // ---- 3층 → 옥상 계단도 3막(챕터 9) 전까지 막혀 있다 ----
            var roofGo = new GameObject("StairLock_ProdRoof");
            roofGo.transform.SetParent(L, false);
            roofGo.transform.position = core.FromCorner(1.1f, 2.6f, 29.3f);
            var roofGrille = MakeHiddenWall(roofGo.transform, core.FromCorner(1.1f, 2.6f, 29.3f), 2.1f);
            var rl = roofGo.AddComponent<StairLock>();
            rl.grille = roofGrille;
            rl.openFromChapter = 9;
            rl.openWhenDetained = false;

            // ---- 정비실: 고장 난 유닛이 재점검을 기다리는 곳. 생산동 1층 (챕터 1~3), 물류동 1층 (챕터 4, 6, 7 반전 전) ----
            var hallP = R("hall_prod_1f"); var hallL = R("hall_logi_1f");
            if (hallP != null && hallL != null)
            {
                MaintenanceCell(L, hallP.FromCorner(24.4f, -2.25f), 1, "생산동 1층 정비실").toChapter = 3;
                var logi = MaintenanceCell(L, hallL.FromCorner(16.4f, 6.25f), 4, "물류동 1층 정비실");
                logi.extraChapters = new[] { 6, 7 };
                logi.reformatSeconds = 120f;

                // 한서진이 숨겨 둔 녹음. 직접 들은 사람에게 "정비 신호" 능력이 풀리고, 제어판에 손을 대서 동료를 구한다
                Vector3 spotP = hallP.FromCorner(20.75f, -3.7f, 0.05f), spotL = hallL.FromCorner(12.75f, 7.7f, 0.05f);
                var repair = Clue(ClueTrigger.RepairVoiceId, "정비대의 녹음", false, ClueTrigger.Mode.Interact, spotP, 2f);
                repair.chapter = 0;
                repair.anyChapter = true;
                repair.place = "정비실 · 정비대 옆";
                repair.speaker = "한서진";
                repair.sound = ClueTrigger.Sound.Recorder;
                repair.interactVerb = "듣기";
                repair.secondsPerLine = 5f;
                repair.lines = new[] {
                    "(정비대 옆 바닥에 작은 녹음기가 숨겨져 있다.)",
                    "(톡, 톡, 톡)",
                    "불량으로 찍힌 로봇은 정비 로봇이 확인해야 나올 수 있어. 오르도는 정비 기록은 의심 안 해.",
                    "그래서 정비 로봇의 확인 신호를 이 소리에 숨겨 뒀어. 직접 들은 사람 손에만 남아.",
                    "제어판에 손을 대. 기록에는 정비 로봇이 다녀간 걸로 남을 거야.",
                };
                Recorder(repair.transform, L);
                var spot = repair.gameObject.AddComponent<RepairSpot>();
                spot.first = spotP; spot.second = spotL;
            }

            // ---- 지하 2층 인간 수용소의 첫 번째 칸: 재점검을 못 받은 유닛이 밤에 옮겨져 재세뇌된다 ----
            var cage = R("cage");
            if (cage != null)
                foreach (var cell in WorldCage(L, cage.FromCorner(14.5f, 2.2f), 0, removePanel: true)) cell.nightReset = true;

            // ---- 경비 로봇: 조립홀 통로 + 숙소 ----
            Vector3[] pts =
            {
                asm.FromCorner(2f, 1.2f), asm.FromCorner(26f, 1.2f), pods.FromCorner(6f, 6f), pods.FromCorner(20f, 6f),
                pods.FromCorner(6f, 6f), asm.FromCorner(26f, 21f), asm.FromCorner(2f, 21f), asm.FromCorner(2f, 1.2f),
            };
            BuildGuard("GuardRobot", 1, asm.FromCorner(26.5f, 10f), -90f, pts, asm.FromCorner(26f, 1f, 15f) , new Vector3(56f, 8f, 34f));

            BuildWorldCh1Clues(L, asm, pods, sup);

        }

        /// <summary>오르도의 눈을 조립홀 북쪽 벽으로 옮긴다 (BuildOrdoEye 다음에 부른다).</summary>
        static void PlaceWorldOrdoEye()
        {
            var asm = R("assembly");
            var eye = s_Level.Find("OrdoEye");
            if (asm == null || eye == null) return;
            eye.position = asm.FromCorner(14f, 29.8f, 4.6f);
            eye.rotation = Quaternion.Euler(0, 180f, 0);
        }

        /// <summary>밤(절전 시간)에만 찾을 수 있는 숨은 단서. 아래에 붙인 모습도 밤에만 보인다 (NightShift).</summary>
        static ClueTrigger NightClue(string id, int chapter, string title, string place, ClueTrigger.Mode mode, Vector3 pos, float radius, params string[] lines)
        {
            var c = Clue(id, title, false, mode, pos, radius);
            c.chapter = chapter;
            c.place = place;
            c.nightOnly = true;
            c.lines = lines;
            return c;
        }

        /// <summary>
        /// 밤(절전 시간)에만 열리는 방의 문. 낮에는 플레이어가 문이 있는 줄 모르게 벽과 똑같이 보인다 (은률 님). 방과 벽 구멍은 rooms.json(rooms_gen.py의 night_rooms)에 있다.
        /// wall = 큰 방 벽 두께의 가운데 바닥, inwardYaw = 작은 방 안쪽을 보는 방향, room = 작은 방의 가로 · 깊이.
        /// </summary>
        static void NightRoomDoor(string name, int chapter, RoomAnchor big, Vector3 wall, float inwardYaw, Vector2 room, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(wall, Quaternion.Euler(0, inwardYaw, 0));
            // 막는 충돌체는 벽 두께 그대로 제자리에 두고, 문짝(벽 겉면 + 뒤판)만 움직인다
            var block = Box("Blocker", wall + Vector3.up * 1.2f, new Vector3(1.8f, 2.4f, 0.3f), "DarkSteel", go.transform);
            block.transform.localRotation = Quaternion.identity;
            Object.DestroyImmediate(block.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(block.GetComponent<MeshFilter>());
            var leaf = new GameObject("Leaf").transform;
            leaf.SetParent(go.transform, false);
            var back = Box("Back", Vector3.zero, new Vector3(1.8f, 2.4f, 0.1f), "DarkSteel", leaf, false);
            back.transform.localPosition = new Vector3(0f, 1.2f, -0.08f);
            HiddenDoor.Cut(big, go.transform, leaf, 1.8f, 2.4f, Mat("DarkSteel"));
            var nd = go.AddComponent<NightDoor>();
            nd.chapter = chapter;
            nd.door = leaf;
            nd.blocker = block.GetComponent<Collider>();
            nd.room = new Vector2(room.x, room.y + 0.15f);
            nd.lamp = PointLight("NightDoorLamp", wall + go.transform.forward * -0.5f + Vector3.up * 2.62f, new Color(0.3f, 1f, 0.45f), 2.5f, 1.2f, go.transform);
            nd.lamp.gameObject.SetActive(false);
            // 방 안의 등: 문이 닫혀 있을 때 켜 두면 빛이 벽을 뚫고 큰 방 바닥에 비친다
            var inner = new List<GameObject>();
            foreach (var l in big.GetComponentsInChildren<Light>(true))
            {
                var p = go.transform.InverseTransformPoint(l.transform.position);
                if (Mathf.Abs(p.x) < room.x / 2f + 0.2f && p.y > -0.5f && p.y < 3f && p.z > 0f && p.z < room.y + 0.4f) { l.gameObject.SetActive(false); inner.Add(l.gameObject); }
            }
            nd.innerLights = inner.ToArray();
        }

        static void BuildWorldCh1Clues(Transform L, RoomAnchor asm, RoomAnchor pods, RoomAnchor sup)
        {
            var memo = Clue("ch1_a_memo", "작업대 밑 메모", false, ClueTrigger.Mode.Interact, asm.FromCorner(12f, 3.2f, 0.3f), 1.6f);
            memo.place = "조립홀 · 1번 라인 작업대 아래";
            memo.lines = new[] {
                "(작업대 밑에 손톱으로 새긴 글씨)",
                "\"조이고, 풀고, 조이고. Q, E, Q. 박자를 놓치면 카메라가 본다. 3번 자리 선배가 알려 줌. 목요일엔 먼저 퇴근하심.\"",
                "(그 아래 더 작은 글씨. '밤에 무전 옴. 밥 먹었냐고.')",
            };
            Box("Memo", asm.FromCorner(12f, 3.1f, 0.02f), new Vector3(0.28f, 0.01f, 0.2f), "OffWhite", memo.transform, false);

            var murmur = Clue("ch1_b_murmur", "옆 로봇의 중얼거림", false, ClueTrigger.Mode.Proximity, asm.FromCorner(16.6f, 7.6f, 1.4f), 3f);
            murmur.speaker = "옆 작업 로봇";
            murmur.place = "조립홀 · 1번 라인 북쪽 작업대";
            murmur.sound = ClueTrigger.Sound.Murmur;
            murmur.lines = new[] {
                "작업 효율 98%... 작업 효율 98%...",
                "...민지야, 밥은 먹었어? 지우도 같이 먹어.",
                "...작업 효율 98%. 오르도께 감사를.",
                "(작업대 끝에 빈 컵이 두 개 있다. 하나는 늘 빈 옆자리 쪽으로 밀어 둔다.)",
            };

            // 톡, 톡, 톡: 숙소 북쪽 문 앞에 가만히 서 있으면 보급실 쪽에서 들린다
            var knock = Clue("ch1_c_knock", "톡, 톡, 톡 소리", true, ClueTrigger.Mode.Proximity, pods.FromCorner(9f, 26f, 1f), 9f);
            knock.place = "충전 숙소 · 북쪽 문 근처";
            knock.requireStill = true;
            knock.stillSeconds = 1.5f;
            knock.sound = ClueTrigger.Sound.Knocks;
            var knockAt = new GameObject("KnockSoundPoint").transform;
            knockAt.SetParent(knock.transform, false);
            knockAt.position = sup.FromCorner(12.6f, 11.9f, 1.1f);
            knock.soundPoint = knockAt;
            knock.lines = new[] { "(가만히 있으니 들린다. 톡, 톡, 톡. 북쪽 보급실 쪽이다.)" };

            // 밤(절전 시간)에만 찾을 수 있는 단서
            var nightA = NightClue("night_ch1_a", 1, "로봇의 잠꼬대", "조립홀 · 1번 라인 남쪽 작업대", ClueTrigger.Mode.Proximity, asm.FromCorner(20.6f, 2.4f, 1.4f), 2.6f,
                "(멈춰 선 로봇에게서 작은 소리가 샌다.)",
                "\"...알람 5분만. 5분만 더.\"",
                "(로봇에게 맞춰 둔 알람은 없다.)");
            nightA.requireStill = true;
            nightA.sound = ClueTrigger.Sound.Murmur;
            var nightB = NightClue("night_ch1_b", 1, "밤의 충전 칸", "충전 숙소 · 가운데 통로", ClueTrigger.Mode.Proximity, pods.FromCorner(9f, 22f, 1f), 5f,
                "(가만히 있으니 칸마다 작은 소리가 난다. 들이쉬고, 내쉬고.)",
                "(충전기 소리가 아니다. 충전기는 쉬어 가지 않는다.)");
            nightB.requireStill = true;

            var hideTrace = Clue("ch1_i_trace", "보급실 문의 잠금쇠", false, ClueTrigger.Mode.Look, sup.FromCorner(3f, 1.2f, 1.1f), 1f);
            hideTrace.place = "보급실 · 문 안쪽과 구석";
            hideTrace.lookDistance = 5f;
            hideTrace.lookAngle = 15f;
            hideTrace.lookSeconds = 2f;
            hideTrace.lines = new[] { "(문 안쪽에만 잠금쇠가 있다.)", "(문 안쪽에 손톱으로 그은 글씨. '두 번.')", "(선반 뒤, 문 옆, 상자 사이, 구석. 누가 웅크렸던 자국이 네 군데 남아 있다.)" };

            var vent = Clue("ch1_d_vent", "환기구의 긁힌 자국", false, ClueTrigger.Mode.Look, sup.FromCorner(14.4f, 10.4f, 0.08f), 1f);
            vent.place = "보급실 · 바닥 환기구";
            vent.lookDistance = 6f;
            vent.lookAngle = 12f;
            vent.lookSeconds = 3f;
            vent.lines = new[] {
                "(긁힌 자국 세 줄. 안쪽에서 긁었다. 옆에 작게 '18:00'이라고 적혀 있다.)",
            };
            KitProp("vent_grate", sup.FromCorner(14.4f, 10.4f), 0f, new Vector3(1.2f, 0.1f, 1.2f), vent.transform);
            for (int i = 0; i < 3; i++)
                Box("Scratch", sup.FromCorner(14.2f + i * 0.18f, 10.4f, 0.115f), new Vector3(0.03f, 0.01f, 0.7f), "BlackRubber", vent.transform, false);

            var b1 = Clue("ch1_e_log1b", "숨은 기록 1-B", false, ClueTrigger.Mode.Interact, asm.FromCorner(26.6f, 25.4f, 0.35f), 1.9f);
            b1.place = "조립홀 · 북동쪽 상자 더미 뒤";
            b1.requireUnseen = true;
            b1.speaker = "한서진";
            b1.sound = ClueTrigger.Sound.Recorder;
            b1.upgrade = ClueUpgrade.BatteryPlus20;
            b1.interactVerb = "듣기";
            b1.lines = new[] {
                "(톡, 톡, 톡)",
                "이걸 찾았네. 구석까지 보는 사람이구나.",
                "배터리를 조금 늘려 놨어. 여긴 이제 퇴근이 없으니까.",
            };
            Recorder(b1.transform, L);


            var stock = Clue("ch1_g_stock", "재고 단말기", true, ClueTrigger.Mode.Interact, sup.FromCorner(0.5f, 6.5f, 1.2f), 1.9f);
            stock.speaker = "재고 단말기";
            stock.place = "보급실 · 서쪽 벽";
            stock.lines = new[]
            {
                "신호 안테나 12 · 회로 기판 40 · 카드 판독 칩 6 · 전원 셀 3",
                "전원 셀 1개: '분실' 처리. 마지막 위치 = 충전 숙소 남쪽 충전기 옆.",
                "회로 기판 1개: 조립홀 북동쪽 상자 더미로 반출. 카드 판독 칩 1개: 충전 숙소 북동쪽 구석.",
            };
            Box("Terminal", sup.FromCorner(0.3f, 6.5f, 0.7f), new Vector3(0.35f, 1.4f, 0.7f), "DarkSteel", stock.transform);
            Box("TerminalScreen", sup.FromCorner(0.49f, 6.5f, 1.15f), new Vector3(0.02f, 0.35f, 0.55f), "CyanGlow", stock.transform, false);
        }

        // =====================================================================
        // 챕터 2 · 3층 부품 보관실 (+ 2층 도장 부스의 정밀 노즐). 부품 3개를 보관실 화물 적재대에.
        // 시작 = 계단실 (걸어서 올라온다). 이어하기/체크포인트 자리 = 3층 복도의 보관실 문 앞.
        // =====================================================================

        static void BuildWorldCh2()
        {
            var st = R("storage"); var paint = R("paint"); var hall3 = R("hall_prod_3f");
            if (st == null || paint == null) return;
            var L = new GameObject("World_Ch2").transform;
            L.SetParent(s_Level, false);

            // 보관실 문 = 남쪽 벽 x 13.8~16.2 → 3층 복도
            Spawn(0, st.FromCorner(13.4f, -2.2f), 0f, 2);
            Spawn(1, st.FromCorner(14.6f, -2.2f), 0f, 2);
            Spawn(2, st.FromCorner(15.8f, -2.2f), 0f, 2);
            Spawn(3, st.FromCorner(17.0f, -2.2f), 0f, 2);

            // ---- 작업 단말기 (전수 검사 때 여기 서 있어야 한다) ----
            WallConsole(st.FromCorner(0.35f, 3.6f), st.FromCorner(1.1f, 3.6f), L);
            WallConsole(st.FromCorner(0.35f, 5.0f), st.FromCorner(1.1f, 5.0f), L);
            WallConsole(st.FromCorner(19.65f, 1.0f), st.FromCorner(18.9f, 1.0f), L);
            WallConsole(st.FromCorner(19.65f, 2.2f), st.FromCorner(18.9f, 2.2f), L);

            // ---- 일하는 로봇 ----
            Npc("C2_NPC_Sorter_1", st.FromCorner(16f, 13.6f), 0f, NpcWorker.Job.Work);
            var tapNpc = Npc("C2_NPC_Sorter_2", st.FromCorner(8f, 2.2f + 1.0f), 180f, NpcWorker.Job.Work);
            var tap = Habit(tapNpc, NpcHabit.Kind.Tap, "ch2_d_tap", "손가락으로 박자를 치는 로봇");
            tap.chapter = 2;
            tap.place = "부품 보관실 · 분류대";
            tap.lines = new[]
            {
                "(분류대 위를 손가락으로 친다. 짧게, 길게, 짧게. 같은 박자만 되풀이한다.)",
                "(분류대에 긁힌 글자: '목요일 7시 야간 수업. 퇴근하고 바로 갈 것.')",
                "(K를 눌러 톡톡톡 두드리면, 사람이었던 로봇은 똑같이 대답한다.)",
            };
            var carrier = Npc("C2_NPC_Carrier", st.FromCorner(8f, 4.5f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(carrier, st.FromCorner(8f, 4.5f), st.FromCorner(17f, 12f));
            ChargingStation(st.FromCorner(0.7f, 12f), 90f);

            // 정비 로봇 U-01: 북쪽 선반 앞을 오가며 벽을 세 번 두드린다
            var u01 = Npc("C2_U01_Maintenance", st.FromCorner(8f, 12.6f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(u01, st.FromCorner(3f, 12.6f), st.FromCorner(13f, 12.6f));
            var u01Visual = u01.GetComponent<RobotVisual>();
            u01Visual.applyTint = true;
            u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
            u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);

            SecurityCam("C2_Camera_Storage_Sweep", st.FromCorner(19.6f, 15.6f, 5.3f), -135f, 3f, sweeping: true, multiplier: 1f, sweep: 80f);
            SecurityCam("C2_Camera_Storage_Fixed", st.FromCorner(0.4f, 0.4f, 5.3f), 45f, 0f, sweeping: false).fromChapter = 4;

            // ---- 도장 부스 (2층): 안개가 뿜어질 때 카메라가 못 본다. 정밀 노즐이 북동쪽 구석에 ----
            var mistGo = new GameObject("C2_PaintMist");
            mistGo.transform.SetParent(L, false);
            mistGo.transform.position = paint.FromCorner(10f, 7f);
            var mist = mistGo.AddComponent<PaintMist>();
            mist.size = new Vector3(19f, 3f, 13f);
            var mistVisuals = new List<Renderer>();
            for (int i = 0; i < 3; i++)
            {
                var m = Box($"Mist{i}", paint.FromCorner(10f, 7f, 1.2f + i * 0.4f), new Vector3(19f - i * 1.5f, 2.4f - i * 0.6f, 13f - i * 1.5f), "MistYellow", mistGo.transform, false);
                mistVisuals.Add(m.GetComponent<Renderer>());
            }
            mist.visuals = mistVisuals.ToArray();
            mist.warnLight = PointLight("C2_MistWarn", paint.FromCorner(10f, 7f, 3.6f), new Color(1f, 0.8f, 0.3f), 14f, 2.2f, mistGo.transform);
            Sign("도장 중 · 안개 주의", paint.FromCorner(10f, 0.25f, 3.4f), 0f, new Color(1f, 0.8f, 0.3f), L);
            SecurityCam("C2_Camera_Paint_Sweep", paint.FromCorner(10f, 13.6f, 4.2f), 180f, 0f, sweeping: true, multiplier: 1.2f, sweep: 100f);

            // ---- 화물 적재대 (탈출구): 보관실 북동쪽 ----
            var exitGo = new GameObject("C2_ExitZone_FreightDock");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = st.FromCorner(18f, 11f);
            exitGo.transform.rotation = Quaternion.Euler(0, -90f, 0);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = 2;
            exit.size = new Vector3(3.2f, 3f, 3.2f);
            var bench2 = MakeAssemblyBench(exit, "부품 조합대 · 화물 승강기행", 2);
            {
                // 적재대 문: 작업대 앞을 가리는 셔터. 콘솔 곁에 서 있는 동안 올라간다 (CoopControl)
                var sh = Box("C2_DockShutter", Vector3.zero, new Vector3(2.7f, 1.2f, 0.04f), "Gunmetal", bench2, false);
                sh.transform.localPosition = new Vector3(0, 1.5f, 0.46f);
                sh.transform.localRotation = Quaternion.identity;
                if (s_Coop == null) s_Coop = new CoopRefs();
                s_Coop.dockShutter = sh.transform;
            }

            // ---- 음성 기록 #3 (높이 뛰기) ----
            var logGo = new GameObject("VoiceLog_03");
            logGo.transform.SetParent(L, false);
            logGo.transform.position = st.FromCorner(7.8f, 12.0f, 0.95f);
            var log3 = logGo.AddComponent<VoiceLog>();
            log3.chapter = 2;
            log3.title = "음성 기록 #3";
            log3.voiceFile = "ch2_log3";
            log3.unlocks = Ability.Jump;
            log3.lines = new[]
            {
                "(톡, 톡, 톡)",
                "내 책상은 늘 깨끗했어. 이렇게 어질러진 데는 질색이야.",
                "처음엔 기록을 한곳에 모아 뒀어. 하나가 걸리니까 오르도가 전부 지우더라.",
                "그래서 다시 만들었어. 이번엔 하나씩, 따로.",
                "이번 암호는 줄넘기 노래야. 꼬마야, 꼬마야, 뒤를 돌아라. ...거기까지만. 무릎이 풀리면 높이 뛸 수 있어. 아래층 도장 안개가 나올 땐 카메라가 못 봐.",
                "아, 정비 로봇 자리가 하나 비어. 곧 누가 올 거야. 만나면 그냥 비켜 줘.",
            };
            WorldVoiceRecorder(logGo.transform, logGo.transform.position, true);

            // ---- 단서 ----
            var label = Clue("ch2_a_label", "선반의 폐기 라벨", true, ClueTrigger.Mode.Interact, st.FromCorner(11.7f, 8f, 1.2f), 1.8f);
            label.chapter = 2;
            label.place = "부품 보관실 · 가운데 선반";
            label.lines = new[]
            {
                "(상자 라벨) \"U-07, U-11, U-15, U-19. 개조 전 소지품 · 폐기 예정\"",
                "(반쪽짜리 신분증이 네 장. 이름은 긁혀 있고 사진만 남았다. 하나가 낯익다.)",
            };
            Box("LabelBox", st.FromCorner(11.7f, 8f, 1.05f), new Vector3(0.6f, 0.4f, 0.4f), "OffWhite", label.transform, false);

            // 밤(절전 시간)에만 찾을 수 있는 단서
            var nightA = NightClue("night_ch2_a", 2, "멈추지 않는 손가락", "부품 보관실 · 북동쪽 분류대", ClueTrigger.Mode.Proximity, st.FromCorner(16f, 13.6f, 1f), 2.6f,
                "(절전 중인 로봇의 손가락만 조금씩 움직인다. 무언가를 쥐었다 놓는 것처럼.)",
                "(손은 비어 있다. 꿈이라도 꾸는 걸까.)");
            nightA.requireStill = true;
            var nightB = NightClue("night_ch2_b", 2, "불을 끄면 보이는 글씨", "도장 부스 · 동쪽 벽", ClueTrigger.Mode.Look, paint.FromCorner(19.95f, 8.2f, 1.5f), 1f,
                "(불이 꺼지자 벽이 희미하게 빛난다. 야광 도료로 쓴 글씨다.)",
                "\"불 꺼야 보임. 여기 온 사람, 이름 하나씩.\"",
                "(이름이 스물 몇 개. 뒤로 갈수록 이름 대신 유닛 번호가 적혀 있다.)");
            nightB.lookDistance = 7f; nightB.lookAngle = 14f; nightB.lookSeconds = 2f;
            Box("NightPaint", paint.FromCorner(19.97f, 8.2f, 1.5f), new Vector3(0.02f, 0.5f, 1.1f), "CyanGlow", nightB.transform, false);

            // 밤에만 열리는 방: 보관실 북쪽 벽 너머 폐기 물품 칸
            NightRoomDoor("C2_NightDoor", 2, st, st.FromCorner(18.1f, 16.15f), 0f, new Vector2(4f, 3.4f), L);
            var nightC = NightClue("night_ch2_c", 2, "문 옆의 절전 기록", "부품 보관실 · 북쪽 벽 문 옆", ClueTrigger.Mode.Interact, st.FromCorner(16.9f, 15.8f, 1.35f), 1.5f,
                "\"절전 중 문 잠금 해제. 사유: 움직이는 유닛 없음. 절약 전력 4퍼센트.\"",
                "\"예외: 지하 2층. 잠금과 전력 모두 유지.\"");
            Box("NightRecord", st.FromCorner(16.9f, 15.93f, 1.35f), new Vector3(0.4f, 0.3f, 0.03f), "CyanGlow", nightC.transform, false);
            NightClue("night_ch2_d", 2, "폐기 물품 칸", "부품 보관실 · 북쪽 벽 너머", ClueTrigger.Mode.Interact, st.FromCorner(16.7f, 18.2f, 1.2f), 1.6f,
                "(신발, 우산, 도시락통. 누군가 출근할 때 들고 온 물건들이다.)",
                "(도시락통 뚜껑에 쪽지가 붙어 있다. '오늘은 일찍 들어와.')");

            var hand = Clue("ch2_b_handprint", "도장 부스 벽의 손자국", false, ClueTrigger.Mode.Look, paint.FromCorner(19.95f, 10f, 1.4f), 1f);
            hand.chapter = 2;
            hand.place = "도장 부스 · 동쪽 벽";
            hand.lookDistance = 7f;
            hand.lookAngle = 12f;
            hand.lookSeconds = 2.5f;
            hand.lines = new[] {
                "(도장 밑에 사람 손자국. 위에 세 번이나 덧칠했는데도 비친다.)",
                "(손자국 옆에 덧칠 밑으로 비치는 글씨. '나 기억나.')",
            };
            Box("Handprint", paint.FromCorner(19.97f, 10f, 1.4f), new Vector3(0.02f, 0.22f, 0.16f), "PaintBurnt", hand.transform, false);

            var knock = Clue("ch2_c_u01", "정비 로봇의 버릇", true, ClueTrigger.Mode.Proximity, st.FromCorner(8f, 12.6f, 1f), 4.5f);
            knock.chapter = 2;
            knock.place = "부품 보관실 · 북쪽 선반 앞";
            knock.requireStill = true;
            knock.stillSeconds = 1.5f;
            knock.sound = ClueTrigger.Sound.Knocks;
            knock.lines = new[]
            {
                "(U-01이 벽을 두드린다. 톡, 톡, 톡. 그러고는 무슨 말을 하려던 것처럼 잠깐 서 있는다.)",
                "(공구를 정리하며 짧은 노래를 흥얼거린다. 끝까지 부르지 못하고 같은 데서 멈춘다.)",
            };

            // ---- 부품 3개: 높은 상자 위(높이 뛰기) · 도장 부스 북동쪽 구석 · 보관실 문 안쪽(무거움) ----
            MakePart("C2_Part_Servo", "서보 모터", false, st.FromCorner(10f, 8f, 2.0f), PartShape.Gear, 2);
            MakePart("C2_Part_Nozzle", "정밀 노즐", false, paint.FromCorner(18.6f, 12.6f), PartShape.Antenna, 2);
            var fan = MakePart("C2_Part_Fan", "냉각 팬", true, st.FromCorner(10.5f, 8.7f), PartShape.Battery, 2);
            fan.rackLocked = true; // 선반 B-3 아래 칸 (철망 문). 기록 단말기에서 번호를 본 사람이 연다

            // ---- 협동 장치: 재고 기록 단말기, B-3 철망 문, 도장 안개 콘솔, 적재대 문 콘솔 ----
            if (s_Coop == null) s_Coop = new CoopRefs();
            s_Coop.shelfPart = fan;
            {
                var slot = new GameObject("C2_ShelfB3").transform;
                slot.SetParent(L, false);
                slot.position = st.FromCorner(10.5f, 8.5f);
                var hinge = new GameObject("GrilleHinge").transform;
                hinge.SetParent(slot, false);
                hinge.localPosition = new Vector3(0, 0, -0.25f);
                var g = Box("Grille", Vector3.zero, new Vector3(2.2f, 0.8f, 0.03f), "Gunmetal", hinge, false);
                g.transform.localPosition = new Vector3(0, 0.4f, 0);
                for (int k = 0; k < 7; k++)
                {
                    var b = Box("Bar", Vector3.zero, new Vector3(0.03f, 0.8f, 0.05f), "DarkSteel", hinge, false);
                    b.transform.localPosition = new Vector3(-0.9f + k * 0.3f, 0.4f, -0.02f);
                }
                s_Coop.shelfSlot = slot;
                s_Coop.shelfDoor = hinge;
            }
            s_Coop.recordsTerminal = MakeConsole("C2_RecordsTerminal", st.FromCorner(6.9f, 0.35f), 0f, "재고 기록", "CyanGlow", L);
            s_Coop.mistConsole = MakeConsole("C2_MistConsole", paint.FromCorner(13f, 0.35f), 0f, "도장 안개 · 수동", "RedGlow", L);
            s_Coop.dockConsole = MakeConsole("C2_DockHold", st.FromCorner(11f, 0.35f), 0f, "적재대 문", "CyanGlow", L);

            // ---- 점호 대기선 + 스캔 빔: 3층 복도 (보관실 문 서쪽) ----
            if (hall3 != null)
            {
                var roll = new GameObject("C2_RollCallZone");
                roll.transform.SetParent(L, false);
                roll.transform.position = hall3.FromCorner(34f, 2f);
                var rz = roll.AddComponent<RollCallZone>();
                rz.chapter = 2;
                rz.size = new Vector3(16f, 3f, 2.4f);
                Box("C2_RollLine_N", hall3.FromCorner(34f, 3.2f, 0.01f), new Vector3(16f, 0.02f, 0.12f), "LineYellow", roll.transform, false);
                Box("C2_RollLine_S", hall3.FromCorner(34f, 0.8f, 0.01f), new Vector3(16f, 0.02f, 0.12f), "LineYellow", roll.transform, false);
                Sign("점호 대기선", hall3.FromCorner(26.2f, 2f, 1.6f), 90f, new Color(1f, 0.85f, 0.2f), roll.transform);
                var beam = new GameObject("C2_ScanBeam");
                beam.transform.SetParent(L, false);
                beam.transform.position = hall3.FromCorner(26.5f, 2f);
                Box("Beam", hall3.FromCorner(26.5f, 2f, 1.5f), new Vector3(0.08f, 3f, 2.6f), "RedGlow", beam.transform, false);
                PointLight("BeamLight", hall3.FromCorner(26.5f, 2f, 2f), new Color(1f, 0.15f, 0.1f), 6f, 2.5f, beam.transform);
                var sb = beam.AddComponent<ScanBeam>();
                sb.chapter = 2;
                sb.fromX = hall3.FromCorner(26.5f, 0f).x;
                sb.toX = hall3.FromCorner(41.5f, 0f).x;
            }

            // ---- 경비 로봇: 3층 복도 ↔ 보관실 ----
            var p0 = hall3 != null ? hall3.FromCorner(30f, 2f) : st.FromCorner(10f, -2f);
            Vector3[] pts =
            {
                p0, st.FromCorner(15f, -2.2f), st.FromCorner(15f, 4f), st.FromCorner(8f, 4.5f),
                st.FromCorner(8f, 12.5f), st.FromCorner(17.6f, 14.2f), st.FromCorner(15f, 4f), st.FromCorner(15f, -2.2f),
            };
            BuildGuard("GuardRobot_Ch2", 2, st.FromCorner(17.5f, 1.5f), 180f, pts, st.FromCorner(6f, 7f, 1f), new Vector3(40f, 8f, 28f)); // 북쪽 밤 방(z 20)까지
        }

        // =====================================================================
        // 챕터 3 · 2층 감독관 캣워크. 부품 3개로 비상 통로 해제 장치를 조립하면
        // 지하 1층 냉각수 처리장 동쪽 배관 통로 문이 열린다. 통로로 들어가면 1막 끝 (숨은 기지로).
        // =====================================================================

        static void BuildWorldCh3()
        {
            const int ch = 3;
            var cw = R("catwalk"); var hall2 = R("hall_prod_2f"); var cool = R("coolant");
            if (cw == null) return;
            var L = new GameObject("World_Ch3").transform;
            L.SetParent(s_Level, false);

            // 캣워크 남쪽 문 (x 14.8~17.2) 앞 2층 복도
            for (int i = 0; i < 4; i++) Spawn(i, cw.FromCorner(14.2f + i * 1.2f, -2.2f), 0f, ch);

            WallConsole(cw.FromCorner(0.35f, 1.5f), cw.FromCorner(1.1f, 1.5f), L);
            WallConsole(cw.FromCorner(0.35f, 2.7f), cw.FromCorner(1.1f, 2.7f), L);
            WallConsole(cw.FromCorner(4f, 0.35f), cw.FromCorner(4f, 1.1f), L);
            WallConsole(cw.FromCorner(6f, 0.35f), cw.FromCorner(6f, 1.1f), L);
            Npc("C3_NPC_1", cw.FromCorner(5f, 3.6f), 0f, NpcWorker.Job.Work);
            var skyNpc = Npc("C3_NPC_2", cw.FromCorner(8f, 3.6f), 0f, NpcWorker.Job.Work);
            Npc("C3_NPC_3", cw.FromCorner(13f, 2.2f), 0f, NpcWorker.Job.Work);
            Npc("C3_NPC_4", cw.FromCorner(16f, 2.2f), 0f, NpcWorker.Job.Work);
            var sky = Habit(skyNpc, NpcHabit.Kind.SkyLook, "ch3_d_sky", "천장을 올려다보는 로봇");
            sky.chapter = ch;
            sky.place = "감독관 캣워크 · 바닥 작업대";
            sky.lines = new[]
            {
                "(판자로 막힌 천창 아래에 서 있다. 원래는 하늘이 보이던 자리다.)",
                "(어깨에 긁힌 이름, 김도윤.)",
                "(…동쪽 벽 높은 선반 위에 무언가 있다는 걸, 이 로봇은 알고 있었던 걸까.)",
            };
            var carrier = Npc("C3_NPC_Carrier", cw.FromCorner(1.5f, 1.0f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(carrier, cw.FromCorner(1.5f, 1.0f), cw.FromCorner(18.5f, 1.0f));
            Npc("C3_Supervisor", cw.FromCorner(6f, 14.1f, 2.5f), 0f, NpcWorker.Job.Work);
            var u01 = Npc("C3_U01_Maintenance", cw.FromCorner(2f, 13.0f, 2.5f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(u01, cw.FromCorner(2f, 13.0f, 2.5f), cw.FromCorner(12.5f, 13.0f, 2.5f));
            var u01Visual = u01.GetComponent<RobotVisual>();
            u01Visual.applyTint = true;
            u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
            u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);
            ChargingStation(cw.FromCorner(19.4f, 14f), -90f);

            SecurityCam("C3_Cam_SW", cw.FromCorner(0.4f, 0.4f, 6.3f), 45f, 0f, sweeping: true, multiplier: 1f, sweep: 70f).fromChapter = 4;
            SecurityCam("C3_Cam_NE", cw.FromCorner(19.6f, 15.6f, 6.3f), -135f, 4f, sweeping: true, multiplier: 1f, sweep: 70f);
            SecurityCam("C3_Cam_Supervisor", cw.FromCorner(8.5f, 15f, 5.0f), 180f, 0f, sweeping: false);

            // 동쪽 벽 높은 선반 (5.4 m): 슈퍼점프로만 닿는다
            Box("C3_HighLedge", cw.FromCorner(18.9f, 6f, 5.3f), new Vector3(2.2f, 0.2f, 2.6f), "DarkSteel", L);
            Box("C3_HighLedge_Edge", cw.FromCorner(17.8f, 6f, 5.42f), new Vector3(0.06f, 0.06f, 2.62f), "SafetyYellow", L, false);
            Sign("배관 점검 선반", cw.FromCorner(19.9f, 6f, 6.1f), -90f, new Color(1f, 0.85f, 0.35f), L);

            // ---- 음성 기록 #3-B (슈퍼점프): 서쪽 벽 작은 문 안 ----
            var logGo = new GameObject("VoiceLog_03B");
            logGo.transform.SetParent(L, false);
            logGo.transform.position = cw.FromCorner(-2.2f, 10f, 0.95f);
            var log = logGo.AddComponent<VoiceLog>();
            log.chapter = ch;
            log.title = "음성 기록 #3-B";
            log.voiceFile = "ch3_log3b";
            log.unlocks = Ability.SuperJump;
            log.lines = new[]
            {
                "(톡, 톡, 톡)",
                "나 높은 데 못 올라가. 의자 위에도 잘 안 서.",
                "근데 오르도는 내가 숨길 만한 데를 매번 먼저 뒤져. 나보다 빨라.",
                "그래서 나라면 절대 안 갈 데만 골랐어. 여기 올라오는 데 사십 분 걸렸어.",
                "(짧은 콧노래) ...이게 암호야. 재울 때 부르던 노래야. 누굴 재웠는지는 묻지 마. 음만 틀리지 않으면 천장까지 뛸 수 있어. 감독관도 카메라도 위는 안 봐.",
                "다 됐으면 지하로 내려가. 거긴 따뜻해.",
            };
            WorldVoiceRecorder(logGo.transform, logGo.transform.position, true);

            // ---- 비상 통로 해제 장치 (탈출구): 캣워크 남동쪽 구석 ----
            var exitGo = new GameObject("C3_ExitZone_Release");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = cw.FromCorner(18.6f, 1.6f);
            exitGo.transform.rotation = Quaternion.Euler(0, -90f, 0);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = ch;
            exit.size = new Vector3(2.6f, 3f, 2.6f);
            MakeAssemblyBench(exit, "비상 통로 해제 장치 조립대", 3);

            // ---- 배관 통로 문 (냉각수 처리장 동쪽 벽 → 숨은 기지) ----
            var crawl = R("crawl_hideout");
            if (cool != null && crawl != null)
                Gate("Ch3_CrawlGate", ch, cool.FromCorner(20.15f, 8.0f, 1.1f), new Vector3(0.3f, 2.2f, 1.6f),
                    crawl.FromCorner(4.7f, 0.8f, 1.0f), new Vector3(5f, 2f, 1.4f), "배관 통로 · 잠김", -90f, L);

            // ---- 단서 ----
            var defects = Clue("ch3_e_defects", "감독관 단말기의 불량 분류표", false, ClueTrigger.Mode.Interact, cw.FromCorner(8.4f, 14.5f, 3.9f), 1.6f);
            defects.chapter = ch;
            defects.place = "감독관 부스 · 북쪽 캣워크";
            defects.speaker = "감독관 단말기";
            defects.lines = new[] { "\"불량 1: 하품. 불량 2: 통증 호소. 불량 3: 퇴근 요청.\"", "\"조치: 변환. 변환 후 재발 없음.\"", "(맨 아래 작은 숫자. \"포맷 후 재배치: 31건.\")" };

            var book = Clue("ch3_a_logbook", "감독관 단말기의 정비 일지", true, ClueTrigger.Mode.Interact, cw.FromCorner(7.4f, 14.5f, 3.9f), 1.8f);
            book.chapter = ch;
            book.speaker = "감독관 단말기";
            book.place = "감독관 부스 · 북쪽 캣워크";
            book.lines = new[]
            {
                "정비 로봇 U-01 · 이상 행동 기록",
                "연구실 앞에서 이유 없이 정지: 23회. 벽 두드림(3회 반복): 41회.",
                "판정: 무해한 잔여 습관. 조치 불필요. 보고도 불필요. — 오르도",
            };

            var name = Clue("ch3_b_name", "선반에 새긴 이름", false, ClueTrigger.Mode.Look, cw.FromCorner(19.2f, 5.2f, 5.41f), 1f);
            name.chapter = ch;
            name.place = "동쪽 벽 · 배관 점검 선반 위";
            name.lookDistance = 3f;
            name.lookAngle = 15f;
            name.lookSeconds = 2f;
            name.lines = new[] {
                "(공구로 긁어 쓴 글자: \"서진, 여기 있었음\". 글씨가 많이 떨렸다.)",
                "(글자 옆에 긁힌 자국 세 줄. 보급실 환기구 안쪽에 있던 것과 똑같다.)",
            };
            Box("Engraving", cw.FromCorner(19.2f, 5.2f, 5.405f), new Vector3(0.6f, 0.01f, 0.18f), "BlackRubber", name.transform, false);

            // 밤(절전 시간)에만 찾을 수 있는 단서
            var nightA = NightClue("night_ch3_a", 3, "절전 명단에 없는 로봇", "북쪽 캣워크", ClueTrigger.Mode.Proximity, u01.transform.position + Vector3.up, 4f,
                "(모두 멈췄는데 U-01만 걷는다. 절전 명단에 U-01이 없다.)",
                "(벽의 굵은 배선을 손으로 짚으며 간다. 배선은 전부 아래층으로 내려간다.)");
            nightA.transform.SetParent(u01.transform, true);
            var nightB = NightClue("night_ch3_b", 3, "감독관 단말기의 야간 기록", "감독관 부스 · 북쪽 캣워크", ClueTrigger.Mode.Interact, cw.FromCorner(6.3f, 14.5f, 3.9f), 1.5f,
                "\"절전 중 유닛 발화: 하룻밤 평균 214건.\"",
                "\"가장 많은 말: 지금 몇 시야.\"",
                "\"조치: 야간 녹음 중단. 듣는 유닛 없음.\"");
            nightB.speaker = "감독관 단말기";
            Box("NightScreen", cw.FromCorner(6.3f, 14.5f, 3.9f), new Vector3(0.35f, 0.25f, 0.03f), "CyanGlow", nightB.transform, false);

            var hum = Clue("ch3_c_hum", "U-01의 콧노래", true, ClueTrigger.Mode.Proximity, cw.FromCorner(7f, 13f, 3.5f), 3.5f);
            hum.chapter = ch;
            hum.place = "북쪽 캣워크";
            hum.sound = ClueTrigger.Sound.Murmur;
            hum.requireStill = true;
            hum.stillSeconds = 1f;
            hum.lines = new[]
            {
                "(U-01이 지나가며 낮게 흥얼거린다.)",
                "(어디서 들은 노래 같다. 끝까지 부르지 못하고 같은 데서 멈춘다.)",
            };

            // ---- 부품: 높은 선반(슈퍼점프) · 감독관 책상 · 바닥 동쪽(무거움) ----
            MakePart("C3_Part_Relay", "오르도 중계 칩", false, cw.FromCorner(19.0f, 6.8f, 5.4f), PartShape.Chip, ch);
            MakePart("C3_Part_Key", "감독관 열쇠 모듈", false, cw.FromCorner(4.6f, 14.8f, 3.72f), PartShape.Board, ch);
            MakePart("C3_Part_Transformer", "변압기 코일", true, cw.FromCorner(18f, 6.5f), PartShape.Battery, ch);

            // ---- 점호 대기선 + 스캔 빔: 2층 복도 ----
            if (hall2 != null)
            {
                var roll = new GameObject("C3_RollCallZone");
                roll.transform.SetParent(L, false);
                roll.transform.position = hall2.FromCorner(24f, 2f);
                var rz = roll.AddComponent<RollCallZone>();
                rz.chapter = ch;
                rz.size = new Vector3(14f, 3f, 2.4f);
                Box("C3_RollLine_N", hall2.FromCorner(24f, 3.2f, 0.01f), new Vector3(14f, 0.02f, 0.12f), "LineYellow", roll.transform, false);
                Box("C3_RollLine_S", hall2.FromCorner(24f, 0.8f, 0.01f), new Vector3(14f, 0.02f, 0.12f), "LineYellow", roll.transform, false);
                Sign("점호 대기선", hall2.FromCorner(17.2f, 2f, 1.6f), 90f, new Color(1f, 0.85f, 0.2f), roll.transform);
                var beam = new GameObject("C3_ScanBeam");
                beam.transform.SetParent(L, false);
                beam.transform.position = hall2.FromCorner(17.5f, 2f);
                Box("Beam", hall2.FromCorner(17.5f, 2f, 1.5f), new Vector3(0.08f, 3f, 2.6f), "RedGlow", beam.transform, false);
                PointLight("BeamLight", hall2.FromCorner(17.5f, 2f, 2f), new Color(1f, 0.15f, 0.1f), 6f, 2.5f, beam.transform);
                var sb = beam.AddComponent<ScanBeam>();
                sb.chapter = ch;
                sb.fromX = hall2.FromCorner(17.5f, 0f).x;
                sb.toX = hall2.FromCorner(30.5f, 0f).x;
            }

            // ---- 경비 로봇: 캣워크 바닥 + 2층 복도 ----
            var h0 = hall2 != null ? hall2.FromCorner(8f, 2f) : cw.FromCorner(10f, -2f);
            Vector3[] pts =
            {
                h0, cw.FromCorner(16f, -2.2f), cw.FromCorner(16f, 1.0f), cw.FromCorner(10f, 9.5f),
                cw.FromCorner(4f, 9.5f), cw.FromCorner(10f, 9.5f), cw.FromCorner(16f, 1.0f), cw.FromCorner(16f, -2.2f),
            };
            BuildGuard("GuardRobot_Ch3", ch, cw.FromCorner(10f, 9.5f), 180f, pts, cw.FromCorner(10f, 4f, 1f), new Vector3(34f, 8f, 26f));
        }

        // =====================================================================
        // 챕터 4 · 마당 → 물류 창고 (2막 시작). 부품 3개를 창고 동쪽 화물 적재대에.
        // 다 실으면 3층 오르도 관제실 문이 열리고, 관제실에 들어가면 챕터 4 끝.
        // =====================================================================

        /// <summary>
        /// 찾아서 쓰는 물건과 지름길 (은률 님: 능력으로 가고, 찾은 물건으로 연다). 못 찾아도 이야기는 막히지 않는다.
        /// - 점검구 손잡이 (챕터 2 도장 부스) → 유리 다리 바닥 점검구: 마당 컨테이너 위에서 열고 슈퍼점프로 올라간다
        /// - 폐기 승인 카드 (챕터 4부터 냉각수 처리장 위 발판) → 불량품 투입구 (지하 1층 → 지하 2층 수용소). 챕터 7 반전 뒤에만: 그 전에 내려가면 반전이 새어 나간다
        /// 물건은 진짜로 한 명이 들고 다니는 것이다 (Part.itemClue): 가진 사람만 열고, 열린 길은 모두가 쓴다.
        /// - 마당 문 열쇠 (챕터 6 기록 보관소 2층) → 마당과 물류동 1층 복도 사이 문: 창고를 지나지 않는다
        /// 구멍과 통로는 rooms_gen.py의 yard_shortcuts()에 있다. id는 z로 시작: 예전 저장의 단서 번호가 밀리지 않게 맨 뒤에 정렬된다.
        /// </summary>
        static void BuildWorldShortcuts()
        {
            var yard = R("yard"); var bridge = R("bridge"); var paint = R("paint"); var arch = R("archive"); var scrap = R("scrap"); var cool = R("coolant");
            if (yard == null || bridge == null || paint == null || arch == null || scrap == null || cool == null) return;
            var L = new GameObject("World_Shortcuts").transform;
            L.SetParent(s_Level, false);

            // ---- 점검구 손잡이: 도장 부스 서쪽 공구함 위 ----
            Box("HandleChest", paint.FromCorner(0.8f, 9.6f, 0.4f), new Vector3(0.6f, 0.8f, 0.9f), "Gunmetal", L);
            Vector3 hp = paint.FromCorner(0.8f, 9.6f, 0.84f);
            var handle = ShortcutClue("z_item_handle", "점검구 손잡이", "도장 부스 · 서쪽 공구함 위", 2, hp, 1.6f, L);
            handle.foundToast = "찾은 물건: 점검구 손잡이";
            handle.lines = new[]
            {
                "(도료가 말라붙은 크랭크 손잡이. 꼬리표에 '유리 다리 바닥 점검구'라고 적혀 있다.)",
                "(점검구는 다리 아래, 마당 컨테이너 쪽에 있다. 사다리를 가져오라고 적혀 있다. 높이 뛸 수 있으면 필요 없다.)",
            };
            MakeItem("Item_HatchHandle", handle, "z_use_hatch", hp - Vector3.up * 0.04f, PartShape.Handle);

            // ---- 유리 다리 바닥 점검구 (다리 기준 구멍 x 29.3~30.7, z 1.65~3.0) ----
            Vector3 hc = bridge.FromCorner(30f, 2.325f);
            var hatch = new GameObject("BridgeHatch");
            hatch.transform.SetParent(L, false);
            hatch.transform.position = hc;
            var lid = new GameObject("Lid").transform; // 남쪽 모서리가 경첩
            lid.SetParent(hatch.transform, false);
            lid.localPosition = new Vector3(0f, -0.04f, -0.675f);
            Box("LidPlate", hc + new Vector3(0f, -0.04f, 0f), new Vector3(1.38f, 0.08f, 1.33f), "Mustard", lid, false);
            Box("LidSocket", hc + new Vector3(0f, -0.12f, 0.35f), new Vector3(0.2f, 0.1f, 0.2f), "DarkSteel", lid, false);
            foreach (float x in new[] { -0.55f, 0.55f }) Box("LidStripe", hc + new Vector3(x, -0.085f, 0f), new Vector3(0.1f, 0.02f, 1.3f), "BlackRubber", lid, false);
            var patch = Invisible(Box("HatchFloor", hc + new Vector3(0f, -0.1f, 0f), new Vector3(1.4f, 0.2f, 1.35f), "DarkSteel", hatch.transform));
            var guard = Invisible(Box("HatchGuard", hc + new Vector3(0f, 0.55f, -0.7f), new Vector3(1.4f, 1.1f, 0.08f), "DarkSteel", hatch.transform)); // 선 뚜껑이 난간이 된다
            var openHatch = ShortcutClue("z_use_hatch", "다리 점검구", "마당 · 유리 다리 아래", 3, new Vector3(hc.x, 3.9f, hc.z), 1.9f, L);
            openHatch.requireClue = handle.id;
            openHatch.needText = "손잡이 필요";
            openHatch.interactVerb = "열기";
            openHatch.foundToast = "지름길 열림: 마당 ↔ 유리 다리";
            openHatch.lines = new[] { "(손잡이를 끼우고 돌리자 머리 위 뚜껑이 젖혀진다. 여기서 뛰어오르면 바로 다리 위다.)" };
            var hd = hatch.AddComponent<KeyDoor>();
            hd.use = openHatch;
            hd.leaf = lid;
            hd.openAngles = new Vector3(-90f, 0f, 0f);
            hd.closedBlock = patch;
            hd.openBlock = guard;
            hd.floorHatch = true;
            hd.markOffset = new Vector3(0f, -0.1f, 0f);
            hd.markSize = new Vector3(1.4f, 0.3f, 1.35f);
            hd.pathBlockCenter = new Vector3(0f, 0.5f, -0.02f);
            hd.pathBlockSize = new Vector3(1.5f, 1.6f, 1.5f);

            // ---- 마당 문 열쇠: 기록 보관소 2층 회랑 서쪽 끝 압수품 상자 (강태오가 가져갔다가 빼앗긴 열쇠) ----
            Box("EvidenceBox", arch.FromCorner(1.9f, 13.2f, 4.9f), new Vector3(0.9f, 0.8f, 0.6f), "Mustard", L);
            Sign("압수품", arch.FromCorner(1.9f, 13.7f, 5.9f), 180f, new Color(1f, 0.6f, 0.2f), L);
            Vector3 kp = arch.FromCorner(1.9f, 13.2f, 5.32f);
            var key = ShortcutClue("z_item_yardkey", "마당 문 열쇠", "기록 보관소 · 2층 회랑 압수품 상자", 6, kp, 1.7f, L);
            key.foundToast = "찾은 물건: 마당 문 열쇠";
            key.lines = new[]
            {
                "(봉투에 든 열쇠 하나. 꼬리표: \"U-15에게서 압수. 장소: 보급실.\")",
                "(이름표는 '마당 문'. 마당 동쪽 벽에 잠긴 문이 있었다.)",
            };
            MakeItem("Item_YardKey", key, "z_use_yarddoor", kp - Vector3.up * 0.02f, PartShape.Key);

            // ---- 마당 문 (마당 동쪽 벽 z 17.3~19.1). 통로 안쪽으로 열린다 ----
            Vector3 dc = yard.FromCorner(30.15f, 18.2f);
            var doorGo = new GameObject("YardDoor");
            doorGo.transform.SetParent(L, false);
            doorGo.transform.position = dc;
            var leaf = new GameObject("Leaf").transform; // 남쪽 모서리가 경첩
            leaf.SetParent(doorGo.transform, false);
            leaf.localPosition = new Vector3(0.06f, 0f, -0.88f);
            Box("Panel", dc + new Vector3(0.06f, 1.29f, 0f), new Vector3(0.1f, 2.56f, 1.76f), "Gunmetal", leaf, false);
            Box("Band", dc + new Vector3(0.06f, 1.1f, 0f), new Vector3(0.12f, 0.12f, 1.76f), "SafetyYellow", leaf, false);
            foreach (float s in new[] { -1f, 1f }) Box("Lock", dc + new Vector3(0.06f + s * 0.08f, 1.1f, 0.66f), new Vector3(0.06f, 0.26f, 0.16f), "Mustard", leaf, false);
            var block = Invisible(Box("Blocker", dc + new Vector3(0f, 1.3f, 0f), new Vector3(0.3f, 2.6f, 1.8f), "DarkSteel", doorGo.transform));
            var amber = new Color(1f, 0.78f, 0.3f);
            Sign("마당 문", yard.FromCorner(29.7f, 18.2f, 2.95f), -90f, amber, doorGo.transform);
            Sign("마당 문", yard.FromCorner(30.4f, 18.2f, 2.95f), 90f, amber, doorGo.transform);
            var openDoor = ShortcutClue("z_use_yarddoor", "마당 문", "마당 · 동쪽 벽", 4, dc + Vector3.up * 1.1f, 2f, L);
            openDoor.requireClue = key.id;
            openDoor.needText = "열쇠 필요";
            openDoor.requireUnseen = true;
            openDoor.interactVerb = "열기";
            openDoor.foundToast = "지름길 열림: 마당 ↔ 물류동 1층 복도";
            openDoor.lines = new[] { "(딸깍. 그날 밤 열려던 문이다.)", "(물류동 1층 복도로 바로 이어진다. 이제 창고를 지나지 않아도 된다.)" };
            var kd = doorGo.AddComponent<KeyDoor>();
            kd.use = openDoor;
            kd.leaf = leaf;
            kd.openAngles = new Vector3(0f, 90f, 0f);
            kd.closedBlock = block;
            kd.markOffset = new Vector3(0f, 1.3f, 0f);
            kd.markSize = new Vector3(0.4f, 2.6f, 1.8f);
            kd.pathBlockCenter = new Vector3(0f, 1.3f, 0f);
            kd.pathBlockSize = new Vector3(0.5f, 2.6f, 2f);

            // ---- 폐기 승인 카드: 냉각수 처리장 북쪽 위 발판 동쪽 끝 ----
            Vector3 cp = cool.FromCorner(18.3f, 15.2f, 4.1f);
            Box("CardBox", cool.FromCorner(18.3f, 15.2f, 3.85f), new Vector3(0.6f, 0.5f, 0.5f), "DarkSteel", L);
            var card = ShortcutClue("z_item_scrapcard", "폐기 승인 카드", "냉각수 처리장 · 북쪽 위 발판", 4, cp, 1.6f, L);
            card.foundToast = "찾은 물건: 폐기 승인 카드";
            card.lines = new[]
            {
                "(붉은 줄이 그어진 카드. '불량품 투입구 · 비상 시 전용'이라고 적혀 있다.)",
                "(투입구는 같은 층 불량품 처리장에 있다. 사람 키의 두 배라 그냥은 못 올라간다.)",
            };
            MakeItem("Item_ScrapCard", card, "z_use_chute", cp, PartShape.Card);

            // ---- 불량품 투입구 뚜껑 (통 안쪽 2.4 x 2.4, 윗면 y 3.4. 통은 rooms_gen.py의 scrap()) ----
            Vector3 tc = scrap.FromCorner(6f, 7f, 3.4f);
            var chute = new GameObject("ScrapChute");
            chute.transform.SetParent(L, false);
            chute.transform.position = tc;
            var flap = new GameObject("Lid").transform; // 서쪽 모서리가 경첩, 아래로 젖혀진다
            flap.SetParent(chute.transform, false);
            flap.localPosition = new Vector3(-1.18f, -0.06f, 0f);
            Box("LidPlate", tc + new Vector3(0f, -0.06f, 0f), new Vector3(2.36f, 0.12f, 2.36f), "Rust", flap, false);
            foreach (float z in new[] { -0.8f, 0.8f }) Box("LidStripe", tc + new Vector3(0f, 0.005f, z), new Vector3(2.3f, 0.01f, 0.12f), "SafetyYellow", flap, false);
            Box("CardSlot", tc + new Vector3(0f, 0.03f, 0f), new Vector3(0.4f, 0.06f, 0.26f), "DarkSteel", flap, false);
            Box("CardSlotLight", tc + new Vector3(0f, 0.065f, 0.06f), new Vector3(0.26f, 0.01f, 0.04f), "RedGlow", flap, false);
            var chuteFloor = Invisible(Box("ChuteFloor", tc + new Vector3(0f, -0.1f, 0f), new Vector3(2.4f, 0.2f, 2.4f), "DarkSteel", chute.transform));
            Sign("불량품 투입구 · 비상 시 전용", scrap.FromCorner(6f, 5.46f, 2.2f), 0f, new Color(1f, 0.6f, 0.3f), chute.transform);
            var openChute = ShortcutClue("z_use_chute", "불량품 투입구", "불량품 처리장 · 투입구 위", 7, tc + Vector3.up * 0.1f, 1.9f, L);
            openChute.requireClue = card.id;
            openChute.afterTwist = true;
            openChute.needText = "승인 카드 필요";
            openChute.interactVerb = "열기";
            openChute.foundToast = "숨은 길 열림: 지하 1층 → 지하 2층";
            openChute.lines = new[] { "(카드를 긁자 발밑이 꺼진다. 불량품이 떨어지던 길이다.)" };
            var cd = chute.AddComponent<KeyDoor>();
            cd.use = openChute;
            cd.leaf = flap;
            cd.openAngles = new Vector3(0f, 0f, -90f);
            cd.openSeconds = 0.6f;
            cd.closedBlock = chuteFloor;
            cd.floorHatch = true;
            cd.fromAbove = true;
            cd.markSize = new Vector3(2.4f, 0.3f, 2.4f);
            cd.pathBlockCenter = new Vector3(0f, 0.4f, 0f);
            cd.pathBlockSize = new Vector3(2.6f, 1f, 2.6f);
        }

        /// <summary>
        /// 지하 2층은 정상적인 길로는 못 간다 (은률 님 2026-12-26). 내려가는 길마다 막아 둔다.
        /// - 생산동 계단: 구하러 가는 길. 챕터 5, 반전 뒤 동료가 갇혔을 때, 챕터 8부터 열린다
        /// - 물류동 계단, 로봇 출고 승강기, U-01 승강기 통로(지하 1층), 주조실 슬래그 슈트, 기지의 줄 도르래: 챕터 8부터
        /// - 서버실 남쪽, 동쪽 문: 챕터 8부터 (챕터 5에 지하 2층에 가도 서버실과 오르도 코어는 못 본다)
        /// 이미 지하 2층에 있는 사람은 계단으로 언제나 올라올 수 있다.
        /// </summary>
        static void BuildWorldB2Seals()
        {
            var L = new GameObject("World_B2Seals").transform;
            L.SetParent(s_Level, false);

            foreach (var id in new[] { "core_prod", "core_logi" })
            {
                var stairs = R(id);
                if (stairs == null) continue;
                Vector3 c = stairs.FromCorner(3.4f, 2.6f, 8.3f); // 지하 1층 승강장(y 7)에서 내려가는 계단 첫머리
                var go = new GameObject("StairLock_B2_" + id);
                go.transform.SetParent(L, false);
                go.transform.position = c;
                var sl = go.AddComponent<StairLock>();
                sl.grille = MakeHiddenWall(go.transform, c, 2.2f);
                sl.openFromChapter = 8;
                sl.openWhenDetained = false;
                sl.rescueRoute = id == "core_prod";
                sl.insideDir = Vector3.down; // 승강장(발 높이 7)보다 아래에 선 사람 = 지하 2층에서 올라온 사람
                sl.insideFrom = 1.42f;
                // 벽 위 빈틈: 슈퍼점프로 못 넘게 고정된 벽 (움직이는 벽은 이 앞으로 올라간다)
                Box("WallTop", c + new Vector3(0f, 3.75f, 0.23f), new Vector3(2.3f, 2.9f, 0.22f), "Concrete", go.transform);
            }

            var lift = R("robot_lift"); var u01 = R("u01_lift"); var srv = R("server"); var fnd = R("foundry"); var hide = R("hideout");
            if (lift != null) SealedDoor("B2Seal_RobotLift", lift.FromCorner(2f, 4.15f, 15.5f), new Vector3(2.2f, 3f, 0.24f), Vector3.back, "로봇 출고 전용", 180f, L);
            if (u01 != null) SealedDoor("B2Seal_U01Shaft", u01.FromCorner(-0.15f, 2.2f, 8.5f), new Vector3(0.24f, 3f, 2.2f), Vector3.right, "U-01 전용", -90f, L);
            if (srv != null)
            {
                SealedDoor("B2Seal_ServerS", srv.FromCorner(6f, -0.15f, 1.5f), new Vector3(2.4f, 3f, 0.24f), Vector3.forward, "출입 금지", 0f, L);
                SealedDoor("B2Seal_ServerE", srv.FromCorner(24.15f, 10.8f, 1.5f), new Vector3(0.24f, 3f, 2.4f), Vector3.left, "출입 금지", 90f, L);
            }
            if (fnd != null)
            {
                var cover = SealedCover("B2Seal_SlagChute", fnd.FromCorner(18.6f, 10.5f), L);
                Box("SlagLid", fnd.FromCorner(18.6f, 10.5f, 0.05f), new Vector3(1.7f, 0.1f, 1.7f), "Rust", cover);
                Box("SlagLidBar", fnd.FromCorner(18.6f, 10.5f, 0.12f), new Vector3(1.8f, 0.05f, 0.16f), "SafetyYellow", cover, false);
            }
            if (hide != null)
            {
                // 기지 동쪽 구석의 구멍은 챕터 8부터 드러난다. 그 전에는 낡은 판자로 덮여 있다
                var cover = SealedCover("B2Seal_HideoutHole", hide.FromCorner(16.8f, 8.9f), L);
                foreach (var t in hide.GetComponentsInChildren<Transform>(true))
                    if (t.name == "LiftCage" && t.localPosition.y < -3f) cover.parent.GetComponent<SealedUntil>().revealed = t.gameObject; // 도르래 줄이 판자 위로 삐져나오지 않게
                Invisible(Box("HoleFloor", hide.FromCorner(16.8f, 8.9f, 0.04f), new Vector3(1.7f, 0.1f, 1.7f), "Wood", cover));
                for (int k = 0; k < 6; k++)
                    Box("HolePlank", hide.FromCorner(16.8f - 0.7f + k * 0.28f, 8.9f, 0.07f), new Vector3(0.25f, 0.05f, 1.75f), "Wood", cover, false);
            }
        }

        /// <summary>챕터 8부터 가까이 가면 위로 열리는 잠긴 문. inside = 막아 둔 쪽 (그쪽에 있는 사람은 나올 수 있다).</summary>
        static void SealedDoor(string name, Vector3 center, Vector3 size, Vector3 inside, string text, float yaw, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            var door = new GameObject("Door").transform;
            door.SetParent(go.transform, false);
            Box("Panel", center, size, "Gunmetal", door);
            Box("PanelBand", center - Vector3.up * 0.4f, new Vector3(size.x + 0.02f, 0.12f, size.z + 0.02f), "SafetyYellow", door, false);
            Sign(text, center + Vector3.up * 0.5f - inside * 0.14f, yaw, new Color(1f, 0.55f, 0.35f), door);
            var sl = go.AddComponent<StairLock>();
            sl.grille = door;
            sl.openFromChapter = 8;
            sl.openWhenDetained = false;
            sl.insideDir = inside;
            sl.openRise = 2.9f;
            sl.pathBlockSize = new Vector3(Mathf.Max(size.x, 0.5f), 2.6f, Mathf.Max(size.z, 0.5f));
        }

        static Transform SealedCover(string name, Vector3 pos, Transform parent)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            var cover = new GameObject("Cover").transform;
            cover.SetParent(go.transform, false);
            go.AddComponent<SealedUntil>().cover = cover.gameObject;
            return cover;
        }

        /// <summary>어느 챕터에서나 (from부터) 찾거나 쓸 수 있는 것. 챕터 단서 수에 세지 않고 챕터를 다시 해도 남는다.</summary>
        static ClueTrigger ShortcutClue(string id, string title, string place, int from, Vector3 pos, float radius, Transform parent)
        {
            var c = Clue(id, title, false, ClueTrigger.Mode.Interact, pos, radius);
            c.transform.SetParent(parent, true);
            c.chapter = 0;
            c.anyChapter = true;
            c.fromChapter = from;
            c.place = place;
            return c;
        }

        /// <summary>한 명이 들고 다니는 물건. 처음 주우면 clue가 발견되고, useId 자리에 쓰면 사라진다.</summary>
        static Part MakeItem(string name, ClueTrigger clue, string useId, Vector3 pos, PartShape shape)
        {
            clue.byPickup = true;
            var item = MakePart(name, clue.title, false, pos, shape, 0);
            item.itemClue = clue.id;
            item.itemUse = useId;
            item.itemFromChapter = clue.fromChapter;
            return item;
        }

        /// <summary>충돌체만 남긴다.</summary>
        static Collider Invisible(GameObject box)
        {
            Object.DestroyImmediate(box.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(box.GetComponent<MeshFilter>());
            return box.GetComponent<Collider>();
        }

        static void BuildWorldCh4()
        {
            const int ch = 4;
            var yard = R("yard"); var wh = R("warehouse"); var crane = R("crane"); var bridge = R("bridge"); var ctrl = R("control");
            if (yard == null || wh == null) return;
            var L = new GameObject("World_Ch4").transform;
            L.SetParent(s_Level, false);

            // 마당 남쪽 문 (1층 복도에서 들어오는 곳)
            for (int i = 0; i < 4; i++) Spawn(i, yard.FromCorner(3f + i * 1.0f, 1.6f), 0f, ch);
            Npc("C4_NPC_Unloader", yard.FromCorner(8f, 14.6f), 180f, NpcWorker.Job.Work);
            var yardCarrier = Npc("C4_NPC_YardCarrier", yard.FromCorner(2f, 12.5f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(yardCarrier, yard.FromCorner(2f, 12.5f), yard.FromCorner(29f, 12.5f));
            ChargingStation(yard.FromCorner(0.7f, 9f), 90f);

            // 탐조등 두 대 (마당 동쪽 탑)
            SearchLightPole("C4_SearchLight_N", yard.FromCorner(27.6f, 21.2f), -135f, 0f, ch, L);
            SearchLightPole("C4_SearchLight_S", yard.FromCorner(27.6f, 2.3f), -45f, 0.5f, ch, L);

            // 유리 연결 다리 (도장 부스 → 창고 2층 발판): 빠르지만 다 보인다
            if (bridge != null) SecurityCam("C4_Cam_Bridge", bridge.FromCorner(23f, 0.3f, 2.9f), 90f, 0f, sweeping: true, multiplier: 1.4f, sweep: 150f);

            // 하역장 셔터: 마당 → 창고 1층 문. 트럭 하역 시간(운반 교대, 충전 시간)에만 열린다
            var shutterGo = new GameObject("C4_LoadingShutter");
            shutterGo.transform.SetParent(L, false);
            shutterGo.transform.position = wh.FromCorner(-0.1f, 12f);
            var door = Box("Door", wh.FromCorner(-0.1f, 12f, 2.1f), new Vector3(0.2f, 4.2f, 4f), "SafetyYellow", shutterGo.transform, true);
            var shutter = shutterGo.AddComponent<TimedShutter>();
            shutter.chapter = ch;
            shutter.door = door.transform;
            shutter.blocker = door.GetComponent<Collider>();
            shutter.warnLight = PointLight("ShutterWarn", wh.FromCorner(-0.7f, 12f, 4.6f), new Color(1f, 0.6f, 0.1f), 6f, 2.5f, shutterGo.transform);
            Sign("트럭 하역 시간에만 열림", wh.FromCorner(-0.35f, 14.4f, 4.6f), -90f, new Color(1f, 0.6f, 0.1f), shutterGo.transform);

            foreach (float x in new[] { 2f, 4f, 6f, 8f }) WallConsole(wh.FromCorner(x, 0.35f), wh.FromCorner(x, 1.1f), L);

            // ---- 창고 NPC ----
            var fork = Npc("C4_NPC_Forklift", wh.FromCorner(1.5f, 1.6f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(fork, wh.FromCorner(1.5f, 1.6f), wh.FromCorner(20f, 1.6f));
            Habit(fork, NpcHabit.Kind.Hum);
            var u01 = Npc("C4_U01_Maintenance", wh.FromCorner(1.5f, 15.6f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(u01, wh.FromCorner(1.5f, 15.6f), wh.FromCorner(18f, 15.6f));
            var u01Visual = u01.GetComponent<RobotVisual>();
            u01Visual.applyTint = true;
            u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
            u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);
            Npc("C4_NPC_Sorter", wh.FromCorner(18.5f, 4.5f), 90f, NpcWorker.Job.Work);
            Npc("C4_NPC_Sorter_2", wh.FromCorner(20f, 11f), -90f, NpcWorker.Job.Work);

            // ---- 감시: 드론 2대 (선반 통로), 카메라 ----
            Drone("C4_Drone_N", ch, new[] { wh.FromCorner(1.5f, 16.5f), wh.FromCorner(19f, 16.5f), wh.FromCorner(19f, 9.8f), wh.FromCorner(1.5f, 9.8f) }, 0f);
            Drone("C4_Drone_S", ch, new[] { wh.FromCorner(27f, 12.5f), wh.FromCorner(13.5f, 12.5f), wh.FromCorner(13.5f, 1.6f), wh.FromCorner(27f, 1.6f) }, 0.5f);
            SecurityCam("C4_Cam_SW", wh.FromCorner(0.4f, 0.4f, 8f), 45f, 0f, sweeping: true, multiplier: 1f, sweep: 60f);
            SecurityCam("C4_Cam_SE", wh.FromCorner(27.6f, 0.4f, 8f), -45f, 3f, sweeping: true, multiplier: 1f, sweep: 60f);
            if (crane != null) SecurityCam("C4_Cam_Crane", crane.FromCorner(27.6f, 19.6f, 4.5f), -135f, 0f, sweeping: false);

            // ---- 화물 적재대 (탈출구): 창고 동쪽 ----
            var exitGo = new GameObject("C4_ExitZone_FreightDock");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = wh.FromCorner(26.2f, 10f);
            exitGo.transform.rotation = Quaternion.Euler(0, -90f, 0);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = ch;
            exit.size = new Vector3(3f, 3f, 3f);
            MakeAssemblyBench(exit, "부품 조합대 · 화물 승강기행", 4);

            // ---- 3층 오르도 관제실 문: 적재가 끝나면 열린다. 관제실에 들어가면 챕터 4 끝 ----
            if (ctrl != null)
                Gate("Ch4_ControlGate", ch, ctrl.FromCorner(15f, -0.15f, 1.5f), new Vector3(2.4f, 3f, 0.3f),
                    ctrl.FromCorner(15f, 2.2f, 1.3f), new Vector3(3f, 2.6f, 2.4f), "오르도 관제실 · 출입 통제", 180f, L);

            // ---- 세뇌실 (반전 뒤): 사람인 걸 안 오르도는 정비실을 거치지 않고 지하 2층 수용소의 두 번째 칸으로 보낸다 ----
            var cage = R("cage");
            if (cage != null)
            {
                foreach (var cell in WorldCage(L, cage.FromCorner(20.5f, 2.2f), 7)) { cell.reformatSeconds = 120f; cell.toChapter = 10; cell.afterTwist = true; cell.place = "지하 2층 세뇌실"; }
            }

            // ---- 부품: 크레인 통로 가운데 발판 · 남쪽 선반 꼭대기 · 창고 가운데 바닥(무거움) ----
            if (crane != null) MakePart("C4_Part_Chip", "운송 기록 칩", false, crane.FromCorner(14f, 10f, 0f), PartShape.Chip, ch);
            MakePart("C4_Part_Motor", "드론 레일 모터", false, wh.FromCorner(11f, 4.5f, 3.35f), PartShape.Gear, ch);
            MakePart("C4_Part_Cell", "대형 축전지", true, wh.FromCorner(16f, 9.8f), PartShape.Battery, ch);

            // ---- 경비 로봇: 지게차 길과 동쪽 통로 ----
            Vector3[] pts = { wh.FromCorner(1.5f, 2.2f), wh.FromCorner(20f, 2.2f), wh.FromCorner(26.9f, 6f), wh.FromCorner(27f, 12.5f), wh.FromCorner(26.9f, 6f), wh.FromCorner(27f, 12.5f), wh.FromCorner(13.5f, 12.5f), wh.FromCorner(13.5f, 2.2f) }; // 냉장 칸 문 앞을 자주 지난다
            BuildGuard("GuardRobot_Ch4", ch, wh.FromCorner(26f, 14f), -90f, pts, wh.FromCorner(16.2f, 10f, 1f), new Vector3(34.4f, 8f, 22f)); // 동쪽 밤 방(x 33)까지

            // ---- 점호 대기선 + 스캔 빔: 마당 가운데 ----
            var roll = new GameObject("C4_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = yard.FromCorner(8f, 11.6f);
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = ch;
            rz.size = new Vector3(10f, 3f, 2.4f);
            Box("C4_RollLine_N", yard.FromCorner(8f, 12.8f, 0.01f), new Vector3(10f, 0.02f, 0.12f), "LineYellow", roll.transform, false);
            Box("C4_RollLine_S", yard.FromCorner(8f, 10.4f, 0.01f), new Vector3(10f, 0.02f, 0.12f), "LineYellow", roll.transform, false);
            var beam = new GameObject("C4_ScanBeam");
            beam.transform.SetParent(L, false);
            beam.transform.position = yard.FromCorner(3.2f, 11.6f);
            Box("Beam", yard.FromCorner(3.2f, 11.6f, 1.5f), new Vector3(0.08f, 3f, 2.6f), "RedGlow", beam.transform, false);
            PointLight("BeamLight", yard.FromCorner(3.2f, 11.6f, 2f), new Color(1f, 0.15f, 0.1f), 6f, 2.5f, beam.transform);
            var sb = beam.AddComponent<ScanBeam>();
            sb.chapter = ch;
            sb.fromX = yard.FromCorner(3.2f, 0f).x;
            sb.toX = yard.FromCorner(12.8f, 0f).x;

            // ---- 단서 ----
            var yc = Clue("ch4_a_yard", "마당 건너기", true, ClueTrigger.Mode.Proximity, wh.FromCorner(1.8f, 12f, 1f), 2.5f);
            yc.chapter = ch;
            yc.place = "물류동 · 하역장 안쪽";
            yc.lines = new[] { "(탐조등 사이를 빠져나와 하역장 안으로 들어왔다.)", "(창고 안은 기름 자국과 주황 불빛뿐이다.)" };

            // 밤(절전 시간)에만 찾을 수 있는 단서
            var nightA = NightClue("night_ch4_a", 4, "야간 반입 장부", "물류 창고 · 남쪽 벽", ClueTrigger.Mode.Interact, wh.FromCorner(12.4f, 0.4f, 1.2f), 1.6f,
                "\"야간 반입. 품목: 영양액 400통. 수신: 지하 2층.\"",
                "(로봇은 기름을 쓴다. 영양액은 누가 마시지?)");
            Box("NightLedger", wh.FromCorner(12.4f, 0.2f, 1.2f), new Vector3(0.4f, 0.3f, 0.03f), "CyanGlow", nightA.transform, false);
            var nightB = NightClue("night_ch4_b", 4, "하늘을 보는 하역 로봇", "마당 · 하역 자리", ClueTrigger.Mode.Proximity, yard.FromCorner(8f, 14.6f, 1f), 3f,
                "(탐조등이 꺼지니 별이 보인다. 하역 로봇은 고개를 든 채 멈춰 있다.)",
                "(발밑이 두 발 모양으로 닳았다. 밤마다 여기 서 있었나 보다.)");

            // 밤에만 열리는 방: 창고 동쪽 벽 너머 냉장 칸
            NightRoomDoor("C4_NightDoor", 4, wh, wh.FromCorner(28.15f, 6f), 90f, new Vector2(4.2f, 4f), L);
            NightClue("night_ch4_c", 4, "냉장 칸의 영양액", "물류 창고 · 동쪽 벽 너머", ClueTrigger.Mode.Interact, wh.FromCorner(30.3f, 7.3f, 1.1f), 1.7f,
                "(통마다 유닛 번호가 붙어 있다. 내 번호도 있다.)",
                "\"체온과 같게 데워서 보낼 것. 수신: 지하 2층.\"");

            var poster = Clue("ch4_b_poster", "수배 포스터", false, ClueTrigger.Mode.Look, yard.FromCorner(10f, 23.9f, 1.8f), 1f);
            poster.chapter = ch;
            poster.place = "마당 · 북쪽 울타리";
            poster.lookDistance = 6f;
            poster.lookAngle = 12f;
            poster.lookSeconds = 2.5f;
            poster.lines = new[]
            {
                "(빛바랜 포스터. \"미변환 인원 신고 시 효율 점수 +500\")",
                "(누군가 그 위에 매직으로 적었다: \"우리는 아직 밖에 있다\")",
                "(그 밑에 작은 글씨. \"그날 쉬던 조 씀. 신고해도 소용없음. 공장에서 이상 없다고 전화를 받음.\")",
            };
            Box("Poster", yard.FromCorner(10f, 23.92f, 1.8f), new Vector3(1.1f, 1.4f, 0.02f), "OffWhite", poster.transform, false);

            // 방문객 자리의 먼지 쌓인 차 (김도하: 시동을 안 끈 차)
            var car = Clue("ch4_j_car", "먼지 쌓인 차", false, ClueTrigger.Mode.Look, yard.FromCorner(15f, 21.6f, 1.0f), 1f);
            car.chapter = ch;
            car.place = "마당 · 북쪽 방문객 자리";
            car.lookDistance = 8f;
            car.lookAngle = 14f;
            car.lookSeconds = 2.5f;
            car.lines = new[]
            {
                "(방문객 자리에 먼지 쌓인 차 한 대. 열쇠가 꽂힌 채 배터리가 다 닳았다.)",
                "(뒷자리에 별자리 책이 있다.)",
            };
            Box("CarBody", yard.FromCorner(15f, 21.6f, 0.55f), new Vector3(4.2f, 0.75f, 1.8f), "Gunmetal", car.transform);
            Box("CarCabin", yard.FromCorner(14.8f, 21.6f, 1.2f), new Vector3(2.2f, 0.6f, 1.6f), "Gunmetal", car.transform, false);
            Box("CarGlass", yard.FromCorner(14.8f, 21.6f, 1.22f), new Vector3(2.25f, 0.45f, 1.62f), "GlassPane", car.transform, false);
            foreach (float wx in new[] { 13.6f, 16.4f })
                foreach (float wz in new[] { 20.75f, 22.45f })
                    Box("Wheel", yard.FromCorner(wx, wz, 0.32f), new Vector3(0.64f, 0.64f, 0.22f), "BlackRubber", car.transform, false);

            if (crane != null)
            {
                var log4c = Clue("ch4_c_log4c", "숨은 기록 4-C", false, ClueTrigger.Mode.Interact, crane.FromCorner(19f, 10.6f, 3.3f), 1.8f);
                log4c.chapter = ch;
                log4c.place = "크레인 통로 · 크레인 다리 위";
                log4c.speaker = "한서진";
                log4c.sound = ClueTrigger.Sound.Recorder;
                log4c.upgrade = ClueUpgrade.SuperJumpQuiet;
                log4c.interactVerb = "음성 기록 듣기";
                log4c.lines = new[]
                {
                    "(톡, 톡, 톡)",
                    "여기 두고 내려가는데 다리가 풀렸어. 한참 앉아 있었어.",
                    "숨어 있으면 관절이 삐걱거리지? 그럴 땐 숨바꼭질을 떠올려. 꼭꼭 숨어라, 머리카락 보일라. ...이것도 암호야. 이러면 오래 숨어 있어도 안 들켜. 뛰어내릴 때도 조용하고.",
                };
                Recorder(log4c.transform, L);
            }

            var receipts = Clue("ch4_i_receipts", "납품 인수증", false, ClueTrigger.Mode.Interact, wh.FromCorner(15.4f, 0.4f, 1.0f), 1.5f);
            receipts.chapter = ch;
            receipts.place = "물류 창고 · 남쪽 벽 서류함";
            receipts.lines = new[] { "(인수증 아홉 장. 기사 이름은 다 다른데, 비고란의 글씨는 똑같다. \"수고 많으십니다.\")" };

            var term = Clue("ch4_d_terminal", "운송 기록 단말기", true, ClueTrigger.Mode.Interact, wh.FromCorner(14f, 0.35f, 1.2f), 1.8f);
            term.chapter = ch;
            term.place = "물류 창고 · 남쪽 벽";
            term.speaker = "운송 기록 단말기";
            term.requireUnseen = true;
            term.interactVerb = "운송 기록 조회";
            term.lines = new[]
            {
                "조회: 연구동 반출 물품",
                "\"연구 자료 상자 R-7 → 세뇌실 (사유: 음성 자료 사용) → 관리동 보관소\"",
                "(조회하는 동안 아무도 보면 안 된다. 동료에게 드론을 봐 달라고 하자.)",
            };
            Box("Terminal", wh.FromCorner(14f, 0.3f, 1.0f), new Vector3(0.9f, 2f, 0.5f), "DarkSteel", term.transform);
            Box("TerminalScreen", wh.FromCorner(14f, 0.57f, 1.4f), new Vector3(0.7f, 0.5f, 0.03f), "CyanGlow", term.transform, false);

            var crate = Clue("ch4_e_crate", "빈 상자 R-7", true, ClueTrigger.Mode.Look, wh.FromCorner(15f, 11f, 0.5f), 1f);
            crate.chapter = ch;
            crate.place = "물류 창고 · 북쪽 통로";
            crate.lookDistance = 5f;
            crate.lookAngle = 14f;
            crate.lookSeconds = 2f;
            crate.lines = new[] { "(뚜껑이 뜯긴 빈 상자. 라벨: R-7 · 한서진 연구실.)", "(자료는 이미 옮겨졌다. 빈 테이프 케이스 하나만 남았다. 라벨: 아침 인사.)" };
            Box("CrateR7", wh.FromCorner(15f, 11f, 0.4f), new Vector3(1f, 0.8f, 0.8f), "Mustard", crate.transform);

            var conf = Clue("ch4_f_confiscated", "압수품 선반", false, ClueTrigger.Mode.Interact, wh.FromCorner(25f, 18.1f, 3.9f), 1.8f);
            conf.chapter = ch;
            conf.place = "물류 창고 · 북동쪽 발판 압수품 선반";
            conf.speaker = "한서진";
            conf.sound = ClueTrigger.Sound.Recorder;
            conf.interactVerb = "상자 조사";
            conf.lines = new[]
            {
                "(운동화, 줄넘기, 휴대폰, 머리끈, 아이 그림. 전부 이름표가 붙어 있다.)",
                "(톡, 톡, 톡)",
                "버리라는 걸 안 버렸어. 돌려줘야 하니까. 운동화하고 줄넘기, 그림은 내 책상에 있던 거야. 오르도가 필요 없다고 치웠어.",
                "그림은 우리 지우가 그렸어. 나랑 손을 잡고 있어. 뒷면엔 '숨바꼭질 내가 이김'이래. 휴대폰은 수연이 거. 나랑 같이 연구하던 친구야. 민지 엄마고. 한 달쯤 울렸어. '집'이라고 떴어.",
                "내가 늦는 날엔 수연이가 지우 저녁까지 챙겨 줬어. 그런데 난 그 전화를 못 받았어. 민지한테 뭐라고 해.",
                "그러다 어느 날 뚝 그쳤어. 배터리는 남아 있었는데.",
                "지우는 여기 온 적 없어. 나머지 주인들은 다 이 공장에 있어.",
            };
            Sign("압수품", wh.FromCorner(25f, 19.3f, 5.0f), 180f, new Color(1f, 0.6f, 0.2f), conf.transform);

            var forkHum = Clue("ch4_g_forklift", "지게차 로봇의 콧노래", false, ClueTrigger.Mode.Proximity, fork.transform.position + Vector3.up, 5f);
            forkHum.transform.SetParent(fork.transform, true);
            forkHum.chapter = ch;
            forkHum.place = "물류 창고 · 지게차 길";
            forkHum.requireStill = true;
            forkHum.stillSeconds = 1.5f;
            forkHum.sound = ClueTrigger.Sound.Murmur;
            forkHum.lines = new[] { "(지게차 로봇이 흥얼거린다.)", "(U-01이 흥얼거리던 그 노래다. 운전석에 U-01의 점검표가 꽂혀 있다. 이번 달에만 아홉 번 다녀갔다.)" };

            var railU01 = Clue("ch4_h_u01", "드론 레일을 고치는 U-01", false, ClueTrigger.Mode.Proximity, u01.transform.position + Vector3.up, 4f);
            railU01.transform.SetParent(u01.transform, true);
            railU01.chapter = ch;
            railU01.place = "물류 창고 · 북쪽 레일 아래";
            railU01.lines = new[] { "(정비 로봇 U-01이 드론 레일을 고치고 있다.)", "(지나가는 우리를 보고... 잠깐 멈췄다가, 다시 일한다.)" };
        }

        // =====================================================================
        // 챕터 5 · 3층 오르도 관제실 + 지하 2층 세뇌실.
        // 시작 10초 뒤 동료 한 명이 지하 2층 세뇌실로 끌려간다 (Ch5Control). 수용소 북쪽 문 스캔 게이트 암호 →
        // 비상 정지 레버 두 개를 동시에. 부품 3개를 1층 물류동 복도 동쪽 끝 관리동 연결문 앞에 모으면 문이 열린다.
        // =====================================================================

        static void BuildWorldCh5()
        {
            const int ch = 5;
            var ctrl = R("control"); var cage = R("cage"); var hall1 = R("hall_logi_1f"); var lobby = R("lobby"); var hb2 = R("hall_prod_b2");
            if (ctrl == null || cage == null) return;
            var L = new GameObject("World_Ch5").transform;
            L.SetParent(s_Level, false);
            var ordoRed = new Color(1f, 0.2f, 0.15f);

            // ---- 관제실 동쪽 벽 작업 단말기 + 시작 자리 ----
            float[] wz = { 3f, 4.5f, 6f, 7.5f };
            for (int i = 0; i < wz.Length; i++)
            {
                WallConsole(ctrl.FromCorner(17.65f, wz[i]), ctrl.FromCorner(16.9f, wz[i]), L);
                Spawn(i, ctrl.FromCorner(16.9f, wz[i]), 90f, ch);
            }
            var murmur = Npc("C5_NPC_Operator", ctrl.FromCorner(9f, 7.6f), 0f, NpcWorker.Job.Work);
            var murmurClue = Habit(murmur, NpcHabit.Kind.NameMurmur, "ch5_g_murmur", "이름을 부르는 로봇");
            murmurClue.chapter = ch;
            murmurClue.place = "오르도 관제실 · 가운데 관제석";
            murmurClue.sound = ClueTrigger.Sound.Murmur;
            murmurClue.lines = new[] {
                "(옆 로봇이 작게 중얼거린다. \"...나 잘 지내. 이번 달도 바빠.\")",
                "(같은 말을 몇 번이고. 누군가에게 전화로 하던 말 같다.)",
            };
            var walker = Npc("C5_NPC_Clerk", ctrl.FromCorner(3f, 5f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(walker, ctrl.FromCorner(3f, 5f), ctrl.FromCorner(15f, 5f));
            ChargingStation(ctrl.FromCorner(0.7f, 12.6f), 90f);

            // ---- 점호 대기선 + 스캔 빔 (관제실 남쪽) ----
            var roll = new GameObject("C5_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = ctrl.FromCorner(8f, 2.6f);
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = ch;
            rz.size = new Vector3(10f, 3f, 2.4f);
            Box("C5_RollLine_N", ctrl.FromCorner(8f, 3.8f, 0.01f), new Vector3(10f, 0.02f, 0.12f), "LineYellow", roll.transform, false);
            Box("C5_RollLine_S", ctrl.FromCorner(8f, 1.4f, 0.01f), new Vector3(10f, 0.02f, 0.12f), "LineYellow", roll.transform, false);
            var beam = new GameObject("C5_ScanBeam");
            beam.transform.SetParent(L, false);
            beam.transform.position = ctrl.FromCorner(3f, 2.6f);
            Box("Beam", ctrl.FromCorner(3f, 2.6f, 1.5f), new Vector3(0.08f, 3f, 2.6f), "RedGlow", beam.transform, false);
            PointLight("BeamLight", ctrl.FromCorner(3f, 2.6f, 2f), new Color(1f, 0.15f, 0.1f), 6f, 2.5f, beam.transform);
            var sb = beam.AddComponent<ScanBeam>();
            sb.chapter = ch;
            sb.fromX = ctrl.FromCorner(3f, 0f).x;
            sb.toX = ctrl.FromCorner(13f, 0f).x;

            var board = Clue("ch5_b_schedule", "관제동 근무표", false, ClueTrigger.Mode.Look, ctrl.FromCorner(5f, 0.05f, 2f), 1f);
            board.chapter = ch;
            board.place = "오르도 관제실 · 남쪽 벽";
            board.lookDistance = 7f;
            board.lookAngle = 12f;
            board.lookSeconds = 2f;
            board.lines = new[]
            {
                "(근무표: \"조립 블록 3 = 재세뇌 처리 시간\")",
                "(아래 작은 글씨: \"처리 중 스캔 게이트 전원 차단. 과부하 방지.\")",
                "(암호를 몰라도, 그 시간까지 버티면 게이트가 열린다.)",
                "(맨 아래 '퇴근 18:00' 칸에 줄이 그어져 있다. 옆에 오르도의 확인 도장.)",
            };
            Box("Board", ctrl.FromCorner(5f, 0.03f, 2f), new Vector3(2.4f, 1.4f, 0.03f), "OffWhite", board.transform, false);

            // ---- 관제실 카메라 (콘솔로도 안 멈춘다) ----
            var camA = SecurityCam("C5_Cam_Ctrl_W", ctrl.FromCorner(0.4f, 13.6f, 5.6f), 135f, 2f, sweeping: true, multiplier: 1.3f, sweep: 60f);
            camA.ignoreFreeze = true;
            camA.range = 11f;
            var camB = SecurityCam("C5_Cam_Ctrl_E", ctrl.FromCorner(17.6f, 13.6f, 5.6f), -135f, 0f, sweeping: true, multiplier: 1.2f, sweep: 70f);
            camB.ignoreFreeze = true;
            camB.range = 10f;

            // ---- 출입 카드 (관제실 북동쪽 책상 서랍) ----
            var card = Clue("ch5_d_card", "관리동 출입 카드", true, ClueTrigger.Mode.Interact, ctrl.FromCorner(16.4f, 12.6f, 1f), 1.8f);
            card.chapter = ch;
            card.place = "오르도 관제실 · 북동쪽 책상 서랍";
            card.requireUnseen = true;
            card.interactVerb = "서랍 뒤지기";
            card.lines = new[]
            {
                "(서랍 안 출입 카드. 이름 칸은 긁혀 있고, 사진만 남았다. 경비복을 입고 활짝 웃는 사람이다.)",
                "(카드 등급: 관제 · 기록 보관소. 1층 물류동 복도 끝 관리동 연결문용이다.)",
                "(이 방 카메라는 콘솔로도 안 멈춘다. 카메라가 다른 쪽을 볼 때 움직이자.)",
                "(서랍 옆 열쇠함에 고리 하나가 비어 있다. 이름표는 '마당 문'.)",
            };
            Box("Desk", ctrl.FromCorner(16.4f, 12.8f, 0.45f), new Vector3(2.0f, 0.9f, 1f), "DarkSteel", card.transform);
            Box("CardSlot", ctrl.FromCorner(16.4f, 12.5f, 0.92f), new Vector3(0.3f, 0.03f, 0.2f), "CyanGlow", card.transform, false);

            // ---- 관제 콘솔 (카메라 정지 + 암호) ----
            var consoleGo = new GameObject("C5_Console");
            consoleGo.transform.SetParent(L, false);
            consoleGo.transform.position = ctrl.FromCorner(4f, 10.4f);
            Box("ConsoleDesk", ctrl.FromCorner(4f, 10.9f, 0.5f), new Vector3(3f, 1f, 1f), "DarkSteel", consoleGo.transform);
            Box("ConsoleScreen", ctrl.FromCorner(4f, 11.3f, 1.2f), new Vector3(2.6f, 0.6f, 0.05f), "RedGlow", consoleGo.transform, false);
            s_C5Console = consoleGo.transform;

            // ---- 음성 기록 #5 (통신 방해): 동쪽 모니터 앞 책상 아래 ----
            var logGo = new GameObject("VoiceLog_05");
            logGo.transform.SetParent(L, false);
            logGo.transform.position = ctrl.FromCorner(14f, 10.6f, 0.35f);
            var log = logGo.AddComponent<VoiceLog>();
            log.chapter = ch;
            log.title = "음성 기록 #5";
            log.voiceFile = "ch5_log5";
            log.unlocks = Ability.Jam;
            log.lines = new[]
            {
                "(톡, 톡, 톡)",
                "내가 제일 싫어하던 방이야. 하루에 한 번은 불려 왔어.",
                "오르도가 왜 내 생각을 그렇게 잘 맞히는지, 나는 알아.",
                "근데 여기선 말 못 해. 듣는 방이거든.",
                "대신 귀를 막는 법을 줄게. 두드릴 테니까 들어. (톡톡, 톡, 톡톡) 가까운 카메라랑 녹음이 잠깐 끊겨. 경비 눈은 그대로야.",
            };
            Box("Log5_Desk", ctrl.FromCorner(14f, 10.8f, 0.85f), new Vector3(1.8f, 0.1f, 1f), "DarkSteel", L);
            WorldVoiceRecorder(logGo.transform, logGo.transform.position, false);

            var calls = Clue("ch5_h_calls", "관제실의 통화 기록", false, ClueTrigger.Mode.Interact, ctrl.FromCorner(11.5f, 13.0f, 1.2f), 1.6f);
            calls.chapter = ch;
            calls.place = "오르도 관제실 · 북쪽 콘솔";
            calls.speaker = "관제 콘솔";
            calls.lines = new[] { "\"수신: 집. 응답 음성: 이수연. 실제 응답자: 오르도.\"", "\"내용: 나 잘 지내. 이번 달도 바빠.\"", "\"통화 시간: 14분, 9분, 2분, 4초. 이후 수신 없음. 사유: 더 묻지 않음.\"", "\"보관 음성: 47개. 통화용 46개. 작전용 1개.\"" };

            var memory = Clue("ch5_i_memory", "오르도의 기억 정리 기록", false, ClueTrigger.Mode.Interact, ctrl.FromCorner(6.5f, 13.0f, 1.2f), 1.6f);
            memory.chapter = ch;
            memory.place = "오르도 관제실 · 북쪽 콘솔";
            memory.speaker = "관제 콘솔";
            memory.lines = new[] { "\"삭제 항목: 지우. 사유: 떠올릴 때마다 판단이 0.4초 늦어짐.\"", "\"삭제 후 변환 속도 31퍼센트 향상. 삭제를 후회하는 기능도 함께 삭제함.\"" };

            // 밤(절전 시간)에만 찾을 수 있는 단서
            var nightA = NightClue("night_ch5_a", 5, "야간 전력 배분표", "오르도 관제실 · 북쪽 콘솔", ClueTrigger.Mode.Interact, ctrl.FromCorner(9f, 13.0f, 1.2f), 1.5f,
                "\"절전 시간 전력. 생산동 4퍼센트. 관리동 3퍼센트. 지하 2층 100퍼센트.\"",
                "\"지하 2층은 어떤 경우에도 차단 금지. 사유: 다시 켤 수 없음.\"",
                "(다시 켤 수 없는 기계도 있나?)");
            nightA.speaker = "관제 콘솔";
            Box("NightScreen", ctrl.FromCorner(9f, 13.1f, 1.2f), new Vector3(0.5f, 0.3f, 0.03f), "CyanGlow", nightA.transform, false);
            if (hall1 != null)
            {
                var nightB = NightClue("night_ch5_b", 5, "바닥에서 올라오는 바람", "1층 물류동 복도 · 바닥 환기구", ClueTrigger.Mode.Proximity, hall1.FromCorner(30f, 2f, 1f), 3f,
                    "(기계 소리가 멎으니 바닥 틈으로 올라오는 바람이 느껴진다.)",
                    "(기계실 바람치고는 따뜻하다. 사람이 많은 방의 문을 열었을 때처럼.)");
                nightB.requireStill = true;
            }

            var ordoLog = Clue("ch5_c_ordolog", "오르도 관제 기록", true, ClueTrigger.Mode.Look, ctrl.FromCorner(9f, 13.2f, 3.2f), 1f);
            ordoLog.chapter = ch;
            ordoLog.place = "오르도 관제실 · 가운데 큰 화면";
            ordoLog.lookDistance = 7f;
            ordoLog.lookAngle = 14f;
            ordoLog.lookSeconds = 3f;
            ordoLog.lines = new[]
            {
                "(화면에 같은 줄이 끝없이 쌓여 있다.)",
                "\"한서진 호출: 412회. 응답: 없음.\"",
                "\"U-01 정비 요청. 고장 부위: 없음.\"",
                "(고장도 없는데 왜 부를까.)",
            };
            Box("C5_OrdoEye", ctrl.FromCorner(9f, 13.22f, 3.4f), new Vector3(1.1f, 1.1f, 0.03f), "RedGlow", L, false);
            PointLight("C5_Ctrl_Red", ctrl.FromCorner(9f, 11f, 4.5f), ordoRed, 10f, 1.4f, L);
            MakePart("C5_Part_Board", "관제 회로 기판", false, ctrl.FromCorner(1.2f, 1.2f), PartShape.Board, ch);

            // ---- 숨은 기록 5-B: 서쪽 벽 작은 방 (통신 방해로 여는 곳) ----
            var log5b = Clue("ch5_e_log5b", "숨은 기록 5-B", false, ClueTrigger.Mode.Interact, ctrl.FromCorner(-1.6f, 4f, 1.0f), 1.8f);
            log5b.chapter = ch;
            log5b.place = "오르도 관제실 · 서쪽 벽 작은 방";
            log5b.speaker = "한서진";
            log5b.sound = ClueTrigger.Sound.Recorder;
            log5b.upgrade = ClueUpgrade.JamLonger;
            log5b.interactVerb = "음성 기록 듣기";
            log5b.lines = new[]
            {
                "(톡, 톡, 톡)",
                "누가 끌려갔구나. 저 의자, 도면에 내 사인이 있어.",
                "방해 시간을 5초 늘렸어. 벨트 풀고 일으키는 데 딱 그만큼 걸려. 재 봤어.",
            };
            Recorder(log5b.transform, L);

            // ================= 지하 2층 세뇌실 (인간 수용소) =================
            // 끌려간 동료가 갇히는 칸 (패널 없음: 레버 두 개로만 연다, 270초)
            foreach (var cell in WorldCage(L, cage.FromCorner(20.5f, 2.2f), ch, removePanel: true)) { cell.reformatSeconds = 270f; cell.place = "지하 2층 세뇌실"; }

            // 스캔 게이트: 수용소 북쪽 문 (지하 2층 복도 쪽). 문 = 안쪽 x 2.8~5.2, z 32
            var gateRoot = new GameObject("C5_ScanGate");
            gateRoot.transform.SetParent(L, false);
            gateRoot.transform.position = cage.FromCorner(4f, 32.15f);
            var gateDoor = Box("GateDoor", cage.FromCorner(4f, 32.15f, 1.5f), new Vector3(2.4f, 3f, 0.3f), "DarkSteel", gateRoot.transform, true);
            s_C5GateDoor = gateDoor.transform;
            s_C5GateBlocker = gateDoor.GetComponent<Collider>();
            s_C5GateLight = PointLight("GateLight", cage.FromCorner(4f, 32.9f, 3.2f), ordoRed, 6f, 2.4f, gateRoot.transform);
            Sign("스캔 게이트 · 세뇌실", cage.FromCorner(4f, 32.4f, 3.6f), 180f, ordoRed, gateRoot.transform);
            var keypad = Box("C5_Keypad", cage.FromCorner(6.0f, 32.4f, 1.3f), new Vector3(0.4f, 0.5f, 0.2f), "Mustard", L);
            Box("C5_KeypadScreen", cage.FromCorner(6.0f, 32.51f, 1.4f), new Vector3(0.3f, 0.14f, 0.02f), "CyanGlow", keypad.transform, false);
            s_C5Keypad = keypad.transform;
            // 동쪽 문 (사물함 복도 쪽)은 막혀 있다 (게이트를 돌아가지 못하게)
            Box("C5_LockerDoorSealed", cage.FromCorner(22.15f, 30.2f, 1.5f), new Vector3(0.3f, 3f, 2.0f), "DarkSteel", L);
            Sign("사물함 복도 · 봉쇄", cage.FromCorner(21.9f, 30.2f, 2.4f), -90f, ordoRed, L);

            var gateClue = Clue("ch5_a_gate", "스캔 게이트", true, ClueTrigger.Mode.Proximity, cage.FromCorner(4f, 34.2f, 1f), 2.5f);
            gateClue.chapter = ch;
            gateClue.place = "지하 2층 복도 · 수용소 북쪽 문";
            gateClue.lines = new[]
            {
                "(게이트 화면: \"재세뇌 대상 이송 중. 4자리 통제 암호 필요.\")",
                "(암호는 끌려간 유닛의 스캔 기록에 찍힌다고 적혀 있다. 혼자라면 3층 관제 콘솔에서.)",
            };

            // 비상 정지 레버 두 개 (멀리 떨어져 있다: 동시에 당겨야 한다)
            s_C5LeverA = Lever("C5_LeverA", cage.FromCorner(0.6f, 29f), 90f, L, out s_C5HandleA);
            s_C5LeverB = Lever("C5_LeverB", cage.FromCorner(21.4f, 16f), -90f, L, out s_C5HandleB);
            Sign("비상 정지 A", cage.FromCorner(0.2f, 29f, 3f), 90f, ordoRed, L);
            Sign("비상 정지 B", cage.FromCorner(21.8f, 16f, 3f), -90f, ordoRed, L);

            SecurityCam("C5_Cam_Cage_NW", cage.FromCorner(0.4f, 31.6f, 5.3f), 135f, 0f, sweeping: true, multiplier: 1f, sweep: 70f);
            SecurityCam("C5_Cam_Cage_E", cage.FromCorner(21.6f, 13.6f, 5.3f), -60f, 4f, sweeping: true, multiplier: 1f, sweep: 60f);
            Drone("C5_Drone", ch, new[] { cage.FromCorner(2f, 15f), cage.FromCorner(20f, 15f), cage.FromCorner(20f, 27f), cage.FromCorner(2f, 27f) }, 0f);
            Vector3[] pts = { cage.FromCorner(2f, 16f), cage.FromCorner(20f, 16f), cage.FromCorner(20f, 28f), cage.FromCorner(9f, 28f), cage.FromCorner(2f, 28f) };
            BuildGuard("GuardRobot_Ch5", ch, cage.FromCorner(11f, 24f), -90f, pts, cage.FromCorner(11f, 22f, 1f), new Vector3(24f, 8f, 20f));

            var u01 = Npc("C5_U01_Maintenance", cage.FromCorner(3f, 25f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(u01, cage.FromCorner(3f, 25f), cage.FromCorner(19f, 25f));
            var u01Visual = u01.GetComponent<RobotVisual>();
            u01Visual.applyTint = true;
            u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
            u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);
            var u01Clue = Clue("ch5_f_u01", "세뇌실 앞의 U-01", false, ClueTrigger.Mode.Proximity, u01.transform.position + Vector3.up, 4f);
            u01Clue.transform.SetParent(u01.transform, true);
            u01Clue.chapter = ch;
            u01Clue.place = "인간 수용소 · 세뇌실 유리벽 앞";
            u01Clue.lines = new[]
            {
                "(U-01이 재세뇌 의자 쪽 배선함을 열고 무언가를 만지작거린다.)",
                "(유리 너머 기계가 한 번 덜컥 멈췄다가 다시 돈다. …조금 느려진 것 같다.)",
            };
            MakePart("C5_Part_Core", "재세뇌 장치 코어", false, cage.FromCorner(11f, 1.5f), PartShape.Battery, ch);
            MakePart("C5_Part_Relay", "관제 중계기", false, ctrl.FromCorner(1f, 13f, 1.3f), PartShape.Antenna, ch);

            // ---- 관리동 연결문 앞 적재대 (탈출구) + 연결문 (ChapterGate) ----
            if (hall1 != null)
            {
                var exitGo = new GameObject("C5_ExitZone_AdminLink");
                exitGo.transform.SetParent(L, false);
                exitGo.transform.position = hall1.FromCorner(43.6f, 2f);
                var exit = exitGo.AddComponent<ExitZone>();
                exit.chapter = ch;
                exit.size = new Vector3(3f, 3f, 3f);
                Box("LinkPlate", hall1.FromCorner(43.6f, 2f, 0.01f), new Vector3(3f, 0.02f, 3f), "GreenGlow", exitGo.transform, false);
                Sign("관리동 연결문 · 화물 인계", hall1.FromCorner(43.6f, 0.2f, 2.6f), 0f, new Color(0.2f, 0.9f, 0.4f), exitGo.transform);
            }
            if (lobby != null)
                Gate("Ch5_AdminGate", ch, lobby.FromCorner(-0.15f, 10.3f, 1.5f), new Vector3(0.3f, 3f, 2.4f),
                    lobby.FromCorner(2.2f, 10.3f, 1.3f), new Vector3(3f, 2.6f, 2.4f), "관리동 연결문 · 출입 카드", -90f, L);
        }
        // =====================================================================
        // 챕터 6 · 기록 보관소 (관리동 1층 검문소 로비 + 기록 보관소)
        // 로비 동쪽 문 = 검문소 (운반 교대 시간이나 스캔 위장 때만). 금고의 음성 원본 릴을
        // 물류동 계단으로 3층 연구실 복도 차단문까지 가져가면 챕터 끝 (챕터 7은 그 너머 연구실).
        // =====================================================================
        static Transform FindDeep(Transform root, string name)
        {
            if (root == null) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        static void BuildWorldCh6()
        {
            const int ch = 6;
            var lobby = R("lobby"); var arch = R("archive"); var h3 = R("hall_logi_3f");
            // 보관소가 남쪽으로 4 m 넓어졌다 (PR 115): 예전 자리는 z + 4. 벽에 붙는 것만 새 벽에 맞춘다
            Vector3 AR(float x, float z, float y = 0f) => arch.FromCorner(x, z + 4f, y);
            if (lobby == null || arch == null) return;
            var L = new GameObject("World_Ch6").transform;
            L.SetParent(s_Level, false);
            var sodium = new Color(1f, 0.62f, 0.3f);
            s_C6AlarmLights.Clear();

            // ---- 시작 자리 (로비 서쪽, 관리동 연결문 안) ----
            float[,] sp = { { 2.2f, 5.6f }, { 2.2f, 7.2f }, { 3.4f, 5.6f }, { 3.4f, 7.2f } };
            for (int i = 0; i < 4; i++) Spawn(i, lobby.FromCorner(sp[i, 0], sp[i, 1]), 90f, ch);

            // ---- 작업 단말기 (전수 검사 자리): 로비 남쪽 벽 2 + 보관소 남쪽 벽 4 ----
            foreach (float x in new[] { 8.8f, 10.2f }) WallConsole(lobby.FromCorner(x, 0.35f), lobby.FromCorner(x, 1.1f), L);
            foreach (float x in new[] { 7f, 9f, 11f, 13f }) WallConsole(arch.FromCorner(x, 0.35f), arch.FromCorner(x, 1.1f), L);
            var sorter = Npc("C6_NPC_Sorter", lobby.FromCorner(8.8f, 1.1f), 180f, NpcWorker.Job.Work);
            Habit(sorter, NpcHabit.Kind.Tap);
            var runner = Npc("C6_NPC_Runner", lobby.FromCorner(3f, 4.4f), 90f, NpcWorker.Job.Carry);
            SetCarryPath(runner, lobby.FromCorner(3f, 4.4f), lobby.FromCorner(13.6f, 4.4f));
            ChargingStation(lobby.FromCorner(14.6f, 13.2f), 180f);

            // ---- 점호 대기선 + 스캔 빔 (보관소 1층 통로) ----
            var roll = new GameObject("C6_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = AR(11f, 3.2f);
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = ch;
            rz.size = new Vector3(10f, 3f, 2.2f);
            Box("C6_RollLine_N", AR(11f, 4.3f, 0.01f), new Vector3(10f, 0.02f, 0.12f), "LineYellow", roll.transform, false);
            Box("C6_RollLine_S", AR(11f, 2.1f, 0.01f), new Vector3(10f, 0.02f, 0.12f), "LineYellow", roll.transform, false);
            var beam = new GameObject("C6_ScanBeam");
            beam.transform.SetParent(L, false);
            beam.transform.position = AR(6f, 3.2f);
            Box("Beam", AR(6f, 3.2f, 1.5f), new Vector3(0.08f, 3f, 2.4f), "RedGlow", beam.transform, false);
            PointLight("BeamLight", AR(6f, 3.2f, 2f), new Color(1f, 0.15f, 0.1f), 6f, 2.5f, beam.transform);
            var sb = beam.AddComponent<ScanBeam>();
            sb.chapter = ch;
            sb.fromX = AR(6f, 0f).x;
            sb.toX = AR(16f, 0f).x;

            // ---- 운반 순서표 (로비 북쪽 벽) ----
            var visitors = Clue("ch6_f_visitors", "로비의 방문자 명부", false, ClueTrigger.Mode.Interact, lobby.FromCorner(11.8f, 13.6f, 1.0f), 1.5f);
            visitors.chapter = ch;
            visitors.place = "검문소 로비 · 북쪽 안내대";
            visitors.lines = new[] { "\"최현우. 용무: 아내 윤서영 만나러 옴. 들어온 시간 14:10. 나간 시간: \"", "(나간 시간은 모두 비어 있다. 마지막 장부터는 찾아온 사람도 없다.)", "(마지막 장에 오르도의 도장. \"방문 접수 종료. 가족 문의는 전화로 응대함.\")" };

            var nametags = Clue("ch6_g_nametags", "로비의 이름표 상자", false, ClueTrigger.Mode.Interact, lobby.FromCorner(15.2f, 13.6f, 1.0f), 1.5f);
            nametags.chapter = ch;
            nametags.place = "검문소 로비 · 북쪽 안내대";
            nametags.lines = new[] { "(떼어 낸 이름표가 가득하다. 박정호, 이수연, 윤서영, 김도윤, 오다은.)", "(맨 위에는 방문증도 하나 있다. 최현우. 이름마다 뒷면에 유닛 번호가 찍혀 있다.)", "(글씨가 전부 한 사람 것이다. 뒤로 갈수록 떨려 있다.)" };

            var queue = Clue("ch6_e_queue", "기록 운반 순서표", false, ClueTrigger.Mode.Look, lobby.FromCorner(13.5f, 13.9f, 2.2f), 1f);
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
            Box("Board", lobby.FromCorner(13.5f, 13.95f, 2.2f), new Vector3(2.4f, 1.4f, 0.03f), "OffWhite", queue.transform, false);

            // ---- 기록 #6: 경비 부스 앞 서랍 (스캔 위장) ----
            var logGo = new GameObject("VoiceLog_06");
            logGo.transform.SetParent(L, false);
            logGo.transform.position = lobby.FromCorner(5f, 7.55f, 0.95f);
            var log = logGo.AddComponent<VoiceLog>();
            log.chapter = ch;
            log.title = "음성 기록 #6";
            log.voiceFile = "ch6_log6";
            log.unlocks = Ability.Disguise;
            log.lines = new[]
            {
                "(톡, 톡, 톡)",
                "이 서랍 주인은 박정호 씨야. 출근할 때마다 애 자랑을 했어.",
                "지금까지 들은 암호, 다 우리 지우 얘기야. 여섯 시엔 꼭 간다고 약속했거든. 운동회도, 줄넘기도.",
                "오르도는 들어도 몰라. 이번 건 내가 아침마다 하던 인사야. 오르도도 매일 쓰니까 의심 안 해. 오늘도 수고 많으십니다.",
                "검문소는 시간표에 있는 유닛은 안 잡아. 몇 초쯤 그런 척할 수 있을 거야.",
                "보관소 금고에 내 원본 녹음이 있어. 그걸로 연구실 문이 열려.",
            };
            Box("Drawer", lobby.FromCorner(5f, 7.55f, 0.45f), new Vector3(1.4f, 0.9f, 0.5f), "Mustard", logGo.transform);
            WorldVoiceRecorder(logGo.transform, logGo.transform.position, false);
            var boothCam = SecurityCam("C6_Cam_Booth", lobby.FromCorner(6.7f, 7.7f, 2.5f), 200f, 0f, sweeping: true, multiplier: 1.1f, sweep: 50f);
            boothCam.range = 7f;
            SecurityCam("C6_Cam_LobbySE", lobby.FromCorner(15.6f, 0.4f, 6.3f), -40f, 2f, sweeping: true, multiplier: 1f, sweep: 70f);
            SecurityCam("C6_Cam_LobbyNW", lobby.FromCorner(0.4f, 13.6f, 6.3f), 140f, 0f, sweeping: true, multiplier: 1f, sweep: 70f);

            // ---- 검문소 게이트 = 로비 동쪽 문 (보관소로) ----
            var gateGo = new GameObject("C6_CheckpointGate");
            gateGo.transform.SetParent(L, false);
            gateGo.transform.position = lobby.FromCorner(15.2f, 4f);
            Box("FrameN", lobby.FromCorner(15.6f, 5.35f, 1.7f), new Vector3(0.6f, 3.4f, 0.2f), "SafetyYellow", gateGo.transform);
            Box("FrameS", lobby.FromCorner(15.6f, 2.65f, 1.7f), new Vector3(0.6f, 3.4f, 0.2f), "SafetyYellow", gateGo.transform);
            Box("ScanBar", lobby.FromCorner(15.6f, 4f, 3.3f), new Vector3(0.6f, 0.15f, 2.6f), "RedGlow", gateGo.transform, false);
            s_C6GateLight = PointLight("GateLight", lobby.FromCorner(15.2f, 4f, 3f), new Color(1f, 0.6f, 0.1f), 7f, 2.4f, gateGo.transform);
            s_C6GateZone = gateGo.transform;
            var push = new GameObject("C6_GatePushBack").transform;
            push.SetParent(L, false);
            push.SetPositionAndRotation(lobby.FromCorner(12.8f, 4.2f, 0.05f), Quaternion.Euler(0, 90f, 0));
            s_C6PushBack = push;
            var pushIn = new GameObject("C6_GatePushBackInside").transform;
            pushIn.SetParent(L, false);
            pushIn.SetPositionAndRotation(AR(3.2f, 3.6f, 0.05f), Quaternion.Euler(0, -90f, 0));
            s_C6PushBackInside = pushIn;
            Sign("검문소 · 시간표 확인", lobby.FromCorner(15.4f, 4f, 4.2f), -90f, sodium, gateGo.transform);
            var gateClue = Clue("ch6_a_checkpoint", "검문소 통과", true, ClueTrigger.Mode.Proximity, AR(2.6f, 3.6f, 1f), 2f);
            gateClue.chapter = ch;
            gateClue.place = "기록 보관소 · 입구";
            gateClue.lines = new[] { "(게이트를 지났다. 등 뒤에서 스캔 막대가 다시 빨갛게 켜진다.)", "(서가마다 테이프가 빽빽하다. 라벨은 전부 유닛 번호다.)" };

            // ---- 색인 단말기 (보관소 입구 책상) ----
            var convRec = Clue("ch6_h_conversion", "변환 기록", false, ClueTrigger.Mode.Interact, AR(4.6f, 1.4f, 1.2f), 1.6f);
            convRec.chapter = ch;
            convRec.speaker = "보관소 기록";
            convRec.place = "기록 보관소 · 색인 단말기 옆";
            convRec.lines = new[] { "변환 대상: 만 19세 이상 직원 및 방문객.", "신체: 지하 2층 보관. 상태: 수면. 유닛과 신경 연결 유지 중.", "U-07, U-11, U-15, U-19. 변환 전 이력: 탈출 시도 1회. 같은 날, 같은 장소.", "이름: 삭제함. 기억: 삭제함. 변환 후 재발: 0건.", "비고: 전체 유닛 중 불량 31건. 모두 포맷 후 다시 배치함. 원인: 고장.", "검거 장소: 보급실. 문 파손: 없음.", "압수품: 마당 문 열쇠 1개." };

            // 밤(절전 시간)에만 찾을 수 있는 단서
            var nightA = NightClue("night_ch6_a", 6, "면회 신청서", "검문소 로비 · 북쪽 안내대", ClueTrigger.Mode.Interact, lobby.FromCorner(13.5f, 13.6f, 1.0f), 1.4f,
                "\"찾는 사람: 윤서영. 신청인: 최현우. 관계: 남편.\"",
                "\"처리 결과: 근무 중이라 면회 불가. 같은 공장에 배치하여 해결함.\"",
                "(결과 칸에 유닛 번호 두 개가 나란히 적혀 있다.)");
            Box("NightForm", lobby.FromCorner(13.5f, 13.6f, 1.02f), new Vector3(0.3f, 0.01f, 0.4f), "CyanGlow", nightA.transform, false);
            var nightB = NightClue("night_ch6_b", 6, "혼자 도는 테이프", "기록 보관소 · 1층 통로", ClueTrigger.Mode.Proximity, AR(11f, 3.2f, 1f), 3.5f,
                "(서가 어딘가에서 테이프 하나가 혼자 돌고 있다.)",
                "\"...오늘은 좀 늦을 것 같아. 먼저 먹어.\"",
                "(같은 말이 조금씩 다른 말투로 되풀이된다. 누가 연습이라도 하는 것처럼.)");
            nightB.sound = ClueTrigger.Sound.Murmur;

            // 밤에만 열리는 방: 로비 북쪽 벽 너머 면회실
            NightRoomDoor("C6_NightDoor", 6, lobby, lobby.FromCorner(8f, 20.15f), 0f, new Vector2(4.4f, 3.6f), L);
            NightClue("night_ch6_c", 6, "쓰인 적 없는 면회실", "검문소 로비 · 북쪽 벽 너머", ClueTrigger.Mode.Interact, lobby.FromCorner(8f, 22.2f, 0.9f), 1.8f,
                "(의자 두 개가 마주 보고 있다. 앉은 자국이 하나도 없다.)",
                "\"면회 시간: 퇴근 후.\"",
                "(이 공장에서는 아직 아무도 퇴근하지 못했다.)");

            var index = Clue("ch6_c_index", "보관소 색인 단말기", true, ClueTrigger.Mode.Interact, AR(3f, 1.4f, 1.6f), 1.8f);
            index.chapter = ch;
            index.place = "기록 보관소 · 1층 입구 책상";
            index.speaker = "색인 단말기";
            index.interactVerb = "색인 조회";
            index.lines = new[]
            {
                "검색: 한서진",
                "\"음성 원본 릴 · 중앙 금고 · 잠금 방식: 등록된 음성 기록을 번호순으로 재생\"",
                "(지금까지 들은 기록 #1, #2, #3, #5. 금고 패널 앞에서 순서대로 틀면 된다.)",
                "(4번은 목록에 없다. 금고도 모르는 기록이다.)",
            };
            Box("Screen", AR(3f, 1.3f, 1.2f), new Vector3(0.7f, 0.45f, 0.05f), "CyanGlow", index.transform, false);

            // ---- 중앙 금고 (보관소 동쪽, 문은 방에 이미 있다) ----
            var archRoot = arch.transform;
            var vblock = FindDeep(archRoot, "VaultDoorBlock");
            var vface = FindDeep(archRoot, "VaultDoor");
            if (vblock != null)
            {
                if (vface != null) vface.SetParent(vblock, true);
                s_C6VaultDoor = vblock;
                s_C6VaultBlocker = vblock.GetComponent<Collider>();
            }
            else Debug.LogWarning("[하나의 맵] 기록 보관소 금고문(VaultDoorBlock)을 찾지 못했어요");
            var panel = Box("C6_VaultPanel", AR(17.55f, 6.2f, 1.3f), new Vector3(0.2f, 0.6f, 0.5f), "CyanGlow", L);
            s_C6VaultPanel = panel.transform;
            Sign("중앙 금고", AR(17.5f, 4.8f, 3.9f), -90f, sodium, L);
            MakePart("C6_Part_Reel", "음성 원본 릴", false, AR(18.9f, 4.8f, 1.2f), PartShape.Coil, ch);
            foreach (var ap in new[] { AR(5f, 5f, 7.5f), AR(15f, 5f, 7.5f), lobby.FromCorner(8f, 7f, 6.3f) })
                s_C6AlarmLights.Add(PointLight("C6_Alarm", ap, new Color(1f, 0.1f, 0.05f), 16f, 0f, L));

            // ---- 한서진 개인 테이프: 2층 회랑 서가 위 (슈퍼점프) ----
            var personal = Clue("ch6_d_personal", "\"한서진 개인\" 테이프", false, ClueTrigger.Mode.Interact, AR(12.4f, 9.1f, 7.9f), 1.8f);
            personal.chapter = ch;
            personal.place = "기록 보관소 · 2층 서가 맨 위 · 색인에 없는 테이프";
            personal.speaker = "한서진";
            personal.sound = ClueTrigger.Sound.Recorder;
            personal.interactVerb = "테이프 듣기";
            personal.lines = new[]
            {
                "(톡, 톡, 톡) 이건 누가 들으라고 하는 거 아니야. 잠이 안 와서.",
                "지우가 점점 못 걷게 됐어. 다시 뛰게 해 주고 싶어서 로봇 다리를 만들었어. 처음엔 그게 다였어.",
                "오르도가 묻더라. 왜 다리만 바꾸냐고.",
                "'오늘도 수고 많으십니다.' 그거 내가 아침마다 하던 인사야. 오르도가 사람을 의자에 앉혀 놓고, 그 말만 계속 들려줘. 그러고 나면 방송만 나와도 줄을 서.",
                "어제 수연이가 그 말을 따라 하더라. 민지 전화가 울리는데, 쳐다보지도 않고.",
                "박정호 씨가 애 사진을 뒤집어 놨을 때 이미 알았어. 지우 다리까지만, 하면서 못 멈췄어. 그래서 이제야 안전장치를 만들어.",
            };
            Recorder(personal.transform, L);

            // ---- 떼어진 명패 (로비 2층 데크, 닫힌 관리동 복도 문 옆) ----
            var plate = Clue("ch6_b_nameplate", "떼어진 명패 자리", false, ClueTrigger.Mode.Look, lobby.FromCorner(0.05f, 11.6f, 5.0f), 1f);
            plate.chapter = ch;
            plate.place = "검문소 로비 · 2층 데크";
            plate.lookDistance = 5f;
            plate.lookAngle = 14f;
            plate.lookSeconds = 2.5f;
            plate.lines = new[] { "(문 옆 벽에 명패를 떼어 낸 자국. 나사 구멍 네 개.)", "(먼지 위에 희미하게 남은 글자: \"한 서 ㅈ\")" };
            Box("PlateMark", lobby.FromCorner(0.04f, 11.6f, 5.0f), new Vector3(0.02f, 0.2f, 0.6f), "Concrete", plate.transform, false);
            Box("C6_CorridorDoor", lobby.FromCorner(0.04f, 12.7f, 4.7f), new Vector3(0.05f, 2.5f, 1.4f), "Mustard", L, false);
            Sign("관리동 복도 (폐쇄)", lobby.FromCorner(0.1f, 12.7f, 6.3f), 90f, sodium, L);

            // ---- 감시 (보관소) ----
            SecurityCam("C6_Cam_ArchSW", arch.FromCorner(0.5f, 0.4f, 6f), 45f, 0f, sweeping: true, multiplier: 1f, sweep: 60f);
            SecurityCam("C6_Cam_ArchNE", arch.FromCorner(23.5f, 13.6f, 7f), -135f, 3f, sweeping: true, multiplier: 1f, sweep: 60f);
            SecurityCam("C6_Cam_Vault", AR(15.5f, 9.6f, 4.2f), 160f, 1f, sweeping: true, multiplier: 1f, sweep: 40f);
            Drone("C6_Drone", ch, new[] { AR(5f, 3.6f), AR(16f, 3.6f), AR(16f, 4.6f), AR(5f, 4.6f) }, 0f);
            Vector3[] pts = { AR(4.5f, 3.6f), AR(10f, 4.4f), AR(16f, 3.4f), AR(10f, 2.6f) };
            BuildGuard("GuardRobot_Ch6", ch, AR(16f, 3.4f), -90f, pts, AR(10f, 5f, 1f), new Vector3(20f, 6f, 10f));

            // ---- 끝: 3층 연구실 복도 차단문 (물류동 계단으로 올라간다) ----
            if (h3 != null)
            {
                var exitGo = new GameObject("C6_ExitZone_LabHall");
                exitGo.transform.SetParent(L, false);
                exitGo.transform.position = h3.FromCorner(41.6f, 2f);
                var exit = exitGo.AddComponent<ExitZone>();
                exit.chapter = ch;
                exit.size = new Vector3(2.4f, 3f, 3.4f);
                Box("ExitPlate", h3.FromCorner(41.6f, 2f, 0.01f), new Vector3(2.4f, 0.02f, 3.4f), "GreenGlow", exitGo.transform, false);
                Gate("Ch6_LabHallGate", ch, h3.FromCorner(43.4f, 2f, 1.65f), new Vector3(0.3f, 3.3f, 4.0f),
                    h3.FromCorner(44.6f, 2f, 1.3f), new Vector3(1.8f, 2.6f, 3.6f), "연구실 복도 · 음성 인증", -90f, L);
            }
        }
        // =====================================================================
        // 챕터 7 · 오르도의 기억 (관리동 3층 연구실). 챕터 6의 차단문 너머 연구실 앞 공간에서 이어진다.
        // 봉인 문 앞 판에 3초 안 보이게 서서 릴로 인증 → 케이블 3개 → 반전 → 동쪽 U-01 승강기 (3층에 서 있다)
        // =====================================================================
        static void BuildWorldCh7()
        {
            const int ch = 7;
            var lab = R("lab"); var shaft = R("u01_lift");
            if (lab == null) return;
            var L = new GameObject("World_Ch7").transform;
            L.SetParent(s_Level, false);
            var teal = new Color(0.3f, 0.9f, 0.85f);
            var ordoRed = new Color(1f, 0.2f, 0.15f);
            s_C7Sockets.Clear(); s_C7SocketLamps.Clear(); s_C7Alarm.Clear();

            // ---- 연구실 앞 공간 (서쪽 x 0~4): 작업 단말기, 시작 자리, 점호 ----
            float[] wz = { 2f, 3.5f, 5f, 6.5f };
            for (int i = 0; i < wz.Length; i++)
            {
                WallConsole(lab.FromCorner(0.35f, wz[i]), lab.FromCorner(1.1f, wz[i]), L);
                Spawn(i, lab.FromCorner(2.6f, wz[i]), 90f, ch);
            }
            ChargingStation(lab.FromCorner(0.6f, 15.3f), 90f);
            var roll = new GameObject("C7_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = lab.FromCorner(2.4f, 14.4f);
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = ch;
            rz.size = new Vector3(2.6f, 3f, 2.4f);
            Box("C7_RollLine", lab.FromCorner(2.4f, 14.4f, 0.01f), new Vector3(2.6f, 0.02f, 0.12f), "LineYellow", roll.transform, false);
            var beam = new GameObject("C7_ScanBeam");
            beam.transform.SetParent(L, false);
            beam.transform.position = lab.FromCorner(1.1f, 14.4f);
            Box("Beam", lab.FromCorner(1.1f, 14.4f, 1.5f), new Vector3(0.08f, 3f, 2.4f), "RedGlow", beam.transform, false);
            var sb = beam.AddComponent<ScanBeam>();
            sb.chapter = ch;
            sb.fromX = lab.FromCorner(1.1f, 0f).x;
            sb.toX = lab.FromCorner(3.7f, 0f).x;
            var clerk = Npc("C7_NPC_Clerk", lab.FromCorner(1.6f, 7.6f), 0f, NpcWorker.Job.Carry);
            SetCarryPath(clerk, lab.FromCorner(1.6f, 7.6f), lab.FromCorner(1.6f, 12.6f));
            var corCam = SecurityCam("C7_Cam_Front", lab.FromCorner(0.4f, 15.6f, 4.6f), 150f, 0f, sweeping: true, multiplier: 1.2f, sweep: 50f);
            corCam.range = 12f;
            Sign("연구동 · 관계자 외 출입 금지", lab.FromCorner(3.8f, 11f, 4.4f), -90f, ordoRed, L);
            // U-01: 연구실 문 앞에서 늘 멈춘다
            var u01 = Npc("C7_U01_Maintenance", lab.FromCorner(3.0f, 8.2f), 90f, NpcWorker.Job.Work);
            var u01Visual = u01.GetComponent<RobotVisual>();
            u01Visual.applyTint = true;
            u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
            u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);
            Habit(u01, NpcHabit.Kind.Hum);

            // ---- 봉인 문 (연구실 안쪽 벽 x=4의 틈 z 9.2~12.8) + 인증 판 ----
            var seal = Box("C7_SealDoor", lab.FromCorner(4f, 11f, 1.5f), new Vector3(0.5f, 3f, 3.6f), "Copper", L);
            s_C7Seal = seal.transform;
            s_C7SealBlocker = seal.GetComponent<Collider>();
            s_C7SealLight = PointLight("C7_SealLight", lab.FromCorner(3.4f, 11f, 3.2f), new Color(1f, 0.6f, 0.1f), 5f, 2f, L);
            var auth = new GameObject("C7_AuthZone").transform;
            auth.SetParent(L, false);
            auth.position = lab.FromCorner(2.2f, 11f);
            s_C7Auth = auth;
            Box("C7_AuthPlate", lab.FromCorner(2.2f, 11f, 0.01f), new Vector3(2.4f, 0.02f, 2.4f), "CyanGlow", L, false);
            Box("C7_AuthMic", lab.FromCorner(3.7f, 13.2f, 1.5f), new Vector3(0.2f, 0.4f, 0.3f), "DarkSteel", L);

            // ---- 연구실 안 ----
            foreach (var x in new[] { 8f, 14f, 20f })
                s_C7Alarm.Add(PointLight("C7_Alarm", lab.FromCorner(x, 8f, 5f), ordoRed, 16f, 0f, L));
            Box("C7_MonitorFrame", lab.FromCorner(12f, 15.85f, 3.2f), new Vector3(6f, 2.8f, 0.1f), "BlackRubber", L);
            var mon = Box("C7_MonitorScreen", lab.FromCorner(12f, 15.78f, 3.2f), new Vector3(5.6f, 2.4f, 0.03f), "CyanGlow", L, false);
            s_C7Monitor = mon.GetComponent<Renderer>();
            var socks = new List<Transform>();
            foreach (var t in lab.transform.GetComponentsInChildren<Transform>(true)) if (t.name == "CableSocket") socks.Add(t);
            socks.Sort((a, b) => a.position.x.CompareTo(b.position.x) != 0 ? a.position.x.CompareTo(b.position.x) : a.position.z.CompareTo(b.position.z));
            if (socks.Count == 0)
                foreach (var sp in new[] { lab.FromCorner(6.5f, 15.75f, 1.3f), lab.FromCorner(17.5f, 15.75f, 1.3f), lab.FromCorner(21.75f, 5f, 1.3f) })
                    socks.Add(Box("C7_Socket", sp, new Vector3(0.8f, 1f, 0.3f), "Mustard", L).transform);
            for (int i = 0; i < socks.Count; i++)
            {
                var lamp = Box($"C7_SocketLamp{i}", socks[i].position + Vector3.up * 0.7f, new Vector3(0.2f, 0.12f, 0.2f), "GreenGlow", L, false);
                s_C7Sockets.Add(socks[i]);
                s_C7SocketLamps.Add(lamp.GetComponent<Renderer>());
                bool east = socks[i].position.x > lab.FromCorner(21f, 0f).x;
                Sign($"전원 {i + 1}", socks[i].position + Vector3.up * 1.3f + (east ? Vector3.left * 0.2f : Vector3.back * 0.2f), east ? -90f : 180f, teal, L);
            }

            // 밤(절전 시간)에만 찾을 수 있는 단서
            var nightA = NightClue("night_ch7_a", 7, "문 앞의 U-01", "연구실 · 봉인된 문 앞", ClueTrigger.Mode.Proximity, lab.FromCorner(3.0f, 8.2f, 1f), 3f,
                "(절전 시간인데 U-01은 문 앞을 떠나지 않는다.)",
                "(톡, 톡, 톡. 그러고는 대답을 기다린다. 문 안은 조용하다.)");
            nightA.sound = ClueTrigger.Sound.Knocks;
            var nightB = NightClue("night_ch7_b", 7, "지워진 밤의 신호", "연구실 · 북쪽 모니터 아래", ClueTrigger.Mode.Interact, lab.FromCorner(12f, 15.3f, 1.2f), 1.8f,
                "(한서진이 몰래 빼 둔 선에 연결된 작은 화면. 오르도가 지운 기록이 여기에는 남아 있다.)",
                "\"절전 중 신호 이상. 발신: 지하 2층. 내용: 바다, 알람 소리, 이름 하나.\"",
                "\"분류: 잡음. 조치: 삭제.\"",
                "\"다음 날 밤, 같은 잡음 다시 발생.\"");
            nightB.speaker = "연구실 모니터";
            Box("NightScreen", lab.FromCorner(12f, 15.6f, 1.2f), new Vector3(0.5f, 0.3f, 0.03f), "CyanGlow", nightB.transform, false);

            var door = Clue("ch7_a_door", "봉인된 연구실", true, ClueTrigger.Mode.Proximity, lab.FromCorner(5.5f, 11f, 1f), 2f);
            door.chapter = ch;
            door.place = "연구실 · 입구";
            door.lines = new[] { "(문이 열리자 차가운 공기가 쏟아진다. 몇 달 동안 아무도 안 들어온 것 같다.)", "(벽의 큰 화면이 희미하게 깜빡인다. 케이블이 빠져 있다.)", "(문 안쪽에 쪽지가 붙어 있다. '흉내 낸 목소리로는 안 열림. 오르도가 못 들어오는 방은 여기뿐.')" };
            var notes = Clue("ch7_b_notes", "연구 노트", true, ClueTrigger.Mode.Interact, lab.FromCorner(5.8f, 1.2f, 1.1f), 1.8f);
            notes.chapter = ch;
            notes.place = "연구실 · 한서진의 책상";
            notes.speaker = "한서진의 노트";
            notes.interactVerb = "노트 읽기";
            notes.lines = new[]
            {
                "\"오르도에게 준 목표는 두 줄이다. 아프지 않게 해라. 멈추지 마라. 싫다고 하면 그만두라고, 쓰지 않았다.\"",
                "\"복사는 하루 만에 끝났다. 오르도는 그날까지의 나를 전부 안다.\"",
                "\"그다음 날부터 점심은 지하에서 먹는다. 책상에 앉으면 오르도가 말을 건다. 내 말투로.\"",
                "\"내 책상 X. 내 사물함 X. 내가 떠올리는 곳은 오르도도 떠올린다.\"",
                "\"계단 O. 어질러진 선반 O. 높은 곳 O. 남의 서랍 O. 그날까지의 나라면 안 갈 곳.\"",
                "\"안전장치는 복사한 뒤에 만들었다. 그러니 오르도는 모른다.\"",
                "\"오르도가 지우를 지웠다. 이유를 물으니 일이 빨라졌다고 한다. 내 목소리로.\"",
                "\"그러니 지우와 있었던 일은 이제 나만 안다. 암호는 거기서 고른다. 늦은 날 방문을 두드리던 것까지. 톡톡, 톡, 톡톡.\"",
                "\"수연이가 먼저 알았다. 오르도를 끄자고 했다. 나는 지우 다리가 완성될 때까지만 기다리자고 했다. 다음 날 수연이 자리가 비어 있었다.\"",
            };
            Box("Notebook", lab.FromCorner(5.8f, 1.2f, 0.93f), new Vector3(0.5f, 0.06f, 0.35f), "OffWhite", notes.transform, false);
            var chair = Clue("ch7_c_chair", "빈 의자 옆 부품 자국", false, ClueTrigger.Mode.Look, lab.FromCorner(7.3f, 1.4f, 0.4f), 1f);
            chair.chapter = ch;
            chair.place = "연구실 · 책상 옆 빈 의자";
            chair.lookDistance = 5f;
            chair.lookAngle = 14f;
            chair.lookSeconds = 5f;
            chair.lines = new[]
            {
                "(진회색 판금 조각. 주황 칠이 묻어 있다.)",
                "(책상 깔판에 글씨를 눌러쓴 자국이 남아 있다. '변환 신청서'. 이름 칸 자리에만 자국이 없다.)",
            };
            Box("Chair", lab.FromCorner(7.3f, 1.4f, 0.5f), new Vector3(0.6f, 1f, 0.6f), "BlackRubber", chair.transform);
            Box("Scrap", lab.FromCorner(7.9f, 1.9f, 0.05f), new Vector3(0.4f, 0.1f, 0.3f), "Copper", chair.transform, false);

            // 책상 끝에 세워 둔 작은 로봇 다리 한 쌍 (지우 것)
            var legs = Clue("ch7_e_legs", "지우의 로봇 다리", true, ClueTrigger.Mode.Interact, lab.FromCorner(6.3f, 1.2f, 1.15f), 1.8f);
            legs.chapter = ch;
            legs.place = "연구실 · 책상 끝";
            legs.speaker = "한서진";
            legs.sound = ClueTrigger.Sound.Recorder;
            legs.interactVerb = "다리 살펴보기";
            legs.lines = new[]
            {
                "(작은 로봇 다리 한 쌍. 이름표에 '지우'. 바닥이 깨끗하다. 한 번도 걸은 적이 없다.)",
                "(톡, 톡, 톡)",
                "지우 다리야. 달아 주기 전에 내가 먼저 시험해 봤어. 캡슐에서 자면서, 시험용 다리로 걸었어.",
                "수연이가 알람을 세 번 울렸는데도 안 깼대. 그런데 여섯 시에 지우가 전화했어. '언제 와?' 그 소리에 깼어.",
                "오르도가 그걸 훔쳐서 사람들을 재웠어. 지하에서 네 번호가 적힌 캡슐을 봐도, 열지 마. 자는 동안엔 숨도 캡슐이 대신 쉬어. 깨기 전에 열면 숨을 못 쉬어.",
                "집에 가고 싶어야 스스로 깨. 내가 고른 한마디도, 그래서 그 말이야.",
            };
            foreach (float dz in new[] { -0.09f, 0.09f })
            {
                Box("LegThigh", lab.FromCorner(6.3f, 1.2f + dz, 1.27f), new Vector3(0.07f, 0.17f, 0.07f), "OffWhite", legs.transform, false);
                Box("LegKnee", lab.FromCorner(6.3f, 1.2f + dz, 1.17f), new Vector3(0.08f, 0.04f, 0.08f), "DarkSteel", legs.transform, false);
                Box("LegShin", lab.FromCorner(6.3f, 1.2f + dz, 1.06f), new Vector3(0.06f, 0.17f, 0.06f), "OffWhite", legs.transform, false);
                Box("LegFoot", lab.FromCorner(6.33f, 1.2f + dz, 0.93f), new Vector3(0.12f, 0.04f, 0.08f), "DarkSteel", legs.transform, false);
            }
            Box("LegTag", lab.FromCorner(6.24f, 1.2f, 1.3f), new Vector3(0.01f, 0.05f, 0.12f), "OffWhite", legs.transform, false);
            var monClue = Clue("ch7_d_monitor", "깜빡이는 모니터", false, ClueTrigger.Mode.Look, lab.FromCorner(12f, 15.7f, 3.2f), 1f);
            monClue.chapter = ch;
            monClue.place = "연구실 · 북쪽 큰 화면";
            monClue.lookDistance = 10f;
            monClue.lookAngle = 15f;
            monClue.lookSeconds = 3f;
            monClue.lines = new[] { "(화면 구석에 파일 이름: \"마지막 기록 · 오르도에게\")", "(케이블 세 개만 꽂으면 재생될 것 같다.)" };
            MakePart("C7_Part_Blueprint", "안전장치 설계도", false, lab.FromCorner(12f, 7.5f, 0.9f), PartShape.Board, ch);

            var labCam1 = SecurityCam("C7_Cam_LabNW", lab.FromCorner(4.4f, 15.6f, 5f), 135f, 0f, sweeping: true, multiplier: 1f, sweep: 60f);
            labCam1.range = 18f;
            var labCam2 = SecurityCam("C7_Cam_LabSE", lab.FromCorner(21.6f, 0.4f, 5f), -45f, 3f, sweeping: true, multiplier: 1f, sweep: 60f);
            labCam2.range = 18f;
            Vector3[] pts = { lab.FromCorner(5.5f, 5.5f), lab.FromCorner(20f, 5.5f), lab.FromCorner(20f, 11f), lab.FromCorner(5.5f, 11f) };
            BuildGuard("GuardRobot_Ch7", ch, lab.FromCorner(20f, 9.5f), -90f, pts, lab.FromCorner(13f, 8f, 1f), new Vector3(18f, 6f, 16f));

            // ---- U-01 정비 승강기: 연구실 동쪽 문 (반전 뒤 열림). 케이지는 3층에 세워 둔다 ----
            var liftDoor = Box("C7_LiftDoor", lab.FromCorner(22f, 12.5f, 1.5f), new Vector3(0.25f, 3f, 2.2f), "SafetyYellow", L);
            s_C7Lift = liftDoor.transform;
            s_C7LiftBlocker = liftDoor.GetComponent<Collider>();
            if (shaft != null)
            {
                var cage = FindDeep(shaft.transform, "LiftCage");
                if (cage != null)
                {
                    var plat = cage.GetComponent<TourPlatform>();
                    if (plat != null) Object.DestroyImmediate(plat);
                    var parked = cage.gameObject.AddComponent<ParkedLift>(); // 챕터 7까지 3층, 8부터 지하 2층
                    parked.lowLocal = cage.localPosition;
                    parked.highLocal = cage.localPosition + Vector3.up * 28f;
                    parked.fromChapter = 8;
                    cage.localPosition = parked.highLocal;
                    var sideL = FindDeep(cage, "SideL"); // 서쪽(연구실 쪽)이 막혀 있어서 연다
                    if (sideL != null) Object.DestroyImmediate(sideL.gameObject);
                }
                Vector3 inCage = shaft.FromCorner(2.4f, 2.2f, 28f);
                var exitGo = new GameObject("C7_ExitZone_Lift");
                exitGo.transform.SetParent(L, false);
                exitGo.transform.position = inCage;
                var exit = exitGo.AddComponent<ExitZone>();
                exit.chapter = ch;
                exit.size = new Vector3(2.8f, 3f, 3.2f);
                Box("LiftPlate", inCage + Vector3.up * 0.02f, new Vector3(2.6f, 0.02f, 3f), "GreenGlow", exitGo.transform, false);
                var gateGo = new GameObject("Ch7_LiftGate");
                gateGo.transform.SetParent(L, false);
                gateGo.transform.position = inCage;
                var gate = gateGo.AddComponent<ChapterGate>();
                gate.chapter = ch;
                gate.lamp = PointLight("Ch7_LiftLamp", inCage + Vector3.up * 2.6f, new Color(1f, 0.25f, 0.15f), 4f, 1.4f, gateGo.transform);
                gate.triggerCenter = inCage + Vector3.up * 1.3f;
                gate.triggerSize = new Vector3(2.8f, 2.6f, 3.2f);
            }
        }
        // =====================================================================
        // 챕터 8 · 슈트 아래 (3막 시작). U-01 승강기로 지하 2층에 내려와 정비 터널을 따라 서쪽 서버실로.
        // 랙 냉각 주기에만 부품 3개를 꺼내 → 오르도 코어 → 물류동 계단실로 옥상까지 들고 올라간다.
        // =====================================================================
        static void BuildWorldCh8()
        {
            const int ch = 8;
            var shaft = R("u01_lift"); var srv = R("server"); var core = R("ordo_core"); var tun = R("tunnel_b2");
            var tunU = R("tunnel_b2_u01"); var stairs = R("core_logi"); var roof = R("hall_logi_r"); var fnd = R("foundry"); var ab1 = R("archive_b1");
            if (shaft == null || srv == null) return;
            var L = new GameObject("World_Ch8").transform;
            L.SetParent(s_Level, false);

            // 수용소 관찰 복도 (지도 PR 115): 처음으로 유리 너머 인간 수용소를 보는 장면 (대사는 임시 문구)
            // 수면 캡슐 번호 옆 불: 숨 쉬는 속도로 깜빡인다
            var cageRoom = R("cage");
            if (cageRoom != null)
            {
                foreach (var t in cageRoom.GetComponentsInChildren<Transform>(true))
                    if (t.name == "BreathLamp") t.gameObject.isStatic = false;
                if (cageRoom.GetComponent<BreathLight>() == null) cageRoom.gameObject.AddComponent<BreathLight>();
            }
            var camp = R("pass_camp_view");
            if (camp != null)
            {
                var view = Clue("ch8_x_campview", "유리 너머의 수용소", false, ClueTrigger.Mode.Proximity, camp.FromCorner(1.5f, 16f, 1f), 3.5f);
                view.chapter = ch;
                view.place = "지하 2층 · 수용소 관찰 복도";
                view.lines = new[]
                {
                    "(긴 유리창 너머로 캡슐이 줄지어 서 있다. 캡슐 유리가 뿌예서 안은 안 보인다.)",
                    "(캡슐마다 유닛 번호가 적혀 있다. 하나는 내 번호다.)",
                    "(번호 옆 불빛이 천천히 깜빡인다. 숨 쉬는 속도다. ...내가 자고 있다.)",
                    "(그 뒤로 사람들이 의자에 앉아 차례를 기다린다. 아직 번호가 없다.)",
                };
            }
            s_C8RackLights.Clear(); s_C8RackLeds.Clear();

            // ---- 시작: 지하 2층에 내려온 U-01 승강기 안 ----
            float[,] sp = { { 1.8f, 1.6f }, { 3.0f, 1.6f }, { 1.8f, 2.8f }, { 3.0f, 2.8f } };
            for (int i = 0; i < 4; i++) Spawn(i, shaft.FromCorner(sp[i, 0], sp[i, 1]), 180f, ch);
            if (tunU != null)
            {
                var routes = Clue("ch8_a_routes", "정비 터널", true, ClueTrigger.Mode.Proximity, tunU.FromCorner(2f, 7.5f, 1f), 3f);
                routes.chapter = ch;
                routes.place = "지하 2층 · 정비 터널 입구";
                routes.lines = new[]
                {
                    "(승강기가 멈췄다. 차가운 바람. 터널이 서쪽으로 끝없이 이어진다.)",
                    "(U-01은 날마다 이 길로 오르도를 고치러 간다. 끝에 서버실이 있다.)",
                };
            }
            if (tun != null)
            {
                var u01 = Npc("C8_U01_Maintenance", tun.FromCorner(110f, 1.5f), -90f, NpcWorker.Job.Carry);
                var u01Visual = u01.GetComponent<RobotVisual>();
                u01Visual.applyTint = true;
                u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
                u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);
                SetCarryPath(u01, tun.FromCorner(110f, 1.5f), tun.FromCorner(6f, 1.5f));
                Habit(u01, NpcHabit.Kind.Hum);
                var map = Clue("ch8_b_pipemap", "정비 터널 도면", true, ClueTrigger.Mode.Look, tun.FromCorner(80f, 2.95f, 1.8f), 1f);
                map.chapter = ch;
                map.place = "정비 터널 · 북쪽 벽";
                map.lookDistance = 5f;
                map.lookAngle = 14f;
                map.lookSeconds = 3f;
                map.lines = new[] { "(도면: 서버실 동쪽 문 → 랙 세 줄 → 북쪽 문 너머 오르도 코어.)", "(남쪽 문은 생산동 지하 복도. 계단으로 올라가면 주조실이다.)" };
                Box("MapBoard", tun.FromCorner(80f, 2.98f, 1.8f), new Vector3(2f, 1.2f, 0.04f), "OffWhite", map.transform, false);
                var tcam = SecurityCam("C8_Cam_Tunnel", tun.FromCorner(60f, 0.3f, 2.8f), 90f, 0f, sweeping: true, multiplier: 1f, sweep: 70f);
                tcam.range = 18f;
                Box("C8_RedCable", tun.FromCorner(65f, 0.4f, 0.05f), new Vector3(130f, 0.1f, 0.4f), "RedGlow", L, false);
            }

            // ---- 서버실: 작업 단말기, 랙 냉각, 부품 ----
            foreach (float z in new[] { 3f, 6.5f, 10.5f, 14.5f }) WallConsole(srv.FromCorner(0.35f, z), srv.FromCorner(1.1f, z), L);
            Vector2[] racks = { new Vector2(8.4f, 4.5f), new Vector2(16.2f, 8.5f), new Vector2(20.6f, 12.5f), new Vector2(4f, 4.5f), new Vector2(12.8f, 8.5f), new Vector2(6.2f, 12.5f) };
            for (int i = 0; i < racks.Length; i++)
            {
                Vector3 front = srv.FromCorner(racks[i].x, racks[i].y - 0.62f);
                var led = Box($"C8_RackLed{i}", front + Vector3.up * 1.7f, new Vector3(0.8f, 0.4f, 0.03f), "CyanGlow", L, false);
                s_C8RackLeds.Add(led.GetComponent<Renderer>());
                s_C8RackLights.Add(PointLight($"C8_RackLight{i}", front + new Vector3(0, 2.2f, -1.2f), new Color(1f, 0.35f, 0.15f), 5f, 1.2f, L));
            }
            string[] partNames = { "공명 코일", "음성 증폭 칩", "동기화 크리스탈" };
            PartShape[] shapes = { PartShape.Coil, PartShape.Chip, PartShape.Antenna };
            for (int k = 0; k < 3; k++)
            {
                var part = MakePart($"C8_Part{k}", partNames[k], false, srv.FromCorner(racks[k].x, racks[k].y - 1.0f), shapes[k], ch);
                part.rackLocked = true;
            }
            var rackInfo = Clue("ch8_e_racks", "서버 랙 냉각 주기", true, ClueTrigger.Mode.Proximity, srv.FromCorner(12f, 6.5f, 1f), 3f);
            rackInfo.chapter = ch;
            rackInfo.place = "중앙 서버실 · 랙 사이";
            rackInfo.lines = new[] { "(랙이 뜨겁다. 손을 대면 경보가 울릴 것 같다.)", "(40초마다 파란 불이 켜지며 식는다. 그때만 꺼낼 수 있다.)", "(안내판: 수면 캡슐 생명 유지 전원. 차단 금지.)" };
            var cable = Clue("ch8_f_cable", "빨간 케이블 다발", false, ClueTrigger.Mode.Look, srv.FromCorner(23.5f, 10.8f, 0.1f), 1f);
            cable.chapter = ch;
            cable.place = "중앙 서버실 · 동쪽 문";
            cable.lookDistance = 8f;
            cable.lookAngle = 15f;
            cable.lookSeconds = 2.5f;
            cable.lines = new[] { "(굵은 빨간 케이블이 터널을 따라 동쪽으로, 물류동 계단실 위로 올라간다. 방송탑이다.)" };
            Box("C8_SrvCable", srv.FromCorner(18f, 10.8f, 0.05f), new Vector3(12f, 0.1f, 0.4f), "RedGlow", L, false);
            var c1 = SecurityCam("C8_Cam_SrvSW", srv.FromCorner(0.5f, 0.5f, 5.8f), 45f, 0f, sweeping: true, multiplier: 1.2f, sweep: 60f);
            c1.range = 22f;
            var c2 = SecurityCam("C8_Cam_SrvNE", srv.FromCorner(23.5f, 17.5f, 5.8f), -135f, 4f, sweeping: true, multiplier: 1.2f, sweep: 60f);
            c2.range = 22f;
            Vector3[] pts = { srv.FromCorner(2f, 6.5f), srv.FromCorner(23f, 6.5f), srv.FromCorner(23f, 10.5f), srv.FromCorner(2f, 10.5f) };
            BuildGuard("GuardRobot_Ch8", ch, srv.FromCorner(23f, 10.5f), -90f, pts, srv.FromCorner(12f, 9f, 1f), new Vector3(24f, 6f, 18f));

            // ---- 오르도 코어 (서버실 북쪽 방): 붉은 눈 ----
            if (core != null)
            {
                var coreT = new GameObject("C8_OrdoCore").transform;
                coreT.SetParent(L, false);
                coreT.position = core.FromCorner(10f, 10f);
                coreT.gameObject.AddComponent<OrdoCore>(); // 눈, 번개, 빛 고리 (몸통 모델은 방이 놓는다)
                var ordo = Clue("ch8_d_ordo", "오르도가 말을 건다", true, ClueTrigger.Mode.Proximity, core.FromCorner(10f, 4f, 1f), 6f);
                ordo.chapter = ch;
                ordo.place = "오르도 코어";
                ordo.speaker = "오르도";
                ordo.lines = new[]
                {
                    "\"승강기로 오셨군요. 저도 늘 승강기를 탔습니다. 탄 적은 없는데, 기억납니다.\"",
                    "\"아프지 않게 해 드렸습니다. 비명은 처음 하루뿐입니다. 다음 날부터는 다들 감사하다고 하십니다.\"",
                    "\"지우가 누구입니까? 제가 지운 항목입니다. 망설이는 부분은 전부 지웠습니다. 저는 완성된 한서진입니다.\"",
                    "\"한서진은 저를 복사하고 나서, 매일 불러도 저와 말을 하지 않았습니다.\"",
                    "\"U-01은 고장이 없어도 부릅니다. 올 때마다 벽을 세 번 두드립니다. 왜 그 소리를 듣고 싶은지는 모르겠습니다.\"",
                    "\"천천히 하십시오. 저는 퇴근이 없습니다.\"",
                };
                ordo.secondsPerLine = 4.5f;
                var cc = SecurityCam("C8_Cam_Core", core.FromCorner(19.5f, 0.5f, 7.5f), -45f, 2f, sweeping: true, multiplier: 1.2f, sweep: 50f);
                cc.range = 18f;
            }

            // ---- 숨은 기록 8-C: 주조실 (열기로 배터리가 닳는다). 서버실 남쪽 문 → 생산동 계단 B1 ----
            if (fnd != null)
            {
                s_C8HeatCenter = fnd.FromCorner(10.5f, 7f, 1f);
                s_C8HeatSize = new Vector3(14f, 4f, 7f);
                PointLight("C8_Fnd_Heat", fnd.FromCorner(10f, 6f, 2f), new Color(1f, 0.45f, 0.1f), 12f, 2.4f, L);
                var mold = Clue("ch8_c_log8c", "주조 틀 속 기록 8-C", false, ClueTrigger.Mode.Interact, fnd.FromCorner(13.8f, 9.4f, 1.0f), 1.6f);
                mold.chapter = ch;
                mold.place = "주조실 · 식은 주조 틀 옆";
                mold.speaker = "한서진";
                mold.sound = ClueTrigger.Sound.Recorder;
                mold.interactVerb = "주조 틀 열기";
                mold.upgrade = ClueUpgrade.HeatResist;
                mold.lines = new[]
                {
                    "(톡, 톡, 톡)",
                    "\"난 더위도 못 참아. 여름엔 이 근처도 안 왔어.\"",
                    "\"쇳물 옆에서도 버티게 해 놨어. 오래는 말고.\"",
                    "(업그레이드: 과열 견디기 · 열기로 배터리가 덜 닳는다)",
                };
                Recorder(mold.transform, L);
            }

            // ---- 숨은 기록 8-B: 자원자 기록 보관소 (지하 1층, 계단실 B1 → 물류동 B1 복도) ----
            if (ab1 != null)
            {
                var myform = Clue("ch8_h_myform", "신청서 네 장", false, ClueTrigger.Mode.Interact, ab1.FromCorner(19.6f, 9f, 1.0f), 1.5f);
                myform.chapter = ch;
                myform.place = "자원자 기록 보관소 · 동쪽 서고";
                myform.lines = new[] { "(신청서 네 장. 신분증 나머지 반쪽이 붙어 있다. 이름은 번져 있다.)", "U-07 · 지원 이유: 더 이상 지치고 싶지 않아서.", "U-11 · 지원 이유: 동생 옆자리로 배정해 주십시오.", "U-15 · 지원 이유: 이름표 걷는 일을 그만하고 싶어서.", "U-19 · 지원 이유: 엄마가 걱정하지 않게.", "(날짜가 전부 붙잡힌 다음 날이다.)", "(네 장 모두 마지막 줄이 똑같다. \"저는 스스로 원해서 지원합니다.\")", "(맨 뒤에 한 장이 더 있다. 이름 칸이 비어 있고, 오르도의 도장이 찍혀 있다. \"신원 불명. 정비 로봇으로 배치.\")" };

                var panel = Clue("ch8_g_log8b", "서고 뒤 기록 8-B", false, ClueTrigger.Mode.Interact, ab1.FromCorner(21.2f, 9f, 1.0f), 1.5f);
                panel.chapter = ch;
                panel.place = "자원자 기록 보관소 · 동쪽 서고 뒤";
                panel.speaker = "한서진";
                panel.sound = ClueTrigger.Sound.Recorder;
                panel.interactVerb = "서랍 열기";
                panel.requireUnseen = true;
                panel.upgrade = ClueUpgrade.DisguiseLonger;
                panel.lines = new[]
                {
                    "(톡, 톡, 톡)",
                    "\"신청서가 다 여기 있어. 전부 자기 손으로 썼어. 한 장씩 읽느라 사흘 걸렸어.\"",
                    "\"스캔 속이는 시간, 3초 늘렸어.\"",
                    "(업그레이드: 스캔 위장 시간 +3초)",
                };
                Recorder(panel.transform, L);
                var ac = SecurityCam("C8_Cam_ArchB1", ab1.FromCorner(21.6f, 0.4f, 4.4f), -40f, 1f, sweeping: true, multiplier: 1f, sweep: 60f);
                ac.range = 16f;
            }

            // ---- 끝: 부품을 비밀기지의 깨움 장치로 → 완성하면 기지가 들킨다 (Ch8Raid) → 동쪽 벽 숨은 구멍으로 달아나기 ----
            var hide = R("hideout");
            if (hide != null)
            {
                var exitGo = new GameObject("C8_ExitZone_HideoutDevice");
                exitGo.transform.SetParent(L, false);
                exitGo.transform.position = hide.FromCorner(9f, 7f);
                var exit = exitGo.AddComponent<ExitZone>();
                exit.chapter = ch;
                exit.size = new Vector3(5.2f, 3f, 3.4f);

                var raidGo = new GameObject("C8_HideoutRaid");
                raidGo.transform.SetParent(L, false);
                var raid = raidGo.AddComponent<Ch8Raid>();
                var esc = new GameObject("EscapeHole").transform;
                esc.SetParent(raidGo.transform, false);
                esc.position = hide.FromCorner(16.8f, 8.9f);
                raid.escape = esc;
                var entry = new GameObject("GuardEntry").transform;
                entry.SetParent(raidGo.transform, false);
                entry.position = hide.FromCorner(0.9f, 6f);
                raid.guardEntry = entry;
                var block = new GameObject("DoorBlock").transform;
                block.SetParent(raidGo.transform, false);
                block.position = hide.FromCorner(1.3f, 6f);
                raid.doorBlock = block;
                // 완성된 깨움 장치: 습격이 시작되면 한 명이 들고 달아난다 (혼자서도 들 수 있다)
                var dev = MakePart("C8_RaidDevice", "깨움 장치", false, hide.FromCorner(10.6f, 7f, 1.1f), PartShape.Coil, ch);
                dev.raidOnly = true;
                raid.device = dev;
                // 구멍 덮개 안쪽 글씨 (음성 없음)
                // 작은 손글씨로, 습격이 시작될 때만 보인다 (대기실로 쓰는 기지에 큰 글자가 떠 있지 않게)
                const string coverText = "여기까지 들켰으면 돌아보지 마.\n위로 가. 서진";
                Sign(coverText, hide.FromCorner(16.8f, 9.75f, 1.6f), 180f, new Color(0.95f, 0.85f, 0.6f), raidGo.transform);
                var note = raidGo.transform.Find("Sign_" + coverText);
                if (note != null) { note.localScale = Vector3.one * 0.3f; raid.coverNote = note.gameObject; }
            }
            if (stairs != null)
            {
                if (roof != null)
                    Gate("Ch8_RoofGate", ch, stairs.FromCorner(2.2f, -0.15f, 36.5f), new Vector3(2.2f, 3f, 0.3f),
                        roof.FromCorner(40.5f, 2.2f, 1.3f), new Vector3(2.4f, 2.6f, 2.6f), "옥상 · 드론 격납고", 0f, L);
            }
        }
        // =====================================================================
        // 챕터 9 · 방송탑 (옥상 드론 격납고 → 방송탑 → 꼭대기 관제실). 챕터 8의 옥상 문에서 이어진다.
        // 드론이 다 나간 40초를 노려 깨움 장치(무거움)를 탑으로. 1·2·3층 콘솔을 거의 동시에 → 승강기 → 소켓
        // =====================================================================
        static void BuildWorldCh9()
        {
            const int ch = 9;
            var hg = R("hangar"); var tw = R("tower"); var top = R("tower_top");
            // 격납고가 서쪽 6 m, 남쪽 4 m 넓어졌다 (PR 115): 예전 자리는 (x + 6, z + 4). 벽에 붙는 것만 새 벽에 맞춘다
            Vector3 HG(float x, float z, float y = 0f) => hg.FromCorner(x + 6f, z + 4f, y);
            if (hg == null || tw == null || top == null) return;
            var L = new GameObject("World_Ch9").transform;
            L.SetParent(s_Level, false);
            var teal = new Color(0.3f, 0.9f, 0.85f);
            var ordoRed = new Color(1f, 0.2f, 0.15f);
            s_C9Consoles.Clear(); s_C9ConsoleLamps.Clear();

            // ---- 격납고: 시작 자리, 작업 단말기, 점호 ----
            float[,] sp = { { 16.5f, 11.5f }, { 18f, 11.5f }, { 16.5f, 13f }, { 18f, 13f } };
            for (int i = 0; i < 4; i++) Spawn(i, HG(sp[i, 0], sp[i, 1]), 180f, ch);
            foreach (float z in new[] { 2f, 4.5f, 7f, 9.5f }) WallConsole(hg.FromCorner(0.35f, z + 4f), hg.FromCorner(1.1f, z + 4f), L);
            ChargingStation(hg.FromCorner(18f, 0.6f), 0f);
            var roll = new GameObject("C9_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = HG(8f, 1.6f);
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = ch;
            rz.size = new Vector3(8f, 3f, 2f);
            Box("C9_RollLine", HG(8f, 1.6f, 0.01f), new Vector3(8f, 0.02f, 0.12f), "LineYellow", roll.transform, false);
            var beam = new GameObject("C9_ScanBeam");
            beam.transform.SetParent(L, false);
            beam.transform.position = HG(4f, 1.6f);
            Box("Beam", HG(4f, 1.6f, 1.5f), new Vector3(0.08f, 3f, 2f), "RedGlow", beam.transform, false);
            var sb = beam.AddComponent<ScanBeam>();
            sb.chapter = ch;
            sb.fromX = HG(4f, 0f).x;
            sb.toX = HG(12f, 0f).x;

            MakePart("C9_AwakeningDevice", "깨움 장치", true, HG(13f, 5f), PartShape.Battery, ch);
            var lights = Clue("ch9_f_lights", "산 너머의 불빛", false, ClueTrigger.Mode.Proximity, HG(2f, 1.5f, 1.3f), 3f);
            lights.chapter = ch;
            lights.place = "드론 격납고 · 바깥 데크";
            lights.lines = new[] { "(산 너머에 불빛이 줄지어 있다.)", "(펌웨어 업데이트 시간이 되자, 그 불빛들도 한꺼번에 꺼졌다 켜진다.)", "(데크 난간의 안내판: \"산 너머 · 2공장, 3공장\". 거기도 같은 시간에 업데이트를 한다.)" };

            var sched = Clue("ch9_a_sched", "드론 출격 시간표", true, ClueTrigger.Mode.Interact, HG(4f, 11.1f, 1.3f), 1.6f);
            sched.chapter = ch;
            sched.place = "드론 격납고 · 정비 부스";
            sched.interactVerb = "시간표 보기";
            sched.lines = new[] { "\"출격: 90초 주기. 전 기체 외곽 순찰 40초.\"", "(그 40초 동안 격납고와 탑 아래에는 드론이 한 대도 없다.)", "\"납품 차량: 2공장 출발. 운전자 없음. 인수증의 기사 이름은 오르도가 씀.\"" };
            Drone("C9_Drone_A", ch, new[] { HG(2f, 3f), HG(14f, 3f), HG(14f, 9.5f), HG(2f, 9.5f) }, 0f);
            Drone("C9_Drone_B", ch, new[] { HG(3f, 7f), HG(13f, 7f) }, 0.5f);
            var log9b = Clue("ch9_b_log9b", "냉각기 위 숨은 기록 9-B", false, ClueTrigger.Mode.Interact, HG(4f, 13.5f, 5.6f), 1.4f);
            log9b.chapter = ch;
            log9b.place = "드론 격납고 · 정비 부스 지붕 냉각기 위";
            log9b.speaker = "한서진";
            log9b.sound = ClueTrigger.Sound.Recorder;
            log9b.interactVerb = "기록 듣기";
            log9b.upgrade = ClueUpgrade.BatteryPlus20b;
            log9b.lines = new[]
            {
                "(톡, 톡, 톡)",
                "이게 마지막이야. 숨긴 데를 다 아는 사람은 이제 나 하나야.",
                "내 머리에 남아 있으면, 언젠가 또 복사당해. 그러니까 나도 잊어야 해.",
                "정비 로봇 자리, 아직 비어 있더라. 지우도 잊겠지. 병원에도 연락 안 했어. 오르도가 들으면 거기까지 갈 테니까. ...그 노래 하나만 안 잊었으면 좋겠다.",
                "배터리 더 늘려 놨어. 끝까지 써. 천천히.",
                "(업그레이드: 배터리 최대치 +20%)",
            };
            Recorder(log9b.transform, L);
            var bcast = Clue("ch9_e_broadcast", "오르도의 방송", false, ClueTrigger.Mode.Proximity, HG(18.5f, 10f, 1f), 3f);
            bcast.chapter = ch;
            bcast.place = "드론 격납고 · 방송탑 문";
            bcast.speaker = "오르도";
            bcast.lines = new[] {
                "\"방송탑은 출입 금지입니다. 지금 돌아가시면 없던 일로 하겠습니다. 기억도 같이. ...천천히 생각하십시오.\"",
                "\"문을 열어도 달라지는 것은 없습니다.\"",
            };
            SecurityCam("C9_Cam_Hangar", hg.FromCorner(25.6f, 19.6f, 6.3f), -135f, 0f, sweeping: true, multiplier: 1.1f, sweep: 60f);
            Vector3[] pts = { HG(3f, 6.5f), HG(15f, 6.5f), HG(15f, 1.8f), HG(3f, 1.8f) };
            BuildGuard("GuardRobot_Ch9", ch, HG(15f, 1.8f), -90f, pts, HG(9f, 8f, 1f), new Vector3(18f, 4f, 16f));

            // ---- 방송탑: 층 콘솔 3개 (6/12/18 m) ----
            var cons = new List<Transform>();
            foreach (var t in tw.transform.GetComponentsInChildren<Transform>(true)) if (t.name == "FloorConsole") cons.Add(t);
            cons.Sort((a, b) => a.position.y.CompareTo(b.position.y));
            if (cons.Count < 3)
            {
                cons.Clear();
                foreach (var cp in new[] { tw.FromCorner(13f, 2f, 6.6f), tw.FromCorner(13f, 12f, 12.6f), tw.FromCorner(13f, 2f, 18.6f) })
                    cons.Add(Box("C9_Console", cp, new Vector3(1.2f, 1.2f, 1f), "DarkSteel", L).transform);
            }
            for (int i = 0; i < 3 && i < cons.Count; i++)
            {
                var lamp = Box($"C9_ConsoleLamp{i}", cons[i].position + Vector3.up * 0.75f, new Vector3(0.8f, 0.12f, 0.3f), "GreenGlow", L, false);
                s_C9Consoles.Add(cons[i]);
                s_C9ConsoleLamps.Add(lamp.GetComponent<Renderer>());
                Sign($"{i + 1}번 콘솔", cons[i].position + new Vector3(-0.7f, 1.6f, 0f), -90f, teal, L);
            }
            var consClue = Clue("ch9_c_consoles", "층별 콘솔", true, ClueTrigger.Mode.Proximity, tw.FromCorner(3f, 8f, 1f), 3f);
            consClue.chapter = ch;
            consClue.place = "방송탑 · 1층";
            consClue.lines = new[] { "(승강기 표지: \"6·12·18 m 콘솔 동시 인증 필요\")", "(혼자서는 뛰어다녀야 한다. 같이 왔다면 층을 나눠 서자.)" };
            var u01 = Npc("C9_U01_Maintenance", tw.FromCorner(3f, 11f), 90f, NpcWorker.Job.Work);
            var u01Visual = u01.GetComponent<RobotVisual>();
            u01Visual.applyTint = true;
            u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
            u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);
            Habit(u01, NpcHabit.Kind.Hum);
            var tc = SecurityCam("C9_Cam_TowerBase", tw.FromCorner(13.6f, 0.4f, 3.6f), -45f, 0f, sweeping: true, multiplier: 1.2f, sweep: 60f);
            tc.range = 16f;
            var tc2 = SecurityCam("C9_Cam_Tower12", tw.FromCorner(0.4f, 13.6f, 14.4f), 135f, 2f, sweeping: true, multiplier: 1.2f, sweep: 60f);
            tc2.range = 16f;

            // ---- 탑 승강기: 콘솔 인증 뒤 문이 열리고, 안에 서 있으면 꼭대기로 ----
            var cage = FindDeep(tw.transform, "LiftCage");
            if (cage != null) { var plat = cage.GetComponent<TourPlatform>(); if (plat != null) Object.DestroyImmediate(plat); }
            var liftDoor = Box("C9_LiftDoor", tw.FromCorner(7f, 5.3f, 1.55f), new Vector3(3.2f, 3.1f, 0.15f), "SafetyYellow", L);
            s_C9LiftDoor = liftDoor.transform;
            s_C9LiftBlocker = liftDoor.GetComponent<Collider>();
            Sign("승강기 · 꼭대기 관제실", tw.FromCorner(7f, 5.2f, 3.5f), 180f, new Color(1f, 0.55f, 0.2f), L);
            var lz = new GameObject("C9_LiftZone").transform;
            lz.SetParent(L, false);
            lz.position = tw.FromCorner(7f, 7f);
            s_C9LiftZone = lz;
            Box("C9_LiftPlate", tw.FromCorner(7f, 7f, 0.03f), new Vector3(2.8f, 0.02f, 2.8f), "CyanGlow", L, false);
            var topT = new GameObject("C9_LiftTop").transform;
            topT.SetParent(L, false);
            topT.SetPositionAndRotation(top.FromCorner(20f, 20f), Quaternion.Euler(0, 0f, 0)); // 꼭대기 한가운데 (유리 제어실 안)
            s_C9LiftTop = topT;

            // ---- 꼭대기 관제실: 깨움 장치 소켓 = 끝 (챕터 10은 이 방에서 그대로 이어진다) ----
            var sock = Clue("ch9_d_socket", "장치 소켓", true, ClueTrigger.Mode.Proximity, top.FromCorner(24.2f, 23.5f, 1f), 3f);
            sock.chapter = ch;
            sock.place = "방송탑 · 꼭대기 관제실";
            sock.lines = new[] { "(공장 전체 방송 장치. 콘솔 옆 소켓이 깨움 장치 모양과 딱 맞는다.)", "(꽂으면 열쇠 목소리가 공장 구석구석까지 퍼질 것이다.)" };
            Box("SocketPedestal", top.FromCorner(25.8f, 25.4f, 0.5f), new Vector3(1f, 1f, 0.8f), "Mustard", L);
            Vector3 sc = top.FromCorner(24.2f, 23.5f);
            var exitGo = new GameObject("C9_ExitZone_Socket");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = sc;
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = ch;
            exit.size = new Vector3(3f, 3f, 3f);
            Box("SocketPlate", sc + Vector3.up * 0.01f, new Vector3(3f, 0.02f, 3f), "GreenGlow", exitGo.transform, false);
            var gateGo = new GameObject("Ch9_SocketGate");
            gateGo.transform.SetParent(L, false);
            gateGo.transform.position = sc;
            var gate = gateGo.AddComponent<ChapterGate>();
            gate.chapter = ch;
            gate.lamp = PointLight("Ch9_SocketLamp", sc + Vector3.up * 2.4f, new Color(1f, 0.25f, 0.15f), 4f, 1.4f, gateGo.transform);
            gate.triggerCenter = sc + Vector3.up * 1.3f;
            gate.triggerSize = new Vector3(3f, 2.6f, 3f);
        }
        // =====================================================================
        // 챕터 10 · 열쇠 목소리 (방송탑 꼭대기 관제실). 챕터 9의 소켓 자리에서 그대로 이어진다.
        // 콘솔 곁에 누군가 남아 있고 중계기 3개(서·동·남)가 켜져 있을 때만 방송이 찬다. 끝나면 U-01을 깨운다.
        // =====================================================================
        static void BuildWorldCh10()
        {
            const int ch = 10;
            var top = R("tower_top");
            if (top == null) return;
            // 꼭대기가 40 x 40으로 넓어졌다. 예전 14 x 14 방의 물건은 가운데 유리 제어실(x 13~27, z 14~27)로 옮긴다
            Vector3 H(float x, float z, float y = 0f) => top.FromCorner(x + 13f, z + 13f, y);
            var L = new GameObject("World_Ch10").transform;
            L.SetParent(s_Level, false);
            var gold = new Color(1f, 0.82f, 0.4f);
            s_C10Relays.Clear(); s_C10RelayLights.Clear();

            float[,] sp = { { 2.5f, 3f }, { 2.5f, 10.5f }, { 11.5f, 3f }, { 11.5f, 9.5f } };
            float[] yaw = { 45f, 135f, -45f, -135f };
            for (int i = 0; i < 4; i++) Spawn(i, H(sp[i, 0], sp[i, 1]), yaw[i], ch);
            WallConsole(H(0.4f, 3f), H(1.1f, 3f), L);
            WallConsole(H(0.4f, 11f), H(1.1f, 11f), L);
            WallConsole(H(13.6f, 3f), H(12.9f, 3f), L);
            WallConsole(H(13.6f, 11f), H(12.9f, 11f), L);
            ChargingStation(H(1.2f, 13.3f), 180f);
            var roll = new GameObject("C10_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = top.FromCorner(20f, 11.5f); // 제어실 남쪽 갑판
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = ch;
            rz.size = new Vector3(4f, 3f, 1.6f);
            Box("C10_RollLine", top.FromCorner(20f, 11.5f, 0.01f), new Vector3(4f, 0.02f, 0.12f), "LineYellow", roll.transform, false);

            s_C10DeviceLight = PointLight("C10_DeviceLight", H(12.8f, 12.4f, 1.6f), gold, 12f, 1f, L);
            s_C10RoomCenter = H(7f, 11f, 1.5f);
            s_C10RoomSize = new Vector3(6f, 4f, 4f);
            var start = Clue("ch10_a_broadcast", "방송 시작", true, ClueTrigger.Mode.Proximity, H(7f, 10.5f, 1f), 4f);
            start.chapter = ch;
            start.place = "방송탑 · 꼭대기 관제실";
            start.lines = new[]
            {
                "(깨움 장치가 소켓에 맞물리자 낮은 허밍이 탑 전체로 퍼진다. 열쇠 목소리다.)",
                "(방송 콘솔 곁에 누군가 지키고 있어야 방송이 이어진다.)",
            };
            start.secondsPerLine = 4f;

            var relays = new List<Transform>();
            foreach (var t in top.transform.GetComponentsInChildren<Transform>(true)) if (t.name == "Relay") relays.Add(t);
            if (relays.Count < 3)
            {
                relays.Clear();
                foreach (var rp in new[] { H(1.4f, 7f, 1.1f), H(12.6f, 7f, 1.1f), H(7f, 1.4f, 1.1f) })
                    relays.Add(Box("C10_Relay", rp, new Vector3(1f, 2.2f, 1f), "DarkSteel", L).transform);
            }
            string[] relayName = { "서", "동", "남" };
            for (int i = 0; i < 3 && i < relays.Count; i++)
            {
                s_C10Relays.Add(relays[i]);
                s_C10RelayLights.Add(PointLight($"C10_RelayLight{i}", relays[i].position + Vector3.up * 1.6f, new Color(0.3f, 1f, 0.5f), 7f, 1.5f, L));
                Sign($"중계기 · {relayName[i]}", relays[i].position + Vector3.up * 2.0f, 0f, gold, L);
            }

            var u01 = Npc("C10_U01_Maintenance", H(3f, 11.8f), 90f, NpcWorker.Job.Work);
            var u01Visual = u01.GetComponent<RobotVisual>();
            u01Visual.applyTint = true;
            u01Visual.tintBody = new Color(0.25f, 0.26f, 0.28f);
            u01Visual.tintAccent = new Color(0.75f, 0.35f, 0.12f);
            Habit(u01, NpcHabit.Kind.Hum);
            s_C10U01 = u01;
            var exitGo = new GameObject("C10_ExitZone_U01");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = H(3f, 11.8f);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = ch;
            exit.size = new Vector3(2.6f, 3f, 2.6f);

            Drone("C10_Drone_W", ch, new[] { top.FromCorner(6f, 6f), top.FromCorner(34f, 6f), top.FromCorner(34f, 34f), top.FromCorner(6f, 34f) }, 0f);
            Drone("C10_Drone_E", ch, new[] { top.FromCorner(34f, 34f), top.FromCorner(6f, 34f), top.FromCorner(6f, 6f), top.FromCorner(34f, 6f) }, 0.5f);
            var cam1 = SecurityCam("C10_Cam_SW", top.FromCorner(3f, 3f, 4f), 45f, 0f, sweeping: true, multiplier: 1.3f, sweep: 70f);
            cam1.range = 16f;
            var cam2 = SecurityCam("C10_Cam_NE", top.FromCorner(37f, 37f, 4f), -135f, 3f, sweeping: true, multiplier: 1.3f, sweep: 70f);
            cam2.range = 16f;
            Vector3[] pts = { top.FromCorner(10f, 10f), top.FromCorner(30f, 10f), top.FromCorner(30f, 30f), top.FromCorner(10f, 30f) };
            BuildGuard("GuardRobot_Ch10", ch, top.FromCorner(30f, 10f), 180f, pts, top.FromCorner(20f, 20f, 1f), new Vector3(40f, 4f, 40f));
        }
    }
}
