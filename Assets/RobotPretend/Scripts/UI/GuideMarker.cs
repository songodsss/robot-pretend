using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 화면 길잡이 표시: 세상 속 한 점을 화살표와 글자로 가리킨다. 화면 밖이면 가장자리에 방향 화살표로 뜬다.
    /// 점호 줄(RollCallGuide), 내 작업대(BenchGuide), 튜토리얼이 같이 쓴다. 세로 1080 기준 좌표 (GameHud 안에서 부른다).
    /// </summary>
    public static class GuideMarker
    {
        /// <summary>거리와 층을 붙인 글: "내 작업대 12 m · 위층".</summary>
        public static string WithDistance(string name, Vector3 target, Vector3 from)
        {
            name = Lang.T(name);
            int dist = Mathf.CeilToInt(Vector3.Distance(target, from));
            float dy = target.y - from.y;
            return dy > 2.2f ? $"{name} {dist} m · 위층" : dy < -2.2f ? $"{name} {dist} m · 아래층" : $"{name} {dist} m";
        }

        /// <param name="edge">화면 밖일 때 가장자리에 화살표를 띄우는가. 끄면 화면 안에 있을 때만 보인다.</param>
        public static void Draw(Vector3 target, string text, Color color, float w, float h, int fontSize = 20, bool edge = true)
        {
            if (Event.current.type != EventType.Repaint) return;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 s = cam.WorldToViewportPoint(target);
            Vector2 at = new Vector2(s.x * w, (1f - s.y) * h);
            // 위쪽 목표 칸과 아래쪽 상태 칸을 피한 영역
            var area = new Rect(130f, 330f, w - 260f, h - 330f - 310f);
            Color c = color;
            c.a = 0.75f + 0.25f * Mathf.Sin(Time.time * 4f);
            float angle = 90f; // 아래로 뾰족: 바로 이 자리
            if (s.z <= 0f || !area.Contains(at))
            {
                if (!edge)
                {
                    // 화면에는 보이는데 목표 칸에 가리는 높이면, 그 아래로 살짝 옮겨서 보여 준다
                    if (s.z <= 0f || at.x < area.x || at.x > area.xMax || at.y < 0f || at.y > h) return;
                    at.y = Mathf.Clamp(at.y, area.y, area.yMax);
                }
                else
                {
                    Vector2 mid = area.center;
                    Vector2 dir = at - mid;
                    if (s.z <= 0f) dir = -dir;
                    if (dir.sqrMagnitude < 1f) dir = Vector2.up;
                    dir.Normalize();
                    float k = Mathf.Min(area.width / 2f / Mathf.Max(0.001f, Mathf.Abs(dir.x)), area.height / 2f / Mathf.Max(0.001f, Mathf.Abs(dir.y)));
                    at = mid + dir * k;
                    angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                }
            }
            Arrow(at, angle, c);
            float half = fontSize * 6f, tall = fontSize * 1.5f;
            var label = new Rect(at.x - half, at.y - 32f - tall, half * 2f, tall);
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(label, Texture2D.whiteTexture);
            GUI.color = old;
            ConnectionMenu.Label(label, text, fontSize, TextAnchor.MiddleCenter, color);
        }

        /// <summary>at에 끝이 닿는 세모 화살촉 (angle 0 = 오른쪽, 90 = 아래).</summary>
        static void Arrow(Vector2 at, float angle, Color c)
        {
            var m = GUI.matrix; var old = GUI.color;
            GUI.matrix = m * Matrix4x4.TRS(at, Quaternion.Euler(0f, 0f, angle), Vector3.one);
            GUI.color = c;
            const int n = 12;
            for (int i = 0; i < n; i++) GUI.DrawTexture(new Rect(-(i + 1) * 2f, -(i + 1) * 1.3f, 2f, (i + 1) * 2.6f), Texture2D.whiteTexture);
            GUI.color = old; GUI.matrix = m;
        }
    }

    /// <summary>
    /// "내 작업대" 큰 표시. 할당량이 남은 조립 시간과, 자리로 돌아가야 하는 마감 · 전수 검사 때 내 작업대 위에 뜬다.
    /// 몰래 다니는 동안 거슬리지 않게 화면 안에 있을 때만 보이고(가장자리 화살표 없음), 이미 내 작업대 앞이면 안 뜬다.
    /// </summary>
    public static class BenchGuide
    {
        const float MaxDistance = 22f;
        public static readonly Color Blue = new Color(0.45f, 0.9f, 1f);
        static int s_DrawnFrame = -10;

        /// <summary>방금 큰 표시를 그렸는가 (로봇 시야의 이름과 겹쳐 쓰지 않게).</summary>
        public static bool Showing => Time.frameCount - s_DrawnFrame <= 1;

        public static Vector3 LabelPoint(Workstation bench) => bench.transform.position + Vector3.up * 1.5f;

        public static void Draw(RobotPlayer me, float w, float h)
        {
            var bench = WorkAssignment.MyBench;
            var d = ChapterDirector.Instance;
            if (bench == null || d == null || !d.IsPlaying || me.AtMyBench) return;
            if (FactoryMap.IsOpen || KeyBindMenu.IsOpen) return;
            var sus = me.Suspicion;
            if (sus == null || sus.IsCaptured || sus.IsDetained || sus.IsHidden) return;
            var block = d.CurrentBlock;
            bool work = d.CurrentSlot.kind == WorkSchedule.Kind.Work && !sus.QuotaMet;
            if (!work && block != WorkSchedule.Block.Closing && block != WorkSchedule.Block.FullScan) return;
            Vector3 at = bench.transform.position, p = me.transform.position;
            if (Mathf.Abs(at.y - p.y) > 2.2f || (at - p).sqrMagnitude > MaxDistance * MaxDistance) return;
            DrawAt(bench, me, w, h, false);
        }

        public static void DrawAt(Workstation bench, RobotPlayer me, float w, float h, bool edge)
        {
            GuideMarker.Draw(LabelPoint(bench), GuideMarker.WithDistance("내 작업대", bench.StandPosition, me.transform.position), Blue, w, h, 30, edge);
            s_DrawnFrame = Time.frameCount;
        }
    }
}
