namespace RobotPretend
{
    /// <summary>
    /// 플레이어가 쓸 수 있는 조작/능력.
    /// 오프닝 튜토리얼에서 목소리를 들을 때마다 하나씩 풀리고(둘러보기 → 걷기 → 작업 → 손 쓰기),
    /// 로봇 능력(질주, 점프)은 한서진의 음성 기록을 들으면 팀 전체에게 풀린다.
    /// </summary>
    [System.Flags]
    public enum Ability : ushort
    {
        None = 0,
        Look = 1 << 0,      // 마우스로 둘러보기
        Move = 1 << 1,      // 걷기
        Work = 1 << 2,      // 작업대 Q/E
        Interact = 1 << 3,  // F: 줍기, 듣기, 구출
        Talk = 1 << 4,      // V: 말하기
        Run = 1 << 5,       // 로봇 능력: 질주
        Jump = 1 << 6,      // 로봇 능력: 높이 뛰기
        Dash = 1 << 7,      // 로봇 능력: 대시 (짧게 빠르게 이동)
        SuperJump = 1 << 8, // 로봇 능력: 슈퍼점프 (Shift + Space, 천장 길까지)
        Jam = 1 << 9,       // 로봇 능력: 통신 방해 (G, 주변 카메라와 녹음을 잠깐 끊음)
        Disguise = 1 << 10, // 로봇 능력: 스캔 위장 (X, 검문소와 전수 검사를 정상 유닛처럼 통과)

        /// <summary>튜토리얼이 끝나면 생기는 기본 조작</summary>
        Basic = Look | Move | Work | Interact | Talk,
        /// <summary>음성 기록으로 해금되는 로봇 능력</summary>
        RobotPowers = Run | Jump | Dash | SuperJump | Jam | Disguise,
        All = 0xFFFF,
    }

    public static class AbilityNames
    {
        public static string Korean(Ability a)
        {
            switch (a)
            {
                case Ability.Look: return "둘러보기 (마우스)";
                case Ability.Move: return "걷기 (WASD)";
                case Ability.Work: return "작업 동작 (Q, E)";
                case Ability.Interact: return "손 쓰기 (F)";
                case Ability.Talk: return "말하기 (V)";
                case Ability.Run: return "질주 (Shift)";
                case Ability.Jump: return "높이 뛰기 (Space)";
                case Ability.Dash: return "대시 (Ctrl)";
                case Ability.SuperJump: return "슈퍼점프 (Shift + Space)";
                case Ability.Jam: return "통신 방해 (G)";
                case Ability.Disguise: return "스캔 위장 (X)";
                default: return a.ToString();
            }
        }
    }
}
