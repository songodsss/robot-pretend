using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 게임 안 모든 글씨(IMGUI 화면 글씨 + 벽 글자판)를 Pretendard로 바꾼다.
    /// 글꼴을 따로 안 넣었을 때는 윈도우 기본 글꼴로 대신 그려져서 가늘고 흐릿했다.
    /// Pretendard: SIL Open Font License 1.1 (게임에 넣어 팔 수 있음. 글꼴 파일만 따로 팔면 안 됨).
    /// 라이선스 전문: Resources/Fonts/Pretendard-OFL-LICENSE.txt (출시 때 크레딧에 표기).
    /// </summary>
    public class UiFont : MonoBehaviour
    {
        static Font s_Regular, s_Bold;
        public static Font Regular => s_Regular != null ? s_Regular : (s_Regular = Resources.Load<Font>("Fonts/Pretendard-Medium"));
        public static Font Bold => s_Bold != null ? s_Bold : (s_Bold = Resources.Load<Font>("Fonts/Pretendard-Bold"));

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var go = new GameObject("UiFont");
            DontDestroyOnLoad(go);
            go.AddComponent<UiFont>();
        }

        void Awake() { useGUILayout = false; }

        void OnGUI()
        {
            // 기본 스킨의 글꼴을 바꾸면, 각 화면이 GUI.skin.label 등을 복사해 만든 스타일도 이 글꼴을 쓴다 (font 칸이 비어 있으면 스킨 글꼴을 따른다)
            if (Regular == null) return;
            var skin = GUI.skin;
            if (skin.font == Regular) return;
            skin.font = Regular;
            foreach (var st in new[] { skin.label, skin.button, skin.box, skin.textField, skin.textArea, skin.toggle, skin.window })
                if (st != null) st.font = null; // 스킨 글꼴을 따르게
        }
    }
}
