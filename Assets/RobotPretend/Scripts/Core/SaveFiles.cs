using System;
using System.IO;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 저장 파일 (Application.persistentDataPath/save/*.txt).
    /// 레지스트리(PlayerPrefs) 대신 파일로 저장해서, 출시할 때 Steam 클라우드(Auto-Cloud)가
    /// 이 폴더를 그 사람 Steam 계정에 올려 줄 수 있게 한다. 예전 PlayerPrefs 저장은 처음 읽을 때 옮겨 온다.
    /// </summary>
    public static class SaveFiles
    {
        public static string Folder => Path.Combine(Application.persistentDataPath, "save");
        static string PathOf(string name) => Path.Combine(Folder, name + ".txt");

        public static bool Has(string name, string legacyPrefsKey = null)
        {
            if (File.Exists(PathOf(name))) return true;
            return legacyPrefsKey != null && PlayerPrefs.HasKey(legacyPrefsKey);
        }

        public static string Read(string name, string legacyPrefsKey = null, string fallback = "")
        {
            try
            {
                string p = PathOf(name);
                if (File.Exists(p)) return File.ReadAllText(p);
            }
            catch (Exception e) { Debug.LogWarning("[SaveFiles] 읽기 실패: " + e.Message); }
            if (legacyPrefsKey != null && PlayerPrefs.HasKey(legacyPrefsKey))
            {
                string old = PlayerPrefs.GetString(legacyPrefsKey, fallback);
                Write(name, old);
                return old;
            }
            return fallback;
        }

        public static void Write(string name, string text)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                string p = PathOf(name);
                string tmp = p + ".tmp";
                File.WriteAllText(tmp, text);
                if (File.Exists(p)) File.Delete(p);
                File.Move(tmp, p);
            }
            catch (Exception e) { Debug.LogWarning("[SaveFiles] 쓰기 실패: " + e.Message); }
        }

        public static void Delete(string name, string legacyPrefsKey = null)
        {
            try { string p = PathOf(name); if (File.Exists(p)) File.Delete(p); }
            catch (Exception e) { Debug.LogWarning("[SaveFiles] 지우기 실패: " + e.Message); }
            if (legacyPrefsKey != null) { PlayerPrefs.DeleteKey(legacyPrefsKey); PlayerPrefs.Save(); }
        }
    }
}
