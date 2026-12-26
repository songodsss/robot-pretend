using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 플레이어마다 자기 화면에서 켜고 끄는 공장 지도 (Tab). 게임은 멈추지 않는다.
    /// 씬의 RoomAnchor(방 기준점)로 층별 평면도를 그린다. 위/아래 화살표나 마우스 휠로 층을 넘긴다.
    /// 가 본 방과 가 본 층만 나온다 (은률 님 결정: 안 가 본 곳은 아예 안 보임). 숨은 길과 단서는 그리지 않는다.
    /// 표시: 내 위치·방향, 배정 구역(파랑, 안 가 본 곳이면 층과 방향만 글로), 점호 자리(노랑), 계단·승강기, 운반차 정류장(챕터 4부터).
    /// 동료 위치는 보이지 않는다 (은률 님 결정). ShowTeammates 는 시험용 스위치.
    /// </summary>
    public class FactoryMap : MonoBehaviour
    {
        /// <summary>동료 위치 표시. 은률 님이 안 보이게 하기로 해서 꺼 둔다 (시험용).</summary>
        public static bool ShowTeammates = false;
        public static bool IsOpen { get; private set; }

        static readonly string[] Floors = { "B2", "B1", "1F", "2F", "3F", "R", "T" };
        static readonly float[] FloorY = { -14f, -7f, 0f, 7f, 14f, 21f, 45f };
        static readonly string[] FloorName = { "지하 2층", "지하 1층", "1층", "2층", "3층", "옥상", "방송탑 꼭대기" };
        // 숨은 길: 지도에 그리지 않는다
        static readonly HashSet<string> Secret = new HashSet<string> { "crawl_hideout", "roofpipe" };
        const string PrefKey = "factory_map_visited";
        const string FloorKey = "factory_map_floors";
        readonly HashSet<int> m_Floors = new HashSet<int>();

        static FactoryMap s_Inst;
        readonly HashSet<string> m_Visited = new HashSet<string>();
        readonly List<RoomAnchor> m_Rooms = new List<RoomAnchor>();
        readonly List<Transform> m_TramStops = new List<Transform>();
        float m_NextScan, m_NextVisit;
        int m_Floor = 2;
        bool m_FollowFloor = true;
        Texture2D m_White, m_Arrow;
        GUIStyle m_Label, m_Small, m_Title, m_Hint;
        Rect m_World;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (s_Inst != null) return;
            var go = new GameObject("FactoryMap");
            DontDestroyOnLoad(go);
            s_Inst = go.AddComponent<FactoryMap>();
        }

        void Awake()
        {
            var saved = PlayerPrefs.GetString(PrefKey, "");
            foreach (var id in saved.Split(',')) if (id.Length > 0) m_Visited.Add(id);
            foreach (var f in PlayerPrefs.GetString(FloorKey, "").Split(','))
                if (int.TryParse(f, out var n)) m_Floors.Add(n);
        }

        /// <summary>새 게임: 가 본 방과 층을 잊는다.</summary>
        public static void ForgetVisited()
        {
            PlayerPrefs.DeleteKey(PrefKey);
            PlayerPrefs.DeleteKey(FloorKey);
            if (s_Inst != null) { s_Inst.m_Visited.Clear(); s_Inst.m_Floors.Clear(); }
        }

        void Scan()
        {
            m_Rooms.Clear();
            foreach (var a in FindObjectsByType<RoomAnchor>(FindObjectsSortMode.None))
                if (!string.IsNullOrEmpty(a.id) && !Secret.Contains(a.id)) m_Rooms.Add(a);
            m_TramStops.Clear();
            foreach (var t in FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name.StartsWith("TramStop_")) m_TramStops.Add(t);
            if (m_Rooms.Count == 0) return;
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var a in m_Rooms)
            {
                var c = a.Corner;
                x0 = Mathf.Min(x0, c.x); z0 = Mathf.Min(z0, c.z);
                x1 = Mathf.Max(x1, c.x + a.size.x); z1 = Mathf.Max(z1, c.z + a.size.z);
            }
            m_World = Rect.MinMaxRect(x0 - 3f, z0 - 3f, x1 + 3f, z1 + 3f);
        }

        static int FloorOf(float y)
        {
            int best = 0;
            for (int i = 0; i < FloorY.Length; i++) if (y >= FloorY[i] - 1.5f) best = i;
            return best;
        }

        // 방이 그 층에 걸쳐 있는가 (높은 창고, 계단실, 승강기는 여러 층에 나온다)
        static bool OnFloor(RoomAnchor a, int f)
        {
            float y = FloorY[f] + 1f, b = a.transform.position.y;
            return y >= b - 0.5f && y <= b + a.size.y;
        }

        static bool IsLift(RoomAnchor a) => a.id.StartsWith("core_") || a.id.Contains("lift") || a.id == "freight" || a.id == "tower";

        void Update()
        {
            var me = RobotPlayer.Local;
            if (me == null || SuspicionMeter.LocalCaptured || MemoryVisual.Holding) { IsOpen = false; return; } // 끌려가는 동안: 지도도 꺼지고 지나간 방도 기록하지 않는다
            if (Time.unscaledTime > m_NextScan || m_Rooms.Count == 0) { Scan(); m_NextScan = Time.unscaledTime + 10f; }

            if (Time.unscaledTime > m_NextVisit)
            {
                m_NextVisit = Time.unscaledTime + 0.5f;
                var p = me.transform.position;
                foreach (var a in m_Rooms)
                    if (a.Contains(p, 0.3f) && m_Visited.Add(a.id))
                        PlayerPrefs.SetString(PrefKey, string.Join(",", m_Visited));
                if (m_Floors.Add(FloorOf(p.y + 0.5f)))
                    PlayerPrefs.SetString(FloorKey, string.Join(",", m_Floors));
            }

            if (GameInput.MapPressed) { IsOpen = !IsOpen; m_FollowFloor = true; }
            if (!IsOpen) return;
            if (m_FollowFloor) m_Floor = FloorOf(me.transform.position.y + 0.5f);
            float wheel = GameInput.Scroll;
            if (GameInput.MapFloorUpPressed || wheel > 0.1f) Step(+1);
            if (GameInput.MapFloorDownPressed || wheel < -0.1f) Step(-1);
        }

        // 가 본 층만 넘긴다
        void Step(int dir)
        {
            for (int f = m_Floor + dir; f >= 0 && f < Floors.Length; f += dir)
                if (m_Floors.Contains(f)) { m_Floor = f; m_FollowFloor = false; return; }
        }

        void Styles()
        {
            if (m_White != null) return;
            m_White = Texture2D.whiteTexture;
            const int N = 32;
            m_Arrow = new Texture2D(N, N, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    // 위쪽을 가리키는 삼각형
                    float t = y / (float)(N - 1);           // 0 = 아래, 1 = 위 (텍스처 좌표)
                    float half = (1f - t) * 0.45f;
                    bool inside = Mathf.Abs(x / (float)(N - 1) - 0.5f) <= half && t > 0.05f;
                    m_Arrow.SetPixel(x, y, inside ? Color.white : Color.clear);
                }
            m_Arrow.Apply();
            m_Label = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            m_Label.normal.textColor = new Color(0.9f, 0.92f, 0.95f);
            m_Small = new GUIStyle(m_Label) { fontSize = 13 };
            m_Hint = new GUIStyle(m_Label) { fontSize = 15, alignment = TextAnchor.MiddleLeft };
            m_Hint.normal.textColor = new Color(0.55f, 0.75f, 1f);
            m_Title = new GUIStyle(m_Label) { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        }

        bool SeenAt(Vector3 p)
        {
            foreach (var a in m_Rooms) if (a.Contains(p, 0.5f) && m_Visited.Contains(a.id)) return true;
            return false;
        }

        void Fill(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, m_White); GUI.color = o; }

        void Outline(Rect r, Color c, float w = 1f)
        {
            Fill(new Rect(r.x, r.y, r.width, w), c); Fill(new Rect(r.x, r.yMax - w, r.width, w), c);
            Fill(new Rect(r.x, r.y, w, r.height), c); Fill(new Rect(r.xMax - w, r.y, w, r.height), c);
        }

        void OnGUI()
        {
            if (!IsOpen || RobotPlayer.Local == null || m_Rooms.Count == 0) return;
            Styles();
            GUI.depth = 5; // HUD(0)보다 뒤, 게임 화면보다 앞

            float sc = Screen.height / 1080f; // 세로 1080 기준 좌표로 그린다
            GUI.matrix = Matrix4x4.Scale(new Vector3(sc, sc, 1f));
            float W = Screen.width / sc, H = 1080f;
            var panel = new Rect(W * 0.08f, H * 0.1f, W * 0.84f, H * 0.78f);
            Fill(panel, new Color(0.04f, 0.05f, 0.07f, 0.86f));
            Outline(panel, new Color(0.35f, 0.4f, 0.45f, 0.8f));

            Lang.Label(new Rect(panel.x + 14, panel.y + 6, 400, 26), "공장 지도 · " + FloorName[m_Floor], m_Title);
            KeyCap.Label(new Rect(panel.xMax - 380, panel.y + 6, 366, 26), "[↑] [↓] 층   [Tab] 닫기", m_Small);

            var area = new Rect(panel.x + 16, panel.y + 40, panel.width - 32, panel.height - 80);
            float s = Mathf.Min(area.width / m_World.width, area.height / m_World.height);
            var off = new Vector2(area.x + (area.width - m_World.width * s) / 2f, area.y + (area.height - m_World.height * s) / 2f);
            Vector2 ToScreen(float x, float z) => new Vector2(off.x + (x - m_World.xMin) * s, off.y + (m_World.yMax - z) * s);
            Rect RectOf(Vector3 corner, float sx, float sz)
            {
                var a = ToScreen(corner.x, corner.z + sz);
                return new Rect(a.x, a.y, sx * s, sz * s);
            }

            string mine = WorkAssignment.Mine;
            int chapter = ChapterDirector.Current;

            // 1) 통로(복도, 계단실) 먼저, 방은 위에
            for (int pass = 0; pass < 2; pass++)
                foreach (var a in m_Rooms)
                {
                    if (a.passage != (pass == 0) || !OnFloor(a, m_Floor)) continue;
                    bool seen = m_Visited.Contains(a.id);
                    if (!seen) continue;                      // 안 가 본 곳은 아예 안 보인다
                    var r = RectOf(a.Corner, a.size.x, a.size.z);
                    if (a.passage)
                    {
                        Fill(r, seen ? new Color(0.32f, 0.35f, 0.38f, 0.9f) : new Color(0.2f, 0.22f, 0.24f, 0.35f));
                        if (IsLift(a))
                        {
                            Fill(r, seen ? new Color(0.25f, 0.55f, 0.6f, 0.9f) : new Color(0.2f, 0.35f, 0.38f, 0.4f));
                            if (r.width > 14 && r.height > 14)
                                Lang.Label(r, a.id.StartsWith("core_") ? "계단" : "승강기", m_Small);
                        }
                        continue;
                    }
                    Fill(r, seen ? new Color(0.22f, 0.25f, 0.28f, 0.95f) : new Color(0.12f, 0.13f, 0.15f, 0.5f));
                    Outline(r, seen ? new Color(0.75f, 0.8f, 0.85f, 0.9f) : new Color(0.4f, 0.43f, 0.47f, 0.5f));
                    if (a.id == mine)
                    {
                        Fill(r, new Color(0.2f, 0.45f, 0.95f, 0.25f));
                        Outline(r, new Color(0.35f, 0.6f, 1f, 1f), 3f);
                    }
                    if (r.width > 30 && r.height > 18)
                        Lang.Label(r, string.IsNullOrEmpty(a.displayName) ? a.id : a.displayName, m_Label);
                }

            // 2) 점호 자리
            foreach (var z in FindObjectsByType<RollCallZone>(FindObjectsSortMode.None))
            {
                if (z.fromChapter > chapter) continue;
                var p = z.transform.position;
                if (FloorOf(p.y + 0.5f) != m_Floor || !SeenAt(p)) continue;
                var r = RectOf(p - new Vector3(z.size.x / 2f, 0, z.size.z / 2f), z.size.x, z.size.z);
                Fill(r, new Color(1f, 0.82f, 0.3f, 0.35f));
                Outline(r, new Color(1f, 0.82f, 0.3f, 1f), 2f);
                Lang.Label(new Rect(r.center.x - 40, r.y - 16, 80, 16), "점호", m_Small);
            }

            // 3) 운반차 정류장 (챕터 4부터)
            if (chapter >= 4 && m_Floor == 2)
                foreach (var t in m_TramStops)
                {
                    if (t == null || !SeenAt(t.position)) continue;
                    var c = ToScreen(t.position.x, t.position.z);
                    Fill(new Rect(c.x - 5, c.y - 5, 10, 10), new Color(0.4f, 0.9f, 0.6f, 1f));
                    Lang.Label(new Rect(c.x - 40, c.y + 5, 80, 16), "운반차", m_Small);
                }

            // 4) 동료 (기본 꺼짐)
            if (ShowTeammates)
                foreach (var p in FindObjectsByType<RobotPlayer>(FindObjectsSortMode.None))
                {
                    if (p == RobotPlayer.Local || FloorOf(p.transform.position.y + 0.5f) != m_Floor) continue;
                    var c = ToScreen(p.transform.position.x, p.transform.position.z);
                    Fill(new Rect(c.x - 4, c.y - 4, 8, 8), new Color(0.9f, 0.6f, 1f, 1f));
                }

            // 5) 나: 위치와 방향 (다른 층을 보고 있으면 흐리게)
            var me = RobotPlayer.Local.transform;
            var mc = ToScreen(me.position.x, me.position.z);
            float yaw = me.eulerAngles.y;
            bool here = FloorOf(me.position.y + 0.5f) == m_Floor;
            var old = GUI.matrix; var oc = GUI.color;
            GUI.color = here ? new Color(0.3f, 1f, 0.95f, 1f) : new Color(0.3f, 1f, 0.95f, 0.35f);
            GUI.matrix = old * Matrix4x4.TRS(mc, Quaternion.Euler(0f, 0f, yaw), Vector3.one);
            GUI.DrawTexture(new Rect(-9, -11, 18, 22), m_Arrow);
            GUI.matrix = old; GUI.color = oc;

            // 배정 구역이 안 가 본 곳이면 방 모양 대신 층과 방향만
            if (!string.IsNullOrEmpty(mine) && !m_Visited.Contains(mine))
            {
                var target = RoomAnchor.Get(mine);
                if (target != null)
                {
                    var d = target.Center - me.position;
                    string dir = Mathf.Abs(d.x) > Mathf.Abs(d.z) ? (d.x > 0 ? "동쪽" : "서쪽") : (d.z > 0 ? "북쪽" : "남쪽");
                    string fl = FloorName[FloorOf(target.transform.position.y + 0.5f)];
                    Lang.Label(new Rect(panel.x + 14, panel.y + 26, 600, 20),
                        "배정 구역: " + WorkAssignment.NameOf(mine) + " · " + fl + " · 여기서 " + dir, m_Hint);
                }
            }

            // 범례
            float lx = panel.x + 16, ly = panel.yMax - 30;
            void Key(Color c, string t) { Fill(new Rect(lx, ly + 4, 12, 12), c); Lang.Label(new Rect(lx + 16, ly, 110, 20), t, m_Small); lx += 120; }
            Key(new Color(0.3f, 1f, 0.95f), "나");
            Key(new Color(0.35f, 0.6f, 1f), "배정 구역");
            Key(new Color(1f, 0.82f, 0.3f), "점호 자리");
            Key(new Color(0.25f, 0.55f, 0.6f), "계단 · 승강기");
            if (chapter >= 4) Key(new Color(0.4f, 0.9f, 0.6f), "운반차 정류장");
        }
    }
}
