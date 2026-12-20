using System.Collections;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 오프닝 튜토리얼 (챕터 1 시작).
    ///
    /// 1. 화면이 꺼진 채 로봇이 자동으로 작업한다 (조작 불가).
    /// 2. 지직지직 잡음과 함께 시야가 먼저 열린다.
    /// 3. 나에게만 들리는 목소리가 상황을 알려주고, 한 마디마다 조작이 하나씩 풀린다.
    ///    둘러보기 → 걷기 → 유리에 비친 내 모습 보기 → 작업 동작 → 손 쓰기
    /// 4. 끝나면 챕터 목표가 나온다. 질주/점프 같은 로봇 능력은 음성 기록을 들어야 풀린다.
    ///
    /// 각 플레이어 컴퓨터에서 따로 진행된다 (네트워크 동기화 없음).
    /// 테스트할 때는 Enter로 건너뛰거나 Inspector의 Skip Tutorial을 켠다.
    /// </summary>
    public class TutorialDirector : MonoBehaviour
    {
        public static TutorialDirector Instance { get; private set; }

        public enum Step { WaitingForPlayer, Boot, Glitch, VisionOpening, Look, Walk, Mirror, Work, Hands, Outro, Done }

        [Tooltip("켜면 튜토리얼 없이 바로 시작 (테스트용)")]
        public bool skipTutorial;
        public float bootSeconds = 5f;
        public float glitchSeconds = 3.5f;
        public float visionOpenSeconds = 2.5f;

        [Header("목소리 (나에게만 들리는 한서진의 목소리 조각)")]
        public string speakerName = "??? (머릿속 목소리)";

        public Step CurrentStep { get; private set; } = Step.WaitingForPlayer;
        public Ability Unlocked { get; private set; } = Ability.None;

        /// <summary>몸이 아직 자동 조종 중인가 (조작 불가).</summary>
        public bool IsAutopilot => CurrentStep == Step.WaitingForPlayer || CurrentStep == Step.Boot
                                   || CurrentStep == Step.Glitch || CurrentStep == Step.VisionOpening
                                   || (CurrentStep == Step.Look && (Unlocked & Ability.Look) == 0);
        public bool IsComplete => CurrentStep == Step.Done;

        // ---- HUD가 읽어 가는 값 ----
        /// <summary>화면을 덮는 검은 막 (0 = 다 보임, 1 = 깜깜).</summary>
        public float BlackAlpha { get; private set; } = 1f;
        /// <summary>잡음(지직) 효과 세기 0~1.</summary>
        public float StaticAmount { get; private set; }
        /// <summary>지금 들리는 목소리 자막 (없으면 null).</summary>
        public string VoiceLine { get; private set; }
        /// <summary>해야 할 일 안내 (없으면 null).</summary>
        public string Prompt { get; private set; }
        /// <summary>부팅 중 로봇 시스템 글자.</summary>
        public string SystemText { get; private set; }
        /// <summary>방금 풀린 조작 (잠깐 표시).</summary>
        public string UnlockToast { get; private set; }

        RobotPlayer m_StartedFor;
        AudioSource m_Audio;
        AudioClip m_StaticClip;
        AudioClip m_BlipClip;
        AudioClip m_UnlockClip;
        float m_ToastUntil;

        void Awake()
        {
            Instance = this;
            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 0f;
            m_StaticClip = ToneUtil.Static(glitchSeconds);
            m_BlipClip = ToneUtil.Static(0.25f, 3);
            m_UnlockClip = ToneUtil.Beeps(1320f, 2, 0.07f, 0.05f);
        }

        void Update()
        {
            var local = RobotPlayer.Local;
            var director = ChapterDirector.Instance;
            bool inLobby = director != null && director.IsSpawned && director.IsInLobby;
            if (local != null && inLobby)
            {
                // 숨은 기지: 튜토리얼 없이 기본 조작 모두. 출발하면 처음부터 튜토리얼
                if (m_StartedFor != null || CurrentStep != Step.Done) EnterLobbyState();
            }
            else if (local != null && local != m_StartedFor)
            {
                m_StartedFor = local;
                StopAllCoroutines();
                StartCoroutine(Run(local));
            }
            if (local == null && m_StartedFor != null)
            {
                // 접속이 끊겼다: 다음 접속 때 처음부터
                StopAllCoroutines();
                m_StartedFor = null;
                ResetState();
            }

            if (!IsComplete && m_StartedFor != null && GameInput.SkipPressed) Finish();
            if (UnlockToast != null && Time.time > m_ToastUntil) UnlockToast = null;
        }

        void EnterLobbyState()
        {
            StopAllCoroutines();
            m_StartedFor = null;
            ResetState();
            CurrentStep = Step.Done;
            Unlocked = Ability.Basic;
            BlackAlpha = 0f;
            if (PlayerCamera.Instance != null) PlayerCamera.Instance.SetAutopilot(false, 0f);
        }

        void ResetState()
        {
            CurrentStep = Step.WaitingForPlayer;
            Unlocked = Ability.None;
            BlackAlpha = 1f;
            StaticAmount = 0f;
            VoiceLine = Prompt = SystemText = UnlockToast = null;
        }

        IEnumerator Run(RobotPlayer player)
        {
            ResetState();
            yield return new WaitForSeconds(0.3f); // 시작 위치로 순간이동이 끝나길 기다린다
            var cam = PlayerCamera.Instance;
            var chapter = ChapterDirector.Instance;
            if (skipTutorial || (chapter != null && chapter.SkipTutorialThisRun)) { Finish(); yield break; }

            float benchYaw = player.transform.eulerAngles.y;
            if (cam != null) cam.SetAutopilot(true, benchYaw);

            // ---- 1. 부팅: 깜깜한 화면, 로봇 시스템 글자 ----
            CurrentStep = Step.Boot;
            string[] boot =
            {
                $"UNIT {player.UnitName} :: 작업 프로토콜 실행 중",
                "조립 라인 A / 작업대 할당 확인",
                "나사 조임 312회 ... 313회 ... 314회",
                "오르도 네트워크 연결: 정상",
                "펌웨어 패치 수신 중 ...",
            };
            float t = 0f;
            while (t < bootSeconds)
            {
                int lines = Mathf.Clamp(Mathf.FloorToInt(t / bootSeconds * boot.Length) + 1, 1, boot.Length);
                SystemText = string.Join("\n", boot, 0, lines);
                t += Time.deltaTime;
                yield return null;
            }

            // ---- 2. 지직지직: 잡음과 함께 화면이 깜빡이며 열린다 ----
            CurrentStep = Step.Glitch;
            SystemText = "펌웨어 패치 오류 0x5EO-JIN\n알 수 없는 음성 데이터 수신";
            m_Audio.PlayOneShot(m_StaticClip, 0.8f);
            t = 0f;
            while (t < glitchSeconds)
            {
                float k = t / glitchSeconds;
                StaticAmount = Random.value < 0.25f ? 1f : Mathf.Lerp(0.9f, 0.4f, k);
                BlackAlpha = Random.value < 0.3f ? 1f : Mathf.Lerp(1f, 0.55f, k);
                t += Time.deltaTime;
                yield return null;
            }
            SystemText = null;

            // ---- 3. 시야가 먼저 열린다 (몸은 아직 자동) ----
            CurrentStep = Step.VisionOpening;
            t = 0f;
            while (t < visionOpenSeconds)
            {
                float k = t / visionOpenSeconds;
                BlackAlpha = Mathf.Lerp(0.55f, 0f, k);
                StaticAmount = Mathf.Lerp(0.4f, 0f, k);
                t += Time.deltaTime;
                yield return null;
            }
            BlackAlpha = 0f;
            StaticAmount = 0f;

            yield return Say("...들려? 내 목소리가 들린다면, 너는 아직 너야.", 4f);
            yield return Say("몸은 기계가 됐어. 그래도 생각은 네 거야. ...천천히.", 3.5f);

            // ---- 4. 둘러보기 ----
            CurrentStep = Step.Look;
            if (cam != null) cam.SetAutopilot(false, benchYaw);
            Unlock(Ability.Look);
            Prompt = "마우스를 움직여 주위를 둘러보세요";
            float lookedDegrees = 0f;
            float lastYaw = cam != null ? cam.Yaw : 0f;
            while (lookedDegrees < 150f && cam != null)
            {
                lookedDegrees += Mathf.Abs(Mathf.DeltaAngle(lastYaw, cam.Yaw));
                lastYaw = cam.Yaw;
                yield return null;
            }
            Prompt = null;

            // ---- 5. 걷기 ----
            CurrentStep = Step.Walk;
            yield return Say("좋아. 이제 걸어 봐. 다른 로봇들처럼, 천천히.", 3.5f);
            Unlock(Ability.Move);
            Prompt = "WASD로 걸어 보세요";
            Vector3 start = player.transform.position;
            while (player != null && Vector3.Distance(start, player.transform.position) < 3f) yield return null;
            Prompt = null;

            // ---- 6. 거울(유리)에 비친 내 모습 ----
            var mirror = Mirror.Nearest(player.transform.position);
            if (mirror != null)
            {
                CurrentStep = Step.Mirror;
                yield return Say("저기 유리를 봐. 지금 네 모습이 비칠 거야.", 3.5f);
                Prompt = "유리 앞으로 가서 비친 모습을 보세요";
                float waited = 0f;
                while (waited < 40f && !IsLookingAt(mirror, cam)) { waited += Time.deltaTime; yield return null; }
                Prompt = null;
                yield return Say("...그래, 그게 지금의 너야. 미안해. 꼭 되돌려 놓을게.", 4f);
            }

            // ---- 7. 작업 동작 ----
            CurrentStep = Step.Work;
            yield return Say("카메라가 볼 때는 다른 로봇처럼 일해. 조이고, 풀고, 조이고. 박자를 놓치지 마.", 4.5f);
            Unlock(Ability.Work);
            int startCycles = player.WorkCyclesCompleted;
            while (player != null && player.WorkCyclesCompleted < startCycles + 2)
            {
                int done = player.WorkCyclesCompleted - startCycles;
                Prompt = $"작업대로 돌아가 Q → E → Q 순서로 누르세요 ({done}/2)";
                yield return null;
            }
            Prompt = null;

            // ---- 8. 손 쓰기 ----
            CurrentStep = Step.Hands;
            yield return Say("잘했어. 이제 손도 네 거야. 물건을 집을 수 있을 거야.", 4f);
            Unlock(Ability.Interact | Ability.Talk);

            // ---- 9. 마무리 ----
            CurrentStep = Step.Outro;
            yield return Say("정비실에 내 기록을 숨겨 뒀어. 찾아서 들어 줘. 몸이 조금 더 풀릴 거야.", 4.5f);
            yield return Say("같은 목소리를 들은 유닛이 더 있을 거야. ...조심해.", 3.5f);
            Finish();
        }

        IEnumerator Say(string line, float seconds)
        {
            VoiceLine = line;
            m_Audio.PlayOneShot(m_BlipClip, 0.5f);
            float t = 0f;
            while (t < seconds) { t += Time.deltaTime; yield return null; }
            VoiceLine = null;
            yield return new WaitForSeconds(0.25f);
        }

        void Unlock(Ability a)
        {
            if ((Unlocked & a) == a) return;
            Unlocked |= a;
            var names = new System.Collections.Generic.List<string>();
            foreach (Ability one in new[] { Ability.Look, Ability.Move, Ability.Work, Ability.Interact, Ability.Talk })
                if ((a & one) != 0) names.Add(AbilityNames.Korean(one));
            UnlockToast = "조작 해제: " + string.Join(", ", names);
            m_ToastUntil = Time.time + 3f;
            m_Audio.PlayOneShot(m_UnlockClip, 0.4f);
        }

        void Finish()
        {
            StopAllCoroutines();
            Unlocked |= Ability.Basic;
            CurrentStep = Step.Done;
            BlackAlpha = 0f;
            StaticAmount = 0f;
            VoiceLine = Prompt = SystemText = null;
            if (PlayerCamera.Instance != null) PlayerCamera.Instance.SetAutopilot(false, 0f);
        }

        static bool IsLookingAt(Mirror mirror, PlayerCamera cam)
        {
            if (cam == null) return true;
            Vector3 to = mirror.transform.position - cam.transform.position;
            return to.magnitude < 3.5f && Vector3.Dot(cam.transform.forward, to.normalized) > 0.8f;
        }
    }
}
