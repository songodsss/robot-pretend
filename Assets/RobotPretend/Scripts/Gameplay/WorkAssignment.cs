using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 작업 배정. 챕터 2부터는 챕터를 시작할 때와 점호가 끝날 때마다 오르도가 사람마다 작업 구역을 새로 정해 준다.
    /// 구역은 챕터가 진행될수록 목표 근처로 바뀌고, 플레이어마다 다를 수 있다 (챕터 1은 조립홀 고정).
    /// 챕터 1을 포함해 사람마다 자기 작업대가 하나씩 정해지고, 그 작업대에서 만든 부품만 할당량에 들어간다.
    /// 배정 구역의 작업대에서만 작업대로 인정되고, 구역 안을 걷는 건 덜 수상하며, 구역 밖에 오래 있으면 더 수상하다.
    /// </summary>
    public class WorkAssignment : NetworkBehaviour
    {
        public static WorkAssignment Instance { get; private set; }

        // 챕터마다 배정 후보 (작업 자리가 있는 방). 앞쪽이 그 챕터의 목표와 가까운 곳.
        static readonly string[][] Plan =
        {
            null, null,
            new[] { "storage", "catwalk", "assembly" },
            new[] { "catwalk", "storage", "assembly" },
            new[] { "warehouse", "pass_tram_logi", "catwalk" },
            new[] { "control", "warehouse", "pass_tram_logi" },
            new[] { "archive", "lobby", "pass_tram_admin" },
            new[] { "lab", "archive", "pass_tram_admin" },
            new[] { "server", "warehouse", "pass_tram_logi" },
            new[] { "hangar", "control", "pass_tram_logi" },
            new[] { "tower_top", "hangar", "pass_tram_admin" },
        };

        static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            { "assembly", "1층 조립홀" }, { "storage", "3층 부품 보관실" }, { "catwalk", "2층 감독관 캣워크" },
            { "warehouse", "물류동 1층 창고" }, { "pass_tram_logi", "물류동 트램 작업 구역" }, { "control", "물류동 3층 관제실" },
            { "archive", "관리동 기록 보관소" }, { "lobby", "관리동 로비" }, { "pass_tram_admin", "관리동 트램 작업 구역" },
            { "lab", "관리동 3층 연구실" }, { "server", "지하 2층 서버실" }, { "hangar", "옥상 드론 격납고" }, { "tower_top", "방송탑 꼭대기" },
        };

        public static string NameOf(string room) => room != null && Names.TryGetValue(room, out var n) ? n : room;

        readonly Dictionary<ulong, string> m_Server = new Dictionary<ulong, string>();
        readonly Dictionary<ulong, Workstation> m_ServerBench = new Dictionary<ulong, Workstation>();
        Workstation m_MyBench;
        string m_Mine;
        int m_Round, m_LastChapter = -1;
        bool m_WasRollCall;
        GameObject m_Marker;

        void Awake() { Instance = this; }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        /// <summary>이 컴퓨터의 플레이어가 배정받은 방 (없으면 null).</summary>
        public static string Mine => Instance != null && !ChapterDirector.Fugitive ? Instance.m_Mine : null;

        /// <summary>서버: 그 사람이 배정받은 방 (없으면 null = 어디서 일해도 된다).</summary>
        public static string AssignedRoom(ulong clientId)
        {
            var w = Instance;
            if (w == null || !w.IsServer || ChapterDirector.Current < 2 || ChapterDirector.Fugitive) return null;
            return w.m_Server.TryGetValue(clientId, out var r) ? r : null;
        }

        /// <summary>이 컴퓨터의 플레이어가 배정받은 작업대 (없으면 null = 어디서 일해도 된다).</summary>
        public static Workstation MyBench => Instance != null && !ChapterDirector.Fugitive ? Instance.m_MyBench : null;

        /// <summary>서버: 그 사람이 배정받은 작업대 (없으면 null = 어디서 일해도 된다).</summary>
        public static Workstation AssignedBench(ulong clientId)
        {
            var w = Instance;
            if (w == null || !w.IsServer || ChapterDirector.Fugitive) return null;
            return w.m_ServerBench.TryGetValue(clientId, out var b) ? b : null;
        }

        /// <summary>그 위치가 이 작업대 앞인가 (배정이 없으면 참).</summary>
        public static bool AtBench(Workstation bench, Vector3 pos)
        {
            if (bench == null) return true;
            Vector3 d = bench.StandPosition - pos;
            return Mathf.Abs(d.y) < 2.5f && new Vector2(d.x, d.z).magnitude <= bench.radius + 0.2f;
        }

        /// <summary>그 위치가 배정받은 방 안인가 (배정이 없으면 참).</summary>
        public static bool InAssigned(string room, Vector3 pos)
        {
            if (room == null) return true;
            var a = RoomAnchor.Get(room);
            return a == null || a.Contains(pos, 0.3f);
        }

        void Update()
        {
            UpdateMarker();
            CheckU01Arrival();
            if (!IsSpawned || !IsServer) return;
            var d = ChapterDirector.Instance;
            if (d == null || !d.IsPlaying) return;
            int ch = ChapterDirector.Current;
            bool roll = d.CurrentBlock == WorkSchedule.Block.RollCall;
            bool rollEnded = m_WasRollCall && !roll;
            m_WasRollCall = roll;
            if (ch != m_LastChapter) { m_LastChapter = ch; m_Round = 0; m_ServerBench.Clear(); ServerAssign(ch); }
            else if (rollEnded) { m_Round++; ServerAssign(ch); }
            else
            {
                // 도중에 들어온 사람도 자기 작업대를 받는다
                foreach (var p in RobotPlayer.All)
                    if (p != null && !m_ServerBench.ContainsKey(p.PlayerId)) { ServerAssign(ch, true); break; }
            }
        }

        /// <summary>서버: 챕터 처음으로 돌아갔다 → 첫 배정부터 다시.</summary>
        public void ServerRestart()
        {
            if (!IsServer) return;
            m_Round = 0;
            m_ServerBench.Clear();
            ServerAssign(ChapterDirector.Current);
        }

        /// <summary>newOnly = 아직 자리가 없는 사람에게만 (다른 사람 자리는 그대로).</summary>
        void ServerAssign(int ch, bool newOnly = false)
        {
            if (!newOnly) m_Server.Clear();
            var plan = ch >= 0 && ch < Plan.Length ? Plan[ch] : null;
            var ids = new List<ulong>();
            foreach (var p in RobotPlayer.All) if (p != null) ids.Add(p.PlayerId);
            ids.Sort();
            // 나간 사람 자리는 비운다. 챕터 1은 방이 바뀌지 않으니 점호가 끝나도 자기 자리를 그대로 쓴다
            foreach (var id in new List<ulong>(m_ServerBench.Keys))
                if (!ids.Contains(id) || (!newOnly && plan != null)) m_ServerBench.Remove(id);
            for (int i = 0; i < ids.Count; i++)
            {
                if (newOnly && m_ServerBench.ContainsKey(ids[i])) continue;
                string room = null;
                if (plan != null)
                {
                    // 혼자면 목표 근처 두 곳을 번갈아, 여럿이면 사람마다 다른 곳에서 시작해 점호마다 돈다
                    int k = ids.Count <= 1 ? m_Round % 2 : (i + m_Round) % plan.Length;
                    room = plan[k];
                    if (RoomAnchor.Get(room) == null) room = plan[0];
                }
                if (room != null) m_Server[ids[i]] = room;
                if (!m_ServerBench.TryGetValue(ids[i], out var bench) || bench == null)
                    m_ServerBench[ids[i]] = bench = PickBench(room ?? "assembly", RobotPlayer.All.Find(p => p != null && p.PlayerId == ids[i]));
                AssignRpc(ids[i], room ?? "", bench != null, bench != null ? bench.StandPosition : Vector3.zero);
            }
        }

        /// <summary>서버: 그 방에서 아직 주인이 없는 가장 가까운 작업대. 모자라면 같이 쓴다.</summary>
        Workstation PickBench(string room, RobotPlayer who)
        {
            var anchor = RoomAnchor.Get(room);
            Vector3 from = who != null ? who.transform.position : Vector3.zero;
            Workstation best = null; float bd = float.MaxValue;
            foreach (var w in Workstation.All)
            {
                if (w == null || (anchor != null && !anchor.Contains(w.StandPosition, 0.3f))) continue;
                float d = (w.StandPosition - from).sqrMagnitude + (m_ServerBench.ContainsValue(w) ? 1e6f : 0f);
                if (d < bd) { bd = d; best = w; }
            }
            return best;
        }

        [Rpc(SendTo.Everyone)]
        void AssignRpc(ulong target, string room, bool hasBench, Vector3 benchPos)
        {
            var me = RobotPlayer.Local;
            if (me == null || me.PlayerId != target) return;
            // 작업대 목록의 순서는 컴퓨터마다 다를 수 있어서 자리 위치로 찾는다
            m_MyBench = null; float bd = 1f;
            if (hasBench)
                foreach (var w in Workstation.All)
                {
                    if (w == null) continue;
                    float dd = (w.StandPosition - benchPos).sqrMagnitude;
                    if (dd < bd) { bd = dd; m_MyBench = w; }
                }
            string before = m_Mine;
            m_Mine = string.IsNullOrEmpty(room) ? null : room;
            m_ShowUntil = m_Mine != null ? Time.time + 6f : 0f;
            if (m_Mine != null && m_Mine != before && RobotTalk.Instance != null)
            {
                int ch = ChapterDirector.Current;
                string line = ch >= 4 ? $"{me.UnitName}. 관찰이 쉬운 자리로 이동하십시오. 이유는 묻지 않아도 됩니다."
                    : ch == 2 && m_Moves == 0 ? "U-07, U-11, U-15, U-19. 네 유닛의 자리는 제가 직접 정합니다. 사유: 이력 참조."
                    : m_Moves == 0 ? $"{me.UnitName}. 오차 원인 확인을 위해 작업 위치를 변경합니다."
                    : $"{me.UnitName}. 작업대는 정상이었습니다. 위치를 다시 변경합니다.";
                m_Moves++;
                RobotTalk.Instance.ShowLine("오르도", line, 5f);
                m_U01Pending = true;
            }
            if (m_Marker != null) { Destroy(m_Marker); m_Marker = null; }
        }

        float m_ShowUntil;
        int m_Moves, m_U01Seen;
        bool m_U01Pending;

        /// <summary>새 배정 구역에 처음 들어서면: U-01이 막 점검을 마치고 떠난 자리다 (이 컴퓨터만).</summary>
        void CheckU01Arrival()
        {
            if (!m_U01Pending || m_Mine == null || RobotTalk.Instance == null) return;
            var me = RobotPlayer.Local;
            if (me == null || !InAssigned(m_Mine, me.transform.position)) return;
            m_U01Pending = false;
            RobotTalk.Instance.ShowLine("", m_U01Seen++ == 0
                ? "(U-01이 공구함을 닫고 떠난다. 작업대에 '점검 완료' 딱지가 붙어 있다.)"
                : "(또 U-01이다. 점검표의 고장 칸은 비어 있다.)", 5f);
        }
        /// <summary>새 배정 알림 (HUD가 띄운다).</summary>
        public static string Banner => Instance != null && Instance.m_Mine != null && Time.time < Instance.m_ShowUntil
            ? $"새 작업 배정 · {NameOf(Instance.m_Mine)}\n바닥에 파란 고리가 있는 내 작업대에서 일하세요" : null;

        /// <summary>목표 칸에 붙는 한 줄.</summary>
        public static string ObjectiveLine
        {
            get
            {
                string r = Mine;
                if (r == null) return "";
                var me = RobotPlayer.Local;
                bool inside = me != null && InAssigned(r, me.transform.position);
                return $"\n<color=#9fe8ff>배정 구역</color> · {NameOf(r)}" + (inside ? "" : " <color=#ffb050>(지금 구역 밖: 오래 있으면 의심이 올라요)</color>");
            }
        }

        /// <summary>내 작업대 앞에 파란 고리를 띄운다 (내 화면에만).</summary>
        void UpdateMarker()
        {
            var bench = MyBench;
            if (bench == null) { if (m_Marker != null) m_Marker.SetActive(false); return; }
            if (m_Marker == null)
            {
                m_Marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                m_Marker.name = "AssignMarker";
                Destroy(m_Marker.GetComponent<Collider>());
                m_Marker.transform.position = bench.StandPosition + Vector3.up * 0.02f;
                m_Marker.transform.localScale = new Vector3(1.2f, 0.01f, 1.2f);
                m_Marker.GetComponent<Renderer>().sharedMaterial = MaterialUtil.CreateEmissive(new Color(0.3f, 0.85f, 1f), 1.6f);
            }
            m_Marker.SetActive(true);
        }
    }
}
