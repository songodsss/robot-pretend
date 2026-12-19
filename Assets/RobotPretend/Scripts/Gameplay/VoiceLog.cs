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
            "...이걸 듣고 있다면, 업데이트 오류가 일어났다는 뜻이야.",
            "넌 지금 로봇의 몸 안에 있어. 하지만 네 생각은 네 거야.",
            "카메라 앞에서는 평소처럼 일해. 절대 뛰지 말고.",
            "공장 곳곳에 내 기록을 숨겨 뒀어. 목소리를 완성해 줘.",
            "...다리 출력 제한을 풀어 줄게. 이제 달릴 수 있어. 하지만 카메라 앞에선 절대 안 돼.",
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
                return s_All.Count > 0 ? s_All[0] : null;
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
                if (v.chapter == ch && Vector3.Distance(v.transform.position, pos) <= range) return v;
            return null;
        }
    }
}
