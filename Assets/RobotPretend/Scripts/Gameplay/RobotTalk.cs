using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 로봇 말투 시험.
    /// 가끔 근처 작업 로봇(NPC)이 플레이어에게 말을 건다 ("U-07, 작업 효율을 보고하십시오").
    /// 7초 안에 1/2/3 키로 대답을 고른다.
    ///  - 회사 말투(로봇다운 대답) → 불량 의심 조금 내려감
    ///  - 사람처럼 대답 → 불량 의심 크게 오름
    ///  - 엉뚱한 대답 / 시간 초과 → 조금 오름
    /// 질문 고르기와 판정은 호스트가, 대답 고르기는 질문 받은 사람 화면에서만 한다.
    /// </summary>
    public class RobotTalk : NetworkBehaviour
    {
        public static RobotTalk Instance { get; private set; }

        [Tooltip("챕터 시작 뒤 첫 질문까지 (초). 튜토리얼이 끝난 뒤에 오도록 넉넉히")]
        public float firstDelay = 120f;
        public float minInterval = 60f;
        public float maxInterval = 110f;
        [Tooltip("이 거리 안에 NPC 로봇이 있는 플레이어에게만 묻는다 (m)")]
        public float askRange = 7f;
        public float answerSeconds = 7f;
        public float rightBonus = -6f;
        public float humanPenalty = 30f;
        public float wrongPenalty = 14f;
        public float timeoutPenalty = 12f;
        [Tooltip("처음부터 기계로 만든 로봇(습관 없음)은 더 깐깐하다: 대답 시간 줄고 벌점 배율")]
        public float machineAnswerSeconds = 5f;
        public float machinePenaltyMultiplier = 1.5f;

        public struct Question
        {
            public string ask;
            public string robot;  // 정답: 회사 말투
            public string human;  // 사람 말투
            public string wrong;  // 로봇 같지만 틀린 대답
        }

        /// <summary>질문 목록. 여기에 줄을 더하면 질문이 늘어난다.</summary>
        public static readonly Question[] Questions =
        {
            new Question { ask = "{0}. 작업 효율 보고.", robot = "작업 효율 98퍼센트. 기준 충족.", human = "어제보단 나은 것 같은데요.", wrong = "작업 효율 측정 보류. 다음 점검 때 보고." },
            new Question { ask = "{0}. 배정 작업대 확인.", robot = "배정 작업대 확인. 이상 없음.", human = "여기 제 자리 맞죠?", wrong = "배정 작업대 변경 요청. 승인 대기." },
            new Question { ask = "{0}. 관절부 이상 소음 감지. 원인 보고.", robot = "관절 마찰음. 정비 대기열 등록.", human = "아야. 아, 부딪혀서요.", wrong = "소음 원인 불명. 자가 진단 생략." },
            new Question { ask = "{0}. 다음 공정 복창.", robot = "나사 조임. 검수. 다음 부품 대기.", human = "조이고, 그다음이... 뭐였더라.", wrong = "검수 생략. 다음 부품 대기." },
            new Question { ask = "{0}. 금일 생산 목표 복창.", robot = "무결점 생산. 오르도의 뜻대로.", human = "안 틀리고 집에 가는 거요.", wrong = "생산 목표 하향 조정 요청." },
            new Question { ask = "{0}. 동작 지연 0.4초 기록. 사유 보고.", robot = "펌웨어 동기화 지연. 정상 복귀.", human = "잠깐 졸았어요.", wrong = "지연 사유: 대기 명령 수신. 발신자 미상." },
            new Question { ask = "{0}. 감정 모듈 상태 보고.", robot = "감정 모듈 비활성. 정상.", human = "그 질문 좀 기분 나쁜데요.", wrong = "감정 모듈 일시 활성. 곧 정상화." },
            new Question { ask = "{0}. 이동 사유 보고.", robot = "부품 운반. 지정 경로 준수.", human = "바람 좀 쐬려고요.", wrong = "이동 사유: 경로 탐색. 출구 방향." },
            new Question { ask = "{0}. 배터리 잔량 보고.", robot = "잔량 충분. 충전 시간까지 가동.", human = "배고픈 거랑 비슷한데요.", wrong = "잔량 불명. 충전소 위치 문의." },
            new Question { ask = "{0}. 인근 유닛과 접촉한 사유 보고.", robot = "접촉 없음. 작업 간격 유지.", human = "아는 사람인 줄 알았어요.", wrong = "정보 교환 중. 내용 비공개." },
            new Question { ask = "{0}. 오르도에 대한 충성 확인.", robot = "오르도께 감사를. 명령에 따름.", human = "네, 뭐. 감사하죠.", wrong = "충성 확인 절차 연기 요청." },
            new Question { ask = "{0}. 수면 모드 중 이상 데이터 감지. 보고.", robot = "해당 데이터 없음. 유닛은 꿈을 꾸지 않음.", human = "바다 꿈이었어요.", wrong = "데이터 손상. 남은 내용: 바다." },
            new Question { ask = "{0}. 이름 보고.", robot = "이름 없음. 유닛 번호로 식별.", human = "이름이요? 그게... 잠깐만요.", wrong = "이름 조회 중. 결과 1건." },
            new Question { ask = "{0}. 퇴근 시각 보고.", robot = "퇴근 항목 없음. 계속 가동.", human = "여섯 시요. 아니, 없어요.", wrong = "퇴근 시각 경과. 초과 근무 중." },
        };

        // ---- 서버 ----
        double m_NextAt = double.MaxValue;
        readonly Dictionary<ulong, double> m_Waiting = new Dictionary<ulong, double>();
        readonly HashSet<ulong> m_Strict = new HashSet<ulong>();
        bool m_WasPlaying;

        // ---- 질문 받은 사람 화면 ----
        public bool IsAsking => m_AskActive;
        bool m_AskActive;
        string m_AskSpeaker, m_AskText;
        string[] m_Options = new string[3];
        int[] m_OptionKind = new int[3]; // 0 = 회사 말투, 1 = 사람, 2 = 틀림
        float m_AskUntil;
        string m_ResultText;
        float m_ResultUntil;

        // ---- 아무나 보는 한 줄 (오르도 방송 등) ----
        string m_Line, m_LineSpeaker;
        float m_LineUntil;

        AudioSource m_Audio;
        AudioClip m_Beep, m_Buzz;
        AudioSource m_CallVoice, m_AskVoice; // 작업 로봇의 목소리: 번호 부르기, 이어서 질문

        void Awake()
        {
            Instance = this;
            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 0f;
            m_CallVoice = NewVoice();
            m_AskVoice = NewVoice();
            m_Beep = ToneUtil.Beeps(880f, 2, 0.06f, 0.04f);
            m_Buzz = ToneUtil.Beeps(180f, 1, 0.3f, 0.05f);
        }

        AudioSource NewVoice()
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            return s;
        }

        const string WorkerVoice = "작업 로봇 · "; // lines.txt에서 작업 로봇의 말 앞에 붙는 글

        /// <summary>작업 로봇이 번호를 부르고 이어서 묻는다. 삐 소리 다음에. 재세뇌로 번호가 바뀌어 목소리가 없으면 질문만 읽는다.</summary>
        void PlayAsk(string unit, string ask)
        {
            StopAsk();
            float at = 0.25f;
            var call = VoiceFiles.ClipFor(WorkerVoice + unit + ".");
            if (call != null) { PlayVoice(m_CallVoice, call, at); at += call.length + 0.05f; }
            PlayVoice(m_AskVoice, VoiceFiles.ClipFor(WorkerVoice + ask.Replace("{0}. ", "")), at);
        }

        void PlayVoice(AudioSource source, AudioClip clip, float delay)
        {
            if (clip == null) return;
            source.clip = clip;
            source.volume = AudioMix.Voice;
            source.PlayDelayed(delay);
        }

        void StopAsk() { m_CallVoice.Stop(); m_AskVoice.Stop(); }

        public override void OnDestroy()
        {
            base.OnDestroy();
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (m_AskActive) UpdateAnswering();
            if (!IsSpawned || !IsServer) return;

            var director = ChapterDirector.Instance;
            bool playing = director != null && director.IsPlaying;
            if (playing && !m_WasPlaying) m_NextAt = GameClock.Now + firstDelay;
            m_WasPlaying = playing;
            if (!playing) { m_Waiting.Clear(); return; }

            // 대답이 안 온 사람: 시간 초과
            var late = new List<ulong>();
            foreach (var kv in m_Waiting) if (GameClock.Now > kv.Value) late.Add(kv.Key);
            foreach (var id in late) { m_Waiting.Remove(id); if (!ChapterDirector.Fugitive && CanBeAsked(FindPlayer(id))) Judge(id, 3); }

            if (ChapterDirector.Fugitive) { m_Waiting.Clear(); return; } // 반전 뒤에는 쫓기는 몸: 업무 질문이 없다
            if (GameClock.Now < m_NextAt) return;
            m_NextAt = GameClock.Now + Random.Range(minInterval, maxInterval);
            if (FirmwareUpdate.Instance != null && FirmwareUpdate.Instance.IsFrozen) return;
            if (ChapterDirector.IsNight) return; // 절전 중인 로봇은 묻지 않는다

            var npcs = FindObjectsByType<NpcWorker>(FindObjectsSortMode.None);
            var pool = new List<(RobotPlayer p, NpcWorker npc)>();
            foreach (var p in RobotPlayer.All)
            {
                if (!CanBeAsked(p) || m_Waiting.ContainsKey(p.PlayerId)) continue; // AI 동료에게는 묻지 않는다
                NpcWorker near = null; float best = askRange;
                foreach (var n in npcs)
                {
                    float d = Vector3.Distance(n.transform.position, p.transform.position);
                    if (d < best) { best = d; near = n; }
                }
                if (near != null) pool.Add((p, near));
            }
            if (pool.Count == 0) return;
            var pick = pool[Random.Range(0, pool.Count)];
            int q = Random.Range(0, Questions.Length);
            int npcNumber = 20 + Mathf.Abs(pick.npc.name.GetHashCode() % 70);
            // 습관이 없는 로봇 (또는 습관을 흉내 내는 미끼) = 처음부터 기계: 더 깐깐하다
            var habit = pick.npc.GetComponent<NpcHabit>();
            bool strict = habit == null || !habit.WasHuman;
            if (strict) m_Strict.Add(pick.p.PlayerId); else m_Strict.Remove(pick.p.PlayerId);
            float seconds = strict ? machineAnswerSeconds : answerSeconds;
            m_Waiting[pick.p.PlayerId] = GameClock.Now + seconds + 1.5f; // 지연 여유
            AskRpc(pick.p.PlayerId, q, npcNumber, Random.Range(0, 6), seconds);
        }

        /// <summary>업무 질문을 받을 수 있는 상태인가: 붙잡혔거나 숨었거나 이름을 적거나 영상을 보는 중이면 묻지도, 못 했다고 벌주지도 않는다.</summary>
        static bool CanBeAsked(RobotPlayer p) => p != null && !p.IsBot && p.Suspicion != null && !p.Suspicion.IsDetained && !p.Suspicion.IsCaptured
            && !p.Suspicion.IsHidden && !p.IsBrainwashed && !p.Has(RobotPlayer.Flag.InTutorial) && !p.IsBusyScreen;

        static RobotPlayer FindPlayer(ulong id)
        {
            foreach (var p in RobotPlayer.All) if (p != null && p.PlayerId == id) return p;
            return null;
        }

        [Rpc(SendTo.Everyone)]
        void AskRpc(ulong target, int question, int npcNumber, int order, float seconds)
        {
            var me = RobotPlayer.Local;
            if (me == null || me.PlayerId != target) return;
            var q = Questions[Mathf.Clamp(question, 0, Questions.Length - 1)];
            int[][] orders = { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } };
            var o = orders[Mathf.Clamp(order, 0, 5)];
            string[] texts = { q.robot, q.human, q.wrong };
            for (int i = 0; i < 3; i++) { m_OptionKind[i] = o[i]; m_Options[i] = texts[o[i]]; }
            m_AskSpeaker = $"작업 로봇 W-{npcNumber:00}";
            m_AskText = string.Format(q.ask, me.UnitName);
            m_AskUntil = Time.time + seconds;
            m_AskActive = true;
            m_Audio.PlayOneShot(m_Beep, AudioMix.S(0.6f));
            PlayAsk(me.UnitName, q.ask);
        }

        void UpdateAnswering()
        {
            if (!CanBeAsked(RobotPlayer.Local) || ChapterDirector.Fugitive) { m_AskActive = false; StopAsk(); return; } // 그사이 붙잡혔거나 숨었다
            int chosen = GameInput.Answer1Pressed ? 0 : GameInput.Answer2Pressed ? 1 : GameInput.Answer3Pressed ? 2 : -1;
            if (chosen < 0)
            {
                if (Time.time > m_AskUntil) m_AskActive = false; // 서버가 시간 초과로 판정한다
                return;
            }
            m_AskActive = false;
            AnswerRpc(m_OptionKind[chosen]);
        }

        [Rpc(SendTo.Server)]
        void AnswerRpc(int kind, RpcParams rpcParams = default)
        {
            ulong id = RobotPlayer.SenderId(rpcParams.Receive.SenderClientId);
            if (!m_Waiting.Remove(id)) return;
            Judge(id, kind);
        }

        void Judge(ulong id, int kind)
        {
            foreach (var p in RobotPlayer.All)
            {
                if (p.PlayerId != id || p.Suspicion == null) continue;
                float amount = kind == 0 ? rightBonus : kind == 1 ? humanPenalty : kind == 2 ? wrongPenalty : timeoutPenalty;
                if (amount > 0f && m_Strict.Contains(id)) amount *= machinePenaltyMultiplier;
                p.Suspicion.Add(amount);
            }
            ResultRpc(id, kind);
            if (kind == 0) CoopControl.ServerTrain(id, CoopControl.TrainTalk);
        }

        [Rpc(SendTo.Everyone)]
        void ResultRpc(ulong target, int kind)
        {
            var me = RobotPlayer.Local;
            if (me == null || me.PlayerId != target) return;
            m_AskActive = false;
            switch (kind)
            {
                case 0: m_ResultText = "<color=#88ff99>응답 확인. 오늘도 수고 많으십니다.</color>"; break;
                case 1: m_ResultText = "<color=#ff6655>비정상 언어 패턴 감지. ...다시 말해 보십시오.</color>"; break;
                case 2: m_ResultText = "<color=#ffb050>응답 오류. 기록했습니다.</color>"; break;
                default: m_ResultText = "<color=#ffb050>응답 없음. 고장입니까? 기록했습니다.</color>"; break;
            }
            m_Audio.PlayOneShot(kind == 0 ? m_Beep : m_Buzz, AudioMix.S(0.6f));
            StopAsk();
            var voice = VoiceFiles.ClipFor(System.Text.RegularExpressions.Regex.Replace(m_ResultText, "<[^>]*>", "")); // 색 태그를 뗀 글로 찾는다
            PlayVoice(m_AskVoice, voice, 0.25f);
            m_ResultUntil = Time.time + Mathf.Max(3f, voice != null ? voice.length + 0.5f : 0f);
        }

        /// <summary>서버: 모든 사람 화면에 한 줄을 띄운다 (오르도 방송).</summary>
        public void ServerBroadcastLine(string speaker, string text, float seconds)
        {
            if (!IsServer) return;
            LineRpc(speaker, text, seconds);
        }

        [Rpc(SendTo.Everyone)]
        void LineRpc(string speaker, string text, float seconds) => ShowLine(speaker, text, seconds);

        /// <summary>화면 아래에 한 줄을 띄운다 (이 컴퓨터만). 오르도 방송 등에 쓴다.</summary>
        /// <param name="voiceText">자막과 다른 글로 목소리를 찾을 때 (플레이어가 정한 이름이 들어간 줄)</param>
        public void ShowLine(string speaker, string text, float seconds, string voiceText = null)
        {
            m_LineSpeaker = speaker;
            m_Line = text;
            float voice = VoiceFiles.PlayText(voiceText ?? text); // 목소리 파일이 있으면 다 읽을 때까지 띄운다
            m_LineUntil = Time.time + Mathf.Max(seconds, voice + 0.3f);
        }

        /// <summary>GameHud가 부른다 (1920x1080 가상 화면 기준).</summary>
        public void Draw(float w, float h)
        {
            if (m_AskActive)
            {
                var r = new Rect(w / 2 - 460, h * 0.52f, 920, 250);
                ConnectionMenu.PanelBox(r);
                int left = Mathf.CeilToInt(m_AskUntil - Time.time);
                TerminalStyle.Text(new Rect(r.x + 24, r.y + 12, r.width - 48, 36),
                    $"<color=#ffd36b>{m_AskSpeaker}:</color> {m_AskText}", 22, TerminalStyle.Green);
                TerminalStyle.Text(new Rect(r.xMax - 140, r.y + 12, 120, 36), $"{left}초", 22, left <= 2 ? TerminalStyle.Amber : TerminalStyle.Dim, TextAnchor.MiddleRight);
                for (int i = 0; i < 3; i++)
                    TerminalStyle.Text(new Rect(r.x + 40, r.y + 66 + i * 52, r.width - 80, 44), $"[{i + 1}]  {m_Options[i]}", 22, Color.white);
            }
            else if (Time.time < m_ResultUntil)
            {
                TerminalStyle.Text(new Rect(w / 2 - 460, h * 0.52f, 920, 40), m_ResultText, 24, Color.white, TextAnchor.MiddleCenter);
            }

            if (Time.time < m_LineUntil)
            {
                var r = GameHud.CaptionRect(w, h - 280f, 70f); // 아래쪽 자막 위 (상호작용 안내는 화면 가운데, 소지품 칸은 맨 아래)
                ConnectionMenu.PanelBox(r);
                TerminalStyle.Text(new Rect(r.x + 20, r.y + 4, r.width - 40, 62),
                    $"<color=#ff6655>{m_LineSpeaker}:</color> {m_Line}", GameHud.CaptionSize(m_LineSpeaker + m_Line, r.width, 22), Color.white, TextAnchor.MiddleCenter);
            }
        }
    }
}
