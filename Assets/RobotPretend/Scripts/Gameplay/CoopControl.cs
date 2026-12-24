using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 챕터 1~2 협동 목표 (준비 → 훔치기 → 빠져나가기). 둘이 나누면 빠르고 안전하고, 혼자서도 막히지 않는다.
    /// - 챕터 1 준비: 첫 점호를 넘기고 작업 할당량을 채우면 목표 칸에 부품 위치가 보인다.
    /// - 챕터 1 칩 (읽어 주기/찾기): 보급실 단말기에서 칸 번호를 본 사람만 번호를 안다. 그 번호 칸 사물함만 열린다.
    /// - 챕터 1 기판 (시선 끌기): 조립 라인 끝 비상 정지 레버 → 경비 로봇이 10초 동안 라인 끝을 확인하러 간다 (혼자면 5초 뒤에).
    /// - 챕터 2 준비 (읽어 주기/찾기): 보관실 기록 단말기의 재고 번호 → 그 선반 칸만 열린다.
    /// - 챕터 2 노즐 (시선 끌기): 도장 부스 콘솔 → 안개 8초 (혼자면 4초 뒤에).
    /// - 챕터 2 빠져나가기 (붙잡기): 적재대 문 콘솔 곁에 서 있는 동안 적재대가 열리고, 떠나면 20초 뒤 닫힌다.
    /// 읽은 번호는 그 사람 화면에만 뜨고, 혼자 할 때는 목표 칸에 메모로 남는다.
    /// </summary>
    public class CoopControl : NetworkBehaviour
    {
        public static CoopControl Instance { get; private set; }

        [Header("챕터 1")]
        public Transform stallTerminal;
        public Transform stallLocker;
        public Transform stallLockerDoor;
        public Part chipPart;
        public int stallNumber = 47;
        public Transform estopLever;
        public Transform estopHandle;
        public Transform estopTarget;

        [Header("챕터 2")]
        public Transform recordsTerminal;
        public Transform shelfSlot;
        public Transform shelfDoor;
        public Part shelfPart;
        public string stockCode = "B-3";
        public Transform mistConsole;
        public Transform dockConsole;
        public Transform dockShutter;

        public float range = 1.8f;

        readonly NetworkVariable<bool> m_Prepared = new NetworkVariable<bool>();
        readonly NetworkVariable<bool> m_StallOpen = new NetworkVariable<bool>();
        readonly NetworkVariable<bool> m_ShelfOpen = new NetworkVariable<bool>();
        readonly NetworkVariable<double> m_LeverAt = new NetworkVariable<double>(-999);
        readonly NetworkVariable<double> m_MistFrom = new NetworkVariable<double>(-999);
        readonly NetworkVariable<double> m_MistUntil = new NetworkVariable<double>(-999);
        readonly NetworkVariable<ulong> m_DockHolder = new NetworkVariable<ulong>(ulong.MaxValue);
        readonly NetworkVariable<double> m_DockCloseAt = new NetworkVariable<double>(-999);

        // 이 컴퓨터의 플레이어가 읽은 번호 (다른 사람은 모른다)
        bool m_KnowStall, m_KnowCode;
        bool m_SrvKnowStall, m_SrvKnowCode; // 서버: 누군가(사람이든 AI든) 번호를 봤다
        float m_ShowUntil;
        string m_ShowText;
        int m_LastChapter = -1;
        bool m_LeverInvestigated;
        Vector3 m_ShutterClosed;

        public const float LeverSeconds = 10f, MistSeconds = 8f, DockCloseDelay = 20f;
        static bool Solo => RobotPlayer.All.Count <= 1;

        // ---------------- 챕터 3~10 공통 장치 (CoopDevice) ----------------
        NetworkList<double> m_Times;   // 장치마다: Read=읽은 때, Lock=연 때, Distract=켜질 때, Hold=닫힐 때, Switch=누른 때
        NetworkList<ulong> m_Holders;  // Hold 장치를 붙잡은 사람
        NetworkList<double> m_GroupAt; // group마다 풀린 때 (-1 = 아직)
        readonly List<string> m_Groups = new List<string>();
        bool[] m_Fired;                // 서버: Distract가 경비 로봇을 이미 보냈는가
        readonly HashSet<int> m_ReadLocal = new HashSet<int>(); // 이 컴퓨터의 플레이어가 읽은 Read 장치

        static int Players => Mathf.Max(1, RobotPlayer.All.Count);

        void Awake()
        {
            m_Times = new NetworkList<double>();
            m_Holders = new NetworkList<ulong>();
            m_GroupAt = new NetworkList<double>();
            Instance = this;
            if (dockShutter != null) m_ShutterClosed = dockShutter.localPosition;
        }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        void BuildGroups()
        {
            m_Groups.Clear();
            foreach (var d in CoopDevice.All)
                if (!string.IsNullOrEmpty(d.group) && !m_Groups.Contains(d.group)) m_Groups.Add(d.group);
            m_Groups.Sort(string.CompareOrdinal);
        }

        public override void OnNetworkSpawn()
        {
            BuildGroups();
            var devs = CoopDevice.All;
            m_Fired = new bool[devs.Count];
            if (!IsServer) return;
            if (HostMigration.KeepProgress && m_Times.Count == devs.Count && m_GroupAt.Count == m_Groups.Count) return; // 방장을 이어받았다: 장치 상태 그대로
            m_Times.Clear(); m_Holders.Clear(); m_GroupAt.Clear();
            for (int i = 0; i < devs.Count; i++) { m_Times.Add(-999); m_Holders.Add(ulong.MaxValue); }
            for (int i = 0; i < m_Groups.Count; i++) m_GroupAt.Add(-1);
        }

        int Index(CoopDevice d) => CoopDevice.All.IndexOf(d);
        bool Ready(int i) => IsSpawned && i >= 0 && i < m_Times.Count;
        int GroupIndex(string g) => string.IsNullOrEmpty(g) ? -1 : m_Groups.IndexOf(g);
        bool GroupDone(string g)
        {
            int gi = GroupIndex(g);
            return gi >= 0 && gi < m_GroupAt.Count && m_GroupAt[gi] >= 0;
        }
        double GroupAt(string g)
        {
            int gi = GroupIndex(g);
            return gi >= 0 && gi < m_GroupAt.Count ? m_GroupAt[gi] : -1;
        }

        /// <summary>그룹을 풀려면 몇 개가 필요한가: 4명 기준 전부, 2~3명이면 인원수만큼, 혼자면 전부(대신 시간 제한 없음).</summary>
        static int Needed(int count) => Solo ? count : Mathf.Min(count, Players);

        static bool EffectOn(CoopDevice.Effect e)
        {
            var c = Instance;
            if (c == null || !c.IsSpawned) return false;
            foreach (var d in CoopDevice.All)
            {
                if (d.kind != CoopDevice.Kind.Switch || d.effect != e || d.chapter != ChapterDirector.Current) continue;
                double at = c.GroupAt(d.group);
                if (at < 0) continue;
                if (e == CoopDevice.Effect.Ch10Ready) return true;
                if (GameClock.Now < at + d.seconds) return true;
            }
            return false;
        }

        /// <summary>챕터 5: 콘솔을 함께 눌러 감시 카메라를 잠시 끈 상태.</summary>
        public static bool CamerasOff => EffectOn(CoopDevice.Effect.CamerasOff);
        /// <summary>챕터 8: 냉각수 밸브를 함께 잠가 랙이 더 식는 중.</summary>
        public static bool RackCoolBonus => EffectOn(CoopDevice.Effect.RackCoolBonus);
        /// <summary>챕터 10: 수용소 잠금을 다 풀었는가 (장치가 없으면 항상 참).</summary>
        public static bool Ch10Ready
        {
            get
            {
                bool any = false;
                foreach (var d in CoopDevice.All) if (d.effect == CoopDevice.Effect.Ch10Ready) { any = true; break; }
                return !any || EffectOn(CoopDevice.Effect.Ch10Ready);
            }
        }

        // ---------------- 다른 스크립트가 묻는 것 ----------------

        public static bool PartUnlocked(Part p)
        {
            var c = Instance;
            if (c == null || p == null) return false;
            if (p == c.chipPart) return c.m_StallOpen.Value;
            if (p == c.shelfPart) return c.m_ShelfOpen.Value;
            var devs = CoopDevice.All;
            for (int i = 0; i < devs.Count; i++)
            {
                var d = devs[i];
                if (d.kind != CoopDevice.Kind.Lock || d.parts == null || System.Array.IndexOf(d.parts, p) < 0) continue;
                if (c.Ready(i) && c.m_Times[i] > 0) return true;
            }
            return false;
        }

        /// <summary>안개를 콘솔로 뿜는 중인가 (PaintMist가 묻는다).</summary>
        public static bool MistForced
        {
            get
            {
                var c = Instance;
                return c != null && c.IsSpawned && GameClock.Now >= c.m_MistFrom.Value && GameClock.Now < c.m_MistUntil.Value;
            }
        }

        /// <summary>챕터 2 적재대 문이 열려 있는가. 닫혀 있으면 부품을 실을 수 없다.</summary>
        public static bool DockOpen
        {
            get
            {
                var c = Instance;
                if (c == null || !c.IsSpawned || c.dockConsole == null) return true;
                return c.m_DockHolder.Value != ulong.MaxValue || GameClock.Now < c.m_DockCloseAt.Value;
            }
        }

        public static bool CanDeliver(int chapter)
        {
            if (chapter == 2) return DockOpen;
            var c = Instance;
            if (c == null || !c.IsSpawned) return true;
            var devs = CoopDevice.All;
            bool any = false;
            for (int i = 0; i < devs.Count; i++)
            {
                var d = devs[i];
                if (d.kind != CoopDevice.Kind.Hold || d.chapter != chapter || !c.Ready(i)) continue;
                any = true;
                if (c.m_Holders[i] != ulong.MaxValue || GameClock.Now < c.m_Times[i]) return true;
            }
            return !any;
        }

        /// <summary>목표 칸에 덧붙일 줄 (이 컴퓨터 기준).</summary>
        // ---------------- 챕터 1 훈련 (첫 점호까지 로봇인 척 버티기) ----------------
        public const int TrainQuota = 0, TrainFirmware = 1, TrainTalk = 2, TrainHabit = 3, TrainKnock = 4, TrainRole = 5;
        const int TrainAll = (1 << 6) - 1;
        readonly Dictionary<ulong, int> m_Train = new Dictionary<ulong, int>();
        readonly Dictionary<ulong, float> m_HabitWatch = new Dictionary<ulong, float>();
        int m_MyTrain, m_MyRole;
        bool m_SkippedEarly, m_WasFirmware;
        NpcHabit[] m_Habits; float m_HabitsAt = -99f;
        Transform m_BoardSpot;

        static readonly string[] RoleText =
        {
            "정찰: 조립홀 북동쪽 상자 더미까지 걸어가 보기 (회로 기판 자리)",
            "정찰: 보급실 서쪽 벽 오르도 재고 화면 찾기",
            "정찰: 조립홀 서쪽 끝 비상 정지 레버 찾기 (경비 로봇 순찰길)",
            "정찰: 충전 숙소 북동쪽 구석 사물함 찾기",
        };

        /// <summary>서버: 훈련 한 가지를 마쳤다.</summary>
        public static void ServerTrain(ulong id, int bit)
        {
            var c = Instance;
            if (c == null || !c.IsSpawned || !c.IsServer || ChapterDirector.Current != 1 || c.m_Prepared.Value) return;
            c.m_Train.TryGetValue(id, out int bits);
            if ((bits & (1 << bit)) != 0) return;
            bits |= 1 << bit;
            c.m_Train[id] = bits;
            c.TrainRpc(id, bits);
        }

        /// <summary>서버: 누군가 두드렸다. 동료 곁(8 m)에서 두드리면 훈련 완료 (혼자면 아무 데서나).</summary>
        public static void ServerKnock(RobotPlayer who)
        {
            if (who == null) return;
            if (Solo) { ServerTrain(who.PlayerId, TrainKnock); return; }
            foreach (var p in RobotPlayer.All)
                if (p != null && p != who && (p.transform.position - who.transform.position).sqrMagnitude < 64f)
                { ServerTrain(who.PlayerId, TrainKnock); ServerTrain(p.PlayerId, TrainKnock); }
        }

        [Rpc(SendTo.Everyone)]
        void TrainRpc(ulong target, int bits)
        {
            var me = RobotPlayer.Local;
            if (me == null || me.PlayerId != target) return;
            int newBits = bits & ~m_MyTrain;
            m_MyTrain = bits;
            if (newBits != 0 && s_Clank != null) AudioMix.PlayAt(s_Clank, me.transform.position, 0.35f);
        }

        int RoleOf(RobotPlayer p)
        {
            var ids = new List<ulong>();
            foreach (var q in RobotPlayer.All) if (q != null && !q.IsBot) ids.Add(q.PlayerId); // 훈련 역할은 사람에게만
            ids.Sort();
            return Mathf.Max(0, ids.IndexOf(p.PlayerId)) % RoleText.Length;
        }

        Transform RoleSpot(int role) => role == 0 ? m_BoardSpot : role == 1 ? stallTerminal : role == 2 ? estopLever : stallLocker;

        /// <summary>서버: 훈련 진행 (펌웨어, 할당량, 버릇 관찰, 정찰) 확인 + 다 끝내면 첫 점호를 앞당긴다.</summary>
        void ServerTrainingUpdate(ChapterDirector d)
        {
            if (m_BoardSpot == null)
                foreach (var part in Part.All) if (part != null && part.name == "Part_CircuitBoard") m_BoardSpot = part.transform;
            bool fw = d.CurrentBlock == WorkSchedule.Block.Firmware1 || d.CurrentBlock == WorkSchedule.Block.Firmware2;
            bool fwEnded = m_WasFirmware && !fw;
            m_WasFirmware = fw;
            if (Time.time - m_HabitsAt > 2f) { m_Habits = FindObjectsByType<NpcHabit>(FindObjectsSortMode.None); m_HabitsAt = Time.time; }

            int done = 0, alive = 0;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || p.IsBot || p.Suspicion == null || p.Suspicion.IsDetained || p.Suspicion.IsBrainwashed) continue;
                alive++;
                ulong id = p.PlayerId;
                Vector3 pos = p.transform.position;
                if (p.Suspicion.QuotaMet) ServerTrain(id, TrainQuota);
                if (fwEnded) ServerTrain(id, TrainFirmware);
                // 버릇 있는 로봇을 3초 지켜보기
                bool watching = false;
                if (m_Habits != null)
                    foreach (var h in m_Habits)
                    {
                        if (h == null || h.fake) continue;
                        Vector3 to = h.transform.position - pos; to.y = 0f;
                        if (to.magnitude < 6f && Vector3.Angle(p.transform.forward, to) < 30f) { watching = true; break; }
                    }
                m_HabitWatch.TryGetValue(id, out float wt);
                wt = watching ? wt + Time.deltaTime : 0f;
                m_HabitWatch[id] = wt;
                if (wt > 3f) ServerTrain(id, TrainHabit);
                var spot = RoleSpot(RoleOf(p));
                if (spot != null && (spot.position - pos).sqrMagnitude < 16f && Mathf.Abs(spot.position.y - pos.y) < 2.5f) ServerTrain(id, TrainRole);
                m_Train.TryGetValue(id, out int bits);
                if ((bits & TrainAll) == TrainAll) done++;
            }
            // 모두 훈련을 끝냈는데 첫 점호까지 한참 남았으면: 충전 시간으로 앞당긴다 (첫 사이클만)
            if (!m_SkippedEarly && alive > 0 && done == alive && d.CycleIndex == 0 && d.CycleElapsed < 7f * 60f - 10f)
            {
                m_SkippedEarly = true;
                d.ServerSkipTo(7f * 60f);
                if (RobotTalk.Instance != null) RobotTalk.Instance.ServerBroadcastLine("오르도", "작업 효율 우수. 충전 시간을 앞당깁니다.", 4f);
            }
        }

        string TrainingText()
        {
            var me = RobotPlayer.Local;
            int role = me != null ? RoleOf(me) : 0;
            var items = new (int bit, string text)[]
            {
                (TrainQuota, "배정된 작업대(바닥의 파란 고리)에서 할당량 마저 채우기 (깨어나기 전에 반쯤 해 뒀어요 · 작업대를 보고 화면에 뜬 키 순서대로)"),
                (TrainFirmware, "펌웨어 업데이트가 오면 그 자리에 멈춰 있기 (화면이 파래지면 손 떼기)"),
                (TrainTalk, "로봇이 말을 걸면 로봇 말투로 대답하기 (숫자 키 1~3)"),
                (TrainHabit, "버릇이 있는 로봇을 3초 지켜보기 (콧노래, 손가락 두드리기 등)"),
                (TrainKnock, Solo ? "K로 세 번 두드리기 (동료 확인 신호)" : "동료 곁에서 K로 세 번 두드리기 (동료 확인 신호)"),
                (TrainRole, (Solo ? "" : "내 일 · ") + RoleText[role]),
            };
            var sb = new System.Text.StringBuilder("\n<color=#ffd36b>로봇인 척 버티기</color> · 첫 점호(8:00)를 의심 없이 넘기면 한서진의 신호가 열려요");
            string next = null;
            foreach (var (bit, text) in items)
            {
                bool ok = (m_MyTrain & (1 << bit)) != 0;
                sb.Append(ok ? $"\n  <color=#88ff99>✓</color> <color=#aaaaaa>{text}</color>" : $"\n  ○ {text}");
                if (!ok && next == null) next = text;
            }
            sb.Append(next != null ? $"\n<color=#9fe8ff>다음 할 일</color> · {next}" : "\n<color=#9fe8ff>다음 할 일</color> · 점호 때 조립홀 북쪽 노란 줄에 서기");
            return sb.ToString();
        }

        public static string ObjectiveExtra(int chapter)
        {
            var c = Instance;
            if (c == null || !c.IsSpawned) return "";
            if (chapter == 1)
            {
                if (!c.m_Prepared.Value) return c.TrainingText();
                string s = "\n<color=#9fe8ff>부품 위치</color>: 회로 기판 = 조립홀 북동쪽 상자 뒤 · 신호 안테나 = 보급실 · 판독 칩 = 충전 숙소 사물함 · 전원 셀 = 숙소 남쪽 충전기";
                s += "\n<color=#aaaaaa>배우기 · 작은 부품은 숫자 1~5로 소지품 칸에 넣었다 꺼내요 · 포장대에서 F로 상자에 담으면 덜 수상해요 · 보급실 기록을 들으면 Shift로 달릴 수 있어요</color>";
                if (!Solo) s += "\n역할 예시 · 한 명은 레버로 경비를 끌고, 한 명은 기판을, 한 명은 단말기 번호를 읽어 사물함을, 한 명은 포장대에서 상자에 담아 옮겨요";
                if (!c.m_StallOpen.Value)
                    s += c.m_KnowStall && Solo ? $"\n메모: 판독 칩은 충전 숙소 <b>{c.stallNumber}번 칸</b> 사물함" : "\n판독 칩 사물함 번호는 보급실 오르도 화면 단말기에서 볼 수 있어요";
                s += "\n조립 라인 끝 비상 정지 레버를 당기면 경비 로봇이 그쪽을 보러 가요" + (Solo ? " (혼자면 5초 뒤)" : "");
                return s;
            }
            if (chapter == 2)
            {
                string s = "";
                if (!c.m_ShelfOpen.Value)
                    s += c.m_KnowCode && Solo ? $"\n메모: 냉각 팬은 선반 <b>{c.stockCode}</b>" : "\n냉각 팬이 어느 선반에 있는지는 보관실 기록 단말기에서 볼 수 있어요";
                s += "\n도장 부스 벽 콘솔로 안개를 뿜을 수 있어요" + (Solo ? " (혼자면 4초 뒤)" : "");
                s += DockOpen ? "\n적재대 문이 열려 있어요!" : "\n적재대 문이 닫혀 있어요. 보관실 남쪽 문 옆 콘솔 곁에 서 있으면 열려요";
                return s;
            }
            if (chapter >= 3)
            {
                string g = c.GenericObjective(chapter);
                if (chapter == 4 && !ClueDirector.IsFoundId("ch4_wake")) g += "\n<color=#aaaaaa>(선택) 비밀기지 무전기 듣기</color>";
                return g;
            }
            return "";
        }

        string GenericObjective(int chapter)
        {
            var sb = new System.Text.StringBuilder();
            var devs = CoopDevice.All;
            var shownGroups = new HashSet<string>();
            for (int i = 0; i < devs.Count; i++)
            {
                var d = devs[i];
                if (d.chapter != chapter || !Ready(i)) continue;
                switch (d.kind)
                {
                    case CoopDevice.Kind.Read:
                        if (Solo && m_ReadLocal.Contains(i)) sb.Append($"\n메모 · {d.label}: {d.info}");
                        else if (!GroupDone(d.group) && shownGroups.Add(d.group))
                        {
                            int n = 0, read = 0;
                            for (int j = 0; j < devs.Count; j++) if (devs[j].kind == CoopDevice.Kind.Read && devs[j].group == d.group) { n++; if (m_Times[j] > 0) read++; }
                            sb.Append(n > 1 ? $"\n{d.label} 등 단말기 {Needed(n)}곳을 읽어야 잠금이 풀려요 ({read}/{Needed(n)})" : $"\n{d.label}에서 잠금 정보를 볼 수 있어요");
                        }
                        break;
                    case CoopDevice.Kind.Lock:
                        if (m_Times[i] <= 0) sb.Append(GroupDone(d.group) ? $"\n{d.label}: 이제 열 수 있어요" : $"\n{d.label}: 잠겨 있어요");
                        break;
                    case CoopDevice.Kind.Distract:
                        sb.Append($"\n{d.label}로 경비 로봇을 {d.seconds:0}초 동안 끌 수 있어요" + (Solo ? $" (혼자면 {d.soloDelay:0}초 뒤)" : ""));
                        break;
                    case CoopDevice.Kind.Hold:
                        bool open = m_Holders[i] != ulong.MaxValue || GameClock.Now < m_Times[i];
                        sb.Append(open ? "\n부품 싣는 곳이 열려 있어요!" : $"\n부품 싣는 곳이 닫혀 있어요. {d.label} 곁에 누가 서 있어야 열려요");
                        break;
                    case CoopDevice.Kind.Switch:
                        if (!shownGroups.Add(d.group)) break;
                        int total = 0, on = 0;
                        for (int j = 0; j < devs.Count; j++)
                            if (devs[j].kind == CoopDevice.Kind.Switch && devs[j].group == d.group)
                            {
                                total++;
                                if (Ready(j) && m_Times[j] > 0 && (d.window <= 0f || Solo || GameClock.Now - m_Times[j] < d.window)) on++;
                            }
                        int need = Needed(total);
                        if (d.effect == CoopDevice.Effect.Ch10Ready)
                            sb.Append(GroupDone(d.group) ? "\n수용소 잠금이 모두 풀렸어요" : $"\n{d.label} {need}곳을 모두 풀어야 방송이 나가요 ({Mathf.Min(on, need)}/{need})");
                        else if (EffectOn(d.effect))
                            sb.Append(d.effect == CoopDevice.Effect.CamerasOff ? "\n감시 카메라가 꺼져 있어요!" : "\n냉각수 밸브가 잠겨 랙이 식는 중!");
                        else
                            sb.Append($"\n{d.label} {need}곳을 " + (Solo || d.window <= 0f ? "모두" : $"{d.window:0}초 안에 함께") + $" 켜면 {(d.effect == CoopDevice.Effect.CamerasOff ? $"카메라가 {d.seconds:0}초 꺼져요" : $"랙이 {d.seconds:0}초 식어요")} ({on}/{need})");
                        break;
                }
            }
            return sb.ToString();
        }

        // ---------------- 상호작용 ----------------

        bool Near(Transform t, Vector3 p) => t != null && (t.position - p).sqrMagnitude < range * range && Mathf.Abs(t.position.y - p.y) < 2.2f && RobotPlayer.LooksAt(t.position);
        static int Ch => ChapterDirector.Current;

        public string GetHint(RobotPlayer me)
        {
            if (me == null || !IsSpawned) return null;
            Vector3 p = me.transform.position;
            if (Ch >= 3)
            {
                var devs = CoopDevice.All;
                for (int i = 0; i < devs.Count; i++)
                {
                    var d = devs[i];
                    if (d.chapter != Ch || !Ready(i) || !d.Near(p)) continue;
                    switch (d.kind)
                    {
                        case CoopDevice.Kind.Read: return $"[F] {d.label} 보기";
                        case CoopDevice.Kind.Lock: return m_Times[i] > 0 ? null : GroupDone(d.group) ? $"[F] {d.label} 열기" : null; // 잠긴 건 로봇 시야 표시가 미리 보여 준다
                        case CoopDevice.Kind.Distract: return GameClock.Now - m_Times[i] < d.seconds + 5f ? $"{d.label} · 방금 썼어요" : $"[F] {d.label} · 경비 유인";
                        case CoopDevice.Kind.Hold: return m_Holders[i] == me.PlayerId ? $"{d.label} 붙잡는 중 · 떠나면 {d.seconds:0}초 뒤 닫혀요" : $"[F] {d.label} 붙잡기 · 곁에 있으면 열려요";
                        case CoopDevice.Kind.Switch: return GroupDone(d.group) && d.effect == CoopDevice.Effect.Ch10Ready ? $"{d.label} · 풀림" : $"[F] {d.label} 켜기";
                    }
                }
                return null;
            }
            if (Ch == 1)
            {
                if (Near(stallTerminal, p)) return "[F] 오르도 화면 보기 · 칩 칸 번호";
                if (Near(stallLocker, p) && !m_StallOpen.Value) return m_KnowStall ? $"[F] {stallNumber}번 칸 사물함 열기" : "잠긴 사물함 · 칸 번호가 필요해요";
                if (Near(estopLever, p)) return GameClock.Now - m_LeverAt.Value < LeverSeconds + 5f ? "비상 정지 레버 · 방금 당겼어요" : "[F] 비상 정지 레버 · 경비 유인";
            }
            else if (Ch == 2)
            {
                if (Near(recordsTerminal, p)) return "[F] 기록 단말기 보기 · 재고 위치";
                if (Near(shelfSlot, p) && !m_ShelfOpen.Value) return m_KnowCode ? $"[F] 선반 {stockCode} 칸 열기" : "잠긴 선반 · 재고 번호가 필요해요";
                if (Near(mistConsole, p)) return MistForced || GameClock.Now < m_MistFrom.Value ? "안개 콘솔 · 뿜는 중" : "[F] 도장 안개 · 카메라 8초 가림";
                if (Near(dockConsole, p)) return m_DockHolder.Value == me.PlayerId ? "적재대 문 붙잡는 중 · 떠나면 20초 뒤 닫혀요" : "[F] 적재대 문 붙잡기 · 곁에 있으면 열려요";
            }
            return null;
        }

        /// <summary>AI 동료가 눌러도 되는 장치 앞인가 (레버, 안개, 붙잡기, 동시 스위치, 시선 끌기). 단말기 읽기와 잠금은 사람이 푼다.</summary>
        public static bool BotMayUse(Vector3 p)
        {
            var c = Instance;
            if (c == null || !c.IsSpawned) return false;
            if (Ch >= 3)
            {
                var devs = CoopDevice.All;
                for (int i = 0; i < devs.Count; i++)
                {
                    var d = devs[i];
                    if (d.chapter != Ch || !d.Near(p)) continue;
                    return d.kind == CoopDevice.Kind.Hold || d.kind == CoopDevice.Kind.Switch || d.kind == CoopDevice.Kind.Distract;
                }
                return false;
            }
            if (Ch == 1) return c.Near(c.estopLever, p);
            if (Ch == 2) return c.Near(c.mistConsole, p) || c.Near(c.dockConsole, p);
            return false;
        }

        /// <summary>AI 동료가 눌러도 되는 장치들의 위치 (명령 대상 찾기용).</summary>
        public static void BotDevices(List<Vector3> into)
        {
            into.Clear();
            var c = Instance;
            if (c == null) return;
            if (Ch >= 3)
            {
                foreach (var d in CoopDevice.All)
                    if (d.chapter == Ch && (d.kind == CoopDevice.Kind.Hold || d.kind == CoopDevice.Kind.Switch || d.kind == CoopDevice.Kind.Distract)) into.Add(d.transform.position);
            }
            else if (Ch == 1) { if (c.estopLever != null) into.Add(c.estopLever.position); }
            else if (Ch == 2)
            {
                if (c.mistConsole != null) into.Add(c.mistConsole.position);
                if (c.dockConsole != null) into.Add(c.dockConsole.position);
            }
        }

        /// <summary>그 위치의 장치가 붙잡기/동시 스위치처럼 계속 지켜야 하는 것인가.</summary>
        public static bool BotKeepsPressing(Vector3 p)
        {
            if (Ch >= 3)
                foreach (var d in CoopDevice.All)
                    if (d.chapter == Ch && d.Near(p)) return d.kind == CoopDevice.Kind.Hold || d.kind == CoopDevice.Kind.Switch;
            if (Ch == 2 && Instance != null) return Instance.Near(Instance.dockConsole, p);
            return false;
        }

        public bool TryInteract(RobotPlayer me)
        {
            if (me == null || !IsSpawned) return false;
            Vector3 p = me.transform.position;
            if (Ch >= 3)
            {
                var devs = CoopDevice.All;
                for (int i = 0; i < devs.Count; i++)
                {
                    var d = devs[i];
                    if (d.chapter != Ch || !Ready(i) || !d.Near(p)) continue;
                    if (d.kind == CoopDevice.Kind.Read)
                    {
                        m_ReadLocal.Add(i);
                        Show($"{d.label}\n{d.info}" + (Solo ? "\n(목표 칸에 메모해 뒀어요)" : "\n동료에게 알려 주세요"));
                    }
                    else if (d.kind == CoopDevice.Kind.Lock && m_Times[i] <= 0 && !GroupDone(d.group))
                    {
                        return true; // 아직 못 연다 (로봇 시야 표시에 "번호 필요"로 보인다)
                    }
                    DeviceRpc(i);
                    return true;
                }
                return false;
            }
            if (Ch == 1)
            {
                if (Near(stallTerminal, p))
                {
                    m_KnowStall = true;
                    KnowRpc(0);
                    Show($"오르도 재고 화면\n카드 판독 칩 · 보관 위치: 충전 숙소 <b>{stallNumber}번 칸</b>" + (Solo ? "\n(목표 칸에 메모해 뒀어요)" : "\n동료에게 번호를 알려 주세요"));
                    return true;
                }
                if (Near(stallLocker, p) && !m_StallOpen.Value)
                {
                    if (m_KnowStall) OpenRpc(0);
                    else Show("몇 번 칸인지 몰라서 열 수 없어요.\n보급실 오르도 화면 단말기에서 번호를 보세요");
                    return true;
                }
                if (Near(estopLever, p)) { LeverRpc(); return true; }
            }
            else if (Ch == 2)
            {
                if (Near(recordsTerminal, p))
                {
                    m_KnowCode = true;
                    KnowRpc(1);
                    Show($"보관실 재고 기록\n냉각 팬 · 위치: 선반 <b>{stockCode}</b>" + (Solo ? "\n(목표 칸에 메모해 뒀어요)" : "\n동료에게 선반 번호를 알려 주세요"));
                    return true;
                }
                if (Near(shelfSlot, p) && !m_ShelfOpen.Value)
                {
                    if (m_KnowCode) OpenRpc(1);
                    else Show("재고 번호를 몰라서 열 수 없어요.\n보관실 기록 단말기에서 번호를 보세요");
                    return true;
                }
                if (Near(mistConsole, p)) { MistRpc(); return true; }
                if (Near(dockConsole, p)) { DockRpc(); return true; }
            }
            return false;
        }

        void Show(string text) { m_ShowText = text; m_ShowUntil = Time.time + 6f; }

        RobotPlayer Sender(RpcParams rp)
        {
            foreach (var p in RobotPlayer.All) if (p.PlayerId == RobotPlayer.SenderId(rp.Receive.SenderClientId)) return p;
            return null;
        }

        [Rpc(SendTo.Server)]
        void OpenRpc(int which, RpcParams rp = default)
        {
            var who = Sender(rp);
            if (who == null) return;
            if (which == 0 && Ch == 1 && Near(stallLocker, who.transform.position)) m_StallOpen.Value = true;
            if (which == 1 && Ch == 2 && Near(shelfSlot, who.transform.position)) m_ShelfOpen.Value = true;
            ClankRpc(who.transform.position);
        }

        [Rpc(SendTo.Server)]
        void LeverRpc(RpcParams rp = default)
        {
            ServerLever(Sender(rp));
        }

        bool ServerLever(RobotPlayer who)
        {
            if (who == null || Ch != 1 || !Near(estopLever, who.transform.position)) return false;
            if (GameClock.Now - m_LeverAt.Value < LeverSeconds + 5f) return false;
            m_LeverAt.Value = GameClock.Now + (Solo ? 5f : 0f); // 혼자면 5초 뒤에 멈춘다
            m_LeverInvestigated = false;
            ClankRpc(who.transform.position);
            return true;
        }

        [Rpc(SendTo.Server)]
        void MistRpc(RpcParams rp = default)
        {
            ServerMist(Sender(rp));
        }

        bool ServerMist(RobotPlayer who)
        {
            if (who == null || Ch != 2 || !Near(mistConsole, who.transform.position)) return false;
            if (GameClock.Now < m_MistUntil.Value) return false;
            double from = GameClock.Now + (Solo ? 4f : 0f);
            m_MistFrom.Value = from;
            m_MistUntil.Value = from + MistSeconds;
            ClankRpc(who.transform.position);
            return true;
        }

        [Rpc(SendTo.Server)]
        void DockRpc(RpcParams rp = default)
        {
            var who = Sender(rp);
            if (who == null || Ch != 2 || !Near(dockConsole, who.transform.position)) return;
            m_DockHolder.Value = who.PlayerId;
            ClankRpc(who.transform.position);
        }

        [Rpc(SendTo.Server)]
        void DeviceRpc(int i, RpcParams rp = default) => ServerDevice(i, Sender(rp));

        void ServerDevice(int i, RobotPlayer who)
        {
            var devs = CoopDevice.All;
            if (who == null || !Ready(i) || i >= devs.Count) return;
            var d = devs[i];
            if (d.chapter != Ch || !d.Near(who.transform.position)) return;
            double now = GameClock.Now;
            switch (d.kind)
            {
                case CoopDevice.Kind.Read:
                    if (m_Times[i] <= 0) m_Times[i] = now;
                    CheckReadGroup(d.group);
                    break;
                case CoopDevice.Kind.Lock:
                    if (GroupDone(d.group) && m_Times[i] <= 0) m_Times[i] = now;
                    break;
                case CoopDevice.Kind.Distract:
                    if (now - m_Times[i] < d.seconds + 5f) return;
                    m_Times[i] = now + (Solo ? d.soloDelay : 0f);
                    m_Fired[i] = false;
                    break;
                case CoopDevice.Kind.Hold:
                    m_Holders[i] = who.PlayerId;
                    break;
                case CoopDevice.Kind.Switch:
                    m_Times[i] = now;
                    CheckSwitchGroup(d);
                    break;
            }
            ClankRpc(who.transform.position);
        }

        void CheckReadGroup(string g)
        {
            int gi = GroupIndex(g);
            if (gi < 0 || m_GroupAt[gi] >= 0) return;
            var devs = CoopDevice.All;
            int n = 0, read = 0;
            for (int j = 0; j < devs.Count; j++) if (devs[j].kind == CoopDevice.Kind.Read && devs[j].group == g) { n++; if (m_Times[j] > 0) read++; }
            if (read >= Needed(n)) m_GroupAt[gi] = GameClock.Now;
        }

        void CheckSwitchGroup(CoopDevice d)
        {
            int gi = GroupIndex(d.group);
            if (gi < 0) return;
            if (m_GroupAt[gi] >= 0 && (d.effect == CoopDevice.Effect.Ch10Ready || GameClock.Now < m_GroupAt[gi] + d.seconds)) return;
            var devs = CoopDevice.All;
            int n = 0, on = 0;
            for (int j = 0; j < devs.Count; j++)
            {
                if (devs[j].kind != CoopDevice.Kind.Switch || devs[j].group != d.group) continue;
                n++;
                if (m_Times[j] > 0 && (d.window <= 0f || Solo || GameClock.Now - m_Times[j] < d.window)) on++;
            }
            if (on >= Needed(n))
            {
                m_GroupAt[gi] = GameClock.Now;
                for (int j = 0; j < devs.Count; j++) if (devs[j].group == d.group && d.effect != CoopDevice.Effect.Ch10Ready) m_Times[j] = -999; // 다음에 다시 쓸 수 있게
            }
        }

        // ---------------- AI 동료가 스스로 맡는 일 ----------------

        public enum BotJobKind { Read, Lock, Distract, Hold, Switch, Press, Repeat, Stand, Knock }
        public struct BotJob
        {
            public BotJobKind kind; public Vector3 pos; public string label, group;
            public bool done;     // 이미 끝남 (번호를 봤다, 열었다)
            public bool usable;   // 지금 할 수 있음 (잠금은 번호를 알아야, 시선 끌기는 다시 쓸 수 있어야)
            public bool busy;     // 누가 붙잡고 있다 / 방금 썼다
            public int dev;       // 3챕터부터: 장치 번호, 1~2챕터: -1 - 종류, 챕터 전용: -100 아래 (ChapterJobs)
            public bool shared;   // 여럿이 같이 해도 되는 일 (승강기 타기)
            public float maxY;    // 이 높이보다 위에 있는 AI는 맡지 않는다 (0 = 제한 없음으로 봄)
        }

        [Rpc(SendTo.Server)]
        void KnowRpc(int which) { if (which == 0) m_SrvKnowStall = true; else m_SrvKnowCode = true; }

        [Rpc(SendTo.Everyone)]
        void ShareKnowRpc(int which) { if (which == 0) m_KnowStall = true; else m_KnowCode = true; }

        [Rpc(SendTo.Everyone)]
        void ShareReadRpc(int i) { m_ReadLocal.Add(i); }

        /// <summary>서버: 지금 챕터에서 AI가 맡을 수 있는 장치 일.</summary>
        public static void BotJobs(List<BotJob> into)
        {
            into.Clear();
            var c = Instance;
            if (c == null || !c.IsSpawned) return;
            double now = GameClock.Now;
            ChapterJobs.Add(into);
            if (Ch == 1)
            {
                if (c.stallTerminal != null) into.Add(new BotJob { kind = BotJobKind.Read, pos = c.stallTerminal.position, label = "보급실 단말기", done = c.m_SrvKnowStall, usable = true, dev = -1 });
                if (c.stallLocker != null) into.Add(new BotJob { kind = BotJobKind.Lock, pos = c.stallLocker.position, label = "칩 사물함", done = c.m_StallOpen.Value, usable = c.m_SrvKnowStall, dev = -2 });
                if (c.estopLever != null) into.Add(new BotJob { kind = BotJobKind.Distract, pos = c.estopLever.position, label = "비상 정지 레버", usable = now - c.m_LeverAt.Value >= LeverSeconds + 5f, busy = now - c.m_LeverAt.Value < LeverSeconds, dev = -3 });
            }
            else if (Ch == 2)
            {
                if (c.recordsTerminal != null) into.Add(new BotJob { kind = BotJobKind.Read, pos = c.recordsTerminal.position, label = "기록 단말기", done = c.m_SrvKnowCode, usable = true, dev = -4 });
                if (c.shelfSlot != null) into.Add(new BotJob { kind = BotJobKind.Lock, pos = c.shelfSlot.position, label = "선반 칸", done = c.m_ShelfOpen.Value, usable = c.m_SrvKnowCode, dev = -5 });
                if (c.mistConsole != null) into.Add(new BotJob { kind = BotJobKind.Distract, pos = c.mistConsole.position, label = "안개 콘솔", usable = now >= c.m_MistUntil.Value, busy = MistForced, dev = -6 });
                if (c.dockConsole != null) into.Add(new BotJob { kind = BotJobKind.Hold, pos = c.dockConsole.position, label = "적재대 문", usable = true, busy = c.m_DockHolder.Value != ulong.MaxValue, dev = -7 });
            }
            else
            {
                var devs = CoopDevice.All;
                for (int i = 0; i < devs.Count && i < c.m_Times.Count; i++)
                {
                    var d = devs[i];
                    if (d.chapter != Ch) continue;
                    var j = new BotJob { pos = d.transform.position, label = d.label, group = d.group, dev = i, usable = true };
                    switch (d.kind)
                    {
                        case CoopDevice.Kind.Read: j.kind = BotJobKind.Read; j.done = c.m_Times[i] > 0; break;
                        case CoopDevice.Kind.Lock: j.kind = BotJobKind.Lock; j.done = c.m_Times[i] > 0; j.usable = c.GroupDone(d.group); break;
                        case CoopDevice.Kind.Distract: j.kind = BotJobKind.Distract; j.usable = now - c.m_Times[i] >= d.seconds + 5f; j.busy = now - c.m_Times[i] < d.seconds; break;
                        case CoopDevice.Kind.Hold: j.kind = BotJobKind.Hold; j.busy = c.m_Holders[i] != ulong.MaxValue; break;
                        case CoopDevice.Kind.Switch: j.kind = BotJobKind.Switch; j.done = c.GroupDone(d.group); j.busy = c.m_Times[i] > 0 && now - c.m_Times[i] < Mathf.Max(1f, d.window); break;
                    }
                    into.Add(j);
                }
            }
        }

        /// <summary>서버: AI가 그 장치 앞에서 일을 한다. 동료에게 할 말을 돌려준다 (없으면 null).</summary>
        public static string ServerBotUse(RobotPlayer bot, BotJob job)
        {
            var c = Instance;
            if (c == null || bot == null || !c.IsServer) return null;
            if (job.dev <= -100) return ChapterJobs.Use(bot, job);
            Vector3 p = bot.transform.position;
            if ((job.pos - p).sqrMagnitude > (c.range + 0.6f) * (c.range + 0.6f)) return null;
            switch (job.dev)
            {
                case -1: if (c.m_SrvKnowStall) return null; c.m_SrvKnowStall = true; c.ShareKnowRpc(0); return $"칩 보관 칸은 {c.stallNumber}번이래";
                case -2: if (!c.m_SrvKnowStall || c.m_StallOpen.Value) return null; c.m_StallOpen.Value = true; c.ClankRpc(p); return "사물함 열었어. 칩 꺼내 가자";
                case -3: return c.ServerLever(bot) ? "레버 당겼어. 경비 저쪽으로 간다" : null;
                case -4: if (c.m_SrvKnowCode) return null; c.m_SrvKnowCode = true; c.ShareKnowRpc(1); return $"냉각 팬은 선반 {c.stockCode}래";
                case -5: if (!c.m_SrvKnowCode || c.m_ShelfOpen.Value) return null; c.m_ShelfOpen.Value = true; c.ClankRpc(p); return "선반 칸 열었어";
                case -6: return c.ServerMist(bot) ? "안개 뿜었어. 카메라 잠깐 가려져" : null;
                case -7: bool first = c.m_DockHolder.Value != bot.PlayerId; c.m_DockHolder.Value = bot.PlayerId; if (first) c.ClankRpc(p); return null;
            }
            if (job.dev < 0 || job.dev >= CoopDevice.All.Count) return null;
            var d = CoopDevice.All[job.dev];
            bool wasRead = d.kind == CoopDevice.Kind.Read && c.Ready(job.dev) && c.m_Times[job.dev] > 0;
            c.ServerDevice(job.dev, bot);
            if (d.kind == CoopDevice.Kind.Read && !wasRead)
            {
                c.ShareReadRpc(job.dev);
                string info = (d.info ?? "").Split('\n')[0];
                return $"{d.label}: {info}";
            }
            return null;
        }

        /// <summary>서버: 이 AI가 지금 무언가(적재대 문, 붙잡기 장치)를 붙잡고 있는가.</summary>
        public static bool IsHolding(RobotPlayer bot)
        {
            var c = Instance;
            if (c == null || bot == null) return false;
            if (c.m_DockHolder.Value == bot.PlayerId) return true;
            for (int i = 0; i < c.m_Holders.Count; i++) if (c.m_Holders[i] == bot.PlayerId) return true;
            return false;
        }

        void ServerUpdateDevices()
        {
            var devs = CoopDevice.All;
            int ch = ChapterDirector.Current;
            for (int i = 0; i < devs.Count && i < m_Times.Count; i++)
            {
                var d = devs[i];
                if (d.chapter != ch) continue;
                if (d.kind == CoopDevice.Kind.Distract && !m_Fired[i] && GameClock.Now >= m_Times[i] && GameClock.Now - m_Times[i] < 1.0)
                {
                    m_Fired[i] = true;
                    var g = GuardRobot.Instance;
                    if (g != null) g.ServerInvestigate(d.guardTarget != null ? d.guardTarget.position : d.transform.position, d.seconds);
                }
                else if (d.kind == CoopDevice.Kind.Hold && m_Holders[i] != ulong.MaxValue)
                {
                    RobotPlayer holder = null;
                    foreach (var p in RobotPlayer.All) if (p.PlayerId == m_Holders[i]) holder = p;
                    if (holder == null || !d.Near(holder.transform.position) || (holder.Suspicion != null && holder.Suspicion.IsDetained))
                    {
                        m_Holders[i] = ulong.MaxValue;
                        // 4명이면 더 빨리 닫힌다 (그만큼 손이 많다)
                        m_Times[i] = GameClock.Now + d.seconds * (Solo ? 3f : Players >= 4 ? 0.6f : Players == 3 ? 0.8f : 1f); // 혼자면 직접 뛰어갈 시간
                    }
                }
            }
            // 효과가 끝난 그룹은 다시 쓸 수 있게 되돌린다 (카메라 끄기, 랙 냉각)
            for (int gi = 0; gi < m_Groups.Count && gi < m_GroupAt.Count; gi++)
            {
                if (m_GroupAt[gi] < 0) continue;
                foreach (var d in devs)
                    if (d.group == m_Groups[gi] && d.kind == CoopDevice.Kind.Switch && d.effect != CoopDevice.Effect.Ch10Ready
                        && GameClock.Now > m_GroupAt[gi] + d.seconds + 20f) { m_GroupAt[gi] = -1; break; }
            }
        }

        static AudioClip s_Clank;
        [Rpc(SendTo.Everyone)]
        void ClankRpc(Vector3 pos)
        {
            if (s_Clank == null) s_Clank = ToneUtil.Beeps(330f, 1, 0.12f, 0f);
            AudioMix.PlayAt(s_Clank, pos + Vector3.up, 0.45f);
        }

        // ---------------- 매 프레임 ----------------

        void Update()
        {
            AnimateLocal();
            if (!IsSpawned || !IsServer) return;
            var d = ChapterDirector.Instance;
            if (d == null) return;

            int ch = ChapterDirector.Current;
            if (ch != m_LastChapter) { m_LastChapter = ch; m_RollVoice = HostMigration.KeepProgress && (d.CycleIndex > 0 || d.CycleElapsed > 8.5f * 60f); if (!HostMigration.KeepProgress) ServerReset(); }

            // 챕터 1 준비: 점호 시간이 지나갔고 누군가 할당량을 채웠다
            if (ch == 1 && !m_Prepared.Value)
            {
                bool quota = false;
                foreach (var p in RobotPlayer.All) if (p != null && p.Suspicion != null && p.Suspicion.QuotaMet) quota = true;
                bool rollDone = d.CycleIndex > 0 || d.CycleElapsed > 8.5f * 60f;
                ServerTrainingUpdate(d);
                // 점호를 들키지 않고 넘긴 유닛에게만 들리는 한서진의 목소리
                if (rollDone && !m_RollVoice)
                {
                    m_RollVoice = true;
                    if (ClueDirector.Instance != null) ClueDirector.Instance.ServerSay("ch1_rollcall", "한서진", StoryLines.RollCall, 4.2f);
                }
                if (quota && rollDone)
                {
                    m_Prepared.Value = true;
                    SignalRpc();
                }
            }

            // 비상 정지 레버: 시간이 되면 경비 로봇을 라인 끝으로
            if (ch == 1 && !m_LeverInvestigated && GameClock.Now >= m_LeverAt.Value && GameClock.Now - m_LeverAt.Value < 1.0)
            {
                m_LeverInvestigated = true;
                var g = GuardRobot.Instance;
                if (g != null) g.ServerInvestigate(estopTarget != null ? estopTarget.position : estopLever.position, LeverSeconds);
            }

            ServerUpdateDevices();

            // 적재대 문: 붙잡은 사람이 떠나면 20초 뒤 닫힌다
            if (m_DockHolder.Value != ulong.MaxValue)
            {
                RobotPlayer holder = null;
                foreach (var p in RobotPlayer.All) if (p.PlayerId == m_DockHolder.Value) holder = p;
                if (holder == null || ch != 2 || !Near(dockConsole, holder.transform.position) || (holder.Suspicion != null && holder.Suspicion.IsDetained))
                {
                    m_DockHolder.Value = ulong.MaxValue;
                    m_DockCloseAt.Value = GameClock.Now + DockCloseDelay * (Players >= 4 ? 0.6f : Players == 3 ? 0.8f : 1f); // 4명 기준으로 짧게
                }
            }
        }

        /// <summary>새 챕터를 시작하거나 체크포인트로 돌아갈 때.</summary>
        public void ServerReset()
        {
            if (!IsServer) return;
            m_Train.Clear(); m_HabitWatch.Clear(); m_SkippedEarly = false;
            m_StallOpen.Value = false;
            m_ShelfOpen.Value = false;
            m_SrvKnowStall = false; m_SrvKnowCode = false;
            m_LeverAt.Value = -999;
            m_MistFrom.Value = -999;
            m_MistUntil.Value = -999;
            m_DockHolder.Value = ulong.MaxValue;
            m_DockCloseAt.Value = -999;
            for (int i = 0; i < m_Times.Count; i++) { m_Times[i] = -999; m_Holders[i] = ulong.MaxValue; }
            for (int i = 0; i < m_GroupAt.Count; i++) m_GroupAt[i] = -1;
            if (m_Fired != null) for (int i = 0; i < m_Fired.Length; i++) m_Fired[i] = false;
            ResetLocalRpc();
        }

        [Rpc(SendTo.Everyone)]
        void ResetLocalRpc() { m_KnowStall = false; m_KnowCode = false; m_ReadLocal.Clear(); m_MyTrain = 0; }

        bool m_RollVoice;

        [Rpc(SendTo.Everyone)]
        void SignalRpc()
        {
            Show("<color=#9fe8ff>한서진의 신호 수신</color>\n부품 위치가 목표 칸에 떴어요");
            var me = RobotPlayer.Local;
            if (me != null) AudioMix.PlayAt(ToneUtil.Sweep(300f, 900f, 0.8f), me.transform.position, 0.5f);
        }

        void AnimateLocal()
        {
            if (!IsSpawned) return;
            float dt = Time.deltaTime;
            if (stallLockerDoor != null)
                stallLockerDoor.localRotation = Quaternion.RotateTowards(stallLockerDoor.localRotation, Quaternion.Euler(0, m_StallOpen.Value ? -100f : 0f, 0), 200f * dt);
            if (shelfDoor != null)
                shelfDoor.localRotation = Quaternion.RotateTowards(shelfDoor.localRotation, Quaternion.Euler(m_ShelfOpen.Value ? -95f : 0f, 0, 0), 200f * dt);
            if (estopHandle != null)
            {
                bool down = GameClock.Now - m_LeverAt.Value < LeverSeconds && GameClock.Now - m_LeverAt.Value > -6f;
                estopHandle.localRotation = Quaternion.RotateTowards(estopHandle.localRotation, Quaternion.Euler(down ? 50f : -30f, 0, 0), 240f * dt);
            }
            if (dockShutter != null)
            {
                Vector3 target = DockOpen ? m_ShutterClosed + Vector3.up * 1.3f : m_ShutterClosed;
                dockShutter.localPosition = Vector3.MoveTowards(dockShutter.localPosition, target, 1.5f * dt);
            }
        }

        void OnGUI()
        {
            if (Time.time > m_ShowUntil || string.IsNullOrEmpty(m_ShowText)) return;
            float sc = Screen.height / 1080f; // 세로 1080 기준 좌표로 그린다
            GUI.matrix = Matrix4x4.Scale(new Vector3(sc, sc, 1f));
            float w = 520f, h = 120f;
            var r = new Rect((Screen.width / sc - w) / 2f, 1080f * 0.22f, w, h);
            GUI.color = new Color(0f, 0f, 0f, 0.82f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
            var st = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.MiddleCenter, richText = true, wordWrap = true };
            st.normal.textColor = new Color(0.6f, 0.95f, 1f);
            Lang.Label(r, GameInput.Localize(m_ShowText), st);
        }
    }
}
