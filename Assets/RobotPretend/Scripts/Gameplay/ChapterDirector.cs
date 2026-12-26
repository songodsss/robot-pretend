using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 챕터(한 판)의 진행을 관리한다.
    /// 생산 사이클 타이머 → 부품 납품 → 조립 → 탈출 성공 / 전수 검사로 실패.
    /// 음성 기록 재생과 재시작도 여기서 한다. 규칙 판정은 호스트만.
    /// </summary>
    public class ChapterDirector : NetworkBehaviour
    {
        public static ChapterDirector Instance { get; private set; }

        /// <summary>Lobby = 숨은 기지에 모여 출발을 기다리는 중 (방을 만들면 여기서 시작).</summary>
        public enum State : byte { Playing, Assembling, Escaped, Failed, Lobby }

        [Header("챕터 1 설정")]
        public string chapterTitle = "챕터 1 · 깨어남";
        public string chapter2Title = "챕터 2 · 부품 보관실";
        public string chapter3Title = "챕터 3 · 감독관의 통로";
        public string chapter4Title = "챕터 4 · 물류동";
        public string chapter5Title = "챕터 5 · 관제실";
        public string chapter6Title = "챕터 6 · 기록 보관소";
        public string chapter7Title = "챕터 7 · 오르도의 기억";
        public string chapter8Title = "챕터 8 · 슈트 아래";
        public string chapter9Title = "챕터 9 · 방송탑";
        public string chapter10Title = "챕터 10 · 열쇠 목소리";
        /// <summary>프로토타입에 들어 있는 챕터 수.</summary>
        public const int ChapterCount = 10;
        /// <summary>에디터 전용 "2막 시험장" (드론, 이상 개체 게이지, 세뇌실 시험).</summary>
        public const int TestChapter = 99;
        public string testTitle = "2막 시험장 (에디터 전용)";
        [Tooltip("생산 사이클 길이 (초). 쓰지 않음: 시작할 때 시간표(WorkSchedule)의 길이로 맞춘다")]
        public float cycleSeconds = WorkSchedule.CycleSeconds;
        [Tooltip("쓰지 않음: 사이클 수 제한 없이 계속 이어진다")]
        public int cycles = 3;
        [Tooltip("전수 검사 통과 기준: 불량 의심이 이 값보다 낮고 작업대에 있어야 한다")]
        public float scanPassBelow = 50f;
        [Tooltip("탈출에 필요한 부품 수")]
        public int requiredParts = 3;
        [Tooltip("부품이 다 모인 뒤 조립에 걸리는 시간 (초)")]
        public float assemblySeconds = 25f;
        [Tooltip("전원이 잡힌 뒤 체크포인트에서 다시 시작하기까지 (초)")]
        public float allCaughtDelay = 3f;

        /// <summary>지금 하고 있는 챕터 번호 (1부터).</summary>
        readonly NetworkVariable<byte> m_Chapter = new NetworkVariable<byte>(1,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<byte> m_State = new NetworkVariable<byte>((byte)State.Lobby,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<double> m_CycleEnd = new NetworkVariable<double>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<int> m_Delivered = new NetworkVariable<int>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<float> m_Assembly = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        // 챕터 1: 조립이 끝나면 정비실 바닥 해치가 열리고, 그 안으로 들어가야 끝난다
        readonly NetworkVariable<bool> m_HatchOpen = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public bool HatchOpen => m_HatchOpen.Value;

        // 카드 리더가 달린 문(챕터 1 계단실): 조립한 해킹기를 리더에 꽂아야 열린다
        readonly NetworkVariable<bool> m_GateKeyUsed = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public bool GateKeyUsed => m_GateKeyUsed.Value;

        /// <summary>문 옆 카드 리더에서 F: 조립한 해킹기를 꽂아 문을 연다.</summary>
        [Rpc(SendTo.Server)]
        public void UseGateKeyRpc(RpcParams rpcParams = default)
        {
            RobotPlayer who = null;
            foreach (var p in RobotPlayer.All) if (p.PlayerId == RobotPlayer.SenderId(rpcParams.Receive.SenderClientId)) who = p;
            if (who == null || who.Suspicion == null || who.Suspicion.IsDetained) return;
            var g = ChapterGate.For(Chapter);
            if (g == null || !g.NeedsKey || !g.IsNearReader(who.transform.position) || !m_HatchOpen.Value) return;
            m_GateKeyUsed.Value = true;
        }
        [Tooltip("챕터를 깬 뒤 다음 구역으로 넘어가기까지 (초)")]
        public float autoNextSeconds = 5f;
        [Tooltip("챕터 3을 깨면 중간 컷신이 나오니 더 기다린다 (초)")]
        public float autoNextAfterCutscene = 32f;
        [Tooltip("이 챕터까지는 하나로 이어진 공장 안에 있다: 다음 챕터로 넘어갈 때 순간이동하지 않고 그 자리에서 이어 간다")]
        public int connectedChapters = 0;
        [Tooltip("이어진 공장 안에서 다음 챕터로 넘어가기까지 (초)")]
        public float connectedNextSeconds = 1.5f;
        [Tooltip("승강기를 타고 내려가며 시작하는 챕터: 걸어서 이어지지만 시작 자리로 옮긴다 (루틴은 그대로)")]
        public int[] rideChapters = { 8 };
        float m_AutoNextAt = -1f;
        public bool AutoContinues => CurrentState == State.Escaped && Chapter >= 1 && Chapter < ChapterCount;
        readonly NetworkVariable<double> m_VoiceLogStart = new NetworkVariable<double>(-1,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<bool> m_VoiceLogHeard = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>음성 기록으로 팀 전체에게 풀린 로봇 능력.</summary>
        readonly NetworkVariable<ushort> m_TeamAbilities = new NetworkVariable<ushort>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>녹음에서 암호를 들은 몸 부위 (능력 비트 + QuietLand). 들어도 바로 풀리지 않고, 수첩의 몸 화면에서 암호를 넣어야 풀린다.</summary>
        readonly NetworkVariable<ushort> m_Heard = new NetworkVariable<ushort>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>능력이 아닌 몸 부위 중 풀린 것 (QuietLand).</summary>
        readonly NetworkVariable<ushort> m_BodyOpen = new NetworkVariable<ushort>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>몸 부위 "조용한 착지" (능력 비트와 겹치지 않는 맨 윗 비트).</summary>
        public const ushort QuietLand = 1 << 15;
        /// <summary>몸 부위 "정비 신호". 암호를 치지 않고, 녹음(ClueTrigger.RepairVoiceId)을 직접 들은 사람의 몸에서만 풀린다.</summary>
        public const ushort RepairSignal = 1 << 14;
        public ushort HeardCodes => m_Heard.Value;
        /// <summary>내 몸에서 이 부위를 풀었나 (사람마다 따로).</summary>
        public bool BodyUnlocked(ushort bit) => RobotPlayer.Local != null && (RobotPlayer.Local.Body & bit) == bit;
        /// <summary>서버: 자리(0~3)마다 푼 몸 부위. 저장, 이어하기, 중간 참가, AI 이어받기에 쓴다.</summary>
        readonly ushort[] m_SlotBody = new ushort[4];
        readonly Dictionary<ulong, float> m_BotUnlockAt = new Dictionary<ulong, float>();

        /// <summary>서버: 녹음에서 암호를 들었다 (풀리는 건 몸 화면에서).</summary>
        public void ServerHear(ushort bits) { if (IsServer && bits != 0) m_Heard.Value |= bits; }

        /// <summary>몸 화면에서 맞는 암호를 넣었다: 넣은 사람의 몸에서만 그 부위가 풀린다. 동료는 암호를 듣고 각자 넣어야 한다.</summary>
        [Rpc(SendTo.Server)]
        public void UnlockBodyRpc(ushort bit, RpcParams rpcParams = default)
        {
            if ((m_Heard.Value & bit) == 0) return; // 아직 아무도 듣지 못한 암호
            var p = FindPlayer(RobotPlayer.SenderId(rpcParams.Receive.SenderClientId));
            if (p == null) return;
            ServerGiveBody(p, (ushort)(p.Body | bit));
        }

        /// <summary>서버: 정비 신호 녹음 앞에서 직접 들은 사람의 몸에 넣는다.</summary>
        public void ServerGiveRepairSignal(RobotPlayer p) { if (IsServer && p != null) ServerGiveBody(p, (ushort)(p.Body | RepairSignal)); }

        void ServerGiveBody(RobotPlayer p, ushort body)
        {
            p.ServerSetBody(body);
            int slot = Mathf.Clamp(p.Slot, 0, 3);
            m_SlotBody[slot] |= body;
        }

        /// <summary>서버: 들어온 로봇에게 그 자리의 몸을 입히고, AI는 들은 암호를 스스로 넣는다. 팀 능력 = 누군가 푼 것 (능력 문 등).</summary>
        void ServerBodyTick()
        {
            ushort team = 0;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || !p.IsSpawned) continue;
                int slot = Mathf.Clamp(p.Slot, 0, 3);
                if (!p.BodyApplied) { p.BodyApplied = true; if (m_SlotBody[slot] != 0) p.ServerSetBody((ushort)(p.Body | m_SlotBody[slot])); }
                if (p.IsBot)
                {
                    ushort waiting = (ushort)(m_Heard.Value & ~p.Body);
                    if (waiting == 0) m_BotUnlockAt.Remove(p.PlayerId);
                    else if (!m_BotUnlockAt.TryGetValue(p.PlayerId, out float at)) m_BotUnlockAt[p.PlayerId] = Time.time + Random.Range(15f, 40f); // 사람처럼 잠깐 뒤에
                    else if (Time.time >= at)
                    {
                        ushort one = (ushort)(waiting & -waiting);
                        ServerGiveBody(p, (ushort)(p.Body | one));
                        m_BotUnlockAt.Remove(p.PlayerId);
                    }
                }
                team |= p.Body;
            }
            ushort abil = (ushort)(team & ~(QuietLand | RepairSignal));
            if (m_TeamAbilities.Value != abil) m_TeamAbilities.Value = abil;
        }
        /// <summary>전원 포획 후 체크포인트 재시작 시각 (-1 = 없음).</summary>
        /// <summary>지금 몇 번째 사이클인가 (0부터).</summary>
        readonly NetworkVariable<int> m_CycleIndex = new NetworkVariable<int>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>마지막으로 통과한 체크포인트 = 다시 시작할 사이클 번호.</summary>
        readonly NetworkVariable<int> m_CheckpointCycle = new NetworkVariable<int>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        bool m_ScanDone;
        readonly NetworkVariable<double> m_RescueStart = new NetworkVariable<double>(-1);
        readonly NetworkVariable<ulong> m_Rescuer = new NetworkVariable<ulong>(ulong.MaxValue);
        [Tooltip("세뇌실 제어판을 이 시간(초) 동안 조작해야 구출된다")]
        public float rescueSeconds = 3f;
        /// <summary>제어판 구출 진행도 (0~1, 진행 중이 아니면 -1).</summary>
        public float RescueProgress => m_RescueStart.Value < 0 ? -1f : Mathf.Clamp01((float)(GameClock.Now - m_RescueStart.Value) / rescueSeconds);

        readonly NetworkVariable<double> m_CheckpointAt = new NetworkVariable<double>(-1,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        float m_ToastUntil;
        string m_Toast;

        public State CurrentState => (State)m_State.Value;
        public int Chapter => m_Chapter.Value;
        /// <summary>지금 챕터 번호. 접속 전이면 1.</summary>
        public static int Current => Instance != null ? Instance.m_Chapter.Value : 1;

        /// <summary>
        /// 챕터 7 반전 뒤와 챕터 8~10: 오르도가 공장 안에 인간이 있다는 걸 안다. 우리는 쫓기는 몸이라
        /// 작업 배정, 할당량, 점호, 전수 검사 의무가 없다. 숨은 기지에서 쉬고, 다른 로봇들의 12분 주기는 계속 돈다.
        /// </summary>
        public static bool Fugitive => Current != TestChapter && (Current >= 8 || Ch7Control.TwistDone);
        public string TitleOf(int c) => c == 10 ? chapter10Title : c == 9 ? chapter9Title : c == 8 ? chapter8Title : c == 7 ? chapter7Title : c == 6 ? chapter6Title : c == 5 ? chapter5Title : c == 4 ? chapter4Title : c == 3 ? chapter3Title : c == 2 ? chapter2Title : chapterTitle;
        public string ChapterTitle => Chapter == TestChapter ? testTitle : Chapter == 10 ? chapter10Title : Chapter == 9 ? chapter9Title : Chapter == 8 ? chapter8Title : Chapter == 7 ? chapter7Title : Chapter == 6 ? chapter6Title : Chapter == 5 ? chapter5Title : Chapter == 4 ? chapter4Title : Chapter == 3 ? chapter3Title : Chapter == 2 ? chapter2Title : chapterTitle;
        /// <summary>이 챕터에서 모아야 하는 부품 수 (씬에 놓인 이 챕터 부품 수).</summary>
        public int RequiredParts { get { if (Chapter == Ch10Control.Chapter) return 0; int n = Part.CountFor(Chapter); return n > 0 ? n : requiredParts; } }
        /// <summary>방장이 기지에서 출발하면 시작할 챕터: 신규 배정은 1, 아니면 저장된 진행 지점. 이어받은 방은 그 방이 하던 챕터.</summary>
        public static int NextChapter
        {
            get
            {
                if (HostMigration.TookOver && Current > 1 && Current <= ChapterCount) return Current;
                if (SaveGame.NewGameRequested || !SaveGame.Exists) return 1;
                return Mathf.Clamp(SaveGame.Load().chapter, 1, ChapterCount);
            }
        }

        /// <summary>호스트 저장 기준으로 열린 챕터 수.</summary>
        public static int UnlockedChapters
        {
            get
            {
#if UNITY_EDITOR
                return ChapterCount; // Unity 에디터에서 시험할 때는 모든 챕터를 바로 고를 수 있다
#else
                int mask = SaveGame.Exists ? SaveGame.Load().clearedMask : 0;
                int n = 1;
                while (n < ChapterCount && (mask & (1 << n)) != 0) n++;
                return n;
#endif
            }
        }
        public bool IsPlaying => IsSpawned && (CurrentState == State.Playing || CurrentState == State.Assembling);
        /// <summary>숨은 기지(로비)에 있는가. 접속 전에도 기본값으로 true.</summary>
        public bool IsInLobby => CurrentState == State.Lobby;
        public bool IsAssembling => IsSpawned && CurrentState == State.Assembling;
        public int Delivered => m_Delivered.Value;
        public float Assembly01 => m_Assembly.Value;
        public float SecondsLeft => Mathf.Max(0f, (float)(m_CycleEnd.Value - GameClock.Now));
        /// <summary>이번 사이클이 시작되고 지난 시간 (초).</summary>
        public float CycleElapsed => Mathf.Clamp(cycleSeconds - SecondsLeft, 0f, cycleSeconds);
        public int CycleIndex => m_CycleIndex.Value;
        public WorkSchedule.Slot CurrentSlot => WorkSchedule.At(CycleElapsed);
        public WorkSchedule.Block CurrentBlock => CurrentSlot.block;
        /// <summary>밤(절전 시간): 불과 카메라가 꺼지고 로봇이 멈춘다. 경비만 돌아다닌다. 반전 뒤에는 없다.</summary>
        public static bool IsNight => Instance != null && Instance.IsPlaying && !Fugitive && Instance.CurrentBlock == WorkSchedule.Block.Night;
        /// <summary>다음 시간표 칸까지 남은 초.</summary>
        public float SecondsToNextBlock => Mathf.Max(0f, CurrentSlot.end * 60f - CycleElapsed);
        public float SecondsToScan => Mathf.Max(0f, 12f * 60f - CycleElapsed);
        public bool VoiceLogHeard => m_VoiceLogHeard.Value;

        readonly NetworkVariable<bool> m_SkipTutorial = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>이어하기로 시작했다: 오프닝 튜토리얼을 건너뛴다.</summary>
        public bool SkipTutorialThisRun => m_SkipTutorial.Value;
        public Ability TeamAbilities => (Ability)m_TeamAbilities.Value;
        /// <summary>전원이 잡혀서 곧 체크포인트에서 다시 시작하는 중인가.</summary>
        public bool IsCheckpointPending => m_CheckpointAt.Value >= 0;
        /// <summary>새 능력이 풀렸을 때 잠깐 띄우는 글.</summary>
        public string Toast => Time.time < m_ToastUntil ? m_Toast : null;

        void Awake()
        {
            Instance = this;
            cycleSeconds = WorkSchedule.CycleSeconds; // 예전에 만든 씬에 옛 길이가 저장돼 있어도 시간표와 어긋나지 않게
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                m_ClockOffset.Value = GameClock.ServerOffset;
                if (!HostMigration.KeepProgress) ServerClearLastSession();
            }
            m_State.OnValueChanged += OnStateChanged;
            m_TeamAbilities.OnValueChanged += OnTeamAbilitiesChanged;
            m_VoiceLogStart.OnValueChanged += OnVoiceLogStarted;
        }

        /// <summary>방장을 이어받은 방의 시계 차이 (GameClock).</summary>
        public double ClockOffset => m_ClockOffset.Value;
        readonly NetworkVariable<double> m_ClockOffset = new NetworkVariable<double>(0);
        /// <summary>방장이 나가면 누가 이어받을지 찾는 명단 "자리=주소;" (IP 접속일 때만. HostMigration).</summary>
        public string Roster => m_Roster.Value.ToString();
        readonly NetworkVariable<Unity.Collections.FixedString512Bytes> m_Roster = new NetworkVariable<Unity.Collections.FixedString512Bytes>(default);
        float m_RosterAt;

        /// <summary>서버: 방을 새로 열었다. 같은 게임을 켜 둔 채 앞에서 하던 판의 상태가 남지 않게 처음 값으로.</summary>
        void ServerClearLastSession()
        {
            m_CycleEnd.Value = GameClock.Now + cycleSeconds;
            m_State.Value = (byte)State.Lobby;
            m_Chapter.Value = 1;
            m_Delivered.Value = 0; m_Assembly.Value = 0f;
            m_HatchOpen.Value = false; m_GateKeyUsed.Value = false;
            m_VoiceLogStart.Value = -1; m_VoiceLogHeard.Value = false;
            m_CycleIndex.Value = 0; m_CheckpointCycle.Value = 0; m_CheckpointAt.Value = -1;
            m_RescueStart.Value = -1; m_Rescuer.Value = ulong.MaxValue;
            m_SkipTutorial.Value = false;
            m_Roster.Value = default;
            m_PendingStart = 0; m_AutoNextAt = -1f; m_ScanDone = false; m_StartCycleLeft = -1f;
            m_StartSnap.Clear();
            ServerForgetBodies();
        }

        void ServerForgetBodies()
        {
            m_Heard.Value = 0; m_BodyOpen.Value = 0; m_TeamAbilities.Value = 0;
            System.Array.Clear(m_SlotBody, 0, m_SlotBody.Length);
            m_BotUnlockAt.Clear();
        }

        /// <summary>서버: 나간 방장 대신 이어받았다 (HostMigration). 네트워크 값은 이미 돌아왔고, 예전 방장만 알던 것을 다시 맞춘다.</summary>
        public void ServerAfterTakeover(ushort[] slotBody)
        {
            if (!IsServer) return;
            m_ClockOffset.Value = GameClock.ServerOffset;
            for (int i = 0; i < 4 && slotBody != null && i < slotBody.Length; i++) m_SlotBody[i] = slotBody[i];
            m_SkipTutorial.Value = true;
            m_ScanDone = CycleElapsed >= 12f * 60f;
            m_NightSaid = IsNight;
            m_RescueStart.Value = -1; m_Rescuer.Value = ulong.MaxValue;
            m_AutoNextAt = -1f; m_PendingStart = 0;
            m_StartSnap.Clear(); m_StartCycleLeft = -1f;
            foreach (var g in GuardRobot.All) if (g != null) g.ServerReset();
            Part.ServerRefreshCarryStates();
            if (IsPlaying) ServerSave(cleared: false); // 이제 이 컴퓨터에서 이어 할 수 있게
        }

        public override void OnNetworkDespawn()
        {
            m_TeamAbilities.OnValueChanged -= OnTeamAbilitiesChanged;
            m_State.OnValueChanged -= OnStateChanged;
            m_VoiceLogStart.OnValueChanged -= OnVoiceLogStarted;
        }

        // 챕터 3 중간 컷신을 다 본(건너뛴) 사람. 모두 보면 32초를 채우지 않고 바로 넘어간다
        readonly HashSet<ulong> m_MidpointDone = new HashSet<ulong>();
        [Rpc(SendTo.Server)]
        void MidpointDoneRpc(RpcParams rpcParams = default) => m_MidpointDone.Add(rpcParams.Receive.SenderClientId);
        bool ServerMidpointSeenByAll()
        {
            if (CutscenePlayer.Playing) return false;
            foreach (var p in RobotPlayer.All)
                if (p != null && !p.IsBot && !m_MidpointDone.Contains(p.OwnerClientId)) return false;
            return true;
        }

        void OnVoiceLogStarted(double previous, double current)
        {
            var log = VoiceLog.First;
            if (current >= 0 && log != null && !VoiceFiles.Play(log.voiceFile)) StoryLines.PlayLogCue(log); // 목소리 파일이 있으면 같이 재생, 없으면 암호 소리만 임시로
        }

        void OnStateChanged(byte previous, byte current)
        {
            bool walkedOn = (State)previous == State.Escaped && Chapter > 1; // 걸어서 다음 챕터로 넘어왔다
            if (((State)previous == State.Lobby || walkedOn && (Chapter == 4 || Chapter == 5)) && (State)current == State.Playing)
            {
                m_Toast = walkedOn ? ChapterTitle : ChapterTitle + " · 출발";
                m_ToastUntil = Time.time + 3f;
                if (Chapter == 5)
                {
                    m_Toast += "\n오르도가 유닛 하나를 재세뇌 대상으로 골랐어요...";
                    m_ToastUntil = Time.time + 6f;
                }
                if (Chapter == 4)
                {
                    m_Toast += "\n<color=#ffb050>2막</color> · 게이지가 \"이상 개체\"로 바뀌었어요. 잡히면 물류동 정비실로 끌려가요";
                    m_ToastUntil = Time.time + 7f;
                }
            }
            // 챕터 3 (1막 마지막)을 깨면 숨은 기지 컷신
            if ((State)current == State.Escaped && Chapter == 3) CutscenePlayer.Play(CutscenePlayer.Midpoint, () => { if (IsSpawned) MidpointDoneRpc(); });
            if ((State)current == State.Escaped && Chapter == Ch10Control.Chapter) CutscenePlayer.Play(CutscenePlayer.Ending, StoryLines.PlayCookie);
        }

        void OnTeamAbilitiesChanged(ushort previous, ushort current)
        {
            var added = (Ability)(current & ~previous);
            return; // 몸은 사람마다: 알림은 BodyUnlock이 내 몸 기준으로 띄운다
#pragma warning disable CS0162
            var names = new System.Collections.Generic.List<string>();
            foreach (Ability one in new[] { Ability.Run, Ability.Jump, Ability.Dash, Ability.SuperJump, Ability.Jam, Ability.Disguise })
                if ((added & one) != 0) names.Add(AbilityNames.Korean(one));
            if (names.Count == 0) return;
            if (names.Count > 1) return; // 이어하기로 앞 챕터 능력을 한꺼번에 되찾을 때는 알리지 않는다 (해금은 기록마다 하나씩)
            m_Toast = "몸 제한 해제: " + string.Join(", ", names) + "\n카메라 앞에서 쓰면 불량 의심이 크게 올라요";
            m_ToastUntil = Time.time + 6f;
#pragma warning restore CS0162
        }

        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            if (Time.time >= m_RosterAt)
            {
                m_RosterAt = Time.time + 2f;
                var roster = new Unity.Collections.FixedString512Bytes(HostMigration.ServerBuildRoster());
                if (!m_Roster.Value.Equals(roster)) m_Roster.Value = roster;
            }
            ServerBodyTick();
            StoryLines.ServerTick(this);
            if (m_PendingStart > 0 && Time.time >= m_PendingStartAt) ServerFinishPendingStart(); // 컷신이 안 끝나도 시간이 되면 출발

            // 챕터는 세이브 지점일 뿐: 출구를 지나면 저장하고, 잠시 뒤 바로 다음 구역에서 이어 간다 (숨은 기지로 돌아가지 않음)
            if (CurrentState == State.Escaped && Chapter >= 1 && Chapter < ChapterCount)
            {
                bool walkOn = Chapter + 1 <= connectedChapters; // 다음 구역이 같은 공장 안: 걸어서 간다
                if (m_AutoNextAt < 0f) m_AutoNextAt = Time.time + (Chapter == 3 ? Mathf.Max(autoNextAfterCutscene, CutscenePlayer.RealLength(CutscenePlayer.Midpoint) + 8f) : walkOn ? connectedNextSeconds : autoNextSeconds);
                else if (Time.time >= m_AutoNextAt || Chapter == 3 && ServerMidpointSeenByAll())
                {
                    m_AutoNextAt = -1f;
                    bool ride = walkOn && rideChapters != null && System.Array.IndexOf(rideChapters, Chapter + 1) >= 0;
                    if (ride) AnnounceRpc(5, Chapter + 1);
                    ServerStartChapter(Chapter + 1, teleport: !walkOn || ride, keepRoutine: walkOn);
                }
            }
            else { m_AutoNextAt = -1f; if (CurrentState != State.Escaped) m_MidpointDone.Clear(); }
            if (!IsPlaying) { TutorialHold = false; return; }

            // 챕터 1 튜토리얼: 기본 조작을 배우는 동안 공장 시계를 멈춘다 (로봇과 컨베이어는 그대로 움직인다)
            // 멈춘 시각에 못 박아 둔다: 프레임 시간을 더하는 방식은 한 번 길게 끊기면(맵 불러오기 등) 시계가 새어 나가
            // 튜토리얼 중에 점호와 그 뒤의 한서진 녹음이 나왔다
            TutorialHold = ServerHoldTutorialClock();
            if (TutorialHold) m_CycleEnd.Value = GameClock.Now + cycleSeconds - Ch1WakeAt;

            // 12:00 전수 검사: 작업대에 있고 의심이 절반 아래면 통과 (체크포인트)
            if (!m_ScanDone && CycleElapsed >= 12f * 60f)
            {
                m_ScanDone = true;
                ServerFullScan();
            }

            if (GameClock.Now >= m_CycleEnd.Value || (Fugitive && CurrentBlock == WorkSchedule.Block.Night)) // 쫓기는 몸에게는 밤이 없다
            {
                // 사이클 수 제한은 없다: 공장은 계속 돌아가고, 전수 검사 통과 = 세이브 지점일 뿐
                // 다음 사이클
                m_CycleIndex.Value++;
                m_CycleEnd.Value = GameClock.Now + cycleSeconds;
                m_ScanDone = false;
            }
            ServerNightTick();

            // 충전 시간: 모두 충전소에서 배터리가 다 찼으면 절전 모드로 남은 시간을 건너뛴다
            // (속은 사람이라 필요한 만큼만 충전하고 움직인다. 기다리기 지루하지 않게)
            if (CurrentBlock == WorkSchedule.Block.Charging && !DormPatrol.ActiveFor(Chapter)) ServerChargingFastForward();

            // 전원 포획 → 잠시 뒤 체크포인트에서 다시
            if (m_CheckpointAt.Value >= 0)
            {
                if (GameClock.Now >= m_CheckpointAt.Value) ServerCheckpointRestart();
                return;
            }
            // 못 구한 동료는 재세뇌된다: 밤(절전 시간)이 시작될 때까지 (반전 뒤에는 세뇌실의 제한 시간까지)
            // 사람이 모두 잡혀 AI 동료를 기다리는 중이면 그쪽 시간을 따른다 (ServerWaitForBotRescue)
            if (m_BotRescueBy.Value < 0 && m_RescueStart.Value < 0)
                foreach (var p in RobotPlayer.All)
                {
                    if (p.Suspicion == null || !p.Suspicion.IsDetained) continue;
                    double by = BrainwashAt(p.Suspicion);
                    if (by < 0 || GameClock.Now < by) continue;
                    p.Suspicion.ServerBrainwash();
                    AnnounceRpc((byte)(IsNight ? 10 : 3), 0);
                }
            ServerUpdateRescue();
            // 열쇠 목소리 녹음기: 숨은 기지(단말기 옆)에서 다시 충전
            foreach (var p in RobotPlayer.All)
                if (p.Suspicion != null && !p.Suspicion.KeyCharged && (Ch8Raid.HideoutLost ? ChargingStation.IsNear(p.transform.position) : LobbyTerminal.InHideout(p.transform.position))) // 기지가 들킨 뒤로는 공장 충전기에서
                    p.Suspicion.ServerSetKeyCharged(true);
            if (AllPlayersDetained() && !ServerWaitForBotRescue())
            {
                m_CheckpointAt.Value = GameClock.Now + allCaughtDelay;
                return;
            }

            // 챕터 5: 납치된 동료를 구하기 전에는 출발 못 한다
            bool rescuePending = (Chapter == 5 && Ch5Control.Instance != null && Ch5Control.Instance.RescuePending)
                || (Chapter == Ch10Control.Chapter && (!Ch10Control.U01Awake || !Ch10Control.DoorOpen)); // 챕터 10: 방송을 끝내고 U-01을 깨우고, 공장 문을 열어야 끝난다
            if (CurrentState == State.Playing && m_Delivered.Value >= RequiredParts && !rescuePending)
                m_State.Value = (byte)State.Assembling;

            if (CurrentState == State.Assembling)
            {
                var exit = ExitZone.Instance;
                bool someoneInside = false;
                foreach (var p in RobotPlayer.All)
                {
                    if (p == null || !p.CanAct) continue;
                    if (exit != null && exit.Contains(p.transform.position)) { someoneInside = true; break; }
                }
                if (someoneInside)
                {
                    m_Assembly.Value = Mathf.Min(1f, m_Assembly.Value + Time.deltaTime / Mathf.Max(1f, assemblySeconds));
                }
                // 챕터 8: 기지에서 깨움 장치를 완성하면 기지가 들킨다. 숨은 구멍으로 달아나야 끝난다 (Ch8Raid)
                if (m_Assembly.Value >= 1f && !HasExitDoor && Chapter == Ch8Raid.Chapter && Ch8Raid.Instance != null)
                {
                    if (!m_HatchOpen.Value) m_HatchOpen.Value = true;
                    if (Ch8Raid.Instance.ServerEscaped()) { m_State.Value = (byte)State.Escaped; ServerSave(cleared: true); }
                }
                else if (someoneInside)
                {
                    if (m_Assembly.Value >= 1f && !HasExitDoor) { m_State.Value = (byte)State.Escaped; ServerSave(cleared: true); }
                }
                // 출구 문이 있는 챕터: 장치가 완성되면 문(해치)이 열린다. 누군가 문 너머로 들어가면 클리어
                if (HasExitDoor && m_Assembly.Value >= 1f)
                {
                    if (!m_HatchOpen.Value) m_HatchOpen.Value = true;
                    var gate = ChapterGate.For(Chapter);
                    var hatch = Chapter == 1 ? Ch1Hatch.Instance : null;
                    foreach (var p in RobotPlayer.All)
                    {
                        if (p == null || !p.CanAct) continue; // 끌려가다 문을 스친 건 탈출이 아니다
                        Vector3 pos = p.transform.position;
                        if ((gate != null && gate.InTrigger(pos)) || (hatch != null && hatch.Contains(pos))) { m_State.Value = (byte)State.Escaped; ServerSave(cleared: true); break; }
                    }
                }
            }
        }

        public void ServerOnPartDelivered(Part part)
        {
            if (!IsServer) return;
            m_Delivered.Value = Part.CountDelivered(Chapter);
        }

        // ---------------- 음성 기록 ----------------

        [Rpc(SendTo.Server)]
        public void PlayVoiceLogRpc()
        {
            if (IsVoiceLogPlaying()) return;
            m_VoiceLogStart.Value = GameClock.Now;
            m_VoiceLogHeard.Value = true;
            var log = VoiceLog.First;
            if (log != null) m_Heard.Value |= (ushort)log.unlocks; // 암호를 들었다: 몸 화면에서 풀 수 있다
        }

        // ---------------- 수용 케이지 / 체크포인트 ----------------

        /// <summary>이 사람이 제어판을 쓸 수 있나: 정비 신호 녹음을 직접 들었거나, 반전 뒤라 억지로 열 때 (경보가 울린다).</summary>
        public static bool CanOpenCell(RobotPlayer p) => Fugitive || HasRepairSignal(p);
        static bool HasRepairSignal(RobotPlayer p) => p != null && (p.Body & RepairSignal) != 0;

        /// <summary>케이지 패널에서 F: 갇힌 동료 전원 구출.</summary>
        [Rpc(SendTo.Server)]
        public void RescueRpc(RpcParams rpcParams = default)
        {
            ulong sender = RobotPlayer.SenderId(rpcParams.Receive.SenderClientId);
            RobotPlayer rescuer = null;
            foreach (var p in RobotPlayer.All) if (p.PlayerId == sender) rescuer = p;
            var cell = HoldingCell.Instance;
            if (rescuer == null || cell == null || rescuer.Suspicion.IsDetained) return;
            if (!cell.IsNearPanel(rescuer.transform.position) || m_RescueStart.Value >= 0) return;
            if (!rescuer.IsBot && !CanOpenCell(rescuer)) return;
            if (!Fugitive && HasRepairSignal(rescuer)) { if (!rescuer.IsBrainwashed && !rescuer.Suspicion.IsCaptured && HoldingCell.AnyoneDetained()) ServerOpenCell(); return; } // 손을 대면 바로 열린다
            m_Rescuer.Value = sender;
            m_RescueStart.Value = GameClock.Now; // 억지로 열 때(반전 뒤, 녹음을 못 들은 AI)는 3초 동안 조작해야 한다 (패널 앞에서 떠나면 끊김)
        }

        void ServerUpdateRescue()
        {
            if (m_RescueStart.Value < 0) return;
            RobotPlayer rescuer = null;
            foreach (var p in RobotPlayer.All) if (p.PlayerId == m_Rescuer.Value) rescuer = p;
            var cell = HoldingCell.Instance;
            bool ok = rescuer != null && cell != null && rescuer.Suspicion != null && !rescuer.Suspicion.IsDetained
                      && !rescuer.IsBrainwashed && cell.IsNearPanel(rescuer.transform.position) && HoldingCell.AnyoneDetained();
            if (!ok) { m_RescueStart.Value = -1; m_Rescuer.Value = ulong.MaxValue; return; }
            if (GameClock.Now - m_RescueStart.Value < rescueSeconds) return;
            ServerOpenCell();
        }

        void ServerOpenCell()
        {
            string units = "";
            foreach (var p in RobotPlayer.All)
            {
                if (p.Suspicion == null || !p.Suspicion.IsDetained) continue;
                units += (units.Length > 0 ? ", " : "") + p.UnitName;
                p.Suspicion.ServerRescue();
            }
            StoryLines.ServerOnRescued(units);
            m_RescueStart.Value = -1;
            m_Rescuer.Value = ulong.MaxValue;
        }

        /// <summary>움직일 수 있는 사람이 하나도 없다 (모두 갇혔거나 재세뇌됨) → 체크포인트.</summary>
        bool AllPlayersDetained()
        {
            // 사람만 센다: AI 동료만 남아도 끝없이 이어지지 않게, 사람이 모두 잡히면 챕터 시작으로
            if (RobotPlayer.HumanCount == 0 || HostMigration.WaitingForFriends) return false; // 방장이 바뀐 직후: 친구들이 돌아올 시간을 준다
            foreach (var p in RobotPlayer.All)
                if (!p.IsBot && (p.Suspicion == null || p.CanAct)) { ServerClearBotRescue(); return false; }
            return true;
        }

        [Tooltip("사람이 모두 갇혔어도 움직일 수 있는 AI 동료가 있으면 이만큼은 구하러 올 시간을 준다. 못 구하면 재세뇌된다 (초)")]
        public float botRescueSeconds = 60f;
        [Tooltip("사람이 모두 재세뇌됐을 때 AI 동료가 열쇠 목소리로 깨우러 올 시간. 못 깨우면 챕터 시작으로 (초)")]
        public float botWakeSeconds = 60f;
        readonly NetworkVariable<double> m_BotRescueBy = new NetworkVariable<double>(-1,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        double m_BotWakeBy = -1;

        /// <summary>사람이 모두 갇혀 AI 동료를 기다리는 중이면 재세뇌까지 남은 초 (아니면 -1).</summary>
        public float BotRescueSecondsLeft => m_BotRescueBy.Value < 0 ? -1f : Mathf.Max(0f, (float)(m_BotRescueBy.Value - GameClock.Now));

        [Tooltip("밤이 되기 직전에 잡혔으면 적어도 이만큼은 구할 시간을 준다. 모자라면 다음 날 밤까지 (초)")]
        public float minRescueSeconds = 120f;

        /// <summary>갇힌 동료가 재세뇌되는 시각 (서버 시계). 정해진 때가 없으면 -1.</summary>
        double BrainwashAt(SuspicionMeter s)
        {
            var line = HoldingCell.Instance;
            if (line == null) return -1;
            if (Fugitive) return line.IsReformatLine ? s.DetainedAt + line.LimitSeconds : -1;
            // 멀리 떨어진 챕터에서도 걸어서 구하러 갈 수 있게, 가장 짧은 시간은 거리만큼 늘어난다
            double earliest = s.DetainedAt + Mathf.Max(minRescueSeconds, line.LimitSeconds);
            double night = m_CycleEnd.Value - (cycleSeconds - WorkSchedule.NightSecond);
            while (night < earliest) night += cycleSeconds;
            return night;
        }

        /// <summary>갇힌 동료가 재세뇌되기까지 남은 초 (정해진 때가 없으면 -1).</summary>
        public float SecondsToBrainwash(SuspicionMeter s)
        {
            if (s == null || !s.IsDetained) return -1f;
            double by = BrainwashAt(s);
            return by < 0 ? -1f : Mathf.Max(0f, (float)(by - GameClock.Now));
        }

        bool m_NightSaid;
        /// <summary>서버: 밤이 시작될 때 알리고, 아침이 되면 밤사이 재세뇌된 몸을 로봇들 사이에 세운다.</summary>
        void ServerNightTick()
        {
            foreach (var p in RobotPlayer.All) if (p != null && p.Suspicion != null) p.Suspicion.ServerFollowCell();
            if (IsNight)
            {
                if (!m_NightSaid) { m_NightSaid = true; AnnounceRpc(9, 0); }
                ServerNightFastForward();
                return;
            }
            m_NightSaid = false;
            foreach (var p in RobotPlayer.All)
                if (p != null && p.Suspicion != null && p.Suspicion.ServerLeaveCellAtMorning()) AnnounceRpc(3, 0);
        }

        /// <summary>서버: 움직일 수 있는 사람이 모두 충전소에 모이면 밤을 건너뛴다 (AI 동료는 기다리지 않는다).</summary>
        void ServerNightFastForward()
        {
            int n = 0;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || !p.IsSpawned || p.IsBot || !p.CanAct) continue;
                if (!ChargingStation.IsNear(p.transform.position)) return;
                n++;
            }
            float skip = SecondsLeft - 2f;
            if (n == 0 || skip < 3f || CycleElapsed < WorkSchedule.NightSecond + 4f) return; // 밤이 온 걸 볼 틈은 준다
            m_CycleEnd.Value -= skip;
            AnnounceRpc(8, 0);
        }

        /// <summary>서버: 하루가 지난다. 재세뇌된 몸은 다음 루틴이 시작될 때 로봇들 사이에 서 있다 (깨어 있는 사람이 없어서 건너뛰어도 된다).</summary>
        void ServerNextDay()
        {
            m_CycleIndex.Value++;
            m_CycleEnd.Value = GameClock.Now + cycleSeconds;
            m_ScanDone = false;
            foreach (var p in RobotPlayer.All) if (p != null && p.Suspicion != null) p.Suspicion.ServerResetQuota();
        }

        void ServerClearBotRescue()
        {
            m_BotWakeBy = -1;
            if (m_BotRescueBy.Value >= 0) m_BotRescueBy.Value = -1;
        }

        /// <summary>
        /// 서버: 사람이 모두 잡혔을 때, AI 동료가 도울 수 있으면 바로 챕터를 되돌리지 않는다.
        /// 끌려가는 동안 → 갇힌 뒤 60초 안에 구출 → 못 구하면 재세뇌되고 하루가 지나 다음 루틴 시작 → AI가 열쇠 목소리로 깨운다 → 그것도 못 하면 챕터 시작으로.
        /// </summary>
        bool ServerWaitForBotRescue()
        {
            bool helper = false, captured = false, detained = false;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || p.Suspicion == null) continue;
                if (p.IsBot) helper |= p.CanAct;
                else if (p.Suspicion.IsCaptured) captured = true;
                else if (p.Suspicion.IsDetained) detained = true;
            }
            if (!helper) { ServerClearBotRescue(); return false; }
            if (captured) { ServerClearBotRescue(); return true; }
            if (detained)
            {
                if (m_BotRescueBy.Value < 0) m_BotRescueBy.Value = GameClock.Now + botRescueSeconds;
                if (GameClock.Now < m_BotRescueBy.Value || m_RescueStart.Value >= 0) return true;
                foreach (var p in RobotPlayer.All)
                    if (p != null && !p.IsBot && p.Suspicion != null && p.Suspicion.IsDetained) p.Suspicion.ServerBrainwash();
                ServerNextDay();
                m_BotWakeBy = -1;
            }
            if (IsNight) { ServerNextDay(); m_BotWakeBy = -1; } // 깨어 있는 사람이 없으니 아침으로
            if (m_BotRescueBy.Value >= 0) m_BotRescueBy.Value = -1;
            if (m_BotWakeBy < 0) m_BotWakeBy = GameClock.Now + botWakeSeconds;
            return GameClock.Now < m_BotWakeBy;
        }

        /// <summary>
        /// 체크포인트 재시작: 이미 조립대에 납품한 부품과 남은 시간, 풀린 능력은 그대로 두고
        /// 플레이어, 아직 못 옮긴 부품, 경비 로봇, 펌웨어 타이머만 되돌린다.
        /// </summary>
        void ServerFullScan()
        {
            if (Fugitive)
            {
                // 쫓기는 몸은 검사 줄에 서지 않는다. 대신 경비가 빈 곳을 뒤진다 (GuardRobot).
                foreach (var p in RobotPlayer.All) if (p.Suspicion != null) p.Suspicion.ServerResetQuota();
                AnnounceRpc(7, 0);
                return;
            }
            // 작업 할당량을 못 채운 유닛은 검사 전에 의심이 오른다
            int lazy = 0;
            foreach (var p in RobotPlayer.All)
            {
                var s = p.Suspicion;
                if (s == null || s.IsDetained || s.IsBrainwashed || p.Has(RobotPlayer.Flag.InTutorial)) continue;
                if (!s.QuotaMet) { s.Add(s.quotaMissPenalty); lazy++; }
            }
            if (lazy > 0) AnnounceRpc(6, lazy);
            int passed = 0;
            foreach (var p in RobotPlayer.All)
            {
                var sus = p.Suspicion;
                if (sus == null || sus.IsDetained || sus.IsBrainwashed) continue; // 재세뇌된 몸은 그냥 평범한 유닛으로 찍힌다
                bool atBench = Workstation.FindNear(p.transform.position) != null;
                if ((sus.Value < scanPassBelow || p.IsDisguised) && atBench) { passed++; sus.ServerScanPassed(); } // 스캔 위장 중이면 정상 유닛으로 찍힌다
                else sus.ServerDetain();
            }
            foreach (var p in RobotPlayer.All) if (p.Suspicion != null) p.Suspicion.ServerResetQuota(); // 다음 사이클 할당량은 새로
            if (passed > 0) AnnounceRpc(1, passed); // 중간 저장 지점은 없다: 모두 잡히면 챕터 시작으로
            else AnnounceRpc(2, 0);
        }

        /// <summary>모두에게 알림 (1 = 전수 검사 통과, 2 = 전원 실패)</summary>
        [Rpc(SendTo.Everyone)]
        void AnnounceRpc(byte code, int value)
        {
            if (code == 1) m_Toast = $"전수 검사 통과 ({value}명)\n걸린 동료는 정비실에 있어요";
            else if (code == 2) m_Toast = "전수 검사에 모두 걸렸어요...";
            else if (code == 3) m_Toast = "동료가 재세뇌돼 로봇 무리 속에 서 있어요\n들리는 소리로 찾아서, 습관 없는 로봇 앞에서 [Y]";
            else if (code == 4) m_Toast = "절전 모드 · 충전 시간을 건너뜁니다";
            else if (code == 5) m_Toast = "U-01 정비 승강기가 지하 2층으로 내려갑니다...";
            else if (code == 7) m_Toast = "전수 검사 중 · 다른 로봇들은 작업대에 묶여 있어요\n경비가 빈 복도를 뒤지니 숨어 있거나 기지로 가세요";
            else if (code == 8) m_Toast = "모두 충전소에 모여서 밤을 건너뜁니다";
            else if (code == 9) { m_Toast = "절전 시간 · 카메라가 꺼지고 경비만 돌아다녀요\n밤에만 찾을 수 있는 단서가 있어요 (모두 충전소에 모이면 건너뛰기)"; m_ToastUntil = Time.time + 8f; return; }
            else if (code == 10) { m_Toast = "구하지 못한 동료가 재세뇌되고 있어요\n아침에 로봇들 사이로 돌아와요"; m_ToastUntil = Time.time + 8f; return; }
            else if (code == 6) { m_Toast = $"작업 할당량 미달 유닛 {value}명 · 불량 의심 상승\n조립 블록 동안 작업대에서 부품을 만들어 두세요"; m_ToastUntil = Time.time + 5f; return; }
            m_ToastUntil = Time.time + 5f;
        }

        /// <summary>서버: 이번 사이클 시계를 elapsed초 지점으로 앞당긴다 (챕터 1 훈련을 일찍 끝냈을 때).</summary>
        public void ServerSkipTo(float elapsed)
        {
            if (!IsServer) return;
            float skip = elapsed - CycleElapsed;
            if (skip < 3f) return;
            m_CycleEnd.Value -= skip;
        }

        void ServerChargingFastForward()
        {
            int n = 0;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || !p.IsSpawned) continue;
                // 잡혔거나 끌려가거나 재세뇌된 동료는 충전하러 올 수 없으니 기다리지 않는다
                if (p.Suspicion != null && (p.Suspicion.IsDetained || p.Suspicion.IsCaptured || p.Suspicion.IsBrainwashed)) continue;
                if (!ChargingStation.IsNear(p.transform.position) || p.Battery01 < 0.98f) return;
                n++;
            }
            if (n == 0) return;
            float skip = SecondsToNextBlock - 15f; // 점호 줄까지 걸어갈 시간은 남긴다
            if (skip < 3f) return;
            m_CycleEnd.Value -= skip;
            AnnounceRpc(4, 0);
        }

        /// <summary>챕터 1에서 깨어나는 시각 (사이클 시작 후 초). 첫 펌웨어 업데이트(4:00) 20초 전: 튜토리얼이 끝나고 큰 카운트다운을 볼 틈을 준다.</summary>
        const float Ch1WakeAt = 4f * 60f - 20f;
        /// <summary>한 사람이 튜토리얼을 끝낸 뒤 다른 사람을 기다려 주는 최대 시간 (초).</summary>
        const float TutorialWaitMax = 90f;
        float m_TutorialFirstDoneAt = -1f;
        /// <summary>출발 직후 이만큼은 "튜토리얼 중" 표시가 아직 안 도착했어도 멈춰 둔다 (초).</summary>
        const float TutorialGrace = 4f;
        float m_TutorialStartedAt = -100f;
        /// <summary>서버: 튜토리얼 때문에 공장 시계가 멈춰 있는가. 그동안 AI 동료도 자기 작업대에서 기다린다.</summary>
        public bool TutorialHold { get; private set; }

        /// <summary>서버: 지금 챕터 1 튜토리얼 때문에 시계를 멈춰야 하는가.
        /// 사람 중 누가 아직 기본 조작을 배우는 중이면 멈춘다. 먼저 끝낸 사람이 오래 기다리지 않게 90초까지만.</summary>
        bool ServerHoldTutorialClock()
        {
            if (Chapter != 1 || m_CycleIndex.Value != 0 || m_SkipTutorial.Value) return false;
            bool grace = Time.time - m_TutorialStartedAt < TutorialGrace;
            if (!TutorialHold && !grace && CycleElapsed > Ch1WakeAt + 1f) return false; // 이미 지나갔다
            bool anyLearning = false, anyDone = false;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || p.IsBot) continue;
                if (p.Has(RobotPlayer.Flag.InTutorial)) anyLearning = true; else anyDone = true;
            }
            if (!anyLearning) return grace;
            if (anyDone && !grace)
            {
                if (m_TutorialFirstDoneAt < 0f) m_TutorialFirstDoneAt = Time.time;
                if (Time.time - m_TutorialFirstDoneAt > TutorialWaitMax) return false;
            }
            return true;
        }

        // ---- 챕터 시작 기록 (모두 잡히면 여기로 돌아간다) ----
        struct StartSnap { public Vector3 pos; public float yaw; public float sus; public float record; }
        readonly Dictionary<ulong, StartSnap> m_StartSnap = new Dictionary<ulong, StartSnap>();
        float m_StartCycleLeft = -1f;
        bool m_StartScanDone;

        /// <summary>서버: 챕터를 시작한 순간의 위치, 의심, 시계를 적어 둔다.</summary>
        void ServerSnapshotStart()
        {
            m_StartSnap.Clear();
            foreach (var p in RobotPlayer.All)
            {
                if (p == null) continue;
                var s = p.Suspicion;
                m_StartSnap[p.PlayerId] = new StartSnap
                {
                    pos = p.transform.position, yaw = p.transform.eulerAngles.y,
                    sus = s != null ? s.Value : 0f, record = s != null ? s.RecordValue : 0f,
                };
            }
            m_StartCycleLeft = (float)(m_CycleEnd.Value - GameClock.Now);
            m_StartScanDone = m_ScanDone;
        }

        /// <summary>모두 잡혔다: 그 챕터를 시작한 순간으로 되돌린다 (단서 기록, 가 본 지도, 얻은 능력은 남는다).</summary>
        void ServerCheckpointRestart()
        {
            m_CheckpointAt.Value = -1;
            RestartFxRpc(Chapter);
            ushort abilities = m_TeamAbilities.Value;   // 이 챕터에서 푼 능력도 남긴다 (음성 기록을 다시 못 들어 막히지 않게)
            bool logHeard = m_VoiceLogHeard.Value;
            ulong clues = ClueDirector.Instance != null ? ClueDirector.Instance.FoundMask : 0;
            ulong clues2 = ClueDirector.Instance != null ? ClueDirector.Instance.FoundMask2 : 0;
            ushort ups = ClueDirector.Instance != null ? (ushort)ClueDirector.Instance.Upgrades : (ushort)0;
            ServerResetChapterState();
            m_TeamAbilities.Value = abilities;
            m_VoiceLogHeard.Value = logHeard;
            if (ClueDirector.Instance != null) ClueDirector.Instance.ServerRestore(clues, ups, clues2);
            m_CycleIndex.Value = 0;
            m_CycleEnd.Value = GameClock.Now + (m_StartCycleLeft > 1f ? m_StartCycleLeft : cycleSeconds);
            m_ScanDone = m_StartCycleLeft > 1f && m_StartScanDone;
            foreach (var p in RobotPlayer.All) if (p.Suspicion != null) p.Suspicion.ServerResetQuota();
            ResetPlayersAndGuards(teleport: false);
            foreach (var p in RobotPlayer.All)
            {
                if (p == null) continue;
                if (m_StartSnap.TryGetValue(p.PlayerId, out var snap))
                {
                    if (p.Suspicion != null) p.Suspicion.ServerRestore(snap.sus, snap.record);
                    p.TeleportRpc(snap.pos + Vector3.up * 0.3f, snap.yaw);
                }
                else
                {
                    var spawn = SpawnPoint.Get(p.Slot, false);
                    if (spawn != null) p.TeleportRpc(spawn.position + Vector3.up * 0.3f, spawn.eulerAngles.y);
                }
            }
            if (Ch5Control.Instance != null) Ch5Control.Instance.ServerOnCheckpoint();
            if (WorkAssignment.Instance != null) WorkAssignment.Instance.ServerRestart();
        }

        /// <summary>되돌리기 연출: 화면이 잠깐 꺼졌다가 기록 복원 문구와 함께 켜진다.</summary>
        [Rpc(SendTo.Everyone)]
        void RestartFxRpc(int chapter)
        {
            RestartFxAt = Time.time;
            RestartFxChapter = chapter;
        }
        static RobotPlayer FindPlayer(ulong id)
        {
            foreach (var p in RobotPlayer.All) if (p != null && p.PlayerId == id) return p;
            return null;
        }
        public static float RestartFxAt = -100f;
        public static int RestartFxChapter;

        void ResetPlayersAndGuards(bool toLobby = false, bool teleport = true, bool keepRoutine = false)
        {
            Part.ServerRefreshCarryStates();
            foreach (var p in RobotPlayer.All)
            {
                // 의심 게이지는 공장 전체에서 이어진다: 걸어서 넘어가면 그대로, 체크포인트면 기록선으로, 기지로 돌아가면 0
                if (p.Suspicion != null)
                {
                    if (toLobby) p.Suspicion.ServerResetAll();
                    else if (!keepRoutine) p.Suspicion.ServerResetToRecord();
                }
                var spawn = teleport ? SpawnPoint.Get(p.Slot, toLobby) : null;
                if (spawn != null) p.TeleportRpc(spawn.position + Vector3.up * 0.3f, spawn.eulerAngles.y);
                p.RefillBatteryRpc();
            }
            foreach (var g in GuardRobot.All) g.ServerReset();
            if (CoopControl.Instance != null) CoopControl.Instance.ServerReset();
            if (FirmwareUpdate.Instance != null && !keepRoutine) FirmwareUpdate.Instance.ServerReset();
        }

        bool IsVoiceLogPlaying() => GetVoiceLogLine() != null;

        /// <summary>지금 화면에 띄울 자막. 재생 중이 아니면 null.</summary>
        public string GetVoiceLogLine()
        {
            var log = VoiceLog.First;
            if (log == null || m_VoiceLogStart.Value < 0 || log.lines == null) return null;
            double t = GameClock.Now - m_VoiceLogStart.Value;
            int index = VoiceFiles.LineAt(log.voiceFile, log.lines.Length, log.secondsPerLine, t);
            if (index < 0) return null;
            return log.lines[index];
        }

        // ---------------- 재시작 ----------------

        /// <summary>팀 전체에게 로봇 능력을 푼다 (서버 전용. 단서/숨은 기록용).</summary>
        public void ServerUnlock(Ability abilities)
        {
            if (!IsServer || abilities == Ability.None) return;
            m_Heard.Value |= (ushort)abilities; // 기록의 암호를 들었다. 실제로 푸는 건 수첩의 몸 화면에서
        }

        [Rpc(SendTo.Server)]
        public void RestartRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return; // 호스트만
            ServerStartChapter(Chapter);
        }

        /// <summary>숨은 기지 단말기에서 출발 (호스트만).</summary>
        [Rpc(SendTo.Server)]
        public void StartChapterRpc(int chapter, RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return; // 호스트만
            bool test = chapter == TestChapter && Application.isEditor;
            if (!test && (chapter < 1 || chapter > UnlockedChapters) && chapter != NextChapter || CurrentState != State.Lobby) return; // 열린 챕터만
            if (m_PendingStart > 0) return; // 오프닝 컷신 재생 중

            // 새 게임으로 챕터 1에 처음 들어갈 때: 오프닝 컷신을 모두 같이 보고 출발한다
            if (chapter == 1 && !SaveGame.ResumeRequested && !SaveGame.IsCutsceneSeen(CutscenePlayer.Opening))
            {
                m_PendingStart = chapter;
                m_PendingStartAt = Time.time + CutscenePlayer.RealLength(CutscenePlayer.Opening) + 8f; // 안전장치. 보통은 컷신이 끝나면 바로 출발한다
                PlayCutsceneRpc(CutscenePlayer.Opening);
                return;
            }
            ServerStartChapter(chapter);
        }

        int m_PendingStart;
        float m_PendingStartAt;

        /// <summary>모두의 화면에서 컷신 재생. 호스트가 건너뛰거나 끝나면 바로 출발한다.</summary>
        [Rpc(SendTo.Everyone)]
        void PlayCutsceneRpc(int id)
        {
            CutscenePlayer.Play(id, () => { if (IsServer) ServerFinishPendingStart(); });
        }

        [Rpc(SendTo.NotServer)]
        void StopCutsceneRpc()
        {
            CutscenePlayer.Stop();
        }

        void ServerFinishPendingStart()
        {
            if (m_PendingStart <= 0) return;
            int chapter = m_PendingStart;
            m_PendingStart = 0;
            StopCutsceneRpc();
            ServerStartChapter(chapter);
        }

        /// <summary>결과 화면에서 숨은 기지로 돌아가기 (호스트만).</summary>
        [Rpc(SendTo.Server)]
        public void ReturnToLobbyRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return; // 호스트만
            ServerResetChapterState();
            Part.ServerResetItems();
            if (CoopBots.Instance != null) CoopBots.Instance.ServerClear();
            ResetPlayersAndGuards(toLobby: true);
            m_State.Value = (byte)State.Lobby;
        }

        /// <summary>조립을 끝내도 바로 끝나지 않고, 열린 문(해치) 너머로 걸어 들어가야 끝나는 챕터인가.</summary>
        bool HasExitDoor => !(Chapter == Ch8Raid.Chapter && Ch8Raid.Instance != null) && (ChapterGate.For(Chapter) != null || (Chapter == 1 && Ch1Hatch.Instance != null)); // 챕터 8은 기지 습격에서 끝난다

        /// <summary>신규 배정으로 첫 챕터를 시작한다: 예전 진행이 섞이지 않게 비운다 (깬 챕터 기록은 남는다).</summary>
        void ServerBeginNewGame()
        {
            SaveGame.BeginNew();
            Part.ServerResetItems();
            ServerForgetBodies();
            foreach (var p in RobotPlayer.All) if (p != null) p.ServerSetBody(0);
            if (ClueDirector.Instance != null) { ClueDirector.Instance.ServerReset(); ClueDirector.Instance.ServerSetNames(""); }
            NewGameRpc();
        }

        /// <summary>모두: 이 컴퓨터에만 있는 진행(떠올린 기억, 가 본 지도)도 처음부터.</summary>
        [Rpc(SendTo.Everyone)]
        void NewGameRpc() => SaveGame.ClearPersonal();

        void ServerStartChapter(int chapter, bool teleport = true, bool keepRoutine = false)
        {
            if (SaveGame.NewGameRequested && !SaveGame.ResumeRequested) ServerBeginNewGame();
            m_Chapter.Value = (byte)(chapter == TestChapter ? TestChapter : Mathf.Clamp(chapter, 1, ChapterCount));
            ServerResetChapterState();
            // 능력은 자동으로 풀지 않는다 (사람마다 몸 화면에서 직접). 지난 챕터의 기록을 놓쳤어도
            // 그 암호는 "들은 것"으로 치고, 몸 화면에서 녹음을 다시 들을 수 있다 (기지가 없는 챕터 9~10도).
            ushort past = 0;
            if (m_Chapter.Value >= 2) past |= (ushort)Ability.Run;
            if (m_Chapter.Value >= 3) past |= (ushort)(Ability.Dash | Ability.Jump);
            if (m_Chapter.Value >= 4) past |= (ushort)Ability.SuperJump;
            if (m_Chapter.Value >= 6) past |= (ushort)Ability.Jam;
            if (m_Chapter.Value >= 7) past |= (ushort)Ability.Disguise;
            m_Heard.Value |= past; // 조용한 착지는 숨은 기록이라 직접 찾아야 한다
            ResetPlayersAndGuards(teleport: teleport, keepRoutine: keepRoutine || !teleport);
            // 이어진 공장 안에서 걸어서 넘어가면 12분 생산 주기(시계, 점호, 전수 검사, 펌웨어 업데이트)는 끊기지 않고 그대로 흐른다.
            // 사이클 횟수(실패 판정)만 이 챕터 기준으로 다시 센다.
            if ((teleport && !keepRoutine) || m_CycleEnd.Value <= GameClock.Now)
            {
                m_CycleEnd.Value = GameClock.Now + cycleSeconds;
                m_ScanDone = false;
            }
            m_CycleIndex.Value = 0;
            m_CheckpointCycle.Value = 0;
            m_SkipTutorial.Value = m_Chapter.Value > 1; // 튜토리얼은 챕터 1에만
            // 챕터 1 (새로 시작): 처음부터가 아니라, 작업대에서 자동으로 일하던 중 첫 펌웨어 업데이트 직전에 깨어난다.
            // 할당량은 깨어나기 전에 일한 만큼 이미 절반. 시계는 튜토리얼이 끝날 때까지 멈춰 있다가 곧 펌웨어 → 4분 뒤 점호
            if (m_Chapter.Value == 1 && teleport && !keepRoutine && !SaveGame.ResumeRequested)
            {
                m_CycleEnd.Value = GameClock.Now + cycleSeconds - Ch1WakeAt;
                m_ScanDone = false;
                foreach (var p in RobotPlayer.All) if (p != null && p.Suspicion != null) p.Suspicion.ServerSetQuota(p.Suspicion.Quota / 2);
                m_TutorialFirstDoneAt = -1f;
                m_TutorialStartedAt = Time.time;
            }
            if (SaveGame.ResumeRequested) ServerApplySave();
            m_State.Value = (byte)State.Playing;
            if (CoopBots.Instance != null) CoopBots.Instance.ServerSync(); // 빈자리를 AI 동료로
            ServerSnapshotStart();
            ServerSave(cleared: false); // 이 챕터의 시작 = 저장 지점
        }

        /// <summary>저장된 진행(단서, 능력, 업그레이드, 체크포인트 사이클)을 이어받는다. 부품은 처음 자리부터.</summary>
        void ServerApplySave()
        {
            SaveGame.ResumeRequested = false;
            if (!SaveGame.Exists) return;
            var d = SaveGame.Load();
            // 자리마다 푼 몸 (예전 저장은 팀 능력을 모든 자리에)
            for (int i = 0; i < 4; i++)
            {
                ushort b = d.slotBody != null && d.slotBody.Length == 4 ? (ushort)d.slotBody[i] : (ushort)(d.abilities | d.bodyOpen);
                m_SlotBody[i] |= b;
            }
            foreach (var p in RobotPlayer.All) if (p != null) p.BodyApplied = false; // 다시 입힌다
            m_Heard.Value |= (ushort)(d.heard | d.abilities | d.bodyOpen);
            if (d.chapter != Chapter) return; // 다른 챕터를 골랐다: 몸만
            m_VoiceLogHeard.Value = d.voiceLogHeard;
            if (ClueDirector.Instance != null) ClueDirector.Instance.ServerRestore(d.foundClues, (ushort)d.upgrades, d.foundClues2);
            if (ClueDirector.Instance != null && !string.IsNullOrEmpty(d.slotNames)) ClueDirector.Instance.ServerSetNames(d.slotNames);
            m_CycleIndex.Value = 0;
            m_CheckpointCycle.Value = 0;
            m_SkipTutorial.Value = true;
            // 챕터를 시작할 때의 의심 게이지 (사람 순서대로)
            if (d.startSuspicion != null)
            {
                var ids = new List<ulong>();
                foreach (var p in RobotPlayer.All) if (p != null) ids.Add(p.PlayerId);
                ids.Sort();
                for (int i = 0; i < ids.Count; i++)
                {
                    var p = FindPlayer(ids[i]);
                    if (p == null || p.Suspicion == null) continue;
                    float v = d.startSuspicion.Length == 0 ? 0f : d.startSuspicion[Mathf.Min(i, d.startSuspicion.Length - 1)];
                    float rec = d.startRecord != null && d.startRecord.Length > 0 ? d.startRecord[Mathf.Min(i, d.startRecord.Length - 1)] : 0f;
                    p.Suspicion.ServerRestore(v, rec);
                }
            }
            m_Toast = $"작업 재개 · 챕터 {Chapter} 시작 지점";
            m_ToastUntil = Time.time + 4f;
        }

        /// <summary>방장 컴퓨터에 진행을 저장한다.</summary>
        void ServerSave(bool cleared)
        {
            if (Chapter == TestChapter) return; // 시험장은 저장하지 않는다
            var d = SaveGame.Load();
            d.abilities |= m_TeamAbilities.Value;
            d.heard |= m_Heard.Value;
            d.bodyOpen |= m_BodyOpen.Value;
            if (d.slotBody == null || d.slotBody.Length != 4) d.slotBody = new int[4];
            for (int i = 0; i < 4; i++) d.slotBody[i] |= m_SlotBody[i];
            // 방장을 이어받은 친구: 자기 저장이 이 방보다 앞서 있으면 이어하기 지점은 건드리지 않는다
            bool keepOwn = HostMigration.TookOver && d.chapter > (cleared ? Chapter + 1 : Chapter);
            if (HostMigration.TookOver) for (int c = 1; c < Chapter && c <= ChapterCount; c++) d.clearedMask |= 1 << c;
            if (keepOwn) { if (cleared) d.clearedMask |= 1 << Chapter; }
            else if (cleared)
            {
                d.clearedMask |= 1 << Chapter;
                d.chapter = Mathf.Min(Chapter + 1, ChapterCount); // 다음 챕터부터 이어하기
                d.checkpointCycle = -1;
                d.voiceLogHeard = false;
            }
            else
            {
                d.chapter = Chapter;
                d.checkpointCycle = 0;
                d.voiceLogHeard |= m_VoiceLogHeard.Value;
                // 챕터 시작 때의 의심 게이지 (사람 순서대로)
                var ids = new List<ulong>();
                foreach (var p in RobotPlayer.All) if (p != null) ids.Add(p.PlayerId);
                ids.Sort();
                d.startSuspicion = new float[ids.Count];
                d.startRecord = new float[ids.Count];
                for (int i = 0; i < ids.Count; i++)
                {
                    var p = FindPlayer(ids[i]);
                    if (p == null || p.Suspicion == null) continue;
                    d.startSuspicion[i] = p.Suspicion.Value;
                    d.startRecord[i] = p.Suspicion.RecordValue;
                }
            }
            if (ClueDirector.Instance != null)
            {
                d.foundClues |= ClueDirector.Instance.FoundMask;
                d.foundClues2 |= ClueDirector.Instance.FoundMask2;
                if (!string.IsNullOrEmpty(ClueDirector.Instance.SlotNamesRaw)) d.slotNames = ClueDirector.Instance.SlotNamesRaw;
                d.upgrades |= (int)ClueDirector.Instance.Upgrades;
            }
            SaveGame.Write(d);
        }

        void ServerResetChapterState()
        {
            foreach (var part in Part.All) if (!part.IsItem) part.ServerResetToStart(); // 찾은 물건은 든 사람이 계속 갖고 있다
            m_CheckpointAt.Value = -1;
            m_TeamAbilities.Value = 0;
            if (ClueDirector.Instance != null) ClueDirector.Instance.ServerResetChapter(Chapter);
            if (Ch5Control.Instance != null) Ch5Control.Instance.ServerReset();
            if (Ch6Control.Instance != null) Ch6Control.Instance.ServerReset();
            if (Ch7Control.Instance != null) Ch7Control.Instance.ServerReset();
            if (Ch8Control.Instance != null) Ch8Control.Instance.ServerReset();
            if (Ch9Control.Instance != null) Ch9Control.Instance.ServerReset();
            if (Ch10Control.Instance != null) Ch10Control.Instance.ServerReset();
            JamField.Clear();

            m_Delivered.Value = 0;
            m_Assembly.Value = 0f;
            m_HatchOpen.Value = false;
            m_GateKeyUsed.Value = false;
            m_VoiceLogStart.Value = -1;
            m_VoiceLogHeard.Value = false;
        }

        /// <summary>HUD 상단에 띄울 현재 목표.</summary>
        public string GetObjectiveText()
        {
            switch (CurrentState)
            {
                case State.Assembling:
                    if (Chapter == 10) return $"U-01이 깨어났어요. 곁에 서서 마지막 방송을 지켜 주세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)";
                    if (Chapter == 9) return $"깨움 장치를 소켓에 꽂았어요! 제어실 안에서 방송 준비를 버티세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)";
                    if (Chapter == 8 && connectedChapters >= 8) return m_HatchOpen.Value ? "기지가 들켰어요! 동쪽 벽 배관 뒤 숨은 구멍(승강 발판)으로 달아나세요" : $"부품을 기지로 가져왔어요! 깨움 장치 곁에 서서 완성될 때까지 버티세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)";
                    if (Chapter == 8) return $"랙 부품을 다 챙겼어요! 빨간 케이블 샤프트 안에 서서 버티세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)";
                    if (Chapter == 7) return $"설계도를 챙겼어요! U-01 정비 승강기 안에 서서 버티세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)";
                    if (Chapter == 6 && m_HatchOpen.Value && ChapterGate.For(6) != null) return "차단문이 열렸어요! 안으로 들어가 연구실 문 앞에 서세요";
                    if (Chapter == 7 && m_HatchOpen.Value && ChapterGate.For(7) != null) return "승강기가 움직일 준비가 됐어요. 승강기 안에 그대로 서 있으세요";
                    if (Chapter == 6) return connectedChapters >= 6 ? $"차단문이 릴의 목소리를 듣고 있어요. 문 앞에 서서 버티세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)" : $"음성 원본 릴을 챙겼어요! 비상계단 아래 출구에 서서 버티세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)";
                    if (Chapter == 5 && ChapterGate.For(5) != null)
                        return m_HatchOpen.Value ? "관리동 연결문이 열렸어요! 1층 물류동 복도 동쪽 끝 검문소 로비로 들어가세요"
                                                 : $"부품을 다 모았어요! 관리동 연결문 앞 화물 인계대 위에 서서 버티세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)";
                    if (Chapter == 5) return $"부품을 챙겼어요! 기록 보관소 쪽 뒷문 승강기 안에 서서 출발을 기다리세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)";
                    if (Chapter == 4 && ChapterGate.For(4) != null)
                        return m_HatchOpen.Value ? "적재 완료! 3층 오르도 관제실 문이 열렸어요. 물류동 계단으로 올라가 관제실에 들어가세요"
                                                 : $"부품을 다 실었어요! 화물 적재대 위에 서서 버티세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)";
                    if (Chapter == 4) return $"부품을 다 실었어요! 동쪽 화물 승강기 안에 서서 출발을 기다리세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)";
                    if (Chapter == 3 && ChapterGate.For(3) != null)
                        return m_HatchOpen.Value ? "배관 통로 잠금이 풀렸어요! 지하 1층 냉각수 처리장 동쪽 배관 통로로 숨은 기지에 내려가세요"
                                                 : $"부품을 다 모았어요! 비상 통로 해제 장치 위에 서서 버티세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)";
                    if (Chapter == 3) return $"부품을 다 모았어요! 비상 승강기 안에 서서 숨은 기지로 내려가세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)";
                    if (Chapter == 2) return $"부품을 다 실었어요! 보관실 화물 적재대 위에 서서 출발을 기다리세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)";
                    if (m_HatchOpen.Value && ChapterGate.For(1) != null && ChapterGate.For(1).NeedsKey)
                        return m_GateKeyUsed.Value ? "계단실 문이 열렸어요! 계단실 안으로 들어가세요"
                                                   : "출입 해킹기 완성! 1층 복도 서쪽 끝 계단실 문 옆 카드 리더에 가서 F로 꽂으세요";
                    if (m_HatchOpen.Value) return ChapterGate.For(1) != null
                        ? "탈출 장치가 계단실 문을 열었어요! 1층 복도 서쪽 끝 계단실로 들어가세요"
                        : "탈출 장치가 바닥 정비 해치의 잠금을 풀었어요! 정비실 서쪽 바닥의 열린 해치로 내려가세요";
                    return $"부품이 다 모였어요! {(ChapterGate.For(1) != null ? "보급실" : "정비실")} 조립대 안에 서서 {(ChapterGate.For(1) != null ? "출입 해킹기" : "탈출 장치")}를 조립하세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)\n조립 중에는 감시 AI가 예민해져요.";
                case State.Escaped:
                    if (Chapter == 10) return "열쇠 목소리가 공장을 덮었다. 챕터 10 클리어\n<color=#ffd36b>엔딩</color> · 사람들이 하나둘 고개를 든다...";
                    if (Chapter == 9) return "방송 준비 완료! 챕터 9 클리어\n이제 열쇠 목소리를 공장 전체에 틀 차례다...";
                    if (Chapter == 8 && connectedChapters >= 8) return "옥상으로 나왔다! 챕터 8 클리어 · 저장됨\n깨움 장치의 마지막 부품을 손에 넣었다. 이제 방송탑으로...";
                    if (Chapter == 8) return "케이블 샤프트를 타고 위로! 챕터 8 클리어\n깨움 장치의 마지막 부품을 손에 넣었다. 이제 방송탑으로...";
                    if (Chapter == 7) return "U-01 정비 승강기 출발! 챕터 7 클리어\n<color=#ff7766>2막 완료</color> · 오르도가 사람 사냥을 시작했다...";
                    if (Chapter == 6) return connectedChapters >= 6 ? "차단문이 열렸어요! 챕터 6 클리어\n음성 원본 릴: 한서진의 목소리가 담겨 있다. 봉인된 연구실 문을 열 열쇠다" : "비상계단으로 탈출! 챕터 6 클리어\n음성 원본 릴: 한서진의 목소리가 담겨 있다. 봉인된 연구실 문을 열 열쇠다";
                    if (Chapter == 5 && ChapterGate.For(5) != null) return "관리동에 들어왔다! 챕터 5 클리어 · 저장됨\n오르도의 관제 기록에 \"U-01 정비 요청\"이 계속 찍혀 있었다...";
                    if (Chapter == 5) return "뒷문 승강기 출발! 챕터 5 클리어\n오르도의 관제 기록에 \"U-01 정비 요청\"이 계속 찍혀 있었다...";
                    if (Chapter == 4 && ChapterGate.For(4) != null) return "오르도 관제실에 들어왔다! 챕터 4 클리어 · 저장됨\n연구 자료 상자 R-7은 세뇌실을 거쳐 갔다...";
                    if (Chapter == 4) return "화물 승강기 출발! 챕터 4 클리어\n연구 자료 상자 R-7은 세뇌실을 거쳐 갔다...";
                    if (Chapter == 3 && ChapterGate.For(3) != null) return "배관 통로를 지나 숨은 기지로! 챕터 3 클리어 · 저장됨\n<color=#ffd36b>1막 완료</color> · 오르도가 \"이상 개체\"를 찾기 시작했다...";
                    if (Chapter == 3) return "숨은 기지로 내려가는 승강기 출발! 챕터 3 클리어\n<color=#ffd36b>1막 완료</color> · 오르도가 \"이상 개체\"를 찾기 시작했다...";
                    if (Chapter == 1 && ChapterGate.For(1) != null) return "계단실 문이 열렸다! 챕터 1 클리어 · 저장됨\n계단을 따라 3층 부품 보관실로 올라가자...";
                    return Chapter == 2 ? "화물 승강기 출발! 챕터 2 클리어" : "정비 해치를 타고 아래로! 챕터 1 클리어\n해치 아래 통로는 부품 보관실로 이어진다...";
                case State.Failed:
                    return "전수 검사가 시작됐어요. 탈출 실패...";
                default:
                    string s;
                    if (Chapter == 10)
                    {
                        var c10 = Ch10Control.Instance;
                        if (c10 != null && c10.BroadcastDone)
                            s = connectedChapters >= 10 ? "방송 완료! 관제실 서쪽에 온 U-01에게 다가가 톡톡톡(K)으로 두드리세요" : "방송 완료! 제어실 서쪽 문 앞의 U-01에게 다가가 톡톡톡(K)으로 두드리세요";
                        else
                        {
                            s = $"열쇠 목소리 방송 {Mathf.RoundToInt((c10 != null ? c10.Progress : 0f) * 100f)}% · {(connectedChapters >= 10 ? "방송 콘솔 곁을 지키세요" : "제어실을 지키세요")}";
                            if (c10 != null && c10.RelaysDown > 0) s += $"\n<color=#ff7766>중계기 {c10.RelaysDown}개가 꺼졌어요!</color> {(connectedChapters >= 10 ? "관제실 가장자리 중계기" : "지붕 중계기")}로 가서 F로 다시 켜세요 (꺼져 있으면 방송이 멈춰요)";
                            else s += connectedChapters >= 10 ? "\n오르도가 중계기 3개(서·동·남)를 하나씩 끌 거예요. 콘솔 곁에 한 명은 남고, 꺼지면 바로 다시 켜세요" : "\n오르도가 지붕 중계기 3개를 하나씩 끌 거예요. 꺼지면 바로 다시 켜세요";
                        }
                        s += "\n<color=#ff7766>오르도의 총공격</color> · 동료 목소리도 흉내 내요. 톡톡톡(K)으로 확인";
                    }
                    else if (Chapter == 9)
                    {
                        var c9 = Ch9Control.Instance;
                        s = $"깨움 장치를 방송탑 꼭대기 제어실 소켓으로 ({m_Delivered.Value}/{RequiredParts})";
                        bool world9 = connectedChapters >= 9;
                        if (c9 != null && !c9.LiftUnlocked) s += world9 ? $"\n탑 6·12·18 m 층 콘솔을 거의 동시에 켜면 탑 승강기가 풀려요 ({c9.ConsolesLit}/3)" : $"\n탑 1·2·3층 콘솔을 거의 동시에 켜면 화물 승강기가 풀려요 ({c9.ConsolesLit}/3)";
                        else s += world9 ? "\n탑 승강기 안에 3초 서 있으면 꼭대기로 올라가요. 장치는 둘이 들어야 빨라요" : "\n화물 승강기 안에 3초 서 있으면 꼭대기로 올라가요. 장치는 둘이 들어야 빨라요";
                        s += Ch9Control.DronesAway ? (world9 ? "\n<color=#7fd8ff>드론 출격 중!</color> 지금 격납고를 지나 탑으로" : "\n<color=#7fd8ff>드론 출격 중!</color> 지금 마당을 건너요") : "\n드론이 모두 출격하는 40초를 노리세요 (격납고 시간표)";
                    }
                    else if (Chapter == 8)
                    {
                        bool world8 = connectedChapters >= 8;
                        s = world8 ? $"정비 터널을 따라 서쪽 서버실로. 랙에서 부품 3개를 꺼내 동쪽 정비 터널의 승강 발판으로 비밀기지의 깨움 장치까지 가져가세요 ({m_Delivered.Value}/{RequiredParts})"
                                   : $"서버실 랙에서 깨움 장치의 마지막 부품을 꺼내 빨간 케이블 샤프트로 ({m_Delivered.Value}/{RequiredParts})";
                        s += Ch8Control.RacksCooling ? "\n<color=#7fd8ff>랙 냉각 중!</color> 지금 부품을 꺼낼 수 있어요" : "\n랙은 냉각 주기(파란 불) 중에만 열려요";
                        if (!world8) s += "\n내려가는 길: 불량품 슈트(빠르지만 한 번에 떨어짐) · U-01 정비 통로(운반 교대·충전 시간) · 냉각수 배관(슈퍼점프)";
                        s += "\n<color=#ff7766>오르도가 목소리를 흉내 내요.</color> 톡톡톡(K)으로 확인";
                    }
                    else if (Chapter == 7)
                    {
                        var c7 = Ch7Control.Instance;
                        bool twist = Ch7Control.TwistDone;
                        s = twist ? $"안전장치 설계도를 들고 U-01 정비 승강기로 ({m_Delivered.Value}/{RequiredParts})"
                                  : "봉인된 연구실 문 앞에 서서 음성 원본 릴로 인증하세요 (아무에게도 안 보일 때 3초)";
                        if (!twist && c7 != null) s += $"\n연구실 안 케이블 3개를 꽂아 깜빡이는 모니터를 살리세요 ({c7.CablesDone}/3)";
                        if (twist) s += "\n<color=#ff7766>오르도가 목소리를 흉내 내며 사냥해요.</color> 동료 목소리도 믿지 마세요. 톡톡톡(K)으로 확인";
                    }
                    else if (Chapter == 6)
                    {
                        bool world6 = connectedChapters >= 6;
                        s = world6 ? $"보관소 중앙 금고의 음성 원본 릴을 훔쳐 3층 연구실 복도 차단문까지 가져가세요 (물류동 계단) ({m_Delivered.Value}/{RequiredParts})"
                                   : $"보관소 중앙 금고의 음성 원본 릴을 훔쳐 비상계단으로 나가세요 ({m_Delivered.Value}/{RequiredParts})";
                        if (!m_VoiceLogHeard.Value) s += "\n검문소 경비 부스 서랍에 한서진의 기록 #6이 있어요 (스캔 위장)";
                        else s += "\nX: 스캔 위장. 8초 동안 검문소와 전수 검사를 정상 유닛처럼 통과해요";
                        s += "\n검문소는 기록 운반 시간(운반 교대)에만 지나갈 수 있어요";
                        if (Ch6Control.Alarm) s += world6 ? "\n<color=#ff7766>경보 중!</color> 검문소를 빠져나가 물류동 계단으로 3층까지" : "\n<color=#ff7766>경보 중!</color> 상층 동쪽 비상구로";
                    }
                    else if (Chapter == 5)
                    {
                        var c5 = Ch5Control.Instance;
                        bool world5 = connectedChapters >= 5;
                        s = world5 ? $"부품을 훔쳐 1층 물류동 복도 동쪽 끝 관리동 연결문 앞으로 옮기세요 ({m_Delivered.Value}/{RequiredParts})"
                                   : $"부품을 훔쳐 뒷문 승강기로 옮기세요 ({m_Delivered.Value}/{RequiredParts})";
                        if (c5 != null && c5.RescuePending)
                            s += world5 ? "\n<color=#ff8a6b>동료가 지하 2층 세뇌실로 끌려갔어요!</color> 수용소 북쪽 문 스캔 게이트 암호를 알아내 들어가서, 레버 두 개를 동시에 당기세요"
                                        : "\n<color=#ff8a6b>동료가 세뇌실로 끌려갔어요!</color> 스캔 게이트 암호를 알아내 들어가서, 레버 두 개를 동시에 당기세요";
                        if (world5) s += "\n생산동 계단이 지하 2층까지 열려 있어요";
                        if (!m_VoiceLogHeard.Value) s += world5 ? "\n관제실 동쪽 모니터 앞 책상 아래에 한서진의 기록 #5가 있어요 (통신 방해)" : "\n3층 오르도 관제실 콘솔 아래에 한서진의 기록 #5가 있어요 (통신 방해)";
                        else s += "\nG: 통신 방해. 10 m 안의 카메라와 녹음이 몇 초 끊겨요 (경비 로봇 눈은 못 막아요)";
                        s += world5 ? "\n관리동 출입 카드는 관제실 북동쪽 책상 서랍에 있어요" : "\n뒷문은 2층 관제실의 출입 카드가 있어야 열려요";
                    }
                    else if (Chapter == 4)
                    {
                        s = connectedChapters >= 4
                            ? $"1층 복도 동쪽 끝 마당을 건너 물류 창고에서 부품을 훔쳐 동쪽 화물 적재대로 옮기세요 ({m_Delivered.Value}/{RequiredParts})"
                            : $"부품을 훔쳐 창고 동쪽 화물 승강기로 옮기세요 ({m_Delivered.Value}/{RequiredParts})";
                        s += "\n마당은 탐조등이 엇갈리는 틈에 (펌웨어 업데이트 땐 탐조등도 멈춰요)";
                        s += "\n하역장 셔터는 운반 교대·충전 시간에만 열려요. 유리 다리는 빠르지만 다 보여요";
                    }
                    else if (Chapter == 3)
                    {
                        bool world3 = connectedChapters >= 3;
                        s = world3 ? $"2층 감독관 캣워크에서 부품을 훔쳐 남동쪽 비상 통로 해제 장치로 옮기세요 ({m_Delivered.Value}/{RequiredParts})"
                                   : $"부품을 훔쳐 홀 남동쪽 비상 승강기로 옮기세요 ({m_Delivered.Value}/{RequiredParts})";
                        if (!m_VoiceLogHeard.Value) s += world3 ? "\n캣워크 서쪽 벽 작은 문 안에 한서진의 기록 #3-B가 있어요 (슈퍼점프)" : "\n캣워크 서쪽 끝 사다리 위에 한서진의 기록 #3-B가 있어요 (슈퍼점프)";
                        else s += world3 ? "\n동쪽 벽 높은 선반은 카메라가 못 봐요. 달리다가 Shift + Space" : "\n천장 길은 카메라가 못 봐요. 캣워크에서 Shift + Space로 올라가요";
                    }
                    else if (Chapter == 2)
                    {
                        s = connectedChapters >= 2
                            ? $"계단으로 3층 부품 보관실에 올라가 부품을 훔쳐 화물 적재대에 실으세요 ({m_Delivered.Value}/{RequiredParts})\n정밀 노즐은 2층 도장 부스에 있어요"
                            : $"부품을 훔쳐 도장 부스 끝 화물 승강기에 실으세요 ({m_Delivered.Value}/{RequiredParts})";
                        if (!m_VoiceLogHeard.Value) s += "\n보관실 안쪽 선반 사이에 한서진의 음성 기록 #3이 있어요 (높이 뛰기)";
                        else s += "\n도장 안개가 뿜어질 때는 카메라가 앞을 못 봐요";
                        s += CoopControl.ObjectiveExtra(2);
                    }
                    else
                    {
                        bool world = connectedChapters >= 1;
                        s = $"부품을 훔쳐 {(world ? "보급실" : "정비실")} 조립대로 옮기세요 ({m_Delivered.Value}/{RequiredParts})";
                        if (!m_VoiceLogHeard.Value) s += $"\n{(world ? "보급실" : "정비실")} 어딘가에 한서진의 음성 기록이 있어요 (들으면 로봇 능력이 풀려요)";
                        s += CoopControl.ObjectiveExtra(1);
                    }
                    if (Chapter >= 3) s += CoopControl.ObjectiveExtra(Chapter);
                    s += WorkAssignment.ObjectiveLine;
                    var clues = ClueDirector.Instance;
                    if (clues != null && clues.Total > 0) s += $"\n단서 {clues.FoundCount}/{clues.Total}";
                    return s;
            }
        }
    }
}
