using System;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 저장과 이어하기. 방장(호스트) 컴퓨터에 저장한다 (PlayerPrefs, JSON 한 줄).
    /// 저장되는 때: 단서/음성 기록을 찾을 때, 전수 검사를 통과할 때(체크포인트), 챕터를 깰 때.
    /// 참가한 친구도 자기 컴퓨터에 "깬 챕터와 찾은 단서"를 따로 남긴다 (수첩 보기용).
    /// </summary>
    public static class SaveGame
    {
        const string Key = "rp_save_v1";

        [Serializable]
        public class Data
        {
            public int clearedMask;          // 깬 챕터 (1번 비트 = 챕터 1)
            public int chapter = 1;          // 진행 중인 챕터
            public int checkpointCycle = -1; // 진행 중인 챕터의 체크포인트 사이클 (-1 = 처음부터)
            public uint foundClues;
            public int upgrades;
            public int abilities;
            public bool voiceLogHeard;
            public string savedAt = "";
        }

        static Data s_Cache;

        /// <summary>메뉴에서 "작업 재개"를 골랐다: 다음에 여는 방은 저장된 진행을 이어받는다.</summary>
        public static bool ResumeRequested;

        public static bool Exists => PlayerPrefs.HasKey(Key);

        public static Data Load()
        {
            if (s_Cache != null) return s_Cache;
            s_Cache = new Data();
            if (Exists)
            {
                try { JsonUtility.FromJsonOverwrite(PlayerPrefs.GetString(Key), s_Cache); }
                catch (Exception e) { Debug.LogWarning("[SaveGame] 저장 파일을 읽지 못했어요: " + e.Message); s_Cache = new Data(); }
            }
            return s_Cache;
        }

        public static void Write(Data d)
        {
            d.savedAt = DateTime.Now.ToString("M월 d일 HH:mm");
            s_Cache = d;
            PlayerPrefs.SetString(Key, JsonUtility.ToJson(d));
            PlayerPrefs.Save();
        }

        public static void Delete()
        {
            PlayerPrefs.DeleteKey(Key);
            PlayerPrefs.Save();
            s_Cache = null;
            ResumeRequested = false;
        }

        // 본 컷신은 저장 지우기와 상관없이 따로 기억한다 (메뉴 "기록 영상"에서 다시 보기)
        const string CutsceneKey = "RobotPretend.SeenCutscenes";

        public static bool IsCutsceneSeen(int id) => (PlayerPrefs.GetInt(CutsceneKey, 0) & (1 << id)) != 0;

        public static void MarkCutsceneSeen(int id)
        {
            int m = PlayerPrefs.GetInt(CutsceneKey, 0) | (1 << id);
            PlayerPrefs.SetInt(CutsceneKey, m);
            PlayerPrefs.Save();
        }

        /// <summary>메뉴에 보여 줄 한 줄 요약.</summary>
        public static string Summary()
        {
            if (!Exists) return "저장된 작업 없음";
            var d = Load();
            string where = (d.clearedMask & (1 << d.chapter)) != 0 && d.checkpointCycle < 0
                ? $"챕터 {d.chapter} 완료"
                : d.checkpointCycle > 0 ? $"챕터 {d.chapter} · 사이클 {d.checkpointCycle + 1}부터" : $"챕터 {d.chapter}";
            int clues = 0;
            for (uint m = d.foundClues; m != 0; m &= m - 1) clues++;
            return $"{where} · 단서 {clues}개 · {d.savedAt}";
        }
    }
}
