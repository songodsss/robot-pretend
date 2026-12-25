using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 생산 사이클 시간표 (설계 페이지 "시간표" 탭과 같음).
    /// 사이클 하나 = 12분 + 전수 검사 24초 + 밤(절전 시간) 60초. 반전 뒤(쫓기는 몸)에는 밤이 없다. 챕터 하나 = 사이클 2~3번.
    /// 시간표는 모든 컴퓨터에서 같은 서버 시계로 계산되므로 따로 동기화하지 않는다.
    /// </summary>
    public static class WorkSchedule
    {
        public enum Block : byte { StartBell, Assembly1, Delivery, Firmware1, Assembly2, Charging, RollCall, Assembly3, Firmware2, Closing, FullScan, Night }
        public enum Kind : byte { Move, Work, Stop, Rest, Call }

        public struct Slot
        {
            public Block block;
            public Kind kind;
            public float start, end;   // 분
            public string name;
            public string task;        // 로봇이 해야 하는 일
            public string sneak;       // 몰래 할 수 있는 일
        }

        public const float CycleMinutes = 13.4f;
        /// <summary>밤(절전 시간)이 시작되는 때 (분).</summary>
        public const float NightMinute = 12.4f;
        public const float NightSecond = NightMinute * 60f;
        public const float CycleSeconds = CycleMinutes * 60f;

        public static readonly Slot[] Slots =
        {
            S(Block.StartBell, Kind.Move, 0f, 0.5f, "가동 시작 벨", "배정된 작업대로 걸어가세요", "가는 길에 주변을 훑어볼 수 있어요"),
            S(Block.Assembly1, Kind.Work, 0.5f, 3f, "조립 블록 1", "작업대를 보고 화면에 뜬 키 순서대로", "카메라가 고개를 돌리는 틈에 탐색"),
            S(Block.Delivery, Kind.Move, 3f, 4f, "운반 교대", "걸어 다녀도 되는 시간", "부품을 옮기기 좋은 때. 달리면 안 돼요"),
            S(Block.Firmware1, Kind.Stop, 4f, 4.15f, "펌웨어 업데이트", "모두 정지", "오르도도 잠깐 눈을 감아요"),
            S(Block.Assembly2, Kind.Work, 4.15f, 7f, "조립 블록 2", "작업대를 보고 화면에 뜬 키 순서대로", "부품 찾기, 보급실 쪽 탐색"),
            S(Block.Charging, Kind.Rest, 7f, 8f, "충전 시간", "필요한 만큼 충전 (다 차면 움직여도 돼요)", "모두 충전소에서 다 차면 절전 모드로 빨리 지나가요. 충전 소음 덕분에 작전 회의도 OK"),
            S(Block.RollCall, Kind.Call, 8f, 8.5f, "점호", "노란 점호 줄 안에 서세요", "자리에 없으면 의심이 크게 올라요"),
            S(Block.Assembly3, Kind.Work, 8.5f, 10.65f, "조립 블록 3", "작업대를 보고 화면에 뜬 키 순서대로", "부품이 모였다면 조립을 시작할 때"),
            S(Block.Firmware2, Kind.Stop, 10.65f, 10.8f, "펌웨어 업데이트", "모두 정지", "조립 중이어도 멈춰야 해요"),
            S(Block.Closing, Kind.Move, 10.8f, 12f, "마감 경보", "자기 작업대로 돌아가세요", "작업대 밖에 있으면 검사에서 걸려요"),
            S(Block.FullScan, Kind.Stop, 12f, NightMinute, "전수 검사", "작업대에서 가만히", "불량 의심 절반 이상이면 수용 케이지로"),
            S(Block.Night, Kind.Rest, NightMinute, CycleMinutes, "절전 시간", "카메라는 꺼지고 경비만 다녀요. 경비 앞에서는 멈춰 서세요", "밤에만 찾을 수 있는 단서가 있어요"),
        };

        static Slot S(Block b, Kind k, float s, float e, string n, string t, string sn) =>
            new Slot { block = b, kind = k, start = s, end = e, name = n, task = t, sneak = sn };

        /// <summary>사이클 시작 후 elapsed초일 때의 시간표 칸.</summary>
        public static int IndexAt(float elapsedSeconds)
        {
            float m = Mathf.Repeat(elapsedSeconds, CycleSeconds) / 60f;
            for (int i = 0; i < Slots.Length; i++)
                if (m < Slots[i].end) return i;
            return Slots.Length - 1;
        }

        public static Slot At(float elapsedSeconds) => Slots[IndexAt(elapsedSeconds)];

        /// <summary>펌웨어 업데이트로 멈추기 시작하는 시각 (초). 시간표 칸과 화면의 큰 카운트다운이 이 시각과 같아야 한다.</summary>
        public static float FirmwareSecond(int which, int cycleIndex)
        {
            foreach (var s in Slots)
                if (s.block == (which == 0 ? Block.Firmware1 : Block.Firmware2)) return s.start * 60f;
            return 4f * 60f;
        }

        public static string Clock(float seconds)
        {
            int s = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return $"{s / 60}:{s % 60:00}";
        }
    }
}
