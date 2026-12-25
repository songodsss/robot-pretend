using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 배경음악. 씬에 따로 놓지 않아도 게임이 켜지면 자동으로 생긴다.
    ///
    /// Assets/RobotPretend/Resources/Music/ 폴더에 아래 이름으로 음악 파일을 넣는다 (mp3/ogg/wav).
    /// 없는 곡은 비슷한 곡으로 대신 튼다. 하나도 없으면 음악 없이 돌아간다.
    ///
    ///   title    타이틀 화면                  (없으면 base → calm)
    ///   base     숨은 기지 (로비)              (없으면 calm)
    ///   calm     챕터 평소: 공장이 돌아가는 소리
    ///   tension  카메라에 찍히고 있을 때         (없으면 calm)
    ///   chase    경비 로봇이 추격 중일 때        (없으면 tension) · 시작 전에 siren을 2번
    ///   siren    추격 시작 사이렌 (없으면 코드로 만든 사이렌)
    ///   clear    챕터 클리어 (한 번)
    ///   fail     전수 검사 실패 (한 번)
    ///
    /// 펌웨어 업데이트로 멈춘 동안과 음성 기록이 나오는 동안에는 음악이 작아진다.
    /// M 키로 끄고 켠다.
    /// </summary>
    public class MusicPlayer : MonoBehaviour
    {
        public static MusicPlayer Instance { get; private set; }

        [Range(0f, 1f)] public float volume = 0.35f;
        public float crossfadeSeconds = 2f;
        [Tooltip("들킨 상태가 끝나고 이만큼 지나야 평소 음악으로 돌아간다 (초)")]
        public float tensionHoldSeconds = 4f;
        [Tooltip("음성 기록, 펌웨어 정지 중 음악 크기 (배율)")]
        public float duckVolume = 0.25f;

        [Tooltip("추격이 시작될 때 사이렌을 몇 번 울린 뒤 chase 곡을 트는가")]
        public int sirenRepeats = 2;
        public float sirenVolume = 0.8f;

        static readonly string[] Names = { "title", "base", "calm", "tension", "chase", "clear", "fail", "siren" };
        AudioSource m_Siren;
        bool m_WasChasing;
        float m_ChaseStartsAt;
        float m_SirenStopAt;
        readonly Dictionary<string, AudioClip> m_Clips = new Dictionary<string, AudioClip>();
        readonly Dictionary<AudioClip, AudioSource> m_Sources = new Dictionary<AudioClip, AudioSource>();

        AudioClip m_Current;
        float m_TensionUntil;
        float m_Duck = 1f;
        bool m_Muted;
        ChapterDirector.State m_LastState = ChapterDirector.State.Lobby;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoCreate()
        {
            if (Instance != null) return;
            var go = new GameObject("MusicPlayer");
            DontDestroyOnLoad(go);
            var mp = go.AddComponent<MusicPlayer>();
            if (!mp.Load()) Destroy(go); // 음악 파일이 아직 하나도 없음
        }

        bool Load()
        {
            Instance = this;
            bool any = false;
            foreach (var n in Names)
            {
                var c = Resources.Load<AudioClip>("Music/" + n);
                if (c != null) { m_Clips[n] = c; any = true; }
            }
            return any;
        }

        AudioClip Get(params string[] order)
        {
            foreach (var n in order)
                if (m_Clips.TryGetValue(n, out var c)) return c;
            return null;
        }

        AudioSource SourceFor(AudioClip clip, bool loop)
        {
            if (m_Sources.TryGetValue(clip, out var s)) return s;
            s = gameObject.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = loop;
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.volume = 0f;
            m_Sources[clip] = s;
            return s;
        }

        void PlayOnce(string name)
        {
            var clip = Get(name);
            if (clip == null) return;
            var s = SourceFor(clip, false);
            s.volume = m_Muted ? 0f : volume * AudioMix.Music;
            s.Play();
        }

        void Update()
        {
            if (GameInput.MusicTogglePressed) m_Muted = !m_Muted;
            if (m_Siren != null && m_Siren.isPlaying && (Time.time >= m_SirenStopAt || m_Muted)) m_Siren.Stop();

            AudioClip want = PickTrack();
            if (CutscenePlayer.PlayingVideo) m_Current = null; // 영상이 나오는 동안 음악은 서서히 꺼진다
            if (want != null && want != m_Current)
            {
                m_Current = want;
                var s = SourceFor(want, true);
                if (!s.isPlaying) s.Play();
            }

            // 작아지기: 음성 기록 / 펌웨어 정지
            var director = ChapterDirector.Instance;
            var clues = ClueDirector.Instance;
            var fw = FirmwareUpdate.Instance;
            bool duck = (director != null && director.IsSpawned && director.GetVoiceLogLine() != null)
                        || (clues != null && clues.CurrentLine != null)
                        || (fw != null && fw.IsFrozen)
                        || ChapterDirector.IsNight; // 밤: 공장이 조용해진다
            m_Duck = Mathf.MoveTowards(m_Duck, duck ? duckVolume : 1f, Time.deltaTime * 1.5f);

            float master = m_Muted ? 0f : volume * AudioMix.Music * m_Duck;
            float step = Time.deltaTime / Mathf.Max(0.1f, crossfadeSeconds);
            foreach (var kv in m_Sources)
            {
                var s = kv.Value;
                if (!s.loop) { if (m_Muted) s.volume = 0f; continue; }
                float target = kv.Key == m_Current ? master : 0f;
                s.volume = Mathf.MoveTowards(s.volume, target, step * Mathf.Max(volume, 0.01f));
                if (s.volume <= 0f && kv.Key != m_Current && s.isPlaying) s.Stop();
                else if (kv.Key == m_Current && !s.isPlaying) s.Play();
            }

            // 결과 효과음 (한 번)
            if (director != null && director.IsSpawned)
            {
                var st = director.CurrentState;
                if (st != m_LastState)
                {
                    if (st == ChapterDirector.State.Escaped) PlayOnce("clear");
                    else if (st == ChapterDirector.State.Failed) PlayOnce("fail");
                    m_LastState = st;
                }
            }
        }

        /// <summary>추격 시작: 사이렌을 sirenRepeats번. Music/siren 파일이 없으면 코드로 만든 사이렌.</summary>
        void StartSiren()
        {
            var clip = Get("siren");
            if (clip == null)
            {
                if (s_FallbackSiren == null) s_FallbackSiren = ToneUtil.Sweep(520f, 1150f, 1.3f);
                clip = s_FallbackSiren;
            }
            if (m_Siren == null)
            {
                m_Siren = gameObject.AddComponent<AudioSource>();
                m_Siren.playOnAwake = false;
                m_Siren.spatialBlend = 0f;
                m_Siren.loop = true;
            }
            float length = clip.length * Mathf.Max(1, sirenRepeats);
            m_Siren.clip = clip;
            m_Siren.volume = m_Muted ? 0f : sirenVolume * volume * Mathf.Lerp(0.6f, 1f, AudioMix.Music); // 사이렌은 너무 작아지지 않게
            m_Siren.Play();
            m_SirenStopAt = Time.time + length;
            m_ChaseStartsAt = Time.time + length;
        }

        static AudioClip s_FallbackSiren;

        AudioClip PickTrack()
        {
            // 컷신 중에는 컷마다 정한 곡 (없으면 비슷한 곡)
            if (CutscenePlayer.PlayingVideo) return null; // 영상 소리를 쓴다
            if (CutscenePlayer.Playing && !string.IsNullOrEmpty(CutscenePlayer.CurrentMusic))
            {
                var c = Get(CutscenePlayer.CurrentMusic, "title", "calm");
                if (c != null) return c;
            }
            if (TitleScreen.Showing) return Get("title", "base", "calm");

            var director = ChapterDirector.Instance;
            if (director != null && director.IsSpawned)
            {
                if (director.IsInLobby) return Get("base", "title", "calm");
                if (!director.IsPlaying) return Get("base", "title", "calm"); // 결과 화면
            }

            var local = RobotPlayer.Local;
            // 추격 음악은 "나를" 쫓고 있고 내 의심이 아직 높을 때만. 의심이 내려가면 원래 곡으로 돌아온다 (은률 2026-12-23)
            bool chasing = false;
            if (local != null)
                foreach (var g in GuardRobot.All)
                    if (g != null && g.IsSpawned && g.IsChasingPlayer(local)) { chasing = true; break; }
            if (chasing && local.Suspicion != null && local.Suspicion.Value01 < 0.35f) chasing = false;
            if (!chasing && m_Siren != null && m_Siren.isPlaying) m_Siren.Stop();
            if (chasing && !m_WasChasing) StartSiren();
            m_WasChasing = chasing;
            if (chasing)
            {
                m_TensionUntil = Time.time + tensionHoldSeconds;
                // 사이렌이 울리는 동안은 긴장 곡, 끝나면 추격 곡
                if (Time.time < m_ChaseStartsAt) return Get("tension", "calm");
                return Get("chase", "tension", "calm");
            }
            if (local != null && local.Suspicion != null && local.Suspicion.IsSeen)
                m_TensionUntil = Time.time + tensionHoldSeconds;
            if (Time.time < m_TensionUntil) return Get("tension", "calm");
            return Get("calm", "base");
        }
    }
}
