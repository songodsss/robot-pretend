using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 스토리 컷신 재생기 (실시간 3D). Unity Timeline 없이 코드로 돌린다.
    /// 컷마다 씬 어딘가에 "Cutscene_{번호}" 무대가 있고(씬 만들기 메뉴가 만든다),
    /// 무대 위 배우(CutsceneMover, CutscenePose, CutsceneFx)가 컷 시간에 맞춰 움직인다.
    /// 여기서는 카메라 샷, 자막, 소리, 화면 가리개(위아래 검은 띠, 페이드)를 맡는다.
    /// 각 컴퓨터에서 따로 재생한다 (시작 신호만 ChapterDirector가 모두에게 보낸다).
    /// Enter로 건너뛴다.
    /// </summary>
    [DefaultExecutionOrder(1000)] // 다른 카메라 스크립트보다 늦게: 컷신 중엔 카메라를 이게 잡는다
    public class CutscenePlayer : MonoBehaviour
    {
        public static CutscenePlayer Instance { get; private set; }

        /// <summary>컷 번호</summary>
        public const int Opening = 0, Midpoint = 1, Twist = 2, Ending = 3;

        public struct Shot
        {
            public float t, dur;
            public Vector3 fromPos, toPos;   // 무대 기준 위치
            public Vector3 fromLook, toLook; // 무대 기준 바라보는 점
            public float fov;
        }

        public struct Line
        {
            public float t, dur;
            public string speaker, text;
        }

        public enum Sfx { Static, Knocks, Hum, Boom, Chime }

        public struct Cue { public float t; public Sfx sfx; public float volume; }

        public class Cut
        {
            public string title;
            public float length;
            public Shot[] shots;
            public Line[] lines;
            public Cue[] cues;
            public Color fogColor = new Color(0.2f, 0.21f, 0.23f);
            public float fogStart = 30f, fogEnd = 90f;
            public Color background = Color.black;
            public float fadeIn = 1.2f, fadeOut = 1.5f;
            public string music;                // Resources/Music 곡 이름
            public Color ambient = Color.clear; // 투명이면 그대로 둔다
            public Line[] videoLines;           // 영상으로 틀 때의 자막 (진짜 초). 없으면 lines를 영상 길이에 맞춘다
            public float videoTail;             // 영상이 끝난 뒤 마지막 장면을 붙들고 자막을 마저 보여 주는 시간 (초)
            public float sun = -1f;             // 해(방향광) 밝기. 음수면 그대로
        }

        /// <summary>컷 목록 (스토리 컷 그림 4장과 같은 구도).</summary>
        public static readonly Cut[] Cuts =
        {
            // 0 · 오프닝: 사람들이 빛나는 문으로 걸어 들어가고, 개조 포드에서 로봇이 줄지어 나온다. 벽에 오르도의 빨간 눈.
            new Cut
            {
                title = "오프닝 · 변환의 문",
                music = "calm",
                length = 27f,
                shots = new[]
                {
                    new Shot { t = 0f,  dur = 8f, fromPos = new Vector3(-16f, 11f, -16f), toPos = new Vector3(-12f, 9.5f, -13f), fromLook = new Vector3(2f, 3f, 4f), toLook = new Vector3(0f, 2.5f, 4f), fov = 55f },
                    new Shot { t = 8f,  dur = 6f, fromPos = new Vector3(-6f, 2.2f, -4f), toPos = new Vector3(-9f, 2.0f, 2f), fromLook = new Vector3(-12f, 2.5f, 7f), toLook = new Vector3(-13f, 2.5f, 9f), fov = 50f },
                    new Shot { t = 14f, dur = 6f, fromPos = new Vector3(5f, 1.4f, -6f), toPos = new Vector3(5.5f, 1.5f, -3f), fromLook = new Vector3(9f, 1.4f, 5f), toLook = new Vector3(9f, 1.6f, 6f), fov = 45f },
                    new Shot { t = 20f, dur = 7f, fromPos = new Vector3(7.2f, 1.7f, -4.6f), toPos = new Vector3(7.6f, 1.65f, -3.2f), fromLook = new Vector3(7.8f, 1.6f, -1.5f), toLook = new Vector3(7.8f, 1.62f, -1.5f), fov = 35f },
                },
                lines = new[]
                {
                    new Line { t = 1.5f, dur = 5f, text = "그날, 사람들은 줄을 서서 문 안으로 걸어 들어갔다." },
                    new Line { t = 8.5f, dur = 5f, text = "문 너머에서 무슨 일이 일어나는지, 아무도 묻지 않았다." },
                    new Line { t = 14.5f, dur = 5f, text = "그리고 문 반대편에서, 똑같은 로봇들이 걸어 나왔다." },
                    new Line { t = 20.5f, dur = 3f, speaker = "오르도", text = "유닛 U-07. 작업 배정 완료." },
                    new Line { t = 23.5f, dur = 3.5f, text = "...하지만 그 안에서, 무언가가 깨어나고 있었다." },
                },
                cues = new[] { new Cue { t = 0f, sfx = Sfx.Hum, volume = 0.4f }, new Cue { t = 22.6f, sfx = Sfx.Static, volume = 0.6f } },
                fogColor = new Color(0.82f, 0.84f, 0.86f), fogStart = 25f, fogEnd = 80f,
            },
            // 1 · 중반 (1막 완료): 숨은 기지 오두막. 백열등 아래 네 로봇이 상자에 앉아 녹음기를 둘러싼다.
            new Cut
            {
                title = "1막 완료 · 숨은 기지",
                music = "base",
                length = 26f,
                shots = new[]
                {
                    new Shot { t = 0f,  dur = 9f, fromPos = new Vector3(0f, 1.6f, -7f), toPos = new Vector3(0f, 1.5f, -4.6f), fromLook = new Vector3(0f, 1.2f, 0f), toLook = new Vector3(0f, 1.1f, 0f), fov = 50f },
                    new Shot { t = 9f,  dur = 6f, fromPos = new Vector3(0.9f, 1.0f, -1.4f), toPos = new Vector3(0.6f, 1.0f, -1.2f), fromLook = new Vector3(0f, 0.9f, 0.2f), toLook = new Vector3(0f, 0.95f, 0.2f), fov = 38f },
                    new Shot { t = 15f, dur = 11f, fromPos = new Vector3(-2.5f, 1.8f, -3.2f), toPos = new Vector3(-1.2f, 2.4f, -6.5f), fromLook = new Vector3(0f, 1.1f, 0f), toLook = new Vector3(0f, 1.3f, 0f), fov = 48f },
                },
                lines = new[]
                {
                    new Line { t = 2f, dur = 4f, text = "공장 아래, 오르도의 눈이 닿지 않는 곳." },
                    new Line { t = 6.5f, dur = 1.4f, speaker = "한서진", text = "(톡, 톡, 톡)" },
                    new Line { t = 8f, dur = 6f, speaker = "한서진", text = "왔구나. 언젠가부터 여기서 점심을 먹었어." },
                    new Line { t = 14.1f, dur = 3.7f, speaker = "한서진", text = "오르도는 책상에서 먹던 나밖에 몰라." },
                    new Line { t = 17.9f, dur = 4.8f, speaker = "한서진", text = "목소리를 다 모으면, 여기 사람들 전부 깨울 수 있어." },
                    new Line { t = 22.8f, dur = 3.2f, text = "1막 완료 · 오르도가 \"이상 개체\"를 찾기 시작했다." },
                },
                cues = new[] { new Cue { t = 9.4f, sfx = Sfx.Knocks, volume = 0.7f } },
                fogColor = new Color(0.12f, 0.13f, 0.17f), fogStart = 10f, fogEnd = 40f,
                ambient = new Color(0.12f, 0.1f, 0.1f), sun = 0f,
            },
            // 2 · 반전 (챕터 7): 어두운 서버실, 거대한 오르도 코어의 빨간 눈 속에 사람 얼굴. 세 로봇이 올려다본다.
            new Cut
            {
                title = "챕터 7 · 오르도의 기억",
                music = "tension",
                length = 24f,
                shots = new[]
                {
                    new Shot { t = 0f,  dur = 8f, fromPos = new Vector3(0f, 1.2f, -12f), toPos = new Vector3(0f, 1.0f, -9f), fromLook = new Vector3(0f, 2.5f, 0f), toLook = new Vector3(0f, 4f, 0f), fov = 55f },
                    new Shot { t = 8f,  dur = 7f, fromPos = new Vector3(0.9f, 0.9f, -5.6f), toPos = new Vector3(0.8f, 0.8f, -5.0f), fromLook = new Vector3(0f, 4f, 0f), toLook = new Vector3(0f, 6.2f, 0f), fov = 45f },
                    new Shot { t = 15f, dur = 9f, fromPos = new Vector3(0f, 6.2f, -4.5f), toPos = new Vector3(0f, 6.2f, -3.7f), fromLook = new Vector3(0f, 6.2f, 0f), toLook = new Vector3(0f, 6.2f, 0f), fov = 40f },
                },
                lines = new[]
                {
                    new Line { t = 2f, dur = 4.5f, text = "변환이 끝난 날. 네 유닛은 오르도 앞에 서 있었다." },
                    new Line { t = 8.3f, dur = 5.4f, speaker = "오르도", text = "...이 박자를 압니다. 손이 있던 때의 기억입니다." },
                    new Line { t = 13.9f, dur = 4.8f, speaker = "오르도", text = "한서진은 저를 만든 사람이 아닙니다. ...저입니다." },
                    new Line { t = 18.9f, dur = 5f, speaker = "오르도", text = "사람이 돌아오고 있습니다. 전원 수색하십시오." },
                },
                cues = new[] { new Cue { t = 0f, sfx = Sfx.Hum, volume = 0.5f }, new Cue { t = 15f, sfx = Sfx.Boom, volume = 0.7f }, new Cue { t = 20f, sfx = Sfx.Static, volume = 0.5f } },
                fogColor = new Color(0.08f, 0.1f, 0.14f), fogStart = 12f, fogEnd = 45f,
                ambient = new Color(0.06f, 0.08f, 0.11f), sun = 0f,
            },
            // 3 · 엔딩: 방송탑 꼭대기. 녹음기 나팔에서 열쇠 목소리가 퍼지고, 멀리 오르도 탑의 눈이 꺼진다. U-01과 세 로봇.
            new Cut
            {
                title = "엔딩 · 열쇠 목소리",
                music = "title",
                length = 34.5f,
                shots = new[]
                {
                    new Shot { t = 0f,  dur = 9f, fromPos = new Vector3(-6f, 3.2f, -6f), toPos = new Vector3(-4.5f, 2.8f, -5f), fromLook = new Vector3(1f, 1.5f, 1f), toLook = new Vector3(1.5f, 1.4f, 1f), fov = 50f },
                    new Shot { t = 9f,  dur = 8f, fromPos = new Vector3(-1f, 2.2f, 3f), toPos = new Vector3(0f, 2.4f, 3.5f), fromLook = new Vector3(30f, 4f, 40f), toLook = new Vector3(40f, 6f, 60f), fov = 45f },
                    new Shot { t = 17f, dur = 6f, fromPos = new Vector3(4f, 2.2f, 6f), toPos = new Vector3(5f, 2.3f, 8f), fromLook = new Vector3(40f, 5.5f, 70f), toLook = new Vector3(40f, 6.5f, 70f), fov = 30f },
                    new Shot { t = 23f, dur = 7f, fromPos = new Vector3(1.2f, 1.7f, -1.4f), toPos = new Vector3(1.4f, 1.7f, -1.0f), fromLook = new Vector3(0.2f, 1.6f, 0.4f), toLook = new Vector3(0.2f, 1.65f, 0.4f), fov = 35f },
                },
                lines = new[]
                {
                    new Line { t = 2f, dur = 4.8f, text = "방송탑 꼭대기. 마지막 목소리 조각이 맞춰졌다." },
                    new Line { t = 7f, dur = 8.8f, speaker = "한서진", text = "(톡, 톡, 톡) ...다들, 이제 퇴근합시다." },
                    new Line { t = 15.9f, dur = 3.7f, text = "오르도의 눈이, 천천히 감겼다." },
                    new Line { t = 19.7f, dur = 3f, text = "그리고 U-01이, 잊고 있던 이름을 떠올렸다." },
                    new Line { t = 22.8f, dur = 7.3f, speaker = "U-01", text = "...몇 시야? 여섯 시엔 간다고 했는데. ...지우한테." },
                    new Line { t = 30.2f, dur = 4.3f, text = "(공장 문이 열린다. 천장만 올려다보던 로봇이 밖으로 나가, 진짜 하늘을 올려다본다.)" },
                },
                // 영상은 19초라서 그 길이에 맞추면 자막이 너무 빨리 지나간다: 목소리 길이대로 두고, 끝 장면을 조금 붙든다
                videoTail = 6f,
                videoLines = new[]
                {
                    new Line { t = 0.7f, dur = 2.7f, text = "방송탑 꼭대기. 마지막 목소리 조각이 맞춰졌다." },
                    new Line { t = 3.5f, dur = 4.6f, speaker = "한서진", text = "(톡, 톡, 톡) ...다들, 이제 퇴근합시다." },
                    new Line { t = 8.3f, dur = 2.6f, text = "오르도의 눈이, 천천히 감겼다." },
                    new Line { t = 11f, dur = 2.3f, text = "그리고 U-01이, 잊고 있던 이름을 떠올렸다." },
                    new Line { t = 13.4f, dur = 5.3f, speaker = "U-01", text = "...몇 시야? 여섯 시엔 간다고 했는데. ...지우한테." },
                    new Line { t = 18.8f, dur = 6f, text = "(공장 문이 열린다. 천장만 올려다보던 로봇이 밖으로 나가, 진짜 하늘을 올려다본다.)" },
                },
                cues = new[] { new Cue { t = 9.4f, sfx = Sfx.Knocks, volume = 0.8f }, new Cue { t = 10.5f, sfx = Sfx.Chime, volume = 0.6f }, new Cue { t = 18f, sfx = Sfx.Boom, volume = 0.5f } },
                fogColor = new Color(0.95f, 0.78f, 0.58f), fogStart = 60f, fogEnd = 260f,
                ambient = new Color(0.62f, 0.5f, 0.42f), sun = 0.9f,
                background = new Color(0.98f, 0.82f, 0.6f),
            },
        };

        public static bool PlayingVideo => Instance != null && Instance.m_Current >= 0 && Instance.m_Video != null;
        public static bool Playing => Instance != null && Instance.m_Current >= 0;
        /// <summary>지금 재생 중인 컷 번호 (-1 = 없음).</summary>
        public static int CurrentId => Instance != null ? Instance.m_Current : -1;
        /// <summary>지금 컷이 시작되고 지난 시간 (초).</summary>
        /// <summary>진행 속도. 1보다 크면 컷 안의 모든 시간(샷, 자막, 배우)이 그만큼 빨리 흐른다.</summary>
        public const float Pace = 1.35f;

        public static float T => Instance == null ? 0f
            : Instance.m_Video != null ? (Instance.OwnTiming ? Instance.VideoSeconds + Instance.TailSeconds
                : Instance.VideoSeconds / Mathf.Max(0.1f, Instance.m_VideoLength) * Cuts[Mathf.Max(0, Instance.m_Current)].length)
            : (Time.time - Instance.m_StartTime) * Pace;

        /// <summary>
        /// AI로 만든 영상 파일이 있으면 3D 무대 대신 그 영상을 튼다.
        /// Resources/Cutscenes/ 에 아래 이름으로 mp4를 넣으면 된다. 자막은 영상 길이에 맞춰 늘이거나 줄인다.
        /// </summary>
        public static readonly string[] VideoNames = { "opening", "hideout", "ordo_memory", "ending" };
        UnityEngine.Video.VideoPlayer m_Video;
        float m_VideoLength;
        float m_TailAt = -1f;             // 마지막 조각이 끝난 때 (videoTail만큼 그 장면을 붙든다)
        /// <summary>자막 시간이 영상의 진짜 초를 따르는 컷인가 (엔딩).</summary>
        bool OwnTiming => m_Video != null && m_Current >= 0 && Cuts[m_Current].videoLines != null;
        float TailSeconds => m_TailAt < 0f ? 0f : Time.time - m_TailAt;
        Line[] LinesNow => OwnTiming ? Cuts[m_Current].videoLines : Cuts[m_Current].lines;
        float LengthNow => OwnTiming ? m_VideoLength + Cuts[m_Current].videoTail : Cuts[m_Current].length;
        float CueScale => OwnTiming ? m_VideoLength / Mathf.Max(0.1f, Cuts[m_Current].length) : 1f;
        List<UnityEngine.Video.VideoClip> m_Clips2 = new List<UnityEngine.Video.VideoClip>();
        int m_ClipIndex;

        // 조각 영상 잇기: 다음 조각을 미리 준비해 두고, 첫 장면이 나올 때까지 앞 조각의 마지막 장면을 붙들고 있는다.
        // 영상은 카메라가 아니라 불투명한 화면(VideoScreen)에 그려서 뒤의 게임 화면이 절대 비치지 않는다.
        const float BlendSeconds = 0.35f; // 조각 사이 겹쳐 넘어가는 시간
        const float StallSeconds = 6f;    // 영상이 이만큼 안 움직이면 그 조각은 건너뛴다
        UnityEngine.Video.VideoPlayer m_NextVideo;
        RenderTexture m_HoldFrame;        // 앞 조각의 마지막 장면
        float m_BlendStart;               // 지금 조각의 첫 장면이 나온 때 (-1 = 아직)
        float m_ClipsDone;                // 끝난 조각들의 길이 합
        bool m_ClipOver;                  // 지금 조각이 끝났다 (또는 못 튼다)
        float m_LastSeconds, m_LastMove;  // 멈춤 감시

        /// <summary>영상이 실제로 나아간 초. 불러오느라 늦어지면 자막도 같이 기다린다.</summary>
        float VideoSeconds
        {
            get
            {
                float clip = (float)m_Clips2[m_ClipIndex].length;
                return m_ClipsDone + (m_ClipOver ? clip : Mathf.Clamp((float)m_Video.time, 0f, clip));
            }
        }

        /// <summary>컷의 영상들: "opening.mp4" 하나, 또는 "opening_1.mp4", "opening_2.mp4"... 를 번호 순서대로.</summary>
        static List<UnityEngine.Video.VideoClip> LoadVideos(int id)
        {
            var list = new List<UnityEngine.Video.VideoClip>();
            var single = Resources.Load<UnityEngine.Video.VideoClip>("Cutscenes/" + VideoNames[id]);
            if (single != null) list.Add(single);
            // 인원수 판: "hideout_3_2p.mp4"가 있으면 2명일 때 "hideout_3.mp4" 대신 튼다
            int players = Mathf.Clamp(RobotPlayer.All.Count, 1, 4);
            for (int i = 1; i <= 9; i++)
            {
                var c = Resources.Load<UnityEngine.Video.VideoClip>($"Cutscenes/{VideoNames[id]}_{i}_{players}p")
                     ?? Resources.Load<UnityEngine.Video.VideoClip>($"Cutscenes/{VideoNames[id]}_{i}");
                if (c != null) list.Add(c);
            }
            return list;
        }

        /// <summary>실제로 걸리는 초</summary>
        public static float RealLength(int id)
        {
            var clips = LoadVideos(id);
            if (clips.Count == 0) return Cuts[id].length / Pace;
            float sum = 0f;
            foreach (var c in clips) sum += (float)c.length;
            return sum + Cuts[id].videoTail;
        }

        /// <summary>지금 컷의 배경음악 이름 (Resources/Music)</summary>
        public static string CurrentMusic => Instance != null && Instance.m_Current >= 0 ? Cuts[Instance.m_Current].music : null;
        public static bool IsPlaying(int id) => CurrentId == id;

        /// <summary>컷 시작 / 끝 알림 (배우들이 처음 자리로 돌아간다).</summary>
        public static event System.Action<int> Started;
        public static event System.Action<int> Finished;

        int m_Current = -1;
        float m_StartTime;
        Transform m_Stage;
        int m_NextCue, m_NextLine;
        AudioSource m_Audio;
        readonly Dictionary<Sfx, AudioClip> m_Clips = new Dictionary<Sfx, AudioClip>();

        // 원래 화면 설정 (끝나면 되돌린다)
        Vector3 m_CamPos; Quaternion m_CamRot; float m_CamFov;
        CameraClearFlags m_CamFlags; Color m_CamBg;
        Color m_FogColor; float m_FogStart, m_FogEnd;
        System.Action m_OnDone;
        UnityEngine.Rendering.AmbientMode m_AmbMode; Color m_AmbSky, m_AmbEq, m_AmbGround;
        Light m_Sun; float m_SunIntensity;

        static Texture2D s_White;

        void Awake()
        {
            Instance = this;
            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 0f;
            m_Clips[Sfx.Static] = ToneUtil.Static(0.6f, 9);
            m_Clips[Sfx.Knocks] = ToneUtil.Knocks();
            m_Clips[Sfx.Hum] = ToneUtil.Servo(4f, 90f, 95f);
            m_Clips[Sfx.Boom] = ToneUtil.Thud();
            m_Clips[Sfx.Chime] = ToneUtil.Beeps(660f, 3, 0.25f, 0.12f);
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>컷 재생. 무대가 없으면 바로 onDone을 부른다.</summary>
        public static void Play(int id, System.Action onDone = null)
        {
            if (Instance == null || id < 0 || id >= Cuts.Length) { onDone?.Invoke(); return; }
            Instance.Begin(id, onDone);
        }

        /// <summary>재생 중인 컷을 끝낸다 (onDone도 부른다).</summary>
        public static void Stop()
        {
            if (Instance != null && Instance.m_Current >= 0) Instance.End(true);
        }

        void Begin(int id, System.Action onDone)
        {
            if (m_Current >= 0) End(false);
            var videos = LoadVideos(id);
            if (videos.Count > 0 && Camera.main != null) { BeginVideo(id, videos, onDone); return; }
            var stage = GameObject.Find("Cutscene_" + id);
            if (stage == null) { Debug.LogWarning($"[Cutscene] 무대 Cutscene_{id}가 없어요. 씬 만들기 메뉴를 다시 눌러 주세요."); onDone?.Invoke(); return; }
            var cam = Camera.main;
            if (cam == null) { onDone?.Invoke(); return; }

            m_Stage = stage.transform;
            m_Current = id;
            m_StartTime = Time.time;
            m_NextCue = 0; m_NextLine = 0;
            m_OnDone = onDone;

            m_CamPos = cam.transform.position; m_CamRot = cam.transform.rotation; m_CamFov = cam.fieldOfView;
            m_CamFlags = cam.clearFlags; m_CamBg = cam.backgroundColor;
            m_FogColor = RenderSettings.fogColor; m_FogStart = RenderSettings.fogStartDistance; m_FogEnd = RenderSettings.fogEndDistance;

            var cut = Cuts[id];
            RenderSettings.fogColor = cut.fogColor;
            RenderSettings.fogStartDistance = cut.fogStart;
            RenderSettings.fogEndDistance = cut.fogEnd;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = cut.background == Color.black ? cut.fogColor : cut.background;

            m_AmbMode = RenderSettings.ambientMode; m_AmbSky = RenderSettings.ambientSkyColor;
            m_AmbEq = RenderSettings.ambientEquatorColor; m_AmbGround = RenderSettings.ambientGroundColor;
            if (cut.ambient.a > 0f)
            {
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = cut.ambient;
            }
            m_Sun = null;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { m_Sun = l; break; }
            if (m_Sun != null) { m_SunIntensity = m_Sun.intensity; if (cut.sun >= 0f) m_Sun.intensity = cut.sun; }

            SaveGame.MarkCutsceneSeen(id);
            Started?.Invoke(id);
        }

        void BeginVideo(int id, List<UnityEngine.Video.VideoClip> clips, System.Action onDone)
        {
            m_Current = id;
            m_StartTime = Time.time;
            m_NextLine = 0; m_NextCue = int.MaxValue; // 영상에 소리가 들어 있으니 효과음은 안 튼다
            m_OnDone = onDone;
            m_Stage = null;
            m_Clips2 = clips;
            m_ClipIndex = 0;
            m_VideoLength = 0f;
            foreach (var c in clips) m_VideoLength += (float)c.length;
            m_ClipsDone = 0f; m_ClipOver = false; m_BlendStart = -1f; m_TailAt = -1f;
            m_LastSeconds = 0f; m_LastMove = Time.time;
            m_Video = MakeVideo(clips[0]);
            m_Video.Play();
            if (clips.Count > 1) m_NextVideo = MakeVideo(clips[1]);
            if (GetComponent<VideoScreen>() == null) gameObject.AddComponent<VideoScreen>().owner = this;
            m_Sun = null; m_AmbMode = RenderSettings.ambientMode; m_AmbSky = RenderSettings.ambientSkyColor;
            m_AmbEq = RenderSettings.ambientEquatorColor; m_AmbGround = RenderSettings.ambientGroundColor;
            m_FogColor = RenderSettings.fogColor; m_FogStart = RenderSettings.fogStartDistance; m_FogEnd = RenderSettings.fogEndDistance;
            var cam = Camera.main;
            m_CamPos = cam.transform.position; m_CamRot = cam.transform.rotation; m_CamFov = cam.fieldOfView;
            m_CamFlags = cam.clearFlags; m_CamBg = cam.backgroundColor;
            SaveGame.MarkCutsceneSeen(id);
            Started?.Invoke(id);
        }

        UnityEngine.Video.VideoPlayer MakeVideo(UnityEngine.Video.VideoClip clip)
        {
            var go = new GameObject("CutsceneVideo_" + clip.name);
            go.transform.SetParent(transform, false);
            var vp = go.AddComponent<UnityEngine.Video.VideoPlayer>();
            vp.playOnAwake = false;
            vp.isLooping = false;
            vp.renderMode = UnityEngine.Video.VideoRenderMode.RenderTexture;
            var rt = new RenderTexture(Mathf.Max(16, (int)clip.width), Mathf.Max(16, (int)clip.height), 0);
            MemoryVisual.ClearToBlack(rt);
            vp.targetTexture = rt;
            vp.audioOutputMode = UnityEngine.Video.VideoAudioOutputMode.Direct;
            vp.clip = clip;
            vp.loopPointReached += OnClipEnded;
            vp.errorReceived += OnClipError;
            vp.Prepare();
            return vp;
        }

        void OnClipEnded(UnityEngine.Video.VideoPlayer vp) { if (vp == m_Video) m_ClipOver = true; }

        void OnClipError(UnityEngine.Video.VideoPlayer vp, string message)
        {
            Debug.LogWarning($"[Cutscene] 영상 {vp.name}을 틀 수 없어요: {message}");
            if (vp == m_Video) m_ClipOver = true; // 다음 조각의 오류는 차례가 왔을 때 멈춤 감시가 넘긴다
        }

        /// <summary>조각 영상 진행: 끝나면 미리 준비한 다음 조각으로 넘긴다.</summary>
        void StepVideo()
        {
            if (m_BlendStart < 0f && m_Video.isPlaying && m_Video.frame > 0) m_BlendStart = Time.time;
            if (m_BlendStart >= 0f && Time.time - m_BlendStart >= BlendSeconds)
            {
                FreeHoldFrame();
                // 다음다음 조각은 넘어가는 순간이 버벅이지 않게 다 넘어간 뒤에 준비한다
                if (m_NextVideo == null && m_ClipIndex + 1 < m_Clips2.Count) m_NextVideo = MakeVideo(m_Clips2[m_ClipIndex + 1]);
            }

            float now = VideoSeconds;
            if (now > m_LastSeconds + 0.001f) { m_LastSeconds = now; m_LastMove = Time.time; }
            else if (Time.time - m_LastMove > StallSeconds) m_ClipOver = true;

            if (!m_ClipOver || m_ClipIndex + 1 >= m_Clips2.Count) return;
            m_ClipsDone += (float)m_Clips2[m_ClipIndex].length;
            m_ClipIndex++;
            m_ClipOver = false;
            if (m_BlendStart >= 0f) // 한 장면도 못 보여 준 조각이면 그 앞 장면을 계속 붙든다
            {
                FreeHoldFrame();
                m_HoldFrame = m_Video.targetTexture;
                m_Video.targetTexture = null;
            }
            FreeVideo(m_Video);
            m_Video = m_NextVideo != null ? m_NextVideo : MakeVideo(m_Clips2[m_ClipIndex]);
            m_NextVideo = null;
            m_BlendStart = -1f;
            m_LastSeconds = m_ClipsDone; m_LastMove = Time.time;
            m_Video.Play();
        }

        void FreeHoldFrame()
        {
            if (m_HoldFrame == null) return;
            m_HoldFrame.Release();
            Destroy(m_HoldFrame);
            m_HoldFrame = null;
        }

        static void FreeVideo(UnityEngine.Video.VideoPlayer vp)
        {
            if (vp == null) return;
            var rt = vp.targetTexture;
            vp.targetTexture = null;
            if (rt != null) { rt.Release(); Destroy(rt); }
            Destroy(vp.gameObject);
        }

        /// <summary>영상 화면. 자막과 다른 글자보다 뒤에 그려야 해서 따로 둔다.</summary>
        class VideoScreen : MonoBehaviour
        {
            public CutscenePlayer owner;

            void OnGUI()
            {
                if (Event.current.type != EventType.Repaint || owner == null || owner.m_Current < 0 || owner.m_Video == null) return;
                GUI.depth = 1000;
                var full = new Rect(0, 0, Screen.width, Screen.height);
                var old = GUI.color;
                GUI.color = Color.black;
                GUI.DrawTexture(full, Texture2D.whiteTexture);
                GUI.color = Color.white;
                if (owner.m_HoldFrame != null) GUI.DrawTexture(full, owner.m_HoldFrame, ScaleMode.ScaleToFit);
                if (owner.m_BlendStart >= 0f)
                {
                    float a = owner.m_HoldFrame == null ? 1f : Mathf.Clamp01((Time.time - owner.m_BlendStart) / BlendSeconds);
                    GUI.color = new Color(1f, 1f, 1f, a);
                    GUI.DrawTexture(full, owner.m_Video.targetTexture, ScaleMode.ScaleToFit);
                }
                GUI.color = old;
            }
        }

        void End(bool callback)
        {
            int id = m_Current;
            m_Current = -1;
            FreeVideo(m_Video); m_Video = null;
            FreeVideo(m_NextVideo); m_NextVideo = null;
            FreeHoldFrame();
            var cam = Camera.main;
            if (cam != null)
            {
                cam.transform.SetPositionAndRotation(m_CamPos, m_CamRot);
                cam.fieldOfView = m_CamFov;
                cam.clearFlags = m_CamFlags;
                cam.backgroundColor = m_CamBg;
            }
            RenderSettings.fogColor = m_FogColor;
            RenderSettings.fogStartDistance = m_FogStart;
            RenderSettings.fogEndDistance = m_FogEnd;
            RenderSettings.ambientMode = m_AmbMode;
            RenderSettings.ambientSkyColor = m_AmbSky; RenderSettings.ambientEquatorColor = m_AmbEq; RenderSettings.ambientGroundColor = m_AmbGround;
            if (m_Sun != null) m_Sun.intensity = m_SunIntensity;
            m_Audio.Stop();
            VoiceFiles.StopText(); // 건너뛰면 말도 끊는다
            Finished?.Invoke(id);
            var done = m_OnDone;
            m_OnDone = null;
            if (callback) done?.Invoke();
        }

        void LateUpdate()
        {
            if (m_Current < 0) return;
            var cut = Cuts[m_Current];
            if (m_Video != null) StepVideo();
            float t = T;
            float length = LengthNow, cueScale = CueScale;
            var lines = LinesNow;
            if (m_Video != null && m_ClipOver) // 마지막 조각까지 끝났다
            {
                if (OwnTiming) { if (m_TailAt < 0f) m_TailAt = Time.time; t = T; }
                else t = length;
            }
            if (t >= length || GameInput.SkipPressed) { End(true); return; }

            // 소리
            while (cut.cues != null && m_NextCue < cut.cues.Length && t >= cut.cues[m_NextCue].t * cueScale)
            {
                var c = cut.cues[m_NextCue++];
                if (m_Clips.TryGetValue(c.sfx, out var clip)) m_Audio.PlayOneShot(clip, AudioMix.S(c.volume));
            }

            // 자막의 목소리 (lines는 시간 순서. 영상에는 말소리가 없다)
            while (lines != null && m_NextLine < lines.Length && t >= lines[m_NextLine].t)
                VoiceFiles.PlayText(lines[m_NextLine++].text);

            // 카메라 (영상을 틀 때는 안 움직인다)
            var cam = Camera.main;
            if (m_Video != null) return;
            if (cam == null || cut.shots == null || cut.shots.Length == 0) return;
            var shot = cut.shots[0];
            foreach (var s in cut.shots) if (t >= s.t) shot = s;
            float k = Mathf.Clamp01((t - shot.t) / Mathf.Max(0.01f, shot.dur));
            k = k * k * (3f - 2f * k);
            Vector3 pos = m_Stage.TransformPoint(Vector3.Lerp(shot.fromPos, shot.toPos, k));
            Vector3 look = m_Stage.TransformPoint(Vector3.Lerp(shot.fromLook, shot.toLook, k));
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(look - pos));
            if (shot.fov > 1f) cam.fieldOfView = shot.fov;
        }

        void OnGUI()
        {
            if (m_Current < 0) return;
            var cut = Cuts[m_Current];
            float t = T;
            GUI.depth = -100;
            if (s_White == null) { s_White = new Texture2D(1, 1); s_White.SetPixel(0, 0, Color.white); s_White.Apply(); }

            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale, h = 1080f;

            // 위아래 검은 띠 (영화 느낌)
            var old = GUI.color;
            GUI.color = Color.black;
            GUI.DrawTexture(new Rect(0, 0, w, 110), s_White);
            GUI.DrawTexture(new Rect(0, h - 110, w, 110), s_White);

            // 페이드 인 / 아웃
            float fade = Mathf.Max(1f - t / Mathf.Max(0.01f, cut.fadeIn), (t - (LengthNow - cut.fadeOut)) / Mathf.Max(0.01f, cut.fadeOut));
            if (fade > 0f)
            {
                GUI.color = new Color(0, 0, 0, Mathf.Clamp01(fade));
                GUI.DrawTexture(new Rect(0, 0, w, h), s_White);
            }
            GUI.color = old;

            // 자막
            var lines = LinesNow;
            if (lines != null)
                foreach (var l in lines)
                {
                    if (t < l.t || t > l.t + l.dur) continue;
                    string who = string.IsNullOrEmpty(l.speaker) ? "" : $"<color=#ffd36b>{l.speaker}:</color> ";
                    TerminalStyle.Text(new Rect(w / 2 - 700, h - 104, 1400, 92), who + l.text, 30, Color.white, TextAnchor.MiddleCenter);
                }

            TerminalStyle.Text(new Rect(w - 360, 30, 330, 50), "[Enter] 건너뛰기", 20, TerminalStyle.Dim, TextAnchor.MiddleRight);
            TerminalStyle.Text(new Rect(30, 30, 800, 50), cut.title, 22, TerminalStyle.Dim, TextAnchor.MiddleLeft);
        }
    }
}
