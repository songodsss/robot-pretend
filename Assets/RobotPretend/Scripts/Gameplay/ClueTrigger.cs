using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 장소에 놓는 단서 하나. 메모, 소리, 자국, 숨은 음성 기록이 모두 이 컴포넌트 하나로 만들어진다.
    ///
    /// 발견 방식
    /// - Proximity: 반경 안에 들어오면 (조건이 맞을 때)
    /// - Interact:  가까이에서 F로 조사
    /// - Look:      일정 거리 안에서 몇 초 동안 바라보면
    ///
    /// 조건 (모두 맞아야 발견)
    /// - requireUnseen: 감시 카메라와 경비 로봇의 눈에 안 보일 때만
    /// - requireStill:  가만히 서 있을 때만 (stillSeconds 초)
    /// - requireVoiceLog1: 음성 기록 #1을 들은 뒤에만
    ///
    /// 발견하면 (호스트가 판정하고 모두에게 동기화) 자막이 나오고, 소리가 나고,
    /// 로봇 능력(unlocks)이나 업그레이드(upgrade)가 팀 전체에게 적용된다.
    /// </summary>
    public class ClueTrigger : MonoBehaviour
    {
        public enum Mode { Proximity, Interact, Look }
        public enum Sound { None, Knocks, Murmur, Recorder }

        static readonly List<ClueTrigger> s_All = new List<ClueTrigger>();
        static bool s_Sorted;

        [Tooltip("저장과 동기화에 쓰는 이름. 챕터 안에서 겹치면 안 된다. 예: ch1_memo")]
        public string id = "ch1_clue";
        [Tooltip("어느 챕터의 단서인가 (1부터). id도 ch2_... 처럼 챕터 번호로 시작하게")]
        public int chapter = 1;
        public string title = "단서";
        [Tooltip("단서 수첩에 보이는 발견 장소")]
        public string place = "";
        [Tooltip("메인 단서(길을 열거나 목표를 바꿈)인가, 숨은 단서(다시 하기용 수집)인가")]
        public bool main;

        [Header("발견 방식")]
        public Mode mode = Mode.Interact;
        [Tooltip("근접: 이 반경 안 / 조사: F가 닿는 거리")]
        public float radius = 1.8f;
        [Tooltip("시선: 이 거리 안에서")]
        public float lookDistance = 6f;
        [Tooltip("시선: 화면 가운데에서 이 각도 안에 있어야")]
        public float lookAngle = 9f;
        [Tooltip("시선: 이만큼 계속 바라봐야 (초)")]
        public float lookSeconds = 3f;

        [Header("조건")]
        public bool requireUnseen;
        public bool requireStill;
        public float stillSeconds = 1.5f;
        public bool requireVoiceLog1;
        [Tooltip("밤(절전 시간)에만 찾을 수 있다. 이 물체 아래의 모습도 밤에만 보인다 (NightShift). id는 night_... 로: 'ch' 뒤에 정렬돼야 예전 저장의 번호가 안 밀린다")]
        public bool nightOnly;
        [Tooltip("어느 챕터에서나 찾을 수 있다 (chapter는 0으로: 챕터 단서 수에 세지 않고, 챕터를 다시 해도 남는다)")]
        public bool anyChapter;
        [Tooltip("anyChapter일 때: 이 챕터부터 (수첩에서도 이 챕터 쪽에 나온다)")]
        public int fromChapter;

        [Header("찾아서 쓰는 물건")]
        [Tooltip("이 id의 물건을 갖고 있는 사람만 쓸 수 있다 (Part.itemClue). 비우면 조건 없음. 여기에 쓰는 자리(문, 점검구)는 수첩에 나오지 않는다")]
        public string requireClue = "";
        [Tooltip("물건 자체의 단서: F로 조사하지 않고, 그 물건(Part)을 처음 주울 때 발견된다")]
        public bool byPickup;
        [Tooltip("챕터 7 반전 뒤(쫓기는 때)에만 쓸 수 있다")]
        public bool afterTwist;
        [Tooltip("그 물건이 없을 때 보이는 말. 예: 열쇠 필요")]
        public string needText = "";
        [Tooltip("찾거나 썼을 때 위에 뜨는 알림. 비우면 '숨은 단서 발견: ...'")]
        public string foundToast = "";

        /// <summary>한서진의 녹음: 들으면 정비 신호가 풀려 갇힌 동료를 구할 수 있다.</summary>
        public const string RepairVoiceId = "voice_repair";
        /// <summary>사람마다 직접 들어야 하는 녹음: 동료가 먼저 찾았어도 나는 다시 들을 수 있다.</summary>
        public bool Personal => id == RepairVoiceId;
        public bool InChapter => (!afterTwist || ChapterDirector.Fugitive) && (anyChapter ? ChapterDirector.Current >= fromChapter : chapter == ChapterDirector.Current);
        /// <summary>물건을 쓰는 자리인가 (열쇠를 꽂는 문 등).</summary>
        public bool IsUse => !string.IsNullOrEmpty(requireClue);
        /// <summary>이 사람이 필요한 물건을 갖고 있지 않다.</summary>
        public bool LockedFor(RobotPlayer p) => IsUse && (p == null || !Part.Carries(p.PlayerId, requireClue));

        [Header("발견하면")]
        [Tooltip("자막 앞에 붙는 이름. 비우면 이름 없이 나온다 (메모, 혼잣말 등)")]
        public string speaker = "";
        [TextArea(2, 4)] public string[] lines;
        public float secondsPerLine = 3.5f;
        public Sound sound = Sound.None;
        [Tooltip("소리가 나는 곳. 비우면 이 단서 자리")]
        public Transform soundPoint;
        [Tooltip("팀 전체에게 풀리는 로봇 능력")]
        public Ability unlocks = Ability.None;
        [Tooltip("팀 전체에게 적용되는 업그레이드")]
        public ClueUpgrade upgrade = ClueUpgrade.None;

        [Header("F 안내 문구")]
        public string interactVerb = "조사하기";

        public Vector3 Position => transform.position;
        public bool IsVoiceLog => unlocks != Ability.None || sound == Sound.Recorder;

        void OnEnable() { s_All.Add(this); s_Sorted = false; }
        void OnDisable() { s_All.Remove(this); s_Sorted = false; }

        /// <summary>id 순서로 정렬된 목록. 모든 컴퓨터에서 같은 순서라서 번호로 동기화할 수 있다.</summary>
        public static List<ClueTrigger> All
        {
            get
            {
                if (!s_Sorted)
                {
                    s_All.Sort((a, b) => string.CompareOrdinal(a.id, b.id));
                    s_Sorted = true;
                }
                return s_All;
            }
        }

        public float TotalSeconds => (lines != null ? lines.Length : 0) * secondsPerLine;

        void OnDrawGizmos()
        {
            Gizmos.color = main ? new Color(0.1f, 0.9f, 1f, 0.8f) : new Color(1f, 0.8f, 0.2f, 0.8f);
            Gizmos.DrawWireSphere(transform.position, mode == Mode.Look ? 0.4f : radius);
        }
    }

    /// <summary>숨은 기록으로 얻는 팀 업그레이드 (여러 개 겹칠 수 있다).</summary>
    [System.Flags]
    public enum ClueUpgrade : ushort
    {
        None = 0,
        BatteryPlus20 = 1 << 0,   // 배터리 용량 +20% (숨은 기록 1-B)
        DashQuiet = 1 << 1,       // 대시 소리 줄이기 (2-B, 나중 챕터)
        DashFar = 1 << 2,         // 대시 거리 +30% (2-C, 나중 챕터)
        SuperJumpQuiet = 1 << 3,  // 슈퍼점프 착지 소음 줄이기 + 배터리 25% 덜 씀 (숨은 기록 4-C)
        JamLonger = 1 << 4,       // 통신 방해 시간 +5초 (숨은 기록 5-B)
        DisguiseLonger = 1 << 5,  // 스캔 위장 시간 +3초 (숨은 기록 8-B)
        BatteryPlus20b = 1 << 7,  // 배터리 용량 +20% 더 (숨은 기록 9-B)
        HeatResist = 1 << 6,      // 과열 견디기: 주조실 열기로 배터리가 덜 닳는다 (숨은 기록 8-C)
    }
}
