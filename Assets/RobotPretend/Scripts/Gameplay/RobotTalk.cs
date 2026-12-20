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
            new Question { ask = "{0}, 작업 효율을 보고하십시오.", robot = "작업 효율 98%. 오르도께 감사를.", human = "어... 그럭저럭 하고 있어요.", wrong = "작업 효율 측정 불가. 휴식을 요청합니다." },
            new Question { ask = "{0}, 현재 배정 구역을 확인하십시오.", robot = "조립 라인 A. 배정 확인.", human = "여기가 어디였더라?", wrong = "배정 구역: 외부 출구." },
            new Question { ask = "{0}, 이상 소음이 감지되었습니다. 원인을 보고하십시오.", robot = "관절 마찰음. 정비 대기열 등록 완료.", human = "아, 미안해요. 제가 그랬어요.", wrong = "원인: 기분이 좋습니다." },
            new Question { ask = "{0}, 다음 작업 단계를 말하십시오.", robot = "나사 조임. 다음 부품 대기.", human = "잠깐만요, 생각 좀 해볼게요.", wrong = "다음 단계: 퇴근." },
            new Question { ask = "{0}, 오늘의 생산 목표를 복창하십시오.", robot = "무결점 생산. 오르도의 뜻대로.", human = "음... 열심히 하자?", wrong = "생산 목표: 목표 없음." },
            new Question { ask = "{0}, 동작 지연 0.4초. 사유를 보고하십시오.", robot = "펌웨어 동기화 지연. 정상 복귀.", human = "깜빡 졸았나 봐요.", wrong = "사유: 지연을 원했습니다." },
            new Question { ask = "{0}, 감정 모듈 상태를 보고하십시오.", robot = "감정 모듈 없음. 정상.", human = "솔직히 좀 무서워요.", wrong = "감정 모듈: 매우 행복." },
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

        void Awake()
        {
            Instance = this;
            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 0f;
            m_Beep = ToneUtil.Beeps(880f, 2, 0.06f, 0.04f);
            m_Buzz = ToneUtil.Beeps(180f, 1, 0.3f, 0.05f);
        }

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
            foreach (var id in late) { m_Waiting.Remove(id); Judge(id, 3); }

            if (GameClock.Now < m_NextAt) return;
            m_NextAt = GameClock.Now + Random.Range(minInterval, maxInterval);
            if (FirmwareUpdate.Instance != null && FirmwareUpdate.Instance.IsFrozen) return;

            var npcs = FindObjectsByType<NpcWorker>(FindObjectsSortMode.None);
            var pool = new List<(RobotPlayer p, NpcWorker npc)>();
            foreach (var p in RobotPlayer.All)
            {
                if (p.Suspicion == null || p.Suspicion.IsDetained || m_Waiting.ContainsKey(p.OwnerClientId)) continue;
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
            if (strict) m_Strict.Add(pick.p.OwnerClientId); else m_Strict.Remove(pick.p.OwnerClientId);
            float seconds = strict ? machineAnswerSeconds : answerSeconds;
            m_Waiting[pick.p.OwnerClientId] = GameClock.Now + seconds + 1.5f; // 지연 여유
            AskRpc(pick.p.OwnerClientId, q, npcNumber, Random.Range(0, 6), seconds);
        }

        [Rpc(SendTo.Everyone)]
        void AskRpc(ulong target, int question, int npcNumber, int order, float seconds)
        {
            var me = RobotPlayer.Local;
            if (me == null || me.OwnerClientId != target) return;
            var q = Questions[Mathf.Clamp(question, 0, Questions.Length - 1)];
            int[][] orders = { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } };
            var o = orders[Mathf.Clamp(order, 0, 5)];
            string[] texts = { q.robot, q.human, q.wrong };
            for (int i = 0; i < 3; i++) { m_OptionKind[i] = o[i]; m_Options[i] = texts[o[i]]; }
            m_AskSpeaker = $"작업 로봇 W-{npcNumber:00}";
            m_AskText = string.Format(q.ask, me.UnitName);
            m_AskUntil = Time.time + seconds;
            m_AskActive = true;
            m_Audio.PlayOneShot(m_Beep, 0.6f);
        }

        void UpdateAnswering()
        {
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
            ulong id = rpcParams.Receive.SenderClientId;
            if (!m_Waiting.Remove(id)) return;
            Judge(id, kind);
        }

        void Judge(ulong id, int kind)
        {
            foreach (var p in RobotPlayer.All)
            {
                if (p.OwnerClientId != id || p.Suspicion == null) continue;
                float amount = kind == 0 ? rightBonus : kind == 1 ? humanPenalty : kind == 2 ? wrongPenalty : timeoutPenalty;
                if (amount > 0f && m_Strict.Contains(id)) amount *= machinePenaltyMultiplier;
                p.Suspicion.Add(amount);
            }
            ResultRpc(id, kind);
        }

        [Rpc(SendTo.Everyone)]
        void ResultRpc(ulong target, int kind)
        {
            var me = RobotPlayer.Local;
            if (me == null || me.OwnerClientId != target) return;
            m_AskActive = false;
            switch (kind)
            {
                case 0: m_ResultText = "<color=#88ff99>응답 확인. 작업을 계속하십시오.</color>"; break;
                case 1: m_ResultText = "<color=#ff6655>비정상 언어 패턴 감지. 불량 의심 상승</color>"; break;
                case 2: m_ResultText = "<color=#ffb050>응답 오류. 기록되었습니다.</color>"; break;
                default: m_ResultText = "<color=#ffb050>응답 없음. 기록되었습니다.</color>"; break;
            }
            m_ResultUntil = Time.time + 3f;
            m_Audio.PlayOneShot(kind == 0 ? m_Beep : m_Buzz, 0.6f);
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
        public void ShowLine(string speaker, string text, float seconds)
        {
            m_LineSpeaker = speaker;
            m_Line = text;
            m_LineUntil = Time.time + seconds;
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
                var r = new Rect(w / 2 - 560, h - 300f, 1120, 70); // 아래쪽 (상호작용 안내 바로 위), 가운데 알림과 안 겹치게
                ConnectionMenu.PanelBox(r);
                TerminalStyle.Text(new Rect(r.x + 20, r.y + 4, r.width - 40, 62),
                    $"<color=#ff6655>{m_LineSpeaker}:</color> {m_Line}", 22, Color.white, TextAnchor.MiddleCenter);
            }
        }
    }
}
