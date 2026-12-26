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
    ///    둘러보기 → 걷기 → 거울에 비친 내 모습 보기 → 내 작업대에서 작업 동작 → 나사 통 집기 → 카메라와 경비
    ///    목소리가 말한 것은 바로 다음에 직접 해 보고, 어디 있는지는 화살표가 가리킨다.
    /// 4. 끝나면 챕터 목표가 나온다. 질주/점프 같은 로봇 능력은 음성 기록을 들어야 풀린다.
    ///
    /// 각 플레이어 컴퓨터에서 따로 진행된다 (네트워크 동기화 없음).
    /// 테스트할 때는 Enter로 건너뛰거나 Inspector의 Skip Tutorial을 켠다.
    /// </summary>
    public class TutorialDirector : MonoBehaviour
    {
        public static TutorialDirector Instance { get; private set; }

        public enum Step { WaitingForPlayer, Boot, Glitch, VisionOpening, Look, Walk, Mirror, Vision, Work, Hands, Watch, Outro, Done }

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
        /// <summary>할 일 칸 아래에 로봇 시야 표시 설명 그림을 보여 주는가.</summary>
        public bool ShowVisionGuide { get; private set; }
        /// <summary>1인칭 손을 들어 보여 주는가 (목소리가 손 이야기를 할 때. ViewHands가 읽는다).</summary>
        public bool ShowHands { get; private set; }
        /// <summary>내 작업대로 가라고 가리키는 중인가.</summary>
        public bool GuideToBench { get; private set; }
        /// <summary>목소리 자막에 붙는 이름 (처음 잡음 속 목소리는 아직 누구인지 모른다).</summary>
        public string VoiceSpeaker => CurrentStep == Step.Glitch ? "???" : speakerName;

        RobotPlayer m_StartedFor;
        float m_StartedAt;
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
                m_StartedAt = Time.time;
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

            // 오프닝 영상을 넘기려고 Enter를 연달아 누르면 튜토리얼까지 넘어가지 않게, 시작하고 잠깐은 받지 않는다. 창이 떠 있을 때의 Enter도 건너뛰기가 아니다
            if (!IsComplete && m_StartedFor != null && Time.time - m_StartedAt > 2f && !CutscenePlayer.Playing && !ClueJournal.IsOpen && !PauseMenu.IsOpen && GameInput.SkipPressed) Finish();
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
            ShowVisionGuide = false;
            ClearGuides();
        }

        void ClearGuides()
        {
            ShowHands = GuideToBench = ShowVisionGuide = false;
            Guide(null, null);
            TutorialItem.Remove();
        }

        IEnumerator Run(RobotPlayer player)
        {
            ResetState();
            yield return new WaitForSeconds(0.3f); // 시작 위치로 순간이동이 끝나길 기다린다
            var cam = PlayerCamera.Instance;
            var chapter = ChapterDirector.Instance;
            if (skipTutorial || (chapter != null && chapter.SkipTutorialThisRun)) { Finish(); yield break; }

            while (CutscenePlayer.Playing) yield return null; // 오프닝 영상을 아직 보는 중이면 다 보고 나서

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
            m_Audio.PlayOneShot(m_StaticClip, AudioMix.S(0.45f)); // 잡음은 작게: 그 사이로 목소리 조각이 들려야 한다
            VoiceLine = "(지직) ...근합... (지직)"; // "퇴근합시다"의 가운데 조각
            float heard = VoiceFiles.PlayText(VoiceLine);
            t = 0f;
            while (t < Mathf.Max(glitchSeconds, heard))
            {
                float k = Mathf.Clamp01(t / glitchSeconds);
                StaticAmount = Random.value < 0.25f ? 1f : Mathf.Lerp(0.9f, 0.4f, k);
                BlackAlpha = Random.value < 0.3f ? 1f : Mathf.Lerp(1f, 0.55f, k);
                t += Time.deltaTime;
                yield return null;
            }
            SystemText = null;
            VoiceLine = null;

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

            yield return Say("...들려? 대답은 하지 마. 옆에서 들어.", 4f);
            ShowHands = true; // 일하던 두 손이 눈앞으로 올라온다
            yield return Say("손이 이상하지? 그건 조금 있다가. 우선 둘러봐. 천천히.", 3.5f);
            ShowHands = false;

            // ---- 4. 둘러보기 ----
            CurrentStep = Step.Look;
            if (cam != null) cam.SetAutopilot(false, benchYaw);
            Unlock(Ability.Look);
            Prompt = "마우스로 둘러보세요";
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
            yield return Say("이제 걸어 봐. 옆 로봇 걸음에 맞춰서.", 3.5f);
            Unlock(Ability.Move);
            Prompt = "[WASD] 걸어 보세요";
            Vector3 start = player.transform.position;
            while (player != null && Vector3.Distance(start, player.transform.position) < 3f) yield return null;
            Prompt = null;

            // ---- 6. 거울(유리)에 비친 내 모습 ----
            var mirror = Mirror.Nearest(player.transform.position);
            if (mirror != null)
            {
                CurrentStep = Step.Mirror;
                Guide(() => mirror != null ? mirror.transform.position + Vector3.up * 0.6f : (Vector3?)null, "거울");
                yield return Say("저기 거울 있지. 놀랄 거야. 그래도 한 번은 봐 둬.", 3.5f);
                Prompt = "거울 앞에 서 보세요 · 숙소 문 옆";
                float waited = 0f;
                bool looked = false;
                while (waited < 120f && !(looked = IsLookingAt(mirror, cam))) { waited += Time.deltaTime; yield return null; }
                Prompt = null;
                Guide(null, null);
                // 거울을 못 봤으면 놀랐을 때 하는 말은 건너뛴다
                if (looked) yield return Say("소리 지르고 싶으면 속으로만 해. ...돌아가는 방법은 만들어 뒀어.", 4f);
            }

            // ---- 6-2. 로봇 시야 (거울을 본 뒤 표시가 켜진다). 화면 글자로만, 시야를 꺼 둔 사람은 건너뛴다 ----
            CurrentStep = Step.Vision;
            if (RobotVision.Enabled)
            {
                SystemText = "시야 보조 장치 연결됨\n작업 대상 표시: 켜짐";
                yield return new WaitForSeconds(2.5f);
                SystemText = null;
                // 표시 모양을 그림으로 먼저 보여 주고, 직접 하나 찾아보게 한다
                ShowVisionGuide = true;
                Prompt = "로봇 눈이 켜졌어요\n주변 물건에 이런 표시가 떠요";
                yield return new WaitForSeconds(5f);
                float look = 0f, waitedV = 0f;
                string found = null;
                while (player != null && waitedV < 45f && look < 1.5f)
                {
                    waitedV += Time.deltaTime;
                    if (RobotVision.LookingAtUsable) { look += Time.deltaTime; found = RobotVision.LookedName; }
                    if (RobotVision.AnyUsableShown) Prompt = "청록 괄호가 뜬 물건 하나를\n화면 가운데에 두고 보세요";
                    else
                    {
                        // 근처에 표시가 뜰 물건이 없으면 가까운 작업대로 부른다
                        float best = float.MaxValue;
                        foreach (var w in Workstation.All)
                            if (w != null) best = Mathf.Min(best, Vector3.Distance(w.transform.position, player.transform.position));
                        Prompt = best < 100f ? $"작업대 쪽으로 가서 둘러보세요 · {Mathf.CeilToInt(best)} m" : "주변을 둘러보세요";
                    }
                    yield return null;
                }
                if (look >= 1.5f && found != null)
                {
                    Prompt = $"찾았어요: {found}\n가까이 가면 쓰는 키가 화면에 떠요";
                    yield return new WaitForSeconds(4f);
                }
                ShowVisionGuide = false;
                Prompt = "단서와 비밀 길에는 표시가 안 떠요\n직접 찾아야 해요";
                yield return new WaitForSeconds(4f);
                Prompt = null;
            }

            // ---- 7. 작업 동작: 내 작업대로 가서 두 번 ----
            CurrentStep = Step.Work;
            GuideToBench = true;
            yield return Say("카메라가 볼 땐 일해. 조이고, 풀고, 조이고. 지루해 보일수록 안전해.", 4.5f);
            Unlock(Ability.Work);
            int seenCycles = player.WorkCyclesCompleted, done = 0;
            while (player != null && done < 2)
            {
                if (player.WorkCyclesCompleted != seenCycles)
                {
                    seenCycles = player.WorkCyclesCompleted;
                    if (player.AtMyBench) done++; // 남의 작업대에서 한 건 세지 않는다 (챕터의 할당량과 같은 규칙)
                }
                var bench = WorkAssignment.MyBench;
                Prompt = bench != null && !player.AtMyBench
                    ? $"내 작업대로 가세요 · {Mathf.CeilToInt(Vector3.Distance(bench.StandPosition, player.transform.position))} m\n바닥에 파란 고리가 있어요"
                    : $"내 작업대를 보고 [Q] [E] [Q] ({done}/2)";
                yield return null;
            }
            Prompt = null;
            GuideToBench = false;

            // ---- 8. 손 쓰기: 작업대 위의 나사 통을 집었다가 내려놓는다 ----
            CurrentStep = Step.Hands;
            ShowHands = true;
            yield return Say("이제 손도 움직일 거야. 뭐든 집어 봐. 안 볼 때.", 4f);
            ShowHands = false;
            Unlock(Ability.Interact | Ability.Talk);
            TutorialItem.Spawn(WorkAssignment.MyBench != null ? WorkAssignment.MyBench : NearestBench(player.transform.position));
            if (TutorialItem.Position != null)
            {
                float tried = 0f;
                while (player != null && tried < 60f && !TutorialItem.WasPutDown)
                {
                    bool held = TutorialItem.IsHeld;
                    if (held) Guide(null, null); else Guide(() => TutorialItem.Position + Vector3.up * 0.2f, "나사 통");
                    Prompt = held ? "[F] 다시 내려놓으세요" : "작업대 위 나사 통을 보고 [F]";
                    tried += Time.deltaTime;
                    yield return null;
                }
            }
            Prompt = null;
            Guide(null, null);
            TutorialItem.Remove();

            // ---- 8-2. 감시 (카메라, 경비 로봇): 말하는 것을 화살표로 같이 가리킨다 ----
            CurrentStep = Step.Watch;
            var eye = NearestCamera(player.transform.position);
            if (eye != null) Guide(() => eye != null && eye.EyeTransform != null ? eye.EyeTransform.position : (Vector3?)null, "감시 카메라");
            Prompt = "바닥의 부채꼴 빛 = 감시 카메라가 보는 곳\n그 안에서 뛰면 의심이 올라요";
            yield return Say("천장에 눈 달린 거, 오르도 카메라야. 바닥에 비친 빛이 보는 자리고.", 5f);
            yield return Say("빛 안에선 옆 로봇을 따라 해. 벽 뒤는 못 봐.", 3.5f);
            var guard = GuardRobot.Instance;
            Guide(null, null);
            if (guard != null) Guide(() => guard != null ? guard.transform.position + Vector3.up * 2.1f : (Vector3?)null, "경비 로봇");
            Prompt = "경비 로봇은 가까운 로봇을 살펴요\n의심이 가득 차면 끌려가요";
            yield return Say("돌아다니는 경비는 더 까다로워. 가까이 오면 딴짓하지 마.", 4f);
            yield return Say("의심이 쌓이면 끌려가. 꺼내 줄 사람이 있으면 다행이고.", 4f);
            Guide(null, null);

            // ---- 9. 마무리: 바로 이어질 목표(할당량)와 보급실 기록을 같이 알려 준다 ----
            CurrentStep = Step.Outro;
            Prompt = "먼저 할 일 · 내 작업대에서 할당량 채우기\n틈이 나면 · 보급실에서 기록 듣기";
            yield return Say("보급실에 내 기록이 하나 있어. 들으면 몸이 좀 풀릴 거야.", 4.5f);
            yield return Say("이 목소리, 너만 듣는 게 아닐 거야. 옆을 잘 봐.", 3.5f);
            Finish();
        }

        static Workstation NearestBench(Vector3 pos)
        {
            Workstation best = null; float bd = float.MaxValue;
            foreach (var w in Workstation.All)
            {
                if (w == null) continue;
                float d = (w.StandPosition - pos).sqrMagnitude;
                if (d < bd) { bd = d; best = w; }
            }
            return best;
        }

        static SecurityCamera NearestCamera(Vector3 pos)
        {
            SecurityCamera best = null; float bd = float.MaxValue;
            foreach (var e in SurveillanceEye.All)
            {
                if (!(e is SecurityCamera c) || !c.IsActive) continue;
                float d = (c.transform.position - pos).sqrMagnitude;
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }

        System.Func<Vector3?> m_GuideAt;
        string m_GuideName;
        void Guide(System.Func<Vector3?> at, string name) { m_GuideAt = at; m_GuideName = name; }

        /// <summary>GameHud가 부른다: 지금 말하는 것(거울, 내 작업대, 카메라 ...)을 화살표로 가리킨다.</summary>
        public void DrawGuide(RobotPlayer me, float w, float h)
        {
            if (FactoryMap.IsOpen || KeyBindMenu.IsOpen) return;
            if (GuideToBench)
            {
                var bench = WorkAssignment.MyBench;
                if (bench != null && !me.AtMyBench) BenchGuide.DrawAt(bench, me, w, h, true);
                return;
            }
            var at = m_GuideAt != null ? m_GuideAt() : null;
            if (at != null) GuideMarker.Draw(at.Value, GuideMarker.WithDistance(m_GuideName, at.Value, me.transform.position + Vector3.up), BenchGuide.Blue, w, h, 24);
        }

        /// <summary>다른 사람이 튼 음성 기록이나 단서 목소리가 나오는 중인가. 두 목소리가 겹치지 않게 끝날 때까지 기다린다.</summary>
        static bool OtherVoice
        {
            get
            {
                var d = ChapterDirector.Instance;
                return (d != null && d.IsSpawned && d.GetVoiceLogLine() != null) || (ClueDirector.Instance != null && ClueDirector.Instance.LinesPlaying);
            }
        }

        IEnumerator Say(string line, float seconds)
        {
            for (float w = 0f; w < 45f && OtherVoice; w += Time.deltaTime) yield return null;
            VoiceLine = line;
            m_Audio.PlayOneShot(m_BlipClip, AudioMix.S(0.5f));
            seconds = Mathf.Max(seconds, VoiceFiles.PlayText(line) + 0.3f);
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
            // 둘러보기와 걷기는 할 일 칸이 바로 알려 주니까 또 적지 않는다
            if ((a & Ability.Work) != 0) names.Add("[Q] [E] 작업");
            if ((a & Ability.Interact) != 0) names.Add("[F] 손 쓰기");
            if ((a & Ability.Talk) != 0) names.Add("[V] 말하기");
            UnlockToast = names.Count > 0 ? string.Join("   ", names) : null;
            m_ToastUntil = Time.time + 3f;
            m_Audio.PlayOneShot(m_UnlockClip, AudioMix.S(0.4f));
        }

        void Finish()
        {
            StopAllCoroutines();
            if (VoiceLine != null) VoiceFiles.StopText(); // 건너뛰었을 때
            Unlocked |= Ability.Basic;
            CurrentStep = Step.Done;
            BlackAlpha = 0f;
            StaticAmount = 0f;
            VoiceLine = Prompt = SystemText = null;
            ClearGuides();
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
