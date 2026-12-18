using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 배경음악. 씬에 따로 놓지 않아도 게임이 켜지면 자동으로 생긴다.
    ///
    /// Assets/RobotPretend/Resources/Music/ 폴더에
    ///   calm (평소)   tension (들켰을 때)
    /// 라는 이름의 음악 파일을 넣으면 된다. 확장자는 mp3/ogg/wav 아무거나.
    /// 카메라에 찍히거나 경비 로봇이 추격 중이면 긴장 음악으로 천천히 바뀐다.
    /// M 키로 끄고 켠다.
    /// </summary>
    public class MusicPlayer : MonoBehaviour
    {
        public static MusicPlayer Instance { get; private set; }

        [Range(0f, 1f)] public float volume = 0.35f;
        [Tooltip("평소 ↔ 긴장 음악이 바뀌는 데 걸리는 시간 (초)")]
        public float crossfadeSeconds = 2f;
        [Tooltip("들킨 상태가 끝나고 이만큼 지나야 평소 음악으로 돌아간다 (초)")]
        public float tensionHoldSeconds = 4f;

        AudioSource m_Calm, m_Tension;
        float m_Mix;          // 0 = 평소, 1 = 긴장
        float m_TensionUntil;
        bool m_Muted;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoCreate()
        {
            if (Instance != null) return;
            var calm = Resources.Load<AudioClip>("Music/calm");
            var tension = Resources.Load<AudioClip>("Music/tension");
            if (calm == null && tension == null) return; // 음악 파일이 아직 없음
            var go = new GameObject("MusicPlayer");
            DontDestroyOnLoad(go);
            go.AddComponent<MusicPlayer>().Setup(calm, tension);
        }

        void Setup(AudioClip calm, AudioClip tension)
        {
            Instance = this;
            m_Calm = MakeSource(calm != null ? calm : tension);
            m_Tension = MakeSource(tension != null ? tension : calm);
            m_Calm.Play();
            if (m_Tension.clip != m_Calm.clip) m_Tension.Play();
        }

        AudioSource MakeSource(AudioClip clip)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.volume = 0f;
            return s;
        }

        void Update()
        {
            if (GameInput.MusicTogglePressed) m_Muted = !m_Muted;

            var local = RobotPlayer.Local;
            bool danger = false;
            if (local != null && local.Suspicion != null && local.Suspicion.IsSeen) danger = true;
            if (GuardRobot.Instance != null && GuardRobot.Instance.IsSpawned && GuardRobot.Instance.IsChasing) danger = true;
            if (danger) m_TensionUntil = Time.time + tensionHoldSeconds;

            float target = Time.time < m_TensionUntil ? 1f : 0f;
            m_Mix = Mathf.MoveTowards(m_Mix, target, Time.deltaTime / Mathf.Max(0.1f, crossfadeSeconds));

            float master = m_Muted ? 0f : volume;
            if (m_Tension.clip == m_Calm.clip)
            {
                m_Calm.volume = master;
            }
            else
            {
                m_Calm.volume = master * (1f - m_Mix);
                m_Tension.volume = master * m_Mix;
            }
        }
    }
}
