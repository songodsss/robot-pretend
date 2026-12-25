namespace RobotPretend
{
    /// <summary>
    /// 의심 게이지의 이름과 벌칙은 막(act)마다 바뀐다.
    ///  1막 (챕터 1~3): 불량 의심 → 잡히면 수용 케이지 (수리 대기)
    ///  2막 (챕터 4~6): 이상 개체 → 잡히면 재세뇌실 (시간 안에 구하지 못하면 체크포인트로)
    ///  3막 (챕터 7~):  인간 의심 → 오르도가 사람이 돌아온 걸 안다 (목소리 흉내로 사냥)
    /// 에디터 전용 "2막 시험장"(ChapterDirector.TestChapter)은 2막 규칙을 쓴다.
    /// </summary>
    public static class GaugeStage
    {
        public static int ActOf(int chapter)
        {
            if (chapter == ChapterDirector.TestChapter) return 2;
            if (chapter >= 7) return 3;
            if (chapter >= 4) return 2;
            return 1;
        }

        public static string Name(int chapter)
        {
            if (chapter == Ch7Control.Chapter && !Ch7Control.TwistDone) return "이상 개체"; // 챕터 7은 반전 전까지 2막 이름
            switch (ActOf(chapter))
            {
                case 2: return "이상 개체";
                case 3: return "추적"; // 반전 뒤: 이미 사람인 걸 안다. 오르도가 내 위치를 얼마나 정확히 아는가
                default: return "불량 의심";
            }
        }

        public static string CaughtPlace(int chapter) => chapter == 5 || ChapterDirector.Fugitive ? "재세뇌실" : "정비실";

        public static string Current => Name(ChapterDirector.Current);
    }
}
