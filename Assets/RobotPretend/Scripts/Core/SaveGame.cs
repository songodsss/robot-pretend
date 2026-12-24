using System;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 저장과 이어하기. 방장(호스트) 쪽에 저장한다 (save/progress.txt, JSON 한 줄. Steam 클라우드로 계정에 올릴 수 있다).
    /// 저장되는 때: 단서/음성 기록을 찾을 때, 전수 검사를 통과할 때(체크포인트), 챕터를 깰 때.
    /// 참가한 친구도 자기 컴퓨터에 "깬 챕터와 찾은 단서"를 따로 남긴다 (수첩 보기용).
    /// </summary>
    public static class SaveGame
    {
        const string Key = "rp_save_v1";   // 예전 PlayerPrefs 이름 (옮겨 오기용)
        const string FileName = "progress";

        [Serializable]
        public class Data
        {
            public int clearedMask;          // 깬 챕터 (1번 비트 = 챕터 1)
            public int chapter = 1;          // 진행 중인 챕터
            public int checkpointCycle = -1; // -1 = 챕터를 깨고 저장, 0 = 그 챕터 시작 지점
            public float[] startSuspicion;   // 챕터 시작 때 의심 게이지 (사람 순서대로)
            public float[] startRecord;
            public ulong foundClues;
            public ulong foundClues2; // 64번 넘는 단서 (예전 저장에는 없어서 0으로 읽힌다)
            public string slotNames = "";
            public int[] slotBody; // 자리(0~3)마다 푼 몸 부위 (사람마다 따로 푼다) // 네 자리의 이름 (PlayerMemories)
            public int upgrades;
            public int abilities;
            public int heard;    // 암호를 들은 몸 부위 (아직 안 풀었을 수도)
            public int bodyOpen; // 능력 아닌 몸 부위 중 풀린 것 (조용한 착지)
            public bool voiceLogHeard;
            public string savedAt = "";
        }

        static Data s_Cache;

        /// <summary>메뉴에서 "작업 재개"를 골랐다: 다음에 여는 방은 저장된 진행을 이어받는다.</summary>
        public static bool ResumeRequested;

        /// <summary>메뉴에서 "신규 배정"을 골랐다: 챕터를 시작하는 순간 예전 진행(단서, 능력, 이어하기 지점)을 비운다.</summary>
        public static bool NewGameRequested;

        /// <summary>새 게임을 시작한다: 깬 챕터 기록만 남기고 비운다.</summary>
        public static void BeginNew()
        {
            NewGameRequested = false;
            var fresh = new Data { clearedMask = Exists ? Load().clearedMask : 0 };
            Write(fresh);
        }

        public static bool Exists => SaveFiles.Has(FileName, Key);

        public static Data Load()
        {
            if (s_Cache != null) return s_Cache;
            s_Cache = new Data();
            if (Exists)
            {
                try { JsonUtility.FromJsonOverwrite(SaveFiles.Read(FileName, Key), s_Cache); }
                catch (Exception e) { Debug.LogWarning("[SaveGame] 저장 파일을 읽지 못했어요: " + e.Message); s_Cache = new Data(); }
            }
            return s_Cache;
        }

        public static void Write(Data d)
        {
            d.savedAt = DateTime.Now.ToString("M월 d일 HH:mm");
            s_Cache = d;
            SaveFiles.Write(FileName, JsonUtility.ToJson(d));
        }

        public static void Delete()
        {
            SaveFiles.Delete(FileName, Key);
            ClearPersonal();
            s_Cache = null;
            ResumeRequested = false;
        }

        /// <summary>이 컴퓨터에만 있는 진행: 떠올린 기억과 가 본 지도.</summary>
        public static void ClearPersonal()
        {
            VisionMemo.ClearAll();
            PlayerMemories.ForgetSeen();
            FactoryMap.ForgetVisited();
        }

        // 본 컷신은 저장 지우기와 상관없이 따로 기억한다 (메뉴 "기록 영상"에서 다시 보기)
        const string CutsceneKey = "RobotPretend.SeenCutscenes";

        static int SeenMask()
        {
            if (int.TryParse(SaveFiles.Read("cutscenes"), out int m)) return m;
            return PlayerPrefs.GetInt(CutsceneKey, 0);
        }

        public static bool IsCutsceneSeen(int id) => (SeenMask() & (1 << id)) != 0;

        public static void MarkCutsceneSeen(int id)
        {
            SaveFiles.Write("cutscenes", (SeenMask() | (1 << id)).ToString());
        }

        /// <summary>메뉴에 보여 줄 한 줄 요약.</summary>
        public static string Summary()
        {
            if (!Exists) return "저장된 작업 없음";
            var d = Load();
            string where = (d.clearedMask & (1 << d.chapter)) != 0 && d.checkpointCycle < 0
                ? $"챕터 {d.chapter} 완료"
                : $"챕터 {d.chapter} 시작 지점";
            int clues = 0;
            for (ulong m = d.foundClues; m != 0; m &= m - 1) clues++;
            for (ulong m = d.foundClues2; m != 0; m &= m - 1) clues++;
            return $"{where} · 단서 {clues}개 · {d.savedAt}";
        }
    }
}
