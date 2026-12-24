using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 펌웨어 업데이트 이벤트.
    /// 경고음 → 모든 로봇이 몇 초간 그 자리에 멈춘다 → 끝나면 경비 로봇이 한 바퀴 순찰한다.
    /// 멈춰 있는 동안 움직이면 의심 게이지가 크게 오른다 (SuspicionMeter 참고).
    /// </summary>
    public class FirmwareUpdate : NetworkBehaviour
    {
        public static FirmwareUpdate Instance { get; private set; }

        public enum Phase : byte { Idle, Warning, Frozen }

        [Header("시간 (초)")]
        [Tooltip("첫 업데이트까지 (오프닝 튜토리얼 시간을 넉넉히 둔다)")]
        public float firstDelay = 120f;
        public float minInterval = 55f;
        public float maxInterval = 90f;
        public float warningSeconds = 3f;
        public float frozenSeconds = 8f;
        [Tooltip("켜면 12분 시간표(WorkSchedule의 펌웨어 칸)에 맞춰 업데이트한다. 끄면 예전처럼 무작위 간격.")]
        public bool followSchedule = true;
        int m_FiredMask;
        int m_FiredCycle = -1;

        readonly NetworkVariable<byte> m_Phase = new NetworkVariable<byte>((byte)Phase.Idle,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<double> m_PhaseStart = new NetworkVariable<double>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<double> m_PhaseEnd = new NetworkVariable<double>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        double m_NextUpdateAt;
        AudioSource m_Audio;
        AudioClip m_WarningClip;
        AudioClip m_FreezeClip;

        public Phase CurrentPhase => (Phase)m_Phase.Value;
        public bool IsWarning => IsSpawned && CurrentPhase == Phase.Warning;
        public bool IsFrozen => IsSpawned && CurrentPhase == Phase.Frozen;
        public float FrozenElapsed => (float)(GameClock.Now - m_PhaseStart.Value);
        public float SecondsLeftInPhase => Mathf.Max(0f, (float)(m_PhaseEnd.Value - GameClock.Now));
        /// <summary>다음 업데이트까지 남은 시간 (서버에서만 정확).</summary>
        public float SecondsUntilNext => Mathf.Max(0f, (float)(m_NextUpdateAt - GameClock.Now));

        void Awake()
        {
            Instance = this;
            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 0f;
            m_WarningClip = ToneUtil.Beeps(880f, 3, 0.18f, 0.12f);
            m_FreezeClip = ToneUtil.Sweep(420f, 140f, 0.9f);
        }

        public override void OnNetworkSpawn()
        {
            m_Phase.OnValueChanged += OnPhaseChanged;
            if (IsServer) m_NextUpdateAt = GameClock.Now + firstDelay;
        }

        public override void OnNetworkDespawn()
        {
            m_Phase.OnValueChanged -= OnPhaseChanged;
        }

        void OnPhaseChanged(byte previous, byte current)
        {
            if (m_Audio == null) return;
            if (current == (byte)Phase.Warning) m_Audio.PlayOneShot(m_WarningClip, AudioMix.Key(0.6f));
            else if (current == (byte)Phase.Frozen) m_Audio.PlayOneShot(m_FreezeClip, AudioMix.Key(0.7f));
        }

        void Update()
        {
            if (!IsSpawned || !IsServer) return;
            var director = ChapterDirector.Instance;
            if (director != null && !director.IsPlaying)
            {
                if (CurrentPhase != Phase.Idle) SetPhase(Phase.Idle, 0f);
                return;
            }

            // 방장을 이어받았다: 이번 사이클에 이미 한 업데이트를 또 하지 않는다
            if (HostMigration.KeepProgress && director != null)
            {
                m_FiredCycle = director.CycleIndex;
                m_FiredMask = 0;
                for (int w = 0; w < 2; w++)
                    if (director.CycleElapsed >= WorkSchedule.FirmwareSecond(w, director.CycleIndex) - warningSeconds) m_FiredMask |= 1 << w;
            }

            double now = GameClock.Now;
            switch (CurrentPhase)
            {
                case Phase.Idle:
                    if (followSchedule && director != null)
                    {
                        if (director.CycleIndex != m_FiredCycle) { m_FiredCycle = director.CycleIndex; m_FiredMask = 0; }
                        for (int w = 0; w < 2; w++)
                        {
                            if ((m_FiredMask & (1 << w)) != 0) continue;
                            float at = WorkSchedule.FirmwareSecond(w, director.CycleIndex) - warningSeconds;
                            if (director.CycleElapsed >= at && director.CycleElapsed < at + 20f)
                            {
                                m_FiredMask |= 1 << w;
                                SetPhase(Phase.Warning, warningSeconds);
                                break;
                            }
                        }
                    }
                    else if (now >= m_NextUpdateAt) SetPhase(Phase.Warning, warningSeconds);
                    break;
                case Phase.Warning:
                    if (now >= m_PhaseEnd.Value) SetPhase(Phase.Frozen, frozenSeconds);
                    break;
                case Phase.Frozen:
                    if (now >= m_PhaseEnd.Value)
                    {
                        SetPhase(Phase.Idle, 0f);
                        m_NextUpdateAt = now + Random.Range(minInterval, maxInterval);
                        if (GuardRobot.Instance != null) GuardRobot.Instance.ServerStartPatrolLap();
                    }
                    break;
            }
        }

        void SetPhase(Phase p, float duration)
        {
            double now = GameClock.Now;
            m_PhaseStart.Value = now;
            m_PhaseEnd.Value = now + duration;
            m_Phase.Value = (byte)p;
        }

        /// <summary>재시작용.</summary>
        public void ServerReset()
        {
            if (!IsServer) return;
            SetPhase(Phase.Idle, 0f);
            m_NextUpdateAt = GameClock.Now + firstDelay;
            m_FiredMask = 0;
            m_FiredCycle = -1;
        }
    }
}
