using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// AI 동료의 두뇌 (호스트에서만 돈다). 외부 AI 없이 게임 안 규칙으로만 움직인다.
    /// 평소: 펌웨어 업데이트엔 멈추고, 점호 시간엔 점호 자리에, 그 밖엔 작업대에서 할당량을 채운다.
    /// 명령: 따라와 / 여기 지켜 / 저거 눌러 / 이거 옮겨. 동료가 잡히면 구하러 간다.
    /// 이야기를 풀거나 단서를 먼저 찾지는 않는다.
    /// </summary>
    public class BotBrain : MonoBehaviour
    {
        public enum Order : byte { None, Follow, Guard, Press, Carry, Distract, Rescue, Quota }

        // RobotPlayer가 읽는 입력
        public Vector3 Wish { get; private set; }
        public float Yaw { get; private set; }
        public bool Run { get; private set; }
        bool m_Jump;
        public bool ConsumeJump() { bool j = m_Jump; m_Jump = false; return j; }

        public Order CurrentOrder { get; private set; }
        ulong m_Leader;            // 따라갈 사람
        Vector3 m_Point;           // 지킬 자리 / 누를 장치
        Part m_Part;               // 옮길 부품
        float m_NextPress, m_NextWork, m_NextThink;
        float m_OrderEndsAt;       // 0이 아니면 이 시각에 명령을 풀고 원래 일로
        bool m_Noised;
        Workstation m_Bench;

        RobotPlayer m_Me;
        Vector3 m_LastPos;
        float m_StuckFor, m_SideUntil;
        float m_Side = 1f;
        readonly List<Vector3> m_Trail = new List<Vector3>(); // 따라갈 사람이 지나간 길 (계단도 그대로 따라간다)
        static readonly List<Vector3> s_Devices = new List<Vector3>();

        public void Init(RobotPlayer me) { m_Me = me; Yaw = me.transform.eulerAngles.y; m_LastPos = me.transform.position; }

        /// <summary>명령을 받는다 (서버).</summary>
        public void Command(Order order, ulong leader, Vector3 point, Part part)
        {
            CurrentOrder = order; m_Leader = leader; m_Point = point; m_Part = part;
            m_Trail.Clear(); m_NextPress = 0f; m_StuckFor = 0f; m_OrderEndsAt = 0f; m_Noised = false;
        }

        public void ClearOrder() { CurrentOrder = Order.None; m_Part = null; m_Trail.Clear(); m_OrderEndsAt = 0f; }

        void Update()
        {
            if (m_Me == null || !m_Me.IsSpawned) return;
            Wish = Vector3.zero; Run = false;
            var d = ChapterDirector.Instance;
            var sus = m_Me.Suspicion;
            if (d == null || !d.IsPlaying || sus == null || sus.IsDetained || m_Me.IsBrainwashed) { m_LastPos = m_Me.transform.position; return; }

            // 펌웨어 업데이트: 그 자리에 멈춘다 (붙잡고 있는 장치도 그대로)
            if (FirmwareUpdate.Instance != null && FirmwareUpdate.Instance.IsFrozen) { m_LastPos = m_Me.transform.position; return; }

            RecordLeaderTrail();
            if (m_OrderEndsAt > 0f && Time.time >= m_OrderEndsAt) ClearOrder();

            // "동료 구해" 명령: 가까운 AI가 아니어도 간다. 갇힌 동료가 없으면 원래 일로
            if (CurrentOrder == Order.Rescue)
            {
                var c = HoldingCell.Instance;
                if (c == null || c.panel == null || !HoldingCell.AnyoneDetained()) { ClearOrder(); }
                else
                {
                    if (MoveTo(c.panel.position, 1.0f) && Time.time >= m_NextPress) { m_NextPress = Time.time + 1.2f; m_Me.BotInteract(); }
                    Finish(); return;
                }
            }

            // 동료가 갇혔으면: 가장 가까운 AI가 구하러 간다 ("할당량 채워" 중엔 자리를 지킨다)
            if (CurrentOrder != Order.Quota && ShouldRescue(out var panel))
            {
                if (MoveTo(panel, 1.0f) && Time.time >= m_NextPress) { m_NextPress = Time.time + 1.2f; m_Me.BotInteract(); }
                Finish(); return;
            }

            switch (CurrentOrder)
            {
                case Order.Follow: DoFollow(); break;
                case Order.Guard: if (MoveTo(m_Point, 0.6f)) FaceToward(LeaderPos()); break;
                case Order.Press: DoPress(); break;
                case Order.Carry: DoCarry(); break;
                case Order.Distract: DoDistract(); break;
                default: DoRoutine(d); break;
            }
            Finish();
        }

        // ---------------- 행동 ----------------

        void DoRoutine(ChapterDirector d)
        {
            var block = d.CurrentBlock;
            if (block == WorkSchedule.Block.RollCall)
            {
                var zone = RollCallZone.Instance;
                if (zone != null) { if (MoveTo(zone.transform.position + zone.transform.right * ((m_Me.BotIndex - 2) * 2.2f), 0.8f)) FaceToward(zone.transform.position + zone.transform.forward * 5f); return; }
            }
            // 그 밖의 시간: 작업대 (배정받은 방 안이면 그곳, 아니면 가장 가까운 빈 작업대)
            if (m_Bench == null || Time.time >= m_NextThink) { m_Bench = PickBench(); m_NextThink = Time.time + 6f; }
            if (m_Bench == null) return;
            if (MoveTo(m_Bench.StandPosition, 0.5f))
            {
                FaceToward(m_Bench.transform.position + (m_Bench.transform.position - m_Bench.StandPosition));
                if (d.CurrentSlot.kind == WorkSchedule.Kind.Work && Time.time >= m_NextWork)
                {
                    m_NextWork = Time.time + Random.Range(0.55f, 0.8f);
                    m_Me.BotWorkStep();
                }
            }
        }

        Workstation PickBench()
        {
            string room = WorkAssignment.AssignedRoom(m_Me.PlayerId);
            Workstation best = null; float bestD = float.MaxValue;
            Vector3 me = m_Me.transform.position;
            foreach (var w in Workstation.All)
            {
                if (w == null) continue;
                if (room != null && !WorkAssignment.InAssigned(room, w.StandPosition)) continue;
                bool taken = false;
                foreach (var p in RobotPlayer.All)
                    if (p != m_Me && p != null && (p.transform.position - w.StandPosition).sqrMagnitude < 1.2f) taken = true;
                if (taken) continue;
                float dist = (w.StandPosition - me).sqrMagnitude + Mathf.Abs(w.StandPosition.y - me.y) * 400f;
                if (dist < bestD) { bestD = dist; best = w; }
            }
            if (best == null && room != null) { foreach (var w in Workstation.All) { float dist = (w.StandPosition - me).sqrMagnitude; if (dist < bestD) { bestD = dist; best = w; } } }
            return best;
        }

        void DoFollow()
        {
            var leader = Find(m_Leader);
            if (leader == null || leader.Suspicion == null || leader.Suspicion.IsDetained) { ClearOrder(); return; }
            Vector3 lp = leader.transform.position;
            Vector3 me = m_Me.transform.position;
            float dist = Flat(lp - me).magnitude;
            bool sameFloor = Mathf.Abs(lp.y - me.y) < 1.6f;
            if (sameFloor && dist < 2.6f) { m_Trail.Clear(); FaceToward(lp); return; }
            // 지나간 길을 따라간다 (계단, 문, 모퉁이)
            while (m_Trail.Count > 0 && (Flat(m_Trail[0] - me).magnitude < 0.9f && Mathf.Abs(m_Trail[0].y - me.y) < 1.4f)) m_Trail.RemoveAt(0);
            Vector3 target = m_Trail.Count > 0 && !(sameFloor && dist < 6f && ClearLine(me, lp)) ? m_Trail[0] : lp;
            MoveTo(target, 0.3f, allowWarpTo: lp);
        }

        void DoFollowLeaderOnly()
        {
            var leader = Find(m_Leader);
            if (leader == null) return;
            Vector3 lp = leader.transform.position;
            if (Flat(lp - m_Me.transform.position).magnitude > 1.6f) MoveTo(lp, 1.4f);
            else FaceToward(lp);
        }

        void DoPress()
        {
            if (!MoveTo(m_Point, 1.0f)) return;
            FaceToward(m_Point);
            bool keep = CoopControl.BotKeepsPressing(m_Me.transform.position);
            if (Time.time >= m_NextPress)
            {
                m_NextPress = Time.time + (keep ? 1.4f : 999f);
                m_Me.BotInteract();
                if (!keep) m_OrderEndsAt = Time.time + 1.5f; // 한 번 누르는 장치: 누르고 원래 일로
            }
        }

        /// <summary>시선 끌어: 가리킨 곳까지 가서 소리를 내 경비 로봇을 부른 뒤 잠시 서 있다가 원래 일로.</summary>
        void DoDistract()
        {
            if (!MoveTo(m_Point, 1.2f)) return;
            if (m_Noised) return;
            m_Noised = true;
            GuardRobot.ServerNoise(m_Me.transform.position, 1.3f);
            m_OrderEndsAt = Time.time + 6f;
        }

        void DoCarry()
        {
            if (m_Part == null || m_Part.IsDelivered) { ClearOrder(); return; }
            bool mine = m_Part.IsHeldBy(m_Me.PlayerId);
            if (!mine)
            {
                if (!m_Part.CanBeGrabbed) { ClearOrder(); return; }
                if (MoveTo(m_Part.transform.position, m_Me.interactRange * 0.7f) && Time.time >= m_NextPress) { m_NextPress = Time.time + 1f; m_Me.BotGrab(m_Part); }
                return;
            }
            // 무거운 부품: 같이 든 사람을 따라간다 (혼자 끌고 가지 않는다)
            if (m_Part.heavy) { DoFollowLeaderOnly(); return; }
            // 조합대(이 챕터 싣는 곳)로. 없으면 명령한 사람에게
            var zone = ExitZone.Instance;
            Vector3 target = zone != null ? zone.transform.position : LeaderPos();
            if (MoveTo(target, 1.0f, allowWarpTo: target) && Time.time >= m_NextPress)
            {
                m_NextPress = Time.time + 1f;
                m_Me.BotInteract(); // 내려놓기 → 조합대 안이면 납품된다
                if (!m_Part.IsHeldBy(m_Me.PlayerId)) ClearOrder();
            }
        }

        bool ShouldRescue(out Vector3 panel)
        {
            panel = default;
            var cell = HoldingCell.Instance;
            if (cell == null || cell.panel == null || !HoldingCell.AnyoneDetained()) return false;
            if (CurrentOrder == Order.Carry && m_Part != null && m_Part.IsHeldBy(m_Me.PlayerId)) return false;
            // 가장 가까운 자유로운 AI 하나만 간다
            float mine = (cell.panel.position - m_Me.transform.position).sqrMagnitude;
            foreach (var p in RobotPlayer.All)
                if (p != m_Me && p != null && p.IsBot && p.Suspicion != null && !p.Suspicion.IsDetained && !p.IsBrainwashed
                    && (cell.panel.position - p.transform.position).sqrMagnitude < mine) return false;
            panel = cell.panel.position;
            return true;
        }

        // ---------------- 걷기 ----------------

        /// <summary>목표 쪽으로 걷는다. 다 왔으면 true. 막히면 옆으로 비켜 보고, 낮은 턱은 넘는다.
        /// 오래 막혀 있으면 사람 눈에 안 보일 때만 목표 근처로 슬며시 옮긴다.</summary>
        bool MoveTo(Vector3 target, float arrive, Vector3? allowWarpTo = null)
        {
            Vector3 me = m_Me.transform.position;
            Vector3 to = Flat(target - me);
            if (to.magnitude <= arrive && Mathf.Abs(target.y - me.y) < 1.8f) { m_StuckFor = 0f; return true; }
            Vector3 dir = to.normalized;
            Vector3 eyeLow = me + Vector3.up * 0.45f, eyeHigh = me + Vector3.up * 1.5f;
            bool lowBlocked = Physics.Raycast(eyeLow, dir, 0.9f, ~0, QueryTriggerInteraction.Ignore);
            bool highBlocked = Physics.Raycast(eyeHigh, dir, 0.9f, ~0, QueryTriggerInteraction.Ignore);
            if (lowBlocked && !highBlocked) m_Jump = true; // 컨베이어 같은 낮은 턱
            else if (highBlocked || Time.time < m_SideUntil)
            {
                if (Time.time >= m_SideUntil) { m_SideUntil = Time.time + 0.8f; m_Side = Random.value < 0.5f ? -1f : 1f; }
                dir = Quaternion.Euler(0f, 70f * m_Side, 0f) * dir;
            }
            Wish = dir;
            FaceToward(me + dir);

            // 막힘 감지
            float moved = Flat(me - m_LastPos).magnitude;
            m_StuckFor = moved < 0.4f * Time.deltaTime ? m_StuckFor + Time.deltaTime : Mathf.Max(0f, m_StuckFor - Time.deltaTime * 2f);
            if (m_StuckFor > 6f)
            {
                m_StuckFor = 0f;
                Vector3 dest = allowWarpTo ?? target;
                Vector3 spot = dest - Flat(dest - me).normalized * 1.5f;
                if (!AnyHumanSees(me) && !AnyHumanSees(spot)) m_Me.TeleportRpc(spot + Vector3.up * 0.3f, Yaw);
            }
            return false;
        }

        void Finish() { m_LastPos = m_Me.transform.position; }

        void FaceToward(Vector3 p)
        {
            Vector3 d = Flat(p - m_Me.transform.position);
            if (d.sqrMagnitude < 0.01f) return;
            float want = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            Yaw = Mathf.MoveTowardsAngle(Yaw, want, 360f * Time.deltaTime);
        }

        void RecordLeaderTrail()
        {
            if (CurrentOrder != Order.Follow) return;
            var leader = Find(m_Leader);
            if (leader == null) return;
            Vector3 lp = leader.transform.position;
            if (m_Trail.Count == 0 || (m_Trail[m_Trail.Count - 1] - lp).magnitude > 0.8f) m_Trail.Add(lp);
            if (m_Trail.Count > 200) m_Trail.RemoveAt(0);
        }

        Vector3 LeaderPos() { var l = Find(m_Leader); return l != null ? l.transform.position : m_Me.transform.position; }

        static RobotPlayer Find(ulong id)
        {
            foreach (var p in RobotPlayer.All) if (p != null && p.PlayerId == id) return p;
            return null;
        }

        static bool ClearLine(Vector3 a, Vector3 b) => !Physics.Linecast(a + Vector3.up * 1.2f, b + Vector3.up * 1.2f, ~0, QueryTriggerInteraction.Ignore);

        static bool AnyHumanSees(Vector3 p)
        {
            foreach (var h in RobotPlayer.All)
            {
                if (h == null || h.IsBot) continue;
                Vector3 e = h.transform.position + Vector3.up * 1.6f;
                if ((e - p).sqrMagnitude > 40f * 40f) continue;
                if (!Physics.Linecast(e, p + Vector3.up * 1.2f, ~0, QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
