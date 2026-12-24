using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 로봇 무리의 하루 동선 (설계 문서 "로봇 동선과 방별 할 일", 1막 생산동).
    /// 12분 시간표(WorkSchedule)를 따라 값싼 로봇 무리(CrowdRobots)가 방을 옮겨 다닌다.
    /// - 조립 블록 2 끝 무렵: 동쪽 문에 가까운 작업 로봇 절반이 충전하러 숙소로 간다 (조립홀 동쪽이 빈다)
    /// - 충전 시간: 그 로봇들이 숙소 가운데 칸에서 충전하다가, 점호 전에 조립홀로 돌아온다
    /// - 점호: 조립홀 작업 로봇이 모두 노란 점호 대기선 안에 두 줄로 선다
    /// - 점호가 끝나면 각자 작업대로 돌아간다
    /// 위치는 서버 시계(사이클 경과 시간)만으로 계산하므로 모든 컴퓨터에서 같고, 따로 동기화하지 않는다.
    /// 씬을 다시 만들 필요 없이, 이름이 맞는 무리(Ch1_AssemblyCrowd, Ch1_DormSleepers)에 실행 중에 붙는다.
    /// 1막(챕터 1~3)에서만 움직인다. 밤 숙소 순찰이 있는 챕터와 쫓기는 챕터에서는 원래대로 제자리.
    /// </summary>
    public static class CrowdShifts
    {
        public const string AssemblyCrowd = "Ch1_AssemblyCrowd";
        public const string DormCrowd = "Ch1_DormSleepers";

        // ---- 조립홀 (rooms.json 모서리 좌표) ----
        const float AisleEast = 26.8f;     // 동쪽 벽과 작업대 끝 사이 통로
        const float AisleWest = 1.0f;      // 서쪽 벽과 작업대 끝 사이 통로
        const float DoorZ = 6.0f;          // 조립홀 동쪽 문 = 충전 숙소 서쪽 문 (z 4.5~7.5)
        const float DoorOutX = 28.4f;      // 문을 막 지난 숙소 쪽 자리 (여기서 사라진다)
        static readonly float[] RollRowZ = { 19.95f, 22.45f }; // 점호 대기선(z 19.6~22.8) 안 앞뒤 두 줄. 가운데(번호 발판)는 플레이어와 작업 로봇 자리
        const float RollX0 = 4f;
        static readonly float[] RollX1 = { 24f, 20f };       // 뒷줄 동쪽 끝은 나르는 로봇(NpcWorker) 자리
        const float PacerClearZ = 23.3f;   // 점호 때 서성이던 로봇이 물러서는 곳 (대기선 북쪽 밖)
        const float PacerMove = 4f;        // 물러서고 돌아오는 데 걸리는 시간

        // ---- 충전 숙소 (rooms.json 모서리 좌표) ----
        const float DormDoorX = 0.4f;
        const float DormAisleX = 15f;      // x 12 벽과 x 18 벽 사이 통로
        static readonly float[] GuestStallX = { 12.4f, 17.6f };
        static readonly float[] GuestStallYaw = { 90f, 270f }; // 칸 뒷벽을 등지고 통로 쪽을 본다
        const float GuestStallZ0 = 12.6f, GuestStallDz = 1.1f;
        const int GuestRows = 6;

        // ---- 시간 ----
        const float Speed = 1.8f;          // 무리가 서둘러 걷는 속도 (m/s)
        const float OutAt = -25f;          // 충전 시작 25초 전부터 숙소 문을 지난다
        const float BackAt = 30f;          // 충전 시작 30초 뒤부터 조립홀로 돌아온다 (점호 전에 도착)
        const float Gap = 1.5f;            // 한 대씩 문을 지나는 간격

        public enum Mode : byte { Home, Hidden, Walk, Stand }

        public struct Trip
        {
            public float start;            // 사이클 경과 초
            public Vector3[] pts;          // 무리 물체 기준 로컬 좌표
            public float length;
            public bool hideAtEnd;         // 끝에서 사라진다 (문 너머)
            public bool homeAtEnd;         // 끝에서 원래 작업 자리로 (작업 동작)
            public float endYaw;           // 서 있을 때 바라보는 방향 (로컬)
        }

        public sealed class Plan
        {
            /// <summary>원래 자리 수 뒤에 덧붙는 로봇 수 (숙소에 잠깐 들르는 손님).</summary>
            public int extra;
            /// <summary>로봇마다 시간순 이동 목록 (null = 원래대로).</summary>
            public Trip[][] trips;

            public bool Moves(int i) => trips != null && i < trips.Length && trips[i] != null && trips[i].Length > 0;

            /// <summary>사이클 t초일 때 i번 로봇의 모습.</summary>
            public Mode Pose(int i, float t, out Vector3 pos, out float yaw)
            {
                pos = Vector3.zero; yaw = 0f;
                var list = trips[i];
                int k = -1;
                for (int j = 0; j < list.Length; j++) if (list[j].start <= t) k = j;
                if (k >= 0)
                {
                    var tr = list[k];
                    float d = (t - tr.start) * Speed;
                    if (d < tr.length) { Along(tr, d, out pos, out yaw); return Mode.Walk; }
                }
                else k = list.Length - 1; // 사이클 처음: 지난 사이클의 마지막 이동이 끝난 상태
                var end = list[k];
                if (end.hideAtEnd) return Mode.Hidden;
                if (end.homeAtEnd) return Mode.Home;
                pos = end.pts[end.pts.Length - 1];
                yaw = end.endYaw;
                return Mode.Stand;
            }
        }

        static void Along(Trip tr, float d, out Vector3 pos, out float yaw)
        {
            for (int s = 0; s < tr.pts.Length - 1; s++)
            {
                Vector3 a = tr.pts[s], b = tr.pts[s + 1];
                float len = Vector3.Distance(a, b);
                if (d <= len || s == tr.pts.Length - 2)
                {
                    pos = len > 0f ? Vector3.Lerp(a, b, Mathf.Clamp01(d / len)) : b;
                    Vector3 dir = b - a;
                    yaw = dir.sqrMagnitude > 1e-6f ? Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg : 0f;
                    return;
                }
                d -= len;
            }
            pos = tr.pts[tr.pts.Length - 1]; yaw = 0f;
        }

        static Trip Make(float start, List<Vector3> pts, bool hide, bool home, float endYaw)
        {
            float len = 0f;
            for (int s = 0; s < pts.Count - 1; s++) len += Vector3.Distance(pts[s], pts[s + 1]);
            return new Trip { start = start, pts = pts.ToArray(), length = len, hideAtEnd = hide, homeAtEnd = home, endYaw = endYaw };
        }

        static float Length(List<Vector3> pts)
        {
            float len = 0f;
            for (int s = 0; s < pts.Count - 1; s++) len += Vector3.Distance(pts[s], pts[s + 1]);
            return len;
        }

        /// <summary>점호 때 북쪽 빈터를 서성이던 로봇이 멈춰 서는 정도 (0 = 평소처럼 걷기, 1 = 줄 뒤에 서 있기).</summary>
        public static float PacerHold(CrowdRobots crowd, float t)
        {
            if (crowd.name != AssemblyCrowd) return 0f;
            float a = SlotStart(WorkSchedule.Block.RollCall), b = SlotEnd(WorkSchedule.Block.RollCall);
            return Mathf.Min(Mathf.Clamp01((t - (a - PacerMove)) / PacerMove), Mathf.Clamp01((b + PacerMove - t) / PacerMove));
        }

        /// <summary>서성이던 로봇이 점호 줄을 비켜 서는 자리 (로컬 좌표).</summary>
        public static Vector3 PacerSpot(CrowdRobots crowd, Vector3 local, float hold)
        {
            var asm = RoomAnchor.Get("assembly");
            if (asm == null) return local;
            Vector3 world = crowd.transform.TransformPoint(local);
            float z = asm.Corner.z + PacerClearZ;
            if (world.z < z) world.z = Mathf.Lerp(world.z, z, hold);
            return crowd.transform.InverseTransformPoint(world);
        }

        static float SlotStart(WorkSchedule.Block b)
        {
            foreach (var s in WorkSchedule.Slots) if (s.block == b) return s.start * 60f;
            return 0f;
        }

        static float SlotEnd(WorkSchedule.Block b)
        {
            foreach (var s in WorkSchedule.Slots) if (s.block == b) return s.end * 60f;
            return 0f;
        }

        const float CatchUp = 4f;          // 시간을 건너뛰면 이만큼 빨리 걸어서 따라잡는다 (15초 남기고 건너뛴 45초를 점호 전에 따라잡는 속도)
        const float SnapGap = 60f;         // 이보다 많이 건너뛰면 그만큼은 그냥 넘긴다
        static float s_Shown = -1f, s_ShownAt = -99f;
        static int s_ShownFrame = -1;

        /// <summary>무리가 보여 주는 시각. 시간을 건너뛰어도 순간이동하지 않고 서둘러 걸어 따라잡는다. 모든 무리가 같은 값을 쓴다.</summary>
        static float Shown(float clock)
        {
            if (s_ShownFrame == Time.frameCount) return s_Shown;
            float dt = Time.time - s_ShownAt;
            // 처음이거나, 한동안 안 보였거나, 새 사이클이면 바로 맞춘다
            if (dt > 1f || s_Shown < 0f || clock < s_Shown) s_Shown = clock;
            else s_Shown = Mathf.Min(clock, Mathf.Max(s_Shown, clock - SnapGap) + dt * CatchUp);
            s_ShownAt = Time.time;
            s_ShownFrame = Time.frameCount;
            return s_Shown;
        }

        /// <summary>지금 무리가 시간표대로 움직여도 되는가.</summary>
        public static bool Active(out float cycleSeconds)
        {
            cycleSeconds = 0f;
            var d = ChapterDirector.Instance;
            if (d == null || !d.IsPlaying) return false;
            int ch = ChapterDirector.Current;
            if (ch < 1 || ch > 3 || ChapterDirector.Fugitive || DormPatrol.ActiveFor(ch)) return false;
            cycleSeconds = Shown(d.CycleElapsed);
            return true;
        }

        // ------------------------------------------------------------------
        // 계획 만들기
        // ------------------------------------------------------------------

        /// <summary>이 무리에 맞는 동선 계획 (해당 없으면 null).</summary>
        public static Plan Build(CrowdRobots crowd)
        {
            if (crowd == null) return null;
            if (crowd.name == AssemblyCrowd) return BuildAssembly(crowd);
            if (crowd.name == DormCrowd) return BuildDorm(crowd);
            return null;
        }

        /// <summary>조립홀 무리 중 숙소에 다녀오는 로봇 (문에 가까운 작업 로봇 절반, 숙소 손님 칸 수까지). 문에서 먼 것부터.</summary>
        static List<int> Commuters(CrowdRobots crowd, RoomAnchor asm)
        {
            var work = new List<int>();
            for (int i = 0; i < crowd.Count; i++) if (crowd.WalkLength(i) <= 0f) work.Add(i);
            work.Sort((a, b) =>
            {
                float da = PathToDoor(crowd, asm, a), db = PathToDoor(crowd, asm, b);
                return da != db ? da.CompareTo(db) : a.CompareTo(b);
            });
            int n = Mathf.Min(work.Count / 2, GuestStallX.Length * GuestRows);
            var pick = work.GetRange(0, n);
            // 점호 줄까지 멀리 가야 하는 로봇(숙소 문을 일찍 지나야 하는 로봇)이 먼저: 문에서 먼 것부터
            pick.Sort((a, b) =>
            {
                float da = PathToDoor(crowd, asm, a), db = PathToDoor(crowd, asm, b);
                return da != db ? db.CompareTo(da) : a.CompareTo(b);
            });
            return pick;
        }

        static float PathToDoor(CrowdRobots crowd, RoomAnchor asm, int i)
        {
            Vector3 c = Corner(asm, crowd.transform.TransformPoint(crowd.spots[i]));
            return Mathf.Abs(AisleEast - c.x) + Mathf.Abs(c.z - DoorZ);
        }

        static Vector3 Corner(RoomAnchor r, Vector3 world) => world - r.Corner;

        static Plan BuildAssembly(CrowdRobots crowd)
        {
            var asm = RoomAnchor.Get("assembly");
            if (asm == null) return null;
            Transform tf = crowd.transform;
            float baseYaw = tf.eulerAngles.y;

            float charge = SlotStart(WorkSchedule.Block.Charging);
            float roll = SlotStart(WorkSchedule.Block.RollCall);
            float rollEnd = SlotEnd(WorkSchedule.Block.RollCall);

            var commuters = Commuters(crowd, asm);
            var commuterIndex = new Dictionary<int, int>();
            for (int k = 0; k < commuters.Count; k++) commuterIndex[commuters[k]] = k;

            // 점호 자리: 작업 로봇을 원래 x 순서대로 두 줄에 나눠 세운다
            var work = new List<int>();
            for (int i = 0; i < crowd.Count; i++) if (crowd.WalkLength(i) <= 0f) work.Add(i);
            work.Sort((a, b) =>
            {
                float xa = Corner(asm, tf.TransformPoint(crowd.spots[a])).x, xb = Corner(asm, tf.TransformPoint(crowd.spots[b])).x;
                return xa != xb ? xa.CompareTo(xb) : a.CompareTo(b);
            });
            int cols = Mathf.Max(1, (work.Count + 1) / 2);
            var slot = new Dictionary<int, Vector2>();
            for (int n = 0; n < work.Count; n++)
            {
                int col = n / 2, row = n % 2;
                float x = cols > 1 ? Mathf.Lerp(RollX0, RollX1[row], col / (float)(cols - 1)) : (RollX0 + RollX1[row]) * 0.5f;
                slot[work[n]] = new Vector2(x, RollRowZ[row]);
            }

            var plan = new Plan { extra = 0, trips = new Trip[crowd.Count][] };
            foreach (int i in work)
            {
                Vector3 home = Corner(asm, tf.TransformPoint(crowd.spots[i]));
                float y = home.y;
                Vector2 s = slot[i];
                float aisle = commuterIndex.ContainsKey(i) || home.x >= 14f ? AisleEast : AisleWest;
                float rollYaw = 0f - baseYaw; // 북쪽(오르도 눈)을 본다

                var list = new List<Trip>();
                int ck;
                if (commuterIndex.TryGetValue(i, out ck))
                {
                    // 1) 작업대 → 동쪽 통로 → 숙소 문 (문 너머에서 사라진다 → 숙소 손님이 이어받는다)
                    var outPts = new List<Vector3> { Loc(tf, asm, home.x, home.z, y), Loc(tf, asm, AisleEast, home.z, y), Loc(tf, asm, AisleEast, DoorZ, y), Loc(tf, asm, DoorOutX, DoorZ, y) };
                    float doorOut = charge + OutAt + ck * Gap;
                    list.Add(Make(doorOut - Length(outPts) / Speed, outPts, true, false, 0f));
                    // 2) 숙소 문 → 동쪽 통로 → 점호 자리
                    var backPts = new List<Vector3> { Loc(tf, asm, DoorOutX, DoorZ, y), Loc(tf, asm, AisleEast, DoorZ, y), Loc(tf, asm, AisleEast, s.y, y), Loc(tf, asm, s.x, s.y, y) };
                    list.Add(Make(charge + BackAt + ck * Gap, backPts, false, false, rollYaw));
                }
                else
                {
                    // 점호 3초 전에 도착하도록 출발
                    var toRoll = RollPath(tf, asm, home, s, aisle);
                    list.Add(Make(roll - 3f - Length(toRoll) / Speed, toRoll, false, false, rollYaw));
                }
                // 3) 점호가 끝나면 작업대로 (한 대씩 조금씩 늦게)
                var back = RollPath(tf, asm, home, s, aisle);
                back.Reverse();
                list.Add(Make(rollEnd + work.IndexOf(i) * 0.6f, back, false, true, 0f));
                plan.trips[i] = list.ToArray();
            }
            return plan;
        }

        /// <summary>방 모서리 좌표 → 무리 물체 기준 로컬 좌표.</summary>
        static Vector3 Loc(Transform tf, RoomAnchor room, float x, float z, float y) => tf.InverseTransformPoint(room.FromCorner(x, z, y));

        /// <summary>작업 자리 → 점호 자리 길: 맨 북쪽 줄(z 18 이상)은 바로, 나머지는 옆 통로로 돌아간다.</summary>
        static List<Vector3> RollPath(Transform tf, RoomAnchor asm, Vector3 home, Vector2 slot, float aisle)
        {
            float y = home.y;
            var p = new List<Vector3> { Loc(tf, asm, home.x, home.z, y) };
            if (home.z < 18f) { p.Add(Loc(tf, asm, aisle, home.z, y)); p.Add(Loc(tf, asm, aisle, slot.y, y)); }
            p.Add(Loc(tf, asm, slot.x, slot.y, y));
            return p;
        }

        static Plan BuildDorm(CrowdRobots crowd)
        {
            var pods = RoomAnchor.Get("pods");
            var asm = RoomAnchor.Get("assembly");
            if (pods == null || asm == null) return null;
            CrowdRobots asmCrowd = null;
            foreach (var c in CrowdRobots.All) if (c != null && c.name == AssemblyCrowd) { asmCrowd = c; break; }
            if (asmCrowd == null) return null;
            int guests = Commuters(asmCrowd, asm).Count;
            if (guests == 0) return null;

            Transform tf = crowd.transform;
            float baseYaw = tf.eulerAngles.y;
            float charge = SlotStart(WorkSchedule.Block.Charging);

            var plan = new Plan { extra = guests, trips = new Trip[crowd.Count + guests][] };
            for (int k = 0; k < guests; k++)
            {
                // 문을 먼저 지난 로봇이 안쪽(문에서 먼) 칸부터 채운다 (뒤따라오는 로봇이 앞 로봇을 뚫고 지나가지 않게)
                int col = k % GuestStallX.Length, row = (guests - 1 - k) / GuestStallX.Length;
                row = Mathf.Clamp(row, 0, GuestRows - 1);
                float sx = GuestStallX[col], sz = GuestStallZ0 + row * GuestStallDz;
                var inPts = new List<Vector3> { Loc(tf, pods, DormDoorX, DoorZ, 0.1f), Loc(tf, pods, DormAisleX, DoorZ, 0.1f), Loc(tf, pods, DormAisleX, sz, 0.1f), Loc(tf, pods, sx, sz, 0.1f) };
                var outPts = new List<Vector3>(inPts);
                outPts.Reverse();
                float doorIn = charge + OutAt + k * Gap;    // 조립홀 쪽 로봇이 문 너머로 사라진 그 순간
                float doorBack = charge + BackAt + k * Gap; // 조립홀 쪽 로봇이 문에서 다시 나타나는 순간
                plan.trips[crowd.Count + k] = new[]
                {
                    Make(doorIn, inPts, false, false, GuestStallYaw[col] - baseYaw),
                    Make(doorBack - Length(outPts) / Speed, outPts, true, false, 0f),
                };
            }
            return plan;
        }
    }
}
