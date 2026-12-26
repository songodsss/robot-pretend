using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 로봇 시야 표시: 방 안 거리(14 m)에서 눈에 들어오는, 쓸 수 있는 것들을 화면에 표시한다.
    /// 가까이 가서 하나하나 눌러 보지 않아도 숨는 칸, 부품, 장치, 충전기, 작업대, 포장대, 챕터 문을 구분할 수 있게.
    ///  - 지금 쓸 수 있음: 밝은 청록 모서리 괄호 (모양: 네 귀퉁이)
    ///  - 지금 못 씀: 흐린 회색 점선 테두리 + 자물쇠 모양, 필요한 것 한 줄 ("번호 필요", "조립 후 열림", "사용 중")
    ///  - 멀리(7 m 넘게)서는 작은 표시만, 가까우면 이름
    /// 벽 너머는 안 보인다. 숨은 음성 기록, 단서, 비밀 길은 표시하지 않는다 (찾은 물건으로 여는 문은 무엇이 필요한지 표시한다). 설정에서 끌 수 있다 (PlayerPrefs robot_vision).
    /// </summary>
    public class RobotVision : MonoBehaviour
    {
        /// <summary>
        /// 시야가 열리는 단계. 오르도가 "일에 필요한 것만 보게" 막아 둔 눈이 점점 풀린다. 단계를 더하려면 여기에 하나 넣고 Has()에 조건을 적는다.
        ///  Work: 챕터 1 튜토리얼에서 거울을 본 직후 (작업대, 부품, 단말기, 문, 충전기)
        ///  Hide: 챕터 4부터 "은신 가능"
        ///  Pursuer: 쫓기는 몸(반전 뒤)이 되면 나를 쫓는 경비의 방향이 화면 가장자리에
        /// </summary>
        public enum Stage { Work, Hide, Pursuer }

        public static bool Has(Stage s)
        {
            int ch = ChapterDirector.Current;
            switch (s)
            {
                case Stage.Work:
                    if (ch >= 2) return true;
                    var t = TutorialDirector.Instance;
                    return t == null || t.CurrentStep > TutorialDirector.Step.Mirror || t.CurrentStep == TutorialDirector.Step.WaitingForPlayer && !(RobotPlayer.Local != null && RobotPlayer.Local.Has(RobotPlayer.Flag.InTutorial));
                case Stage.Hide: return ch >= HideLocker.FromChapter;
                case Stage.Pursuer: return ChapterDirector.Fugitive;
            }
            return false;
        }

        const string Pref = "robot_vision";
        public static bool Enabled { get => PlayerPrefs.GetInt(Pref, 1) == 1; set { PlayerPrefs.SetInt(Pref, value ? 1 : 0); PlayerPrefs.Save(); } }

        const float Range = 14f, NameRange = 7f;
        const int MaxShown = 7;

        struct Mark { public Vector3 center; public Vector3 size; public string name; public string need; public bool usable; public float dist; public bool big; }
        readonly List<Mark> m_All = new List<Mark>();
        readonly List<Mark> m_Shown = new List<Mark>();
        readonly List<CoopControl.BotJob> m_Jobs = new List<CoopControl.BotJob>();
        float m_NextScan;
        /// <summary>지금 화면 가운데 쪽에 "쓸 수 있는" 표시가 보이는가 (튜토리얼: 바라보기).</summary>
        public static bool LookingAtUsable { get; private set; }
        /// <summary>그 물건의 이름 (없으면 null).</summary>
        public static string LookedName { get; private set; }
        /// <summary>지금 화면에 "쓸 수 있는" 표시가 하나라도 보이는가.</summary>
        public static bool AnyUsableShown { get; private set; }

        /// <summary>표시 견본: 튜토리얼 설명 칸에 실제와 같은 모양으로 그린다.</summary>
        public static void DrawSample(Rect r, bool usable)
        {
            var old = GUI.color;
            if (usable) Brackets(r, new Color(0.35f, 1f, 0.95f, 0.95f), 3f);
            else { var c = new Color(0.75f, 0.75f, 0.8f, 0.95f); Dashed(r, c); Lock(new Vector2(r.xMax - 2f, r.y + 2f), c); }
            GUI.color = old;
        }
        // 시야가 늘어날 때 한 번씩 알린다
        static string s_Toast; static float s_ToastUntil;
        bool m_HideShown, m_PursuerShown;
        GUIStyle m_Name, m_Need;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("RobotVision");
            DontDestroyOnLoad(go);
            go.AddComponent<RobotVision>();
        }

        void Update()
        {
            if (Time.unscaledTime < m_NextScan) return;
            m_NextScan = Time.unscaledTime + 0.2f;
            m_Shown.Clear();
            m_PursuerOn = false;
            LookingAtUsable = false; LookedName = null; AnyUsableShown = false;
            if (Enabled && RobotPlayer.Local != null)
            {
                bool hide = Has(Stage.Hide), purs = Has(Stage.Pursuer);
                int seen = PlayerPrefs.GetInt("vision_toasts", 0);
                if (hide && !m_HideShown) { m_HideShown = true; if ((seen & 1) == 0) { PlayerPrefs.SetInt("vision_toasts", seen | 1); s_Toast = "시야 갱신: 숨을 수 있는 칸이 표시돼요"; s_ToastUntil = Time.unscaledTime + 6f; } }
                seen = PlayerPrefs.GetInt("vision_toasts", 0);
                if (purs && !m_PursuerShown) { m_PursuerShown = true; if ((seen & 2) == 0) { PlayerPrefs.SetInt("vision_toasts", seen | 2); s_Toast = "시야 갱신: 나를 쫓는 경비의 방향이 화면 가장자리에 떠요"; s_ToastUntil = Time.unscaledTime + 6f; } }
            }
            var me = RobotPlayer.Local;
            var cam = Camera.main;
            var d = ChapterDirector.Instance;
            if (!Enabled || me == null || cam == null || d == null || !d.IsPlaying || CutscenePlayer.Playing || MemoryVisual.Holding) return;
            var sus = me.Suspicion;
            if (sus != null && (sus.IsCaptured || sus.IsDetained || sus.IsBrainwashed || sus.IsHidden)) return;

            m_All.Clear();
            Vector3 eye = cam.transform.position;
            UpdatePursuer(me, cam);
            if (!Has(Stage.Work)) return;

            // 숨는 칸
            if (Has(Stage.Hide))
            {
                HideLocker.EnsureInit();
                foreach (var l in HideLocker.All)
                {
                    if (l == null) continue;
                    var size = l.spot != null ? l.spot.size : new Vector3(0.85f, 2f, 0.6f);
                    bool used = l.Occupant != null;
                    Add(l.transform.position + Vector3.up * size.y * 0.5f, size, "은신 가능", used ? "사용 중" : null, !used);
                }
            }
            // 부품
            foreach (var p in Part.All)
            {
                if (p == null || p.IsDelivered || p.IsHeld) continue;
                if (p.IsItem && !ClueDirector.IsFoundId(p.itemClue)) continue; // 아직 못 찾은 물건은 알려 주지 않는다
                if (p.CanBeGrabbed) Add(p.transform.position, Vector3.one * 0.6f, p.DisplayName, p.IsHeavy ? "둘이 들기" : null, true);
            }
            // 협동 장치 (단말기, 레버, 콘솔, 잠금, 붙잡기 ...): 이미 끝난 건 빼고
            CoopControl.BotJobs(m_Jobs);
            foreach (var j in m_Jobs)
            {
                if (j.done || string.IsNullOrEmpty(j.label)) continue;
                string need = null;
                if (!j.usable) need = j.kind == CoopControl.BotJobKind.Lock ? "번호 필요" : j.kind == CoopControl.BotJobKind.Distract ? "다시 쓸 때까지 대기" : "지금은 못 씀";
                else if (j.busy) need = "사용 중";
                Add(j.pos + Vector3.up * 0.9f, new Vector3(0.7f, 1.2f, 0.7f), j.label, need, need == null);
            }
            // 충전기, 포장대
            foreach (var c in ChargingStation.All) if (c != null) Add(c.transform.position + Vector3.up * 1f, new Vector3(1f, 2f, 0.6f), "충전기", null, true);
            if (!ChapterDirector.Fugitive)
                foreach (var ps in PackingStation.All) if (ps != null) Add(ps.transform.position + Vector3.up * 0.6f, new Vector3(1.2f, 1.2f, 0.8f), "포장대", null, true);
            // 작업대: 많아서 가까운 것만 (배정 구역 밖이면 흐리게)
            if (!ChapterDirector.Fugitive)
            {
                string room = WorkAssignment.Mine;
                // 튜토리얼에서 표시를 찾아볼 때는 거울 앞에서도 작업대가 보이게 멀리까지
                var tut = TutorialDirector.Instance;
                float benchRange = tut != null && tut.CurrentStep == TutorialDirector.Step.Vision ? Range : 6f;
                var myBench = WorkAssignment.MyBench;
                foreach (var w in Workstation.All)
                {
                    if (w == null) continue;
                    bool mine = w == myBench;
                    float reach = mine ? Range : benchRange; // 내 작업대는 멀리서도
                    if ((w.transform.position - eye).sqrMagnitude > reach * reach) continue;
                    bool ok = room == null || WorkAssignment.InAssigned(room, w.transform.position);
                    Add(w.transform.position + Vector3.up * 0.8f, new Vector3(1.2f, 0.8f, 0.8f), mine ? "내 작업대" : "작업대", ok ? null : "배정 구역 아님", ok, mine);
                }
            }
            // 찾은 물건으로 여는 지름길 (열쇠 문, 다리 점검구): 물건이 없으면 무엇이 필요한지
            foreach (var k in KeyDoor.All)
            {
                if (k == null || !k.Shown) continue;
                string need = k.use.LockedFor(RobotPlayer.Local) ? k.use.needText
                    : !k.floorHatch || (eye.y > k.MarkCenter.y) == k.fromAbove ? null : k.fromAbove ? "위에서 열기" : "아래에서 열기";
                Add(k.MarkCenter, k.markSize, k.use.title, need, need == null);
            }
            // 챕터 문
            foreach (var g in FindGates())
            {
                if (g == null || g.door == null || g.chapter != ChapterDirector.Current) continue;
                bool open = g.door.localPosition.y > 1.5f || g.door.position.y - g.transform.position.y > 1.5f;
                if (open) continue;
                Add(g.door.position, new Vector3(2.4f, 2.6f, 0.4f), "출구", g.NeedsKey ? "해킹기 필요" : "조립 후 열림", false);
            }

            // 보이는 것만, 가까운 순서로 몇 개
            m_All.Sort((a, b) => a.dist.CompareTo(b.dist));
            foreach (var m in m_All)
            {
                if (m_Shown.Count >= MaxShown) break;
                Vector3 vp = cam.WorldToViewportPoint(m.center);
                if (vp.z <= 0.2f || vp.x < -0.05f || vp.x > 1.05f || vp.y < -0.05f || vp.y > 1.05f) continue;
                if (Blocked(eye, m)) continue;
                m_Shown.Add(m);
                if (m.usable) AnyUsableShown = true;
                if (m.usable && !LookingAtUsable && Mathf.Abs(vp.x - 0.5f) < 0.18f && Mathf.Abs(vp.y - 0.5f) < 0.22f) { LookingAtUsable = true; LookedName = m.name; }
            }

            void Add(Vector3 c, Vector3 s, string n, string need, bool usable, bool big = false)
            {
                float dist = Vector3.Distance(c, eye);
                if (dist > Range) return;
                m_All.Add(new Mark { center = c, size = s, name = n, need = need, usable = usable, dist = dist, big = big });
            }
        }

        static ChapterGate[] s_Gates; static float s_GatesAt = -100f;
        static ChapterGate[] FindGates()
        {
            if (s_Gates == null || Time.unscaledTime - s_GatesAt > 10f) { s_Gates = FindObjectsByType<ChapterGate>(FindObjectsSortMode.None); s_GatesAt = Time.unscaledTime; }
            return s_Gates;
        }

        static bool Blocked(Vector3 eye, Mark m)
        {
            Vector3 to = m.center - eye;
            float len = to.magnitude;
            if (len < 0.5f) return false;
            // 목표 앞 0.8 m까지만 본다 (목표 자체의 충돌체는 무시)
            float reach = Mathf.Max(0f, len - Mathf.Max(0.8f, m.size.magnitude * 0.5f));
            return Physics.Raycast(eye, to / len, reach, ~0, QueryTriggerInteraction.Ignore);
        }

        // ---- 쫓는 경비의 방향 (Stage.Pursuer) ----
        bool m_PursuerOn; Vector3 m_PursuerPos;
        void UpdatePursuer(RobotPlayer me, Camera cam)
        {
            m_PursuerOn = false;
            if (!Has(Stage.Pursuer)) return;
            foreach (var g in GuardRobot.All)
            {
                if (g == null || !g.IsSpawned || !g.IsActiveChapter) continue;
                bool chasingMe = g.CurrentMode == GuardRobot.Mode.Chase && me.Suspicion != null && me.Suspicion.Value01 > 0.6f;
                bool close = (g.transform.position - me.transform.position).sqrMagnitude < 30f * 30f && g.CurrentMode != GuardRobot.Mode.Charge && g.CurrentMode != GuardRobot.Mode.Idle;
                if (chasingMe || close) { m_PursuerOn = true; m_PursuerPos = g.transform.position + Vector3.up * 1.2f; return; }
            }
        }

        void DrawPursuer(Camera cam)
        {
            if (!m_PursuerOn) return;
            Vector3 s = cam.WorldToScreenPoint(m_PursuerPos);
            float w = Screen.width, h = Screen.height;
            Vector2 c = new Vector2(w / 2f, h / 2f);
            Vector2 p = new Vector2(s.x, h - s.y);
            bool onScreen = s.z > 0f && p.x > 40 && p.x < w - 40 && p.y > 40 && p.y < h - 40;
            var red = new Color(1f, 0.25f, 0.2f, 0.55f + 0.4f * Mathf.PingPong(Time.time * 2f, 1f));
            if (onScreen) { Brackets(new Rect(p.x - 22, p.y - 30, 44, 60), red, 2f); return; }
            Vector2 dir = p - c;
            if (s.z < 0f) dir = -dir;
            if (dir.sqrMagnitude < 1f) dir = Vector2.down;
            dir.Normalize();
            float k = Mathf.Min((w / 2f - 46f) / Mathf.Max(0.001f, Mathf.Abs(dir.x)), (h / 2f - 46f) / Mathf.Max(0.001f, Mathf.Abs(dir.y)));
            Vector2 at = c + dir * k;
            // 화살촉: 방향으로 뾰족한 세모를 사각형 몇 개로
            var m = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg, at);
            for (int i = 0; i < 6; i++) Fill(new Rect(at.x - i * 3f, at.y - (6 - i) * 2.2f, 3f, (6 - i) * 4.4f), red);
            GUI.matrix = m;
            GUI.color = Color.white;
        }

        void OnGUI()
        {
            var camG = Camera.main;
            if (camG != null && Event.current.type == EventType.Repaint) DrawPursuer(camG);
            if (s_Toast != null && Time.unscaledTime < s_ToastUntil)
            {
                float sc = Screen.height / 1080f;
                var st = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(22 * sc), richText = true };
                st.normal.textColor = new Color(0.4f, 0.93f, 1f);
                Lang.Label(new Rect(0, Screen.height * 0.18f, Screen.width, 40 * sc), s_Toast, st);
            }
            if (m_Shown.Count == 0) return;
            var cam = Camera.main;
            if (cam == null) return;
            if (m_Name == null)
            {
                m_Name = new GUIStyle(GUI.skin.label) { fontSize = 17, alignment = TextAnchor.UpperCenter, richText = true };
                m_Need = new GUIStyle(m_Name) { fontSize = 15 };
            }
            float ui = Screen.height / 1080f;
            m_Name.fontSize = Mathf.RoundToInt(17 * ui);
            m_Need.fontSize = Mathf.RoundToInt(15 * ui);
            foreach (var m in m_Shown)
            {
                if (!ScreenRect(cam, m, out Rect r)) continue;
                bool near = m.dist <= NameRange;
                Color c = m.usable ? new Color(0.35f, 1f, 0.95f, near ? 0.95f : 0.7f) : new Color(0.62f, 0.62f, 0.66f, near ? 0.75f : 0.5f);
                if (!near) { float s = 0.6f; r = new Rect(r.center.x - r.width * s * 0.5f, r.center.y - r.height * s * 0.5f, r.width * s, r.height * s); }
                if (m.usable) Brackets(r, c, near ? 2f : 1.5f);
                else { Dashed(r, c); Lock(new Vector2(r.xMax - 2f, r.y + 2f), c); }
                if (m.big && BenchGuide.Showing) continue; // 같은 이름이 큰 길잡이로 이미 떠 있다
                if (!near && !m.big) continue;
                m_Name.fontSize = Mathf.RoundToInt((m.big ? 30 : 17) * ui);
                float nameH = (m.big ? 40 : 22) * ui;
                string txt = m.usable ? $"<color=#7ffff0>{m.name}</color>" : $"<color=#a8a8b0>{m.name}</color>";
                GUI.color = Color.black; Lang.Label(new Rect(r.center.x - 120 * ui + 1, r.yMax + 3 + 1, 240 * ui, nameH), Strip(txt), m_Name);
                GUI.color = Color.white; Lang.Label(new Rect(r.center.x - 120 * ui, r.yMax + 3, 240 * ui, nameH), txt, m_Name);
                if (!string.IsNullOrEmpty(m.need))
                    Lang.Label(new Rect(r.center.x - 120 * ui, r.yMax + 3 + nameH - 4 * ui, 240 * ui, 20 * ui), m.usable ? $"<color=#ffd36b>{m.need}</color>" : $"<color=#ffb050>{m.need}</color>", m_Need);
            }
            GUI.color = Color.white;
        }

        static string Strip(string s) => System.Text.RegularExpressions.Regex.Replace(s, "<.*?>", "");

        static bool ScreenRect(Camera cam, Mark m, out Rect r)
        {
            r = default;
            Vector3 h = m.size * 0.5f;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                Vector3 p = m.center + new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
                Vector3 s = cam.WorldToScreenPoint(p);
                if (s.z <= 0.05f) return false;
                minX = Mathf.Min(minX, s.x); maxX = Mathf.Max(maxX, s.x);
                minY = Mathf.Min(minY, Screen.height - s.y); maxY = Mathf.Max(maxY, Screen.height - s.y);
            }
            float w = Mathf.Clamp(maxX - minX, 18f, Screen.width * 0.4f), hh = Mathf.Clamp(maxY - minY, 18f, Screen.height * 0.6f);
            float cx = (minX + maxX) * 0.5f, cy = (minY + maxY) * 0.5f;
            r = new Rect(cx - w * 0.5f, cy - hh * 0.5f, w, hh);
            return true;
        }

        static void Fill(Rect r, Color c) { GUI.color = c; GUI.DrawTexture(r, Texture2D.whiteTexture); }

        static void Brackets(Rect r, Color c, float t)
        {
            float l = Mathf.Min(r.width, r.height) * 0.28f;
            Fill(new Rect(r.x, r.y, l, t), c); Fill(new Rect(r.x, r.y, t, l), c);
            Fill(new Rect(r.xMax - l, r.y, l, t), c); Fill(new Rect(r.xMax - t, r.y, t, l), c);
            Fill(new Rect(r.x, r.yMax - t, l, t), c); Fill(new Rect(r.x, r.yMax - l, t, l), c);
            Fill(new Rect(r.xMax - l, r.yMax - t, l, t), c); Fill(new Rect(r.xMax - t, r.yMax - l, t, l), c);
        }

        static void Dashed(Rect r, Color c)
        {
            const float dash = 6f, gap = 5f;
            for (float x = r.x; x < r.xMax; x += dash + gap) { float w = Mathf.Min(dash, r.xMax - x); Fill(new Rect(x, r.y, w, 1f), c); Fill(new Rect(x, r.yMax - 1f, w, 1f), c); }
            for (float y = r.y; y < r.yMax; y += dash + gap) { float h = Mathf.Min(dash, r.yMax - y); Fill(new Rect(r.x, y, 1f, h), c); Fill(new Rect(r.xMax - 1f, y, 1f, h), c); }
        }

        /// <summary>작은 자물쇠 모양 (고리 + 몸통).</summary>
        static void Lock(Vector2 p, Color c)
        {
            Fill(new Rect(p.x - 9, p.y + 5, 12, 9), c);
            Fill(new Rect(p.x - 7, p.y, 2, 6), c); Fill(new Rect(p.x - 1, p.y, 2, 6), c); Fill(new Rect(p.x - 7, p.y - 1, 8, 2), c);
            Fill(new Rect(p.x - 4, p.y + 8, 2, 3), new Color(0, 0, 0, 0.8f));
        }
    }
}
