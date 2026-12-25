using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 평범한 작업 로봇 (NPC). 플레이어와 똑같이 생겨서 플레이어가 섞여 숨을 수 있다.
    /// - Work: 작업대 앞에서 계속 작업 동작
    /// - Carry: 두 지점 사이를 일정한 속도로 왕복 (상자 옮기기)
    /// 펌웨어 업데이트 중에는 그 자리에서 멈춘다.
    /// 점호 때는 같은 층의 점호 줄로 걸어가 서 있다가, 끝나면 하던 일로 돌아간다.
    /// 네트워크로 동기화하지 않는다 (화면마다 조금 달라도 게임 규칙엔 영향 없음).
    /// </summary>
    public class NpcWorker : MonoBehaviour
    {
        public enum Job { Work, Carry }

        public Job job = Job.Work;
        [Header("Carry 전용")]
        public Transform pointA;
        public Transform pointB;
        public float walkSpeed = 1.6f;
        public float pauseSeconds = 1.5f;

        [Header("Work 전용: 가끔 자리를 떠서 근처를 다녀온다 (가만히만 있지 않게)")]
        public bool wander = true;
        public Vector2 wanderEverySeconds = new Vector2(18f, 40f);

        RobotVisual m_Visual;
        bool m_IsU01; int m_StallSeed;
        bool m_GoingToB = true;
        float m_Pause;
        float m_BaseY;
        float m_HopT = -1f;          // 낮은 턱 넘기 (0..1)
        float m_BlockedByPlayer;     // 사람이 길을 막은 시간
        Vector3 m_LastPos; float m_StuckTimer;
        // Work 로봇의 짧은 외출
        Vector3 m_Home; Quaternion m_HomeRot;
        Vector3 m_TripTarget; int m_TripStage; // 0 = 작업 중, 1 = 가는 중, 2 = 돌아오는 중
        float m_NextTripAt;

        void Start()
        {
            m_Visual = GetComponent<RobotVisual>();
            if (m_Visual != null) m_Visual.workingOverride = job == Job.Work;
            m_IsU01 = name.Contains("U01");
            foreach (char c in name) m_StallSeed = (m_StallSeed * 31 + c) % 9973; // 이름으로 정해 모든 컴퓨터에서 같다
            m_BaseY = transform.position.y;
            m_Home = transform.position; m_HomeRot = transform.rotation;
            m_LastPos = transform.position;
            m_NextTripAt = Time.time + Random.Range(wanderEverySeconds.x, wanderEverySeconds.y);
        }

        void Update()
        {
            // 밤에는 모두 절전 모드로 멈춘다. U-01만 절전 명단에 없다
            bool frozen = (FirmwareUpdate.Instance != null && FirmwareUpdate.Instance.IsFrozen) || (!m_IsU01 && (ChapterDirector.IsNight || NightShift.Stalled(m_StallSeed)));
            if (m_Visual != null)
            {
                m_Visual.frozen = frozen;
                m_Visual.workingOverride = job == Job.Work && !frozen && m_TripStage == 0 && m_Roll == Roll.None;
            }
            if (frozen) return;
            UpdateHop();
            if (UpdateRollCall()) return;
            if (job == Job.Work) { UpdateWorkTrip(); return; }
            if (job != Job.Carry || pointA == null || pointB == null) return;

            if (m_Pause > 0f) { m_Pause -= Time.deltaTime; return; }

            Vector3 target = m_GoingToB ? pointB.position : pointA.position;
            if (!StepToward(target, walkSpeed))
            {
                m_GoingToB = !m_GoingToB;
                m_Pause = pauseSeconds;
            }
        }

        // ---------------- 점호 ----------------
        // 길은 공장 길 지도(RuntimeNavMesh)로 찾는다. 길이 없거나 너무 멀면 하던 일을 계속한다.

        enum Roll : byte { None, Going, Standing, Returning }
        const float RollSpeed = 1.9f, RollHurry = 3.2f, RollMaxPath = 75f;
        const float LaneClear = 3.95f;   // 줄 한가운데 이 거리 안은 플레이어와 AI 동료 자리로 비워 둔다
        const int BackRowMax = 4;

        Roll m_Roll;
        bool m_RollTried;                // 이번 점호에 이미 자리를 알아봤는가
        float m_RollLeaveAt;             // 점호까지 이만큼 남으면 출발
        RollCallZone m_RollZone; int m_RollSpot = -1;
        Quaternion m_RollBackRot;
        readonly List<Vector3> m_RollPath = new List<Vector3>(); int m_RollIdx;
        float m_RollWait;
        static readonly Dictionary<RollCallZone, HashSet<int>> s_RollTaken = new Dictionary<RollCallZone, HashSet<int>>();

        /// <summary>점호에 가지 않는 로봇: 다친 정비 로봇, 지게차, 감독, 튜토리얼 로봇.</summary>
        bool SkipsRollCall => name.Contains("U01") || name.Contains("Forklift") || name.Contains("Supervisor") || name.StartsWith("TB_");

        /// <summary>점호 때문에 움직이거나 서 있는 중이면 true (평소 일은 쉰다).</summary>
        bool UpdateRollCall()
        {
            var d = ChapterDirector.Instance;
            bool playing = d != null && d.IsPlaying;
            if (playing) RuntimeNavMesh.EnsureWorld();
            bool call = playing && d.CurrentBlock == WorkSchedule.Block.RollCall;
            bool soon = playing && d.CurrentBlock == WorkSchedule.Block.Charging;

            if (m_Roll == Roll.None)
            {
                if (!call && !soon) { m_RollTried = false; LeaveSpot(); return false; }
                if (!m_RollTried)
                {
                    if (!RuntimeNavMesh.WorldReady) return false;
                    m_RollTried = true;
                    if (!SkipsRollCall) PlanRollCall();
                }
                if (m_RollSpot < 0) return false;
                if (soon && d.SecondsToNextBlock > m_RollLeaveAt) return false;
                // 출발: 그사이 자리를 옮겼을 수 있으니 지금 자리에서 길을 다시 찾는다
                if (!FindRollPath(out _)) { LeaveSpot(); return false; }
                m_RollBackRot = transform.rotation;
                m_Roll = Roll.Going; m_RollIdx = 1; m_RollWait = 0f;
            }

            if (m_Roll != Roll.Returning && !call && !soon)
            {
                // 점호 끝 (또는 챕터가 바뀜): 온 길을 되짚어 돌아간다. 가던 중이었으면 지나온 점부터
                int passed = Mathf.Clamp(m_RollIdx, 1, m_RollPath.Count);
                m_RollPath.RemoveRange(passed, m_RollPath.Count - passed);
                m_RollPath.Reverse();
                m_RollIdx = 0; m_RollWait = 0f;
                m_Roll = Roll.Returning;
            }

            switch (m_Roll)
            {
                case Roll.Going:
                    // 충전 시간이 빨리 지나가 늦었으면 서두른다
                    float speed = RollSpeed;
                    if (call || PathLeft() > (d.SecondsToNextBlock - 1f) * RollSpeed) speed = RollHurry;
                    if (FollowRollPath(speed)) m_Roll = Roll.Standing;
                    break;
                case Roll.Standing:
                    if (m_RollZone != null) transform.rotation = Quaternion.RotateTowards(transform.rotation, m_RollZone.transform.rotation, 240f * Time.deltaTime);
                    break;
                case Roll.Returning:
                    if (FollowRollPath(walkSpeed))
                    {
                        transform.rotation = job == Job.Work && m_TripStage == 0 ? m_HomeRot : m_RollBackRot;
                        m_LastPos = transform.position; m_StuckTimer = 0f;
                        m_Roll = Roll.None;
                        LeaveSpot();
                    }
                    break;
            }
            return true;
        }

        void PlanRollCall()
        {
            var zone = RollCallZone.Nearest(transform.position);
            if (zone == null || Mathf.Abs(zone.transform.position.y - transform.position.y) > 1f) return;
            if ((zone.transform.position - transform.position).sqrMagnitude > RollMaxPath * RollMaxPath) return;
            if (!s_RollTaken.TryGetValue(zone, out var taken)) s_RollTaken[zone] = taken = new HashSet<int>();
            for (int i = 0; TrySpot(zone, i, out _); i++)
            {
                if (taken.Contains(i)) continue;
                m_RollZone = zone; m_RollSpot = i;
                if (!FindRollPath(out float len)) { m_RollZone = null; m_RollSpot = -1; return; }
                taken.Add(i);
                m_RollLeaveAt = len / RollSpeed + 4f + (i % 4) * 0.7f; // 조금씩 다른 때에 출발
                return;
            }
        }

        /// <summary>i번째 자리: 가운데 줄 번호 발판을 양 끝에서부터, 다 차면 뒷줄 오른쪽 끝.</summary>
        static bool TrySpot(RollCallZone z, int i, out Vector3 spot)
        {
            spot = default;
            float len = Mathf.Max(1f, z.size.x);
            int pads = Mathf.Max(1, Mathf.FloorToInt(len / 1.5f)); // 바닥 발판(ArtPass.DressRollCall)과 같은 간격
            float step = len / pads;
            int perSide = 0;
            while (perSide < pads / 2 && len / 2f - step * (perSide + 0.5f) >= LaneClear) perSide++;
            float x, zz;
            if (i < perSide * 2)
            {
                x = (len / 2f - step * (i / 2 + 0.5f)) * (i % 2 == 0 ? -1f : 1f);
                zz = 0f;
            }
            else
            {
                int k = i - perSide * 2;
                x = len / 2f - 0.6f - k;
                if (k >= BackRowMax || x < -len / 2f + 0.6f || z.size.z < 2f) return false;
                zz = z.size.z / 2f - 0.35f;
            }
            spot = z.transform.TransformPoint(new Vector3(x, 0f, zz));
            return true;
        }

        bool FindRollPath(out float length)
        {
            length = 0f;
            if (m_RollZone == null || !TrySpot(m_RollZone, m_RollSpot, out var spot)) return false;
            if (!RuntimeNavMesh.FindPath(transform.position, spot, m_RollPath)) return false;
            Vector3 miss = m_RollPath[m_RollPath.Count - 1] - spot; miss.y = 0f;
            if (miss.sqrMagnitude > 1f) return false; // 닫힌 문 같은 것에 막혀 끝까지 못 간다
            foreach (var c in m_RollPath) if (Mathf.Abs(c.y - transform.position.y) > 1f) return false; // 계단은 다니지 않는다
            m_RollPath.Insert(0, transform.position);
            m_RollPath.Add(spot);
            for (int k = 1; k < m_RollPath.Count; k++) length += Vector3.Distance(m_RollPath[k - 1], m_RollPath[k]);
            return length <= RollMaxPath;
        }

        float PathLeft()
        {
            float len = 0f; Vector3 at = transform.position;
            for (int k = m_RollIdx; k < m_RollPath.Count; k++) { len += Vector3.Distance(at, m_RollPath[k]); at = m_RollPath[k]; }
            return len;
        }

        /// <summary>길을 따라 한 걸음. 끝에 닿으면 true. 사람이 막으면 잠깐 기다렸다가 비집고 지나간다.</summary>
        bool FollowRollPath(float speed)
        {
            if (m_RollIdx >= m_RollPath.Count) return true;
            Vector3 to = m_RollPath[m_RollIdx] - transform.position; to.y = 0f;
            float step = speed * Time.deltaTime;
            if (to.magnitude <= step)
            {
                transform.position = new Vector3(m_RollPath[m_RollIdx].x, transform.position.y, m_RollPath[m_RollIdx].z);
                m_RollIdx++;
                return m_RollIdx >= m_RollPath.Count;
            }
            Vector3 dir = to.normalized;
            if (Blocked(dir, out bool byPlayer) && byPlayer)
            {
                m_RollWait += Time.deltaTime;
                if (m_RollWait < 1.5f) return false;
            }
            else m_RollWait = 0f;
            transform.position += dir * step;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 300f * Time.deltaTime);
            return false;
        }

        void LeaveSpot()
        {
            if (m_RollSpot >= 0 && m_RollZone != null && s_RollTaken.TryGetValue(m_RollZone, out var taken)) taken.Remove(m_RollSpot);
            m_RollZone = null; m_RollSpot = -1;
        }

        void OnDisable() { LeaveSpot(); if (m_Roll != Roll.None) { m_Roll = Roll.None; transform.SetPositionAndRotation(m_Home, m_HomeRot); m_TripStage = 0; } }

        /// <summary>Work 로봇: 가끔 근처(2.5~4 m)를 다녀와서 다시 일한다. 갈 수 없는 방향은 고르지 않는다.</summary>
        void UpdateWorkTrip()
        {
            if (!wander) return;
            if (m_TripStage == 0)
            {
                if (Time.time < m_NextTripAt) return;
                m_NextTripAt = Time.time + Random.Range(wanderEverySeconds.x, wanderEverySeconds.y);
                for (int tries = 0; tries < 6; tries++)
                {
                    Vector3 dir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                    float dist = Random.Range(2.5f, 4f);
                    if (Physics.SphereCast(transform.position + Vector3.up * 1.0f, 0.35f, dir, out _, dist + 0.4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (Physics.SphereCast(transform.position + Vector3.up * 0.35f, 0.3f, dir, out _, dist + 0.4f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    m_TripTarget = m_Home + dir * dist;
                    m_TripStage = 1;
                    m_Pause = 0f;
                    break;
                }
                return;
            }
            if (m_Pause > 0f) { m_Pause -= Time.deltaTime; return; }
            Vector3 target = m_TripStage == 1 ? m_TripTarget : m_Home;
            bool moving = StepToward(target, walkSpeed * 0.8f);
            Vector3 flat = target - transform.position; flat.y = 0f;
            if (!moving || flat.magnitude < 0.05f)
            {
                if (m_TripStage == 1) { m_TripStage = 2; m_Pause = Random.Range(1.5f, 3.5f); } // 잠깐 서서 둘러본다
                else
                {
                    transform.position = new Vector3(m_Home.x, transform.position.y, m_Home.z);
                    transform.rotation = m_HomeRot;
                    m_TripStage = 0;
                }
            }
        }

        /// <summary>목표 쪽으로 한 걸음. 도착했거나 막혀서 돌아서야 하면 false.</summary>
        bool StepToward(Vector3 target, float speed)
        {
            Vector3 to = target - transform.position; to.y = 0f;
            float step = speed * Time.deltaTime;
            if (to.magnitude <= step)
            {
                transform.position = new Vector3(target.x, transform.position.y, target.z);
                return false;
            }
            Vector3 dir = to.normalized;
            // 무릎 높이의 낮은 턱(상자, 받침)은 폴짝 넘는다
            if (m_HopT < 0f && KneeBlocked(dir) && LowObstacleOnly(dir)) m_HopT = 0f;
            if (Blocked(dir, out bool byPlayer))
            {
                if (byPlayer)
                {
                    // 사람이 막고 있으면 잠깐 기다리다가, 오래 막으면 돌아선다
                    m_BlockedByPlayer += Time.deltaTime;
                    if (m_BlockedByPlayer < 2.5f) return true;
                    m_BlockedByPlayer = 0f;
                    return false;
                }
                // 낮은 턱이면 넘어간다, 아니면 돌아선다
                if (m_HopT < 0f && LowObstacleOnly(dir)) m_HopT = 0f;
                else if (m_HopT < 0f) return false;
            }
            m_BlockedByPlayer = 0f;
            transform.position += dir * step;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 240f * Time.deltaTime);

            // 끼임 감시: 몇 초 동안 거의 못 움직였으면 돌아선다
            if ((transform.position - m_LastPos).sqrMagnitude > 0.04f) { m_LastPos = transform.position; m_StuckTimer = 0f; }
            else if ((m_StuckTimer += Time.deltaTime) > 3f) { m_StuckTimer = 0f; return false; }
            return true;
        }

        bool KneeBlocked(Vector3 dir)
        {
            int n = Physics.SphereCastNonAlloc(transform.position + Vector3.up * 0.35f, 0.25f, dir, s_Hits, 0.5f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = s_Hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform) || s_Hits[i].distance <= 0f) continue;
                if (c.GetComponentInParent<RobotPlayer>() != null || c.GetComponentInParent<NpcWorker>() != null) continue;
                return true;
            }
            return false;
        }

        bool LowObstacleOnly(Vector3 dir)
        {
            // 무릎 높이는 막혔지만 가슴 높이는 열려 있고, 그 위가 0.7 m 안쪽이면 넘을 수 있다
            Vector3 chest = transform.position + Vector3.up * 1.0f;
            if (Physics.SphereCast(chest, 0.3f, dir, out _, 0.8f, ~0, QueryTriggerInteraction.Ignore)) return false;
            Vector3 top = transform.position + dir * 0.6f + Vector3.up * 1.2f;
            if (!Physics.Raycast(top, Vector3.down, out var hit, 1.2f, ~0, QueryTriggerInteraction.Ignore)) return false;
            return hit.point.y - m_BaseY <= 0.7f;
        }

        void UpdateHop()
        {
            if (m_HopT < 0f) return;
            m_HopT += Time.deltaTime / 0.55f;
            float y = m_HopT >= 1f ? 0f : Mathf.Sin(m_HopT * Mathf.PI) * 0.75f;
            transform.position = new Vector3(transform.position.x, m_BaseY + y, transform.position.z);
            if (m_HopT >= 1f) m_HopT = -1f;
        }

        static readonly RaycastHit[] s_Hits = new RaycastHit[8];

        bool Blocked(Vector3 dir, out bool byPlayer)
        {
            byPlayer = false;
            Vector3 from = transform.position + Vector3.up * 1.0f;
            int n = Physics.SphereCastNonAlloc(from, 0.3f, dir, s_Hits, 0.55f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var c = s_Hits[i].collider;
                if (c == null || c.transform.IsChildOf(transform)) continue;
                if (s_Hits[i].distance <= 0f) continue; // 처음부터 겹쳐 있던 것은 무시 (끼어서 못 움직이는 일 방지)
                byPlayer = c.GetComponentInParent<RobotPlayer>() != null;
                return true;
            }
            return false;
        }
    }
}
