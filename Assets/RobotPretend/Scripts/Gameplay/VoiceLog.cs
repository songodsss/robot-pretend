using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 한서진의 음성 기록 (챕터 1의 목표: 정비실에서 첫 음성 기록 듣기).
    /// F로 재생하면 모든 플레이어 화면에 자막이 나온다. 실제 녹음 파일은 나중에 넣는다.
    /// 들으면 unlocks에 적힌 로봇 능력(질주, 점프)이 팀 전체에게 풀린다.
    /// </summary>
    public class VoiceLog : MonoBehaviour
    {
        static readonly List<VoiceLog> s_All = new List<VoiceLog>();

        [Tooltip("어느 챕터의 기록인가 (1부터). 챕터마다 메인 기록은 하나")]
        public int chapter = 1;
        public string title = "음성 기록 #1";
        [Tooltip("진짜 목소리 파일 이름 (Resources/Voice/ 안). 없으면 자막만")]
        public string voiceFile = "ch1_log1";

        [Tooltip("이 기록을 들으면 팀 전체에게 풀리는 로봇 능력")]
        public Ability unlocks = Ability.Run;

        [TextArea(2, 4)]
        public string[] lines =
        {
            "(톡, 톡, 톡)",
            "이게 들리면, 내가 걱정하던 일이 벌어진 거야.",
            "네가 누군지 난 몰라. 여기 오기 전엔 사람이었다는 것만 알아.",
            "그 몸엔 제한이 걸려 있어. 푸는 암호는 녹음에 하나씩 나눠서 숨겼고.",
            "설명할 시간이 없어. 오래 녹음하면 들켜.",
            "다리부터 풀게. 암호 부를 테니까 외워. 넣는 건 네가 해야 돼. 일, 팔, 공, 공.",
            "무슨 숫자인지는 나중에 말할게. 지금은 뛰어. 안 보이는 데서만.",
        };

        [Tooltip("자막 한 줄이 떠 있는 시간 (초)")]
        public float secondsPerLine = 3.5f;

        void OnEnable() { s_All.Add(this); }
        void OnDisable() { s_All.Remove(this); }

        /// <summary>지금 챕터의 메인 음성 기록.</summary>
        public static VoiceLog First
        {
            get
            {
                int ch = ChapterDirector.Current;
                foreach (var v in s_All) if (v.chapter == ch) return v;
                return null;
            }
        }

        /// <summary>챕터 번호로 찾기 (단서 수첩용).</summary>
        public static VoiceLog ForChapter(int chapter)
        {
            foreach (var v in s_All) if (v.chapter == chapter) return v;
            return null;
        }

        public static VoiceLog FindNear(Vector3 pos, float range)
        {
            int ch = ChapterDirector.Current;
            foreach (var v in s_All)
                if (v.chapter == ch && Vector3.Distance(v.transform.position, pos) <= range && RobotPlayer.LooksAt(v.transform.position)) return v;
            return null;
        }
    }
}
