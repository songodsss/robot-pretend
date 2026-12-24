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
            GuideMarker.Draw(floor + Vector3.up * 1.4f, GuideMarker.WithDistance("점호 줄", floor, p), Amber, w, h);
        }
    }
}
