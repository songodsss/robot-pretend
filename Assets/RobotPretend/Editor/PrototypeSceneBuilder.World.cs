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
        const int ConnectedChapters = 4;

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
            if (factory != null) ArtPass.AutoDress(factory, null, ArtPass.ActStyle(1), Mat, "rooms"); // 팩 판 (Art/Packs가 있을 때만)

            BuildWorldCh1();
            BuildWorldCh2();
            BuildWorldCh3();
            BuildWorldCh4();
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
            foreach (float x in new[] { 6.5f, 11.6f })
                for (float z = 13.7f; z <= 27.0f; z += 3.3f) { sleep.Add(pods.FromCorner(x, z, 0.1f)); sYaw.Add(90f); sWalk.Add(0f); }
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
            SecurityCam("Camera_B_Dorm", pods.FromCorner(23.6f, 0.4f, 5.3f), -45f, 2f, sweeping: true, multiplier: 1f, sweep: 90f);
            SecurityCam("Camera_C_Supply", sup.FromCorner(2.6f, 12.7f, 4.3f), 135f, 0f, sweeping: true, multiplier: 1f, sweep: 70f);

            // ---- 튜토리얼 거울: 조립홀 서쪽 벽 (거울은 +X 쪽을 본다) ----
            BuildMirror(asm.FromCorner(0.35f, 10.5f), L);

            // ---- 점호 대기선 + 스캔 빔: 조립홀 북쪽 빈터 ----
            var roll = new GameObject("RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = asm.FromCorner(14f, 21.2f);
            roll.AddComponent<RollCallZone>();
            Box("RollCallLine_N", asm.FromCorner(14f, 22.8f, 0.01f), new Vector3(22f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            Box("RollCallLine_S", asm.FromCorner(14f, 19.6f, 0.01f), new Vector3(22f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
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
            MakePart("Part_GearBundle", "기어 뭉치", false, asm.FromCorner(26.4f, 27.4f), PartShape.Gear);
            MakePart("Part_CopperCoil", "구리 코일", false, sup.FromCorner(1.2f, 2.0f), PartShape.Coil);
            MakePart("Part_BigBattery", "대형 배터리", true, pods.FromCorner(19f, 2.2f), PartShape.Battery);

            // ---- 탈출 장치 조립대: 보급실 동쪽 ----
            var exitGo = new GameObject("ExitZone_AssemblyBay");
            exitGo.transform.SetParent(L, false);
            exitGo.transform.position = sup.FromCorner(13f, 6.5f);
            exitGo.transform.rotation = Quaternion.Euler(0, -90f, 0);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.size = new Vector3(3.4f, 3f, 3.4f);
            Box("AssemblyPlate", sup.FromCorner(13f, 6.5f, 0.01f), new Vector3(3.4f, 0.02f, 3.4f), "GreenGlow", exitGo.transform, false);
            Box("AssemblyFrame", sup.FromCorner(15.6f, 6.5f, 1.5f), new Vector3(0.2f, 3f, 3.4f), "DarkSteel", exitGo.transform);
            Sign("탈출 장치 조립대", sup.FromCorner(15.4f, 6.5f, 2.6f), -90f, new Color(0.2f, 0.9f, 0.4f), exitGo.transform);

            // ---- 계단실 문 (1층 복도 서쪽 끝): 조립이 끝나면 열린다. 계단실 안으로 들어가면 챕터 1 끝 ----
            // 계단실 1층 문은 동쪽 벽 (계단실 안쪽 좌표 x 4.4~4.7, z 0.1~2.3, 1층 = 안쪽 y 14)
            Gate("Ch1_StairGate", 1, core.FromCorner(4.55f, 1.2f, 15.5f), new Vector3(0.25f, 3f, 2.3f),
                core.FromCorner(2.2f, 1.2f, 15.2f), new Vector3(3.6f, 2.6f, 2.2f), "계단실 · 잠김", -90f, L);
            Sign("← 계단실", hall != null ? hall.FromCorner(6f, 3.6f, 2.6f) : core.FromCorner(6f, 1.2f, 16f), 180f, new Color(0.15f, 0.15f, 0.15f), L);

            // ---- 음성 기록 #1 (질주): 보급실 기름 카운터 위 ----
            var logGo = new GameObject("VoiceLog_01");
            logGo.transform.SetParent(L, false);
            logGo.transform.position = sup.FromCorner(12.6f, 11.9f, 1.05f);
            logGo.AddComponent<VoiceLog>().unlocks = Ability.Run;
            WorldVoiceRecorder(logGo.transform, logGo.transform.position, false);

            // ---- 수용 케이지: 지하 2층 인간 수용소의 재세뇌 칸 (첫 번째 바닥판) ----
            var cage = R("cage");
            if (cage != null)
            {
                // 1막 (챕터 1~3)은 이 칸 하나를 같이 쓴다
                BuildCage(L, cage.FromCorner(14.5f, 2.2f) - new Vector3(-12.525f, 0f, 8.225f), 1);
                foreach (var cell in L.GetComponentsInChildren<HoldingCell>()) cell.toChapter = 3;
            }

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

        static void BuildWorldCh1Clues(Transform L, RoomAnchor asm, RoomAnchor pods, RoomAnchor sup)
        {
            var memo = Clue("ch1_a_memo", "작업대 밑 메모", false, ClueTrigger.Mode.Interact, asm.FromCorner(12f, 3.2f, 0.3f), 1.6f);
            memo.place = "조립홀 · 1번 라인 작업대 아래";
            memo.lines = new[] { "(작업대 밑에 손톱으로 새긴 글씨)", "\"조이고, 풀고, 조이고. Q, E, Q. 박자를 놓치면 카메라가 본다.\"" };
            Box("Memo", asm.FromCorner(12f, 3.1f, 0.02f), new Vector3(0.28f, 0.01f, 0.2f), "OffWhite", memo.transform, false);

            var murmur = Clue("ch1_b_murmur", "옆 로봇의 중얼거림", false, ClueTrigger.Mode.Proximity, asm.FromCorner(16.6f, 7.6f, 1.4f), 3f);
            murmur.speaker = "옆 작업 로봇";
            murmur.place = "조립홀 · 1번 라인 북쪽 작업대";
            murmur.sound = ClueTrigger.Sound.Murmur;
            murmur.lines = new[] { "작업 효율 98%... 작업 효율 98%...", "...민지야.", "...작업 효율 98%. 오르도께 감사를." };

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

            var vent = Clue("ch1_d_vent", "환기구의 긁힌 자국", false, ClueTrigger.Mode.Look, sup.FromCorner(14.4f, 10.4f, 0.08f), 1f);
            vent.place = "보급실 · 바닥 환기구";
            vent.lookDistance = 6f;
            vent.lookAngle = 12f;
            vent.lookSeconds = 3f;
            vent.lines = new[] { "(환기구 덮개에 긁힌 자국 세 줄. 안쪽에서 긁은 것 같다.)" };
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
            b1.lines = new[] { "(톡, 톡, 톡)", "여기까지 찾아왔구나. 배터리 제한도 조금 풀어 둘게.", "오래 버텨. ...기다리는 사람이 있잖아." };
            Recorder(b1.transform, L);

            var log2 = Clue("ch1_f_log2", "음성 기록 #2", true, ClueTrigger.Mode.Interact, pods.FromCorner(22.6f, 28.6f, 0.95f), 1.8f);
            log2.place = "충전 숙소 · 북동쪽 구석";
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
            Box("Log2_Stand", pods.FromCorner(22.6f, 28.6f, 0.4f), new Vector3(0.7f, 0.8f, 0.6f), "Mustard", log2.transform);
            Recorder(log2.transform, L);

            var stock = Clue("ch1_g_stock", "재고 단말기", true, ClueTrigger.Mode.Interact, sup.FromCorner(0.5f, 6.5f, 1.2f), 1.9f);
            stock.speaker = "재고 단말기";
            stock.place = "보급실 · 서쪽 벽";
            stock.lines = new[]
            {
                "구리 코일 12 · 기어 40 · 대형 배터리 3",
                "대형 배터리 1개: '분실' 처리. 마지막 위치 = 충전 숙소 남쪽 충전기 옆.",
                "기어 뭉치 1개: 조립홀 북동쪽 상자 더미로 반출.",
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

            // ---- 일하는 로봇 ----
            Npc("C2_NPC_Sorter_1", st.FromCorner(16f, 13.6f), 0f, NpcWorker.Job.Work);
            var tapNpc = Npc("C2_NPC_Sorter_2", st.FromCorner(8f, 2.2f + 1.0f), 180f, NpcWorker.Job.Work);
            var tap = Habit(tapNpc, NpcHabit.Kind.Tap, "ch2_d_tap", "손가락으로 박자를 치는 로봇");
            tap.chapter = 2;
            tap.place = "부품 보관실 · 분류대";
            tap.lines = new[]
            {
                "(분류대 위를 손가락으로 톡톡 친다. 피아노 치듯이.)",
                "(분류대에 긁힌 글자: '목요일 7시 학원. 지각하면 혼남.')",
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
            SecurityCam("C2_Camera_Storage_Fixed", st.FromCorner(0.4f, 0.4f, 5.3f), 45f, 0f, sweeping: false);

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
            Box("DockPlate", st.FromCorner(18f, 11f, 0.01f), new Vector3(3.2f, 0.02f, 3.2f), "GreenGlow", exitGo.transform, false);
            Box("DockFrame_Top", st.FromCorner(18f, 11f, 3.1f), new Vector3(3.4f, 0.2f, 3.4f), "SafetyYellow", exitGo.transform, false);
            Sign("화물 적재대 · 화물 승강기행", st.FromCorner(19.85f, 11f, 2.6f), -90f, new Color(0.2f, 0.9f, 0.4f), exitGo.transform);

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
                "보관실까지 왔구나. 여긴 사람 손이 닿지 않는 높이에 부품을 쌓아 둬.",
                "다리 제한을 하나 더 풀게. 이제 높이 뛸 수 있어.",
                "아래층 도장 안개가 뿜어질 때는 카메라가 앞을 못 봐. 그때 움직여.",
                "...그리고 정비 로봇을 조심해. 아니, 조심하지 않아도 돼. 그 애는... 아무것도 못 해.",
            };
            WorldVoiceRecorder(logGo.transform, logGo.transform.position, true);

            // ---- 단서 ----
            var label = Clue("ch2_a_label", "선반의 폐기 라벨", true, ClueTrigger.Mode.Interact, st.FromCorner(11.7f, 8f, 1.2f), 1.8f);
            label.chapter = 2;
            label.place = "부품 보관실 · 가운데 선반";
            label.lines = new[]
            {
                "(상자 라벨) \"U-07 개조 전 소지품 · 폐기 예정\"",
                "(안에는 사원증 반쪽. 이름 칸은 긁혀 있고, 얼굴 사진만 남아 있다.)",
            };
            Box("LabelBox", st.FromCorner(11.7f, 8f, 1.05f), new Vector3(0.6f, 0.4f, 0.4f), "OffWhite", label.transform, false);

            var hand = Clue("ch2_b_handprint", "도장 부스 벽의 손자국", false, ClueTrigger.Mode.Look, paint.FromCorner(19.95f, 10f, 1.4f), 1f);
            hand.chapter = 2;
            hand.place = "도장 부스 · 동쪽 벽";
            hand.lookDistance = 7f;
            hand.lookAngle = 12f;
            hand.lookSeconds = 2.5f;
            hand.lines = new[] { "(도장 안개에 찍힌 사람 손바닥 자국. 로봇 손은 이렇게 생기지 않았다.)" };
            Box("Handprint", paint.FromCorner(19.97f, 10f, 1.4f), new Vector3(0.02f, 0.22f, 0.16f), "PaintBurnt", hand.transform, false);

            var knock = Clue("ch2_c_u01", "정비 로봇의 버릇", true, ClueTrigger.Mode.Proximity, st.FromCorner(8f, 12.6f, 1f), 4.5f);
            knock.chapter = 2;
            knock.place = "부품 보관실 · 북쪽 선반 앞";
            knock.requireStill = true;
            knock.stillSeconds = 1.5f;
            knock.sound = ClueTrigger.Sound.Knocks;
            knock.lines = new[]
            {
                "(정비 로봇 U-01이 지나가다 멈춰서 벽을 두드린다. 톡, 톡, 톡.)",
                "(음성 기록 앞에서 들리던 바로 그 박자다.)",
            };

            // ---- 부품 3개: 높은 상자 위(높이 뛰기) · 도장 부스 북동쪽 구석 · 보관실 문 안쪽(무거움) ----
            MakePart("C2_Part_Servo", "서보 모터", false, st.FromCorner(10f, 8f, 2.0f), PartShape.Gear, 2);
            MakePart("C2_Part_Nozzle", "정밀 노즐", false, paint.FromCorner(18.6f, 12.6f), PartShape.Coil, 2);
            MakePart("C2_Part_Fan", "냉각 팬", true, st.FromCorner(12f, 3.2f), PartShape.Battery, 2);

            // ---- 점호 대기선 + 스캔 빔: 3층 복도 (보관실 문 서쪽) ----
            if (hall3 != null)
            {
                var roll = new GameObject("C2_RollCallZone");
                roll.transform.SetParent(L, false);
                roll.transform.position = hall3.FromCorner(34f, 2f);
                var rz = roll.AddComponent<RollCallZone>();
                rz.chapter = 2;
                rz.size = new Vector3(16f, 3f, 2.4f);
                Box("C2_RollLine_N", hall3.FromCorner(34f, 3.2f, 0.01f), new Vector3(16f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
                Box("C2_RollLine_S", hall3.FromCorner(34f, 0.8f, 0.01f), new Vector3(16f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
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
                st.FromCorner(8f, 12.5f), st.FromCorner(17f, 13.2f), st.FromCorner(15f, 4f), st.FromCorner(15f, -2.2f),
            };
            BuildGuard("GuardRobot_Ch2", 2, st.FromCorner(17.5f, 1.5f), 180f, pts, st.FromCorner(6f, 6f, 1f), new Vector3(40f, 8f, 26f));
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

            Npc("C3_NPC_1", cw.FromCorner(5f, 3.6f), 0f, NpcWorker.Job.Work);
            var skyNpc = Npc("C3_NPC_2", cw.FromCorner(8f, 3.6f), 0f, NpcWorker.Job.Work);
            Npc("C3_NPC_3", cw.FromCorner(13f, 2.2f), 0f, NpcWorker.Job.Work);
            Npc("C3_NPC_4", cw.FromCorner(16f, 2.2f), 0f, NpcWorker.Job.Work);
            var sky = Habit(skyNpc, NpcHabit.Kind.SkyLook, "ch3_d_sky", "천장을 올려다보는 로봇");
            sky.chapter = ch;
            sky.place = "감독관 캣워크 · 바닥 작업대";
            sky.lines = new[]
            {
                "(작업하다 말고 천장을 한참 올려다본다. 천장 너머 하늘을 보는 것 같다.)",
                "(어깨 장갑에 지워지지 않은 공군 부대 마크가 남아 있다.)",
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

            SecurityCam("C3_Cam_SW", cw.FromCorner(0.4f, 0.4f, 6.3f), 45f, 0f, sweeping: true, multiplier: 1f, sweep: 70f);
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
                "여기까지 잘 찾아왔어. 감독관들은 위를 안 봐. 카메라도 아래만 보지.",
                "다리 제한을 마지막으로 풀게. 달리다가 뛰어 봐. 천장까지 닿을 거야.",
                "높은 선반 위로 다니면 감시가 없어. 내가... 예전에 쓰던 길이야.",
                "여기까지 왔으면 이제 기지로 내려가. 다음은 더 어두운 곳이야.",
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
            Box("ReleasePlate", cw.FromCorner(18.6f, 1.6f, 0.01f), new Vector3(2.6f, 0.02f, 2.6f), "GreenGlow", exitGo.transform, false);
            Box("ReleasePanel", cw.FromCorner(19.8f, 1.6f, 1.1f), new Vector3(0.3f, 1.4f, 1.2f), "DarkSteel", exitGo.transform);
            Sign("비상 통로 해제 장치 · B1", cw.FromCorner(19.85f, 1.6f, 2.4f), -90f, new Color(0.2f, 0.9f, 0.4f), exitGo.transform);

            // ---- 배관 통로 문 (냉각수 처리장 동쪽 벽 → 숨은 기지) ----
            var crawl = R("crawl_hideout");
            if (cool != null && crawl != null)
                Gate("Ch3_CrawlGate", ch, cool.FromCorner(20.15f, 8.0f, 1.1f), new Vector3(0.3f, 2.2f, 1.6f),
                    crawl.FromCorner(4.7f, 0.8f, 1.0f), new Vector3(5f, 2f, 1.4f), "배관 통로 · 잠김", -90f, L);

            // ---- 단서 ----
            var book = Clue("ch3_a_logbook", "감독관 단말기의 정비 일지", true, ClueTrigger.Mode.Interact, cw.FromCorner(7.4f, 14.5f, 3.9f), 1.8f);
            book.chapter = ch;
            book.speaker = "감독관 단말기";
            book.place = "감독관 부스 · 북쪽 캣워크";
            book.lines = new[]
            {
                "정비 로봇 U-01 · 이상 행동 기록",
                "연구실 앞에서 이유 없이 정지: 23회. 벽 두드림(3회 반복): 41회.",
                "판정: 무해한 잔여 습관. 조치 불필요. — 오르도",
            };

            var name = Clue("ch3_b_name", "선반에 새긴 이름", false, ClueTrigger.Mode.Look, cw.FromCorner(19.2f, 5.2f, 5.41f), 1f);
            name.chapter = ch;
            name.place = "동쪽 벽 · 배관 점검 선반 위";
            name.lookDistance = 3f;
            name.lookAngle = 15f;
            name.lookSeconds = 2f;
            name.lines = new[] { "(선반 위에 공구로 긁어 쓴 글자: \"서진, 여기 있었음\". 아주 오래전 자국이다.)" };
            Box("Engraving", cw.FromCorner(19.2f, 5.2f, 5.405f), new Vector3(0.6f, 0.01f, 0.18f), "BlackRubber", name.transform, false);

            var hum = Clue("ch3_c_hum", "U-01의 콧노래", true, ClueTrigger.Mode.Proximity, cw.FromCorner(7f, 13f, 3.5f), 3.5f);
            hum.chapter = ch;
            hum.place = "북쪽 캣워크";
            hum.sound = ClueTrigger.Sound.Murmur;
            hum.requireStill = true;
            hum.stillSeconds = 1f;
            hum.lines = new[]
            {
                "(U-01이 지나가며 낮게 흥얼거린다.)",
                "(음성 기록이 끝날 때마다 뒤에서 들리던 멜로디와 똑같다.)",
            };

            // ---- 부품: 높은 선반(슈퍼점프) · 감독관 책상 · 바닥 동쪽(무거움) ----
            MakePart("C3_Part_Relay", "오르도 중계 칩", false, cw.FromCorner(19.0f, 6.8f, 5.4f), PartShape.Gear, ch);
            MakePart("C3_Part_Key", "감독관 열쇠 모듈", false, cw.FromCorner(4.6f, 14.8f, 3.72f), PartShape.Coil, ch);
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
                Box("C3_RollLine_N", hall2.FromCorner(24f, 3.2f, 0.01f), new Vector3(14f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
                Box("C3_RollLine_S", hall2.FromCorner(24f, 0.8f, 0.01f), new Vector3(14f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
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
            exitGo.transform.rotation = Quaternion.Euler(0, 90f, 0);
            var exit = exitGo.AddComponent<ExitZone>();
            exit.chapter = ch;
            exit.size = new Vector3(3f, 3f, 3f);
            Box("DockPlate", wh.FromCorner(26.2f, 10f, 0.01f), new Vector3(3f, 0.02f, 3f), "GreenGlow", exitGo.transform, false);
            Box("DockFrame_Top", wh.FromCorner(26.2f, 10f, 3.2f), new Vector3(3.2f, 0.2f, 3.2f), "SafetyYellow", exitGo.transform, false);
            Sign("화물 적재대 · 화물 승강기행", wh.FromCorner(27.9f, 10f, 3.8f), -90f, new Color(0.2f, 0.9f, 0.4f), exitGo.transform);

            // ---- 3층 오르도 관제실 문: 적재가 끝나면 열린다. 관제실에 들어가면 챕터 4 끝 ----
            if (ctrl != null)
                Gate("Ch4_ControlGate", ch, ctrl.FromCorner(15f, -0.15f, 1.5f), new Vector3(2.4f, 3f, 0.3f),
                    ctrl.FromCorner(15f, 2.2f, 1.3f), new Vector3(3f, 2.6f, 2.4f), "오르도 관제실 · 출입 통제", 180f, L);

            // ---- 재세뇌실 (2막): 지하 2층 수용소의 두 번째 칸. 120초 안에 동료가 구해야 한다 ----
            var cage = R("cage");
            if (cage != null)
            {
                var cellRoot = new GameObject("Ch4_CellRoot").transform;
                cellRoot.SetParent(L, false);
                BuildCage(cellRoot, cage.FromCorner(20.5f, 2.2f) - new Vector3(-12.525f, 0f, 8.225f), ch);
                foreach (var cell in cellRoot.GetComponentsInChildren<HoldingCell>()) cell.reformatSeconds = 120f;
            }

            // ---- 부품: 크레인 통로 가운데 발판 · 남쪽 선반 꼭대기 · 창고 가운데 바닥(무거움) ----
            if (crane != null) MakePart("C4_Part_Chip", "운송 기록 칩", false, crane.FromCorner(14f, 10f, 0f), PartShape.Gear, ch);
            MakePart("C4_Part_Motor", "드론 레일 모터", false, wh.FromCorner(11f, 4.5f, 3.35f), PartShape.Coil, ch);
            MakePart("C4_Part_Cell", "대형 축전지", true, wh.FromCorner(16f, 9.8f), PartShape.Battery, ch);

            // ---- 경비 로봇: 지게차 길과 동쪽 통로 ----
            Vector3[] pts = { wh.FromCorner(1.5f, 2.2f), wh.FromCorner(20f, 2.2f), wh.FromCorner(27f, 12.5f), wh.FromCorner(13.5f, 12.5f), wh.FromCorner(13.5f, 2.2f) };
            BuildGuard("GuardRobot_Ch4", ch, wh.FromCorner(26f, 14f), -90f, pts, wh.FromCorner(14f, 10f, 1f), new Vector3(30f, 8f, 22f));

            // ---- 점호 대기선 + 스캔 빔: 마당 가운데 ----
            var roll = new GameObject("C4_RollCallZone");
            roll.transform.SetParent(L, false);
            roll.transform.position = yard.FromCorner(8f, 11.6f);
            var rz = roll.AddComponent<RollCallZone>();
            rz.chapter = ch;
            rz.size = new Vector3(10f, 3f, 2.4f);
            Box("C4_RollLine_N", yard.FromCorner(8f, 12.8f, 0.01f), new Vector3(10f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
            Box("C4_RollLine_S", yard.FromCorner(8f, 10.4f, 0.01f), new Vector3(10f, 0.02f, 0.12f), "SafetyYellow", roll.transform, false);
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
            yc.lines = new[] { "(탐조등 사이를 빠져나와 하역장 안으로 들어왔다.)", "(창고 안 공기는 기름 냄새와 주황 불빛뿐이다.)" };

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
            };
            Box("Poster", yard.FromCorner(10f, 23.92f, 1.8f), new Vector3(1.1f, 1.4f, 0.02f), "OffWhite", poster.transform, false);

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
                    "크레인 위까지 왔네. 착지할 때 쿵 소리가 나지? 무릎 완충 설정을 바꿔 뒀어.",
                    "이제 높은 데서 내려와도 조용할 거야. 배터리도 덜 써.",
                };
                Recorder(log4c.transform, L);
            }

            var term = Clue("ch4_d_terminal", "운송 기록 단말기", true, ClueTrigger.Mode.Interact, wh.FromCorner(14f, 0.35f, 1.2f), 1.8f);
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
            Box("Terminal", wh.FromCorner(14f, 0.3f, 1.0f), new Vector3(0.9f, 2f, 0.5f), "DarkSteel", term.transform);
            Box("TerminalScreen", wh.FromCorner(14f, 0.57f, 1.4f), new Vector3(0.7f, 0.5f, 0.03f), "CyanGlow", term.transform, false);

            var crate = Clue("ch4_e_crate", "빈 상자 R-7", true, ClueTrigger.Mode.Look, wh.FromCorner(15f, 11f, 0.5f), 1f);
            crate.chapter = ch;
            crate.place = "물류 창고 · 북쪽 통로";
            crate.lookDistance = 5f;
            crate.lookAngle = 14f;
            crate.lookSeconds = 2f;
            crate.lines = new[] { "(뚜껑이 뜯긴 빈 상자. 라벨: R-7 · 한서진 연구실.)", "(자료는 이미 옮겨졌다. 재세뇌실을 거쳐서.)" };
            Box("CrateR7", wh.FromCorner(15f, 11f, 0.4f), new Vector3(1f, 0.8f, 0.8f), "Mustard", crate.transform);

            var conf = Clue("ch4_f_confiscated", "압수품 선반", false, ClueTrigger.Mode.Interact, wh.FromCorner(25f, 18.1f, 3.9f), 1.8f);
            conf.chapter = ch;
            conf.place = "물류 창고 · 북동쪽 발판 압수품 선반";
            conf.speaker = "한서진";
            conf.sound = ClueTrigger.Sound.Recorder;
            conf.interactVerb = "상자 조사";
            conf.lines = new[]
            {
                "(운동화, 휴대폰, 머리끈, 아이 그림... 변환 전에 압수한 물건들이다.)",
                "(맨 아래 상자에 녹음기. 숨은 기록 4-B.)",
                "여기 있는 물건 주인들, 전부 아직 이 공장 안에 있어. 몸만 바뀌었을 뿐이야.",
            };
            Sign("압수품", wh.FromCorner(25f, 19.3f, 5.0f), 180f, new Color(1f, 0.6f, 0.2f), conf.transform);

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
    }
}
