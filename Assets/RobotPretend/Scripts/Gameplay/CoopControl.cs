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
        float m_ShowUntil;
        string m_ShowText;
        int m_LastChapter = -1;
        bool m_LeverInvestigated;
        Vector3 m_ShutterClosed;

        public const float LeverSeconds = 10f, MistSeconds = 8f, DockCloseDelay = 20f;
        static bool Solo => RobotPlayer.All.Count <= 1;

        void Awake()
        {
            Instance = this;
            if (dockShutter != null) m_ShutterClosed = dockShutter.localPosition;
        }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        // ---------------- 다른 스크립트가 묻는 것 ----------------

        public static bool PartUnlocked(Part p)
        {
            var c = Instance;
            if (c == null || p == null) return false;
            if (p == c.chipPart) return c.m_StallOpen.Value;
            if (p == c.shelfPart) return c.m_ShelfOpen.Value;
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

        public static bool CanDeliver(int chapter) => chapter != 2 || DockOpen;

        /// <summary>목표 칸에 덧붙일 줄 (이 컴퓨터 기준).</summary>
        public static string ObjectiveExtra(int chapter)
        {
            var c = Instance;
            if (c == null || !c.IsSpawned) return "";
            if (chapter == 1)
            {
                string s = c.m_Prepared.Value
                    ? "\n<color=#9fe8ff>부품 위치</color>: 회로 기판 = 조립홀 북동쪽 상자 뒤 · 신호 안테나 = 보급실 · 판독 칩 = 충전 숙소 사물함 · 전원 셀 = 숙소 남쪽 충전기"
                    : "\n준비: 첫 점호를 넘기고 작업 할당량을 채우면 부품 위치가 보여요";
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
            return "";
        }

        // ---------------- 상호작용 ----------------

        bool Near(Transform t, Vector3 p) => t != null && (t.position - p).sqrMagnitude < range * range && Mathf.Abs(t.position.y - p.y) < 2.2f;
        static int Ch => ChapterDirector.Current;

        public string GetHint(RobotPlayer me)
        {
            if (me == null || !IsSpawned) return null;
            Vector3 p = me.transform.position;
            if (Ch == 1)
            {
                if (Near(stallTerminal, p)) return "[F] 오르도 화면 단말기 보기 (칩 보관 칸 번호)";
                if (Near(stallLocker, p) && !m_StallOpen.Value) return m_KnowStall ? $"[F] {stallNumber}번 칸 사물함 열기" : "잠긴 사물함 · 몇 번 칸인지 모르면 열 수 없어요";
                if (Near(estopLever, p)) return GameClock.Now - m_LeverAt.Value < LeverSeconds + 5f ? "비상 정지 레버 · 방금 당겼어요" : "[F] 비상 정지 레버 당기기 (경비 로봇을 라인 끝으로)";
            }
            else if (Ch == 2)
            {
                if (Near(recordsTerminal, p)) return "[F] 기록 단말기 보기 (재고 위치)";
                if (Near(shelfSlot, p) && !m_ShelfOpen.Value) return m_KnowCode ? $"[F] 선반 {stockCode} 칸 열기" : "잠긴 선반 칸 · 재고 번호를 모르면 열 수 없어요";
                if (Near(mistConsole, p)) return MistForced || GameClock.Now < m_MistFrom.Value ? "안개 콘솔 · 뿜는 중" : "[F] 도장 안개 뿜기 (카메라 8초 가림)";
                if (Near(dockConsole, p)) return m_DockHolder.Value == me.OwnerClientId ? "적재대 문을 붙잡고 있어요 (떠나면 20초 뒤 닫힘)" : "[F] 적재대 문 열기 (곁에 서 있는 동안 열림)";
            }
            return null;
        }

        public bool TryInteract(RobotPlayer me)
        {
            if (me == null || !IsSpawned) return false;
            Vector3 p = me.transform.position;
            if (Ch == 1)
            {
                if (Near(stallTerminal, p))
                {
                    m_KnowStall = true;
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
            foreach (var p in RobotPlayer.All) if (p.OwnerClientId == rp.Receive.SenderClientId) return p;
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
            var who = Sender(rp);
            if (who == null || Ch != 1 || !Near(estopLever, who.transform.position)) return;
            if (GameClock.Now - m_LeverAt.Value < LeverSeconds + 5f) return;
            m_LeverAt.Value = GameClock.Now + (Solo ? 5f : 0f); // 혼자면 5초 뒤에 멈춘다
            m_LeverInvestigated = false;
            ClankRpc(who.transform.position);
        }

        [Rpc(SendTo.Server)]
        void MistRpc(RpcParams rp = default)
        {
            var who = Sender(rp);
            if (who == null || Ch != 2 || !Near(mistConsole, who.transform.position)) return;
            if (GameClock.Now < m_MistUntil.Value) return;
            double from = GameClock.Now + (Solo ? 4f : 0f);
            m_MistFrom.Value = from;
            m_MistUntil.Value = from + MistSeconds;
            ClankRpc(who.transform.position);
        }

        [Rpc(SendTo.Server)]
        void DockRpc(RpcParams rp = default)
        {
            var who = Sender(rp);
            if (who == null || Ch != 2 || !Near(dockConsole, who.transform.position)) return;
            m_DockHolder.Value = who.OwnerClientId;
            ClankRpc(who.transform.position);
        }

        static AudioClip s_Clank;
        [Rpc(SendTo.Everyone)]
        void ClankRpc(Vector3 pos)
        {
            if (s_Clank == null) s_Clank = ToneUtil.Beeps(330f, 1, 0.12f, 0f);
            AudioSource.PlayClipAtPoint(s_Clank, pos + Vector3.up, 0.8f);
        }

        // ---------------- 매 프레임 ----------------

        void Update()
        {
            AnimateLocal();
            if (!IsSpawned || !IsServer) return;
            var d = ChapterDirector.Instance;
            if (d == null) return;

            int ch = ChapterDirector.Current;
            if (ch != m_LastChapter) { m_LastChapter = ch; ServerReset(); }

            // 챕터 1 준비: 점호 시간이 지나갔고 누군가 할당량을 채웠다
            if (ch == 1 && !m_Prepared.Value)
            {
                bool quota = false;
                foreach (var p in RobotPlayer.All) if (p != null && p.Suspicion != null && p.Suspicion.QuotaMet) quota = true;
                bool rollDone = d.CycleIndex > 0 || d.CycleElapsed > 8.5f * 60f;
                if (quota && rollDone) m_Prepared.Value = true;
            }

            // 비상 정지 레버: 시간이 되면 경비 로봇을 라인 끝으로
            if (ch == 1 && !m_LeverInvestigated && GameClock.Now >= m_LeverAt.Value && GameClock.Now - m_LeverAt.Value < 1.0)
            {
                m_LeverInvestigated = true;
                var g = GuardRobot.Instance;
                if (g != null) g.ServerInvestigate(estopTarget != null ? estopTarget.position : estopLever.position, LeverSeconds);
            }

            // 적재대 문: 붙잡은 사람이 떠나면 20초 뒤 닫힌다
            if (m_DockHolder.Value != ulong.MaxValue)
            {
                RobotPlayer holder = null;
                foreach (var p in RobotPlayer.All) if (p.OwnerClientId == m_DockHolder.Value) holder = p;
                if (holder == null || ch != 2 || !Near(dockConsole, holder.transform.position) || (holder.Suspicion != null && holder.Suspicion.IsDetained))
                {
                    m_DockHolder.Value = ulong.MaxValue;
                    m_DockCloseAt.Value = GameClock.Now + DockCloseDelay;
                }
            }
        }

        /// <summary>새 챕터를 시작하거나 체크포인트로 돌아갈 때.</summary>
        public void ServerReset()
        {
            if (!IsServer) return;
            m_StallOpen.Value = false;
            m_ShelfOpen.Value = false;
            m_LeverAt.Value = -999;
            m_MistFrom.Value = -999;
            m_MistUntil.Value = -999;
            m_DockHolder.Value = ulong.MaxValue;
            m_DockCloseAt.Value = -999;
            ResetLocalRpc();
        }

        [Rpc(SendTo.Everyone)]
        void ResetLocalRpc() { m_KnowStall = false; m_KnowCode = false; }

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
            float w = 520f, h = 120f;
            var r = new Rect((Screen.width - w) / 2f, Screen.height * 0.22f, w, h);
            GUI.color = new Color(0f, 0f, 0f, 0.82f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
            var st = new GUIStyle(GUI.skin.label) { fontSize = 20, alignment = TextAnchor.MiddleCenter, richText = true, wordWrap = true };
            st.normal.textColor = new Color(0.6f, 0.95f, 1f);
            GUI.Label(r, m_ShowText, st);
        }
    }
}
