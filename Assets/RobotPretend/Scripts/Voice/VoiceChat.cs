using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 근접 음성채팅. 플레이어 로봇마다 하나씩 붙는다.
    ///
    /// - 내 로봇: 마이크 소리를 20ms씩 잘라 압축해서 다른 사람에게 보낸다.
    ///   기본은 V를 누르고 있을 때만 말하기(푸시 투 토크). Inspector에서 항상 켜기로 바꿀 수 있다.
    /// - 남의 로봇: 받은 소리를 그 로봇의 머리 위치에서 3D로 튼다. 멀어질수록 작아진다 (16 m에서 안 들림).
    /// - 모든 목소리에 약한 기계음 필터가 씌워진다.
    /// - 들은 말은 오르도의 녹음 재생용으로 메모리에만 잠깐 보관된다 (VoiceMemory).
    /// - 말하는 동안 카메라에 보이면 불량 의심이 오른다 (목소리가 클수록 더).
    /// </summary>
    [RequireComponent(typeof(RobotPlayer))]
    public class VoiceChat : NetworkBehaviour
    {
        const int Rate = VoiceMemory.SampleRate;
        const int FrameSamples = 320; // 20ms

        [Header("말하기")]
        [Tooltip("켜면 V를 누를 때만 전송. 끄면 목소리가 감지될 때 자동 전송")]
        public bool pushToTalk = true;
        [Tooltip("이 크기보다 작은 소리는 말로 치지 않는다 (잡음 차단)")]
        [Range(0f, 0.2f)] public float voiceGate = 0.02f;
        [Tooltip("마이크 음량 배율")]
        public float micGain = 1.5f;

        [Header("듣기 (근접)")]
        public float hearMinDistance = 1.5f;
        public float hearMaxDistance = 16f;
        [Range(0f, 1f)] public float voiceVolume = 1f;

        // ---- 보내는 쪽 ----
        string m_Device;
        AudioClip m_MicClip;
        bool m_Mine; // 이 컴퓨터 사람의 로봇인가 (마이크를 켠 로봇)
        int m_MicReadPos;
        readonly List<float> m_Pending = new List<float>(FrameSamples * 4);
        readonly float[] m_Frame = new float[FrameSamples];
        float m_Loudness;
        bool m_WasSending;
        float m_SilentSeconds;

        // ---- 받는 쪽 ----
        AudioSource m_Source;
        readonly object m_Lock = new object();
        float[] m_Ring;
        int m_RingWrite, m_RingRead, m_RingCount;
        bool m_Primed;
        readonly RobotVoiceFilter m_Filter = new RobotVoiceFilter();
        readonly float[] m_Decode = new float[FrameSamples];
        float m_LastReceiveTime = -10f;

        RobotPlayer m_Player;

        /// <summary>지금 말하고 있는가 (내 로봇: 전송 중이고 소리가 남 / 남의 로봇: 방금 소리를 받음).</summary>
        public bool IsSpeaking => IsOwner ? m_WasSending && m_Loudness > voiceGate : Time.time - m_LastReceiveTime < 0.25f;
        /// <summary>목소리 크기 0~1 (불량 의심 계산용).</summary>
        public float Loudness01 => Mathf.Clamp01(m_Loudness * 6f);
        /// <summary>마이크를 찾았는가.</summary>
        public bool HasMicrophone => m_MicClip != null;
        public string MicrophoneName => m_Device;

        // ---- 마이크 고르기 (이 컴퓨터에 저장) ----
        const string PrefDevice = "mic_device";
        static string[] s_Devices;
        static float s_DevicesAt = -99f;

        static string[] Devices
        {
            get
            {
                if (s_Devices == null || Time.unscaledTime - s_DevicesAt > 2f)
                {
                    s_Devices = Microphone.devices ?? new string[0];
                    s_DevicesAt = Time.unscaledTime;
                }
                return s_Devices;
            }
        }

        /// <summary>쓸 마이크 이름. 고른 것이 뽑혔거나 고른 적이 없으면 첫 번째, 하나도 없으면 null.</summary>
        public static string CurrentDevice
        {
            get
            {
                var all = Devices;
                if (all.Length == 0) return null;
                string saved = PlayerPrefs.GetString(PrefDevice, "");
                return System.Array.IndexOf(all, saved) >= 0 ? saved : all[0];
            }
        }

        /// <summary>다음 마이크로 바꾼다. 게임 중이면 바로 그 마이크로 듣는다.</summary>
        public static void NextDevice()
        {
            s_DevicesAt = -99f; // 방금 꽂은 마이크도 나오게
            var all = Devices;
            if (all.Length == 0) return;
            int i = System.Array.IndexOf(all, CurrentDevice);
            PlayerPrefs.SetString(PrefDevice, all[(i + 1) % all.Length]);
            PlayerPrefs.Save();
            var me = RobotPlayer.Local;
            var voice = me != null ? me.GetComponent<VoiceChat>() : null;
            if (voice != null && voice.m_Mine) voice.RestartMicrophone();
        }

        void RestartMicrophone()
        {
            if (m_MicClip != null) { Microphone.End(m_Device); m_MicClip = null; }
            m_Pending.Clear();
            StartMicrophone();
        }

        void Awake()
        {
            m_Player = GetComponent<RobotPlayer>();
        }

        public override void OnNetworkSpawn()
        {
            // AI 동료는 서버 것이라 IsOwner지만 마이크를 켜면 안 된다 (방장 마이크와 같은 장치라 서로 끊는다).
            // 대신 듣기를 준비해 둔다: 나간 친구가 돌아와 이 로봇을 이어받으면 바로 들린다
            if (IsOwner && !m_Player.IsBot) StartMicrophone();
            else SetupPlayback();
        }

        public override void OnNetworkDespawn()
        {
            if (!m_Mine) return; // AI 동료나 남의 로봇이 사라질 때는 내 마이크와 녹음 기억을 건드리지 않는다
            m_Mine = false;
            if (m_MicClip != null) { Microphone.End(m_Device); m_MicClip = null; }
            VoiceMemory.Clear(); // 접속이 끝나면 녹음 기억을 지운다
        }

        // =====================================================================
        // 보내기 (내 로봇)
        // =====================================================================

        /// <summary>돌아와서 예전 로봇을 넘겨받았을 때: 내 마이크를 켠다.</summary>
        public void OwnerReturned() { if (IsOwner && m_MicClip == null) StartMicrophone(); }

        void StartMicrophone()
        {
            m_Mine = true;
            if (Microphone.devices == null || Microphone.devices.Length == 0)
            {
                Debug.Log("[RobotPretend] 마이크가 없어요. 음성채팅 없이 진행합니다 (V 키는 '말하는 척'으로 동작).");
                return;
            }
            m_Device = CurrentDevice;
            m_MicClip = Microphone.Start(m_Device, true, 1, Rate);
            m_MicReadPos = 0;
        }

        void Update()
        {
            if (!IsSpawned) return;
            if (IsOwner) UpdateCapture();
            else if (m_Source != null) m_Source.volume = voiceVolume * AudioMix.Voice; // 게임 중에 목소리 크기를 바꿔도 바로
        }

        void UpdateCapture()
        {
            bool allowed = m_Player.Can(Ability.Talk) && !m_Player.IsBrainwashed && (PlayerCamera.Instance == null || PlayerCamera.Instance.InputEnabled); // 재세뇌되면 말 못 함
            bool keyHeld = allowed && GameInput.TalkHeld;
            if (m_MicClip == null)
            {
                // 마이크가 없으면 V 키를 누르는 동안 "말하는 중"으로만 처리
                m_WasSending = keyHeld;
                m_Loudness = keyHeld ? 0.1f : 0f;
                return;
            }

            int pos = Microphone.GetPosition(m_Device);
            if (pos < 0) return;
            int total = m_MicClip.samples;
            int available = (pos - m_MicReadPos + total) % total;
            if (available > 0)
            {
                var tmp = new float[available];
                if (m_MicReadPos + available <= total)
                {
                    m_MicClip.GetData(tmp, m_MicReadPos);
                }
                else
                {
                    int first = total - m_MicReadPos;
                    var a = new float[first];
                    var b = new float[available - first];
                    m_MicClip.GetData(a, m_MicReadPos);
                    m_MicClip.GetData(b, 0);
                    a.CopyTo(tmp, 0);
                    b.CopyTo(tmp, first);
                }
                m_MicReadPos = pos;
                m_Pending.AddRange(tmp);
            }

            while (m_Pending.Count >= FrameSamples)
            {
                float sum = 0f;
                for (int i = 0; i < FrameSamples; i++)
                {
                    float s = Mathf.Clamp(m_Pending[i] * micGain, -1f, 1f);
                    m_Frame[i] = s;
                    sum += s * s;
                }
                m_Pending.RemoveRange(0, FrameSamples);
                float rms = Mathf.Sqrt(sum / FrameSamples);
                m_Loudness = Mathf.Lerp(m_Loudness, rms, 0.5f);

                bool send = pushToTalk ? keyHeld : (allowed && rms > voiceGate);
                if (!pushToTalk && !send && m_WasSending)
                {
                    // 자동 모드: 말이 잠깐 끊겨도 0.3초는 계속 보낸다
                    m_SilentSeconds += FrameSamples / (float)Rate;
                    send = m_SilentSeconds < 0.3f;
                }
                else m_SilentSeconds = 0f;

                if (send)
                {
                    var bytes = new byte[FrameSamples];
                    for (int i = 0; i < FrameSamples; i++) bytes[i] = VoiceCodec.Encode(m_Frame[i]);
                    VoiceFrameRpc(bytes);
                    VoiceMemory.Append(OwnerClientId, m_Frame, FrameSamples); // 내 말도 기억 (오르도가 나에게 틀 수 있게)
                }
                else if (m_WasSending)
                {
                    VoiceMemory.EndPhrase(OwnerClientId);
                }
                m_WasSending = send;
            }
            if (!keyHeld && pushToTalk && m_WasSending) { m_WasSending = false; VoiceMemory.EndPhrase(OwnerClientId); }
        }

        /// <summary>목소리 한 조각 (20ms)을 다른 모든 사람에게. 늦게 온 조각은 버려도 되므로 Unreliable.</summary>
        [Rpc(SendTo.NotMe, Delivery = RpcDelivery.Unreliable)]
        void VoiceFrameRpc(byte[] ulaw)
        {
            if (IsOwner || ulaw == null || m_Ring == null) return;
            int n = Mathf.Min(ulaw.Length, FrameSamples);
            for (int i = 0; i < n; i++) m_Decode[i] = VoiceCodec.Decode(ulaw[i]);

            VoiceMemory.Append(OwnerClientId, m_Decode, n);
            m_Filter.Process(m_Decode, n, Rate);
            m_LastReceiveTime = Time.time;

            lock (m_Lock)
            {
                for (int i = 0; i < n; i++)
                {
                    if (m_RingCount == m_Ring.Length) { m_RingRead = (m_RingRead + 1) % m_Ring.Length; m_RingCount--; }
                    m_Ring[m_RingWrite] = m_Decode[i];
                    m_RingWrite = (m_RingWrite + 1) % m_Ring.Length;
                    m_RingCount++;
                }
            }
        }

        // =====================================================================
        // 듣기 (남의 로봇)
        // =====================================================================

        void SetupPlayback()
        {
            m_Ring = new float[Rate * 2]; // 최대 2초 쌓아 둠
            var head = new GameObject("VoiceSource");
            head.transform.SetParent(transform, false);
            head.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            m_Source = head.AddComponent<AudioSource>();
            m_Source.spatialBlend = 1f;
            m_Source.rolloffMode = AudioRolloffMode.Linear;
            m_Source.minDistance = hearMinDistance;
            m_Source.maxDistance = hearMaxDistance;
            m_Source.dopplerLevel = 0f;
            m_Source.volume = voiceVolume * AudioMix.Voice;
            m_Source.loop = true;
            m_Source.clip = AudioClip.Create($"Voice_{OwnerClientId}", Rate, 1, Rate, true, OnPcmRead);
            m_Source.Play();
        }

        /// <summary>Unity 오디오가 소리를 달라고 부른다 (오디오 스레드).</summary>
        void OnPcmRead(float[] data)
        {
            lock (m_Lock)
            {
                // 조각이 3개(60ms) 쌓일 때까지 기다렸다가 튼다: 끊김 방지
                if (!m_Primed && m_RingCount >= FrameSamples * 3) m_Primed = true;
                for (int i = 0; i < data.Length; i++)
                {
                    if (m_Primed && m_RingCount > 0)
                    {
                        data[i] = m_Ring[m_RingRead];
                        m_RingRead = (m_RingRead + 1) % m_Ring.Length;
                        m_RingCount--;
                    }
                    else
                    {
                        data[i] = 0f;
                        m_Primed = false;
                    }
                }
            }
        }

        void LateUpdate()
        {
            // 말이 끝난 지 0.4초 지나면 한 덩어리로 기억
            if (IsSpawned && !IsOwner && m_LastReceiveTime > 0f && Time.time - m_LastReceiveTime > 0.4f)
            {
                VoiceMemory.EndPhrase(OwnerClientId);
                m_LastReceiveTime = -10f;
            }
        }
    }
}
