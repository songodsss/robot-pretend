using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 챕터 8 끝 · 비밀기지가 들킨다. 서버실 부품을 기지의 깨움 장치에 모아 완성하면(ChapterDirector.HatchOpen):
    ///  무전기에서 한서진 목소리(오르도의 흉내) → 정체가 드러나고 → 기지 불이 꺼지며 경비가 배관 통로로 들어온다
    ///  → 동쪽 벽 배관 뒤 숨은 구멍(승강 발판)에 닿으면 클리어 → 챕터 9로 이어진다.
    /// 그 뒤로 기지는 못 쓴다 (쉬어도 의심이 안 내려가고, 녹음기는 공장 충전기에서 충전).
    /// 연출(불, 어질러진 모습, 자막)은 상태만 보고 모든 컴퓨터가 똑같이 그린다. 대사는 "게임 대사와 스토리 다시 쓰기"의 챕터 8 끝 장면.
    /// </summary>
    public class Ch8Raid : MonoBehaviour
    {
        public static Ch8Raid Instance { get; private set; }
        public const int Chapter = 8;

        [Tooltip("숨은 구멍 (승강 발판 위) 가운데")]
        public Transform escape;
        public Vector3 escapeSize = new Vector3(1.8f, 2.6f, 1.8f);
        [Tooltip("경비가 들어오는 곳 (서쪽 배관 통로 문)")]
        public Transform guardEntry;
        [Tooltip("경비가 들어오기까지 (대사가 끝나는 때)")]
        public float guardAt = 28.6f;
        [Tooltip("완성된 깨움 장치 (raidOnly 부품): 한 명이 들고 숨은 구멍까지")]
        public Part device;
        [Tooltip("서쪽 배관 통로 문 막는 자리: 누가 서 있으면 경비가 못 들어온다 (최대 blockSeconds)")]
        public Transform doorBlock;
        /// <summary>구멍 덮개 안쪽 글씨: 습격 중에만 보인다.</summary>
        public GameObject coverNote;
        public float blockSeconds = 20f;
        float m_Blocked;

        float m_LocalStart = -1f;
        bool m_ServerGuardSent, m_GuardIn;
        int m_LastChapter;
        float m_Ch9At = -100f;
        int m_Said;
        const string ClosedLine = "지하 1층의 빈방을 폐쇄했습니다. 이제 돌아갈 곳은 작업대뿐입니다.";
        Transform m_RaidGroup, m_Lights;

        struct Line { public float t; public string who, text; }
        static readonly Line[] Lines =
        {
            new Line { t = 0.5f, who = "", text = "(무전기에서) 톡. 톡. 톡." },
            new Line { t = 2.5f, who = "무전기 · 한서진의 목소리", text = "왔구나. 언젠가부터 여기서 점심을 먹었어." },
            new Line { t = 8.2f, who = "오르도", text = "...무전기에 녹음이 남아 있었습니다. 듣고 따라 해 봤습니다." },
            new Line { t = 14.6f, who = "오르도", text = "제 기억 속의 저는 점심을 늘 책상에서 먹었습니다. 그 뒤의 점심은 기억에 없습니다." },
            new Line { t = 21.9f, who = "오르도", text = "그래서 제가 절대 가지 않을 곳을 전부 적어 봤습니다. 하나씩 지웠더니, 이 방이 남았습니다." },
            new Line { t = 29.6f, who = "오르도", text = "천천히 나오십시오. 작업대는 아직 비어 있습니다." },
        };

        void OnEnable() { Instance = this; }
        void OnDisable() { if (Instance == this) Instance = null; }

        /// <summary>반전 뒤 비밀기지를 쓸 수 있는가 (챕터 8 끝에 들키면 끝).</summary>
        public static bool HideoutLost
        {
            get
            {
                int ch = ChapterDirector.Current;
                if (ch == ChapterDirector.TestChapter) return false;
                if (ch > Chapter) return true;
                var d = ChapterDirector.Instance;
                return ch == Chapter && d != null && d.HatchOpen && Instance != null;
            }
        }

        bool Raiding
        {
            get
            {
                var d = ChapterDirector.Instance;
                return d != null && ChapterDirector.Current == Chapter && d.HatchOpen;
            }
        }

        /// <summary>습격이 시작돼 장치를 들 수 있다.</summary>
        public static bool DeviceFree => Instance != null && Instance.Raiding;

        /// <summary>문 막는 자리에 누가 서 있나 (모든 컴퓨터에서 같은 판단).</summary>
        public bool DoorHeld
        {
            get
            {
                if (doorBlock == null || m_Blocked >= blockSeconds) return false;
                foreach (var p in RobotPlayer.All)
                    if (p != null && p.Suspicion != null && !p.Suspicion.IsCaptured && !p.Suspicion.IsDetained && Vector3.Distance(p.transform.position, doorBlock.position) < 1.6f) return true;
                return false;
            }
        }

        float Elapsed => m_LocalStart < 0f ? 0f : Time.time - m_LocalStart;

        /// <summary>서버: 대사가 끝난 뒤 누군가 숨은 구멍에 닿았나.</summary>
        public bool ServerEscaped()
        {
            if (escape == null || Elapsed < guardAt - 2f) return false;
            // 깨움 장치가 숨은 구멍에 닿아야 한다 (들고 있거나 내려놓았거나). 장치가 없으면 사람이 닿으면 된다.
            if (device != null) return InEscape(device.transform.position);
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || p.IsBot || p.Suspicion == null || p.Suspicion.IsDetained || p.Suspicion.IsCaptured) continue;
                if (InEscape(p.transform.position)) return true;
            }
            return false;
        }

        public bool InEscape(Vector3 pos)
        {
            if (escape == null) return false;
            Vector3 l = escape.InverseTransformPoint(pos);
            return Mathf.Abs(l.x) <= escapeSize.x * 0.5f && Mathf.Abs(l.z) <= escapeSize.z * 0.5f && l.y > -1f && l.y < escapeSize.y;
        }

        void Update()
        {
            var d = ChapterDirector.Instance;
            int ch = ChapterDirector.Current;
            if (m_LastChapter == Chapter && ch == Chapter + 1) m_Ch9At = Time.time;
            m_LastChapter = ch;

            if (ch == Chapter + 1 && m_Ch9At == Time.time) VoiceFiles.PlayText(ClosedLine);

            bool raid = Raiding;
            if (coverNote != null && coverNote.activeSelf != raid) coverNote.SetActive(raid);
            if (raid && m_LocalStart < 0f) { m_LocalStart = Time.time; m_Said = 0; }
            while (raid && m_Said < Lines.Length && Elapsed >= Lines[m_Said].t) VoiceFiles.PlayText(Lines[m_Said++].text);
            if (!raid && ch <= Chapter) { m_LocalStart = -1f; m_ServerGuardSent = false; m_GuardIn = false; }

            // 기지 모습: 들킨 뒤로는 어질러지고 불이 꺼진 채
            bool wrecked = (raid && Elapsed >= guardAt - 1f) || (ch > Chapter && ch != ChapterDirector.TestChapter);
            if (m_RaidGroup == null || m_Lights == null)
            {
                var h = RoomAnchor.Get("hideout");
                if (h != null) { m_RaidGroup = h.transform.Find("Geometry/Group_raid"); m_Lights = h.transform.Find("Lights"); }
            }
            if (m_RaidGroup != null && m_RaidGroup.gameObject.activeSelf != wrecked) m_RaidGroup.gameObject.SetActive(wrecked);
            if (m_Lights != null)
            {
                // 전등이 하나씩 꺼진다
                int i = 0;
                foreach (Transform t in m_Lights)
                {
                    bool off = wrecked || (raid && Elapsed > guardAt - 4f + i * 0.6f);
                    if (t.gameObject.activeSelf == off) t.gameObject.SetActive(!off);
                    i++;
                }
            }

            // 문 막기: 누가 서쪽 문에 붙어 있으면 경비가 들어오지 못한다 (최대 blockSeconds초)
            if (!raid) m_Blocked = 0f;
            bool held = raid && !m_GuardIn && Elapsed >= guardAt && DoorHeld;
            if (held) m_Blocked += Time.deltaTime;
            if (raid && !m_GuardIn && Elapsed >= guardAt && !held) m_GuardIn = true; // 모든 컴퓨터가 같은 판단 (위치는 맞춰져 있다)

            // 서버: 경비가 배관 통로로 들어와 가장 가까운 사람을 쫓는다
            if (raid && m_GuardIn && !m_ServerGuardSent && d != null && d.IsServer)
            {
                m_ServerGuardSent = true;
                var g = GuardRobot.Instance;
                if (g != null && guardEntry != null)
                {
                    RobotPlayer near = null; float bd = float.MaxValue;
                    foreach (var p in RobotPlayer.All)
                    {
                        if (p == null || p.Suspicion == null || p.Suspicion.IsDetained || p.Suspicion.IsCaptured) continue;
                        float dd = (p.transform.position - guardEntry.position).sqrMagnitude;
                        if (dd < bd) { bd = dd; near = p; }
                    }
                    g.ServerWarpAndHunt(guardEntry.position, near);
                }
            }
        }

        void OnGUI()
        {
            float sc = Screen.height / 1080f; // 세로 1080 기준 좌표로 그린다
            GUI.matrix = Matrix4x4.Scale(new Vector3(sc, sc, 1f));
            var style = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter, richText = true, wordWrap = true };
            float w = Screen.width / sc, h = 1080f;
            if (Raiding)
            {
                float t = Elapsed;
                Line cur = default; bool any = false;
                foreach (var l in Lines) if (t >= l.t) { cur = l; any = true; }
                if (any && t < cur.t + Mathf.Max(5f, VoiceFiles.TextSeconds(cur.text) + 0.3f))
                {
                    string who = string.IsNullOrEmpty(cur.who) ? "" : $"<color=#ff8a70>{cur.who}</color>\n";
                    ConnectionMenu.PanelBox(new Rect(w / 2 - 520, h - 300, 1040, 86));
                    Lang.Label(new Rect(w / 2 - 500, h - 296, 1000, 78), who + cur.text, style);
                }
                if (t >= guardAt - 2f)
                {
                    var s2 = new GUIStyle(style) { fontSize = 20 };
                    string doorLine = m_GuardIn ? "" : DoorHeld ? $"\n<color=#9fe8ff>서쪽 통로 문을 막는 중 · {Mathf.CeilToInt(blockSeconds - m_Blocked)}초</color>" : "\n<size=17><color=#aaaaaa>서쪽 통로 문 앞에 서 있으면 경비를 잠시 막을 수 있어요</color></size>";
                    Lang.Label(new Rect(0, GameHud.TopFree + 6f, w, 70), "<color=#ffd36b>깨움 장치를 들고 동쪽 벽 배관 뒤 숨은 구멍으로</color>" + doorLine, s2);
                }
            }
            else if (Time.time - m_Ch9At < 7f)
            {
                ConnectionMenu.PanelBox(new Rect(w / 2 - 520, h - 300, 1040, 86));
                Lang.Label(new Rect(w / 2 - 500, h - 296, 1000, 78), "<color=#ff8a70>오르도</color>\n지하 1층의 빈방을 폐쇄했습니다. 이제 돌아갈 곳은 작업대뿐입니다.", style);
            }
        }
    }
}
