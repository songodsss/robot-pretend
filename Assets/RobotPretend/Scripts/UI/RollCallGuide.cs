using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 점호 줄 길잡이. 점호 1분 전부터 끝날 때까지, 가장 가까운 점호 줄을 화면에 노란 화살표와 거리로 가리킨다.
    /// 화면 밖이면 가장자리에 방향 화살표로 뜨고, 줄 안에 들어가면 사라진다. 쫓기는 동안에는 점호 의무가 없어서 안 뜬다.
    /// GameHud가 세로 1080 기준 좌표로 그린다.
    /// </summary>
    public static class RollCallGuide
    {
        const float LeadSeconds = 60f;
        static readonly Color Amber = new Color(1f, 0.8f, 0.3f);

        static bool Duty
        {
            get
            {
                var d = ChapterDirector.Instance;
                return d != null && d.IsPlaying && !ChapterDirector.Fugitive && RollCallZone.AnyActive;
            }
        }

        /// <summary>지금 점호 중이고, 줄에 서야 하는가.</summary>
        public static bool InCall => Duty && ChapterDirector.Instance.CurrentBlock == WorkSchedule.Block.RollCall;

        static bool Soon
        {
            get
            {
                if (!Duty) return false;
                var d = ChapterDirector.Instance;
                return d.CurrentBlock == WorkSchedule.Block.Charging && d.SecondsToNextBlock <= LeadSeconds;
            }
        }

        /// <summary>점호 칸 아랫줄: 줄 안인지, 아니면 얼마나 가야 하는지.</summary>
        public static string StatusText(RobotPlayer me, out bool inside)
        {
            Vector3 p = me.transform.position;
            inside = RollCallZone.AnyContains(p);
            if (inside) return "줄 안이에요 · 끝날 때까지 서 있기";
            var zone = RollCallZone.Nearest(p);
            if (zone == null) return "노란 점호 줄 안에 서세요";
            int m = Mathf.CeilToInt(Vector3.Distance(zone.ClosestPoint(p), p));
            return $"노란 점호 줄로 가세요 · {m} m";
        }

        public static void DrawMarker(RobotPlayer me, float w, float h)
        {
            if (Event.current.type != EventType.Repaint) return;
            if (!InCall && !Soon) return;
            if (FactoryMap.IsOpen || KeyBindMenu.IsOpen) return;
            var sus = me.Suspicion;
            if (sus != null && (sus.IsCaptured || sus.IsDetained)) return;
            var cam = Camera.main;
            Vector3 p = me.transform.position;
            if (cam == null || RollCallZone.AnyContains(p)) return;
            var zone = RollCallZone.Nearest(p);
            if (zone == null) return;

            Vector3 floor = zone.ClosestPoint(p);
            int dist = Mathf.CeilToInt(Vector3.Distance(floor, p));
            float dy = floor.y - p.y;
            string text = dy > 2.2f ? $"점호 줄 {dist} m · 위층" : dy < -2.2f ? $"점호 줄 {dist} m · 아래층" : $"점호 줄 {dist} m";

            Vector3 s = cam.WorldToViewportPoint(floor + Vector3.up * 1.4f);
            Vector2 at = new Vector2(s.x * w, (1f - s.y) * h);
            // 위쪽 목표 칸과 아래쪽 상태 칸을 피한 영역
            var area = new Rect(130f, 330f, w - 260f, h - 330f - 310f);
            Color c = Amber;
            c.a = 0.75f + 0.25f * Mathf.Sin(Time.time * 4f);
            float angle = 90f; // 아래로 뾰족: 바로 이 자리
            if (s.z <= 0f || !area.Contains(at))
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
            Arrow(at, angle, c);
            var label = new Rect(at.x - 120f, at.y - 62f, 240f, 30f);
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(label, Texture2D.whiteTexture);
            GUI.color = old;
            ConnectionMenu.Label(label, text, 20, TextAnchor.MiddleCenter, Amber);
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
}
