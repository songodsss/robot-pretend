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

        public enum State : byte { Playing, Assembling, Escaped, Failed }

        [Header("챕터 1 설정")]
        public string chapterTitle = "챕터 1 · 깨어남";
        [Tooltip("생산 사이클 길이 (초). 끝나면 전수 검사가 시작된다.")]
        public float cycleSeconds = 600f;
        [Tooltip("탈출에 필요한 부품 수")]
        public int requiredParts = 3;
        [Tooltip("부품이 다 모인 뒤 조립에 걸리는 시간 (초)")]
        public float assemblySeconds = 25f;

        readonly NetworkVariable<byte> m_State = new NetworkVariable<byte>((byte)State.Playing,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<double> m_CycleEnd = new NetworkVariable<double>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<int> m_Delivered = new NetworkVariable<int>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<float> m_Assembly = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<double> m_VoiceLogStart = new NetworkVariable<double>(-1,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<bool> m_VoiceLogHeard = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        public State CurrentState => (State)m_State.Value;
        public bool IsPlaying => IsSpawned && (CurrentState == State.Playing || CurrentState == State.Assembling);
        public bool IsAssembling => IsSpawned && CurrentState == State.Assembling;
        public int Delivered => m_Delivered.Value;
        public float Assembly01 => m_Assembly.Value;
        public float SecondsLeft => Mathf.Max(0f, (float)(m_CycleEnd.Value - GameClock.Now));
        public bool VoiceLogHeard => m_VoiceLogHeard.Value;

        void Awake()
        {
            Instance = this;
        }

        public override void OnNetworkSpawn()
        {
            if (IsServer) m_CycleEnd.Value = GameClock.Now + cycleSeconds;
        }

        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            if (!IsPlaying) return;

            if (GameClock.Now >= m_CycleEnd.Value)
            {
                // 전수 검사 시작: 탈출하지 못했다
                m_State.Value = (byte)State.Failed;
                return;
            }

            if (CurrentState == State.Playing && m_Delivered.Value >= requiredParts)
                m_State.Value = (byte)State.Assembling;

            if (CurrentState == State.Assembling)
            {
                var exit = ExitZone.Instance;
                bool someoneInside = false;
                foreach (var p in RobotPlayer.All)
                {
                    if (p.Suspicion != null && p.Suspicion.IsDetained) continue;
                    if (exit != null && exit.Contains(p.transform.position)) { someoneInside = true; break; }
                }
                if (someoneInside)
                {
                    m_Assembly.Value = Mathf.Min(1f, m_Assembly.Value + Time.deltaTime / Mathf.Max(1f, assemblySeconds));
                    if (m_Assembly.Value >= 1f) m_State.Value = (byte)State.Escaped;
                }
            }
        }

        public void ServerOnPartDelivered(Part part)
        {
            if (!IsServer) return;
            m_Delivered.Value = Part.CountDelivered();
        }

        // ---------------- 음성 기록 ----------------

        [Rpc(SendTo.Server)]
        public void PlayVoiceLogRpc()
        {
            if (IsVoiceLogPlaying()) return;
            m_VoiceLogStart.Value = GameClock.Now;
            m_VoiceLogHeard.Value = true;
        }

        bool IsVoiceLogPlaying() => GetVoiceLogLine() != null;

        /// <summary>지금 화면에 띄울 자막. 재생 중이 아니면 null.</summary>
        public string GetVoiceLogLine()
        {
            var log = VoiceLog.First;
            if (log == null || m_VoiceLogStart.Value < 0 || log.lines == null) return null;
            double t = GameClock.Now - m_VoiceLogStart.Value;
            int index = (int)(t / Mathf.Max(0.5f, log.secondsPerLine));
            if (t < 0 || index >= log.lines.Length) return null;
            return log.lines[index];
        }

        // ---------------- 재시작 ----------------

        [Rpc(SendTo.Server)]
        public void RestartRpc(RpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return; // 호스트만
            foreach (var part in Part.All) part.ServerResetToStart();
            Part.ServerRefreshCarryStates();
            foreach (var p in RobotPlayer.All)
            {
                if (p.Suspicion != null) p.Suspicion.ServerResetAll();
                var spawn = SpawnPoint.Get((int)p.OwnerClientId);
                if (spawn != null) p.TeleportRpc(spawn.position, spawn.eulerAngles.y);
                p.RefillBatteryRpc();
            }
            if (GuardRobot.Instance != null) GuardRobot.Instance.ServerReset();
            if (FirmwareUpdate.Instance != null) FirmwareUpdate.Instance.ServerReset();

            m_Delivered.Value = 0;
            m_Assembly.Value = 0f;
            m_VoiceLogStart.Value = -1;
            m_VoiceLogHeard.Value = false;
            m_CycleEnd.Value = GameClock.Now + cycleSeconds;
            m_State.Value = (byte)State.Playing;
        }

        /// <summary>HUD 상단에 띄울 현재 목표.</summary>
        public string GetObjectiveText()
        {
            switch (CurrentState)
            {
                case State.Assembling:
                    return $"부품이 다 모였어요! 정비실 조립대 안에 서서 탈출 장치를 조립하세요 ({Mathf.RoundToInt(m_Assembly.Value * 100f)}%)\n조립 중에는 감시 AI가 예민해져요.";
                case State.Escaped:
                    return "탈출 장치 조립 완료! 챕터 1 클리어";
                case State.Failed:
                    return "전수 검사가 시작됐어요. 탈출 실패...";
                default:
                    string s = $"부품을 훔쳐 정비실 조립대로 옮기세요 ({m_Delivered.Value}/{requiredParts})";
                    if (!m_VoiceLogHeard.Value) s += "\n정비실 어딘가에 음성 기록이 있어요";
                    return s;
            }
        }
    }
}
