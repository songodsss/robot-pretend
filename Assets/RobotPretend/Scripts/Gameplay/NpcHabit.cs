using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 작업 로봇의 "사람 시절 습관".
    /// - 진짜 습관 (fake = false): 원래 사람이었던 로봇. 가끔 습관이 나온다 (간격이 들쭉날쭉).
    ///   습관을 지켜보면 단서가 열리고 (같은 로봇에 붙은 ClueTrigger, 시선 모드),
    ///   플레이어가 K로 톡톡톡 두드리면 잠시 뒤 똑같이 두드려 대답한다.
    /// - 가짜 습관 (fake = true): 3막의 미끼. 처음부터 기계인 로봇이 습관을 흉내 낸다.
    ///   간격과 길이가 매번 똑같고, 두드려도 대답하지 않는다.
    ///   가까이서 바라보고 있으면 오르도에게 신고된다 (불량 의심이 크게 오름).
    /// 습관이 없는 NPC = 처음부터 기계로 만든 로봇 (말투 시험이 더 깐깐하다, RobotTalk 참고).
    /// </summary>
    [RequireComponent(typeof(RobotVisual))]
    public class NpcHabit : MonoBehaviour
    {
        public enum Kind { Hum, Tap, Photo, NameMurmur, SkyLook }

        public static readonly List<NpcHabit> All = new List<NpcHabit>();

        public Kind kind = Kind.Hum;
        [Tooltip("3막 미끼: 기계가 습관을 흉내 낸다")]
        public bool fake;
        [Tooltip("습관이 나오는 간격 (초). 재세뇌된 지 얼마 안 된 동료의 몸은 약 3분에 한 번이라, 이보다 훨씬 드물다")]
        public float minGap = 40f;
        public float maxGap = 60f;
        public float duration = 3.2f;
        [Tooltip("가짜 습관의 간격 (매번 똑같다)")]
        public float fakeGap = 6f;

        [Header("가짜 습관: 미끼")]
        public float baitRange = 4.5f;
        public float baitAngle = 25f;
        public float baitSeconds = 2.2f;
        public float baitPenalty = 35f;

        RobotVisual m_Visual;
        AudioSource m_Audio;
        float m_Next, m_Until, m_Weight;
        float m_KnockReplyAt = -1f;
        readonly Dictionary<ulong, float> m_Watch = new Dictionary<ulong, float>();
        float m_BaitCooldown;

        static AudioClip s_Hum, s_Tap, s_Murmur, s_Knock;

        /// <summary>원래 사람이었던 로봇인가 (진짜 습관).</summary>
        public bool WasHuman => !fake;
        public bool IsPerforming => Time.time < m_Until;

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        void Start()
        {
            m_Visual = GetComponent<RobotVisual>();
            if (s_Hum == null)
            {
                s_Hum = Hum();
                s_Tap = ToneUtil.Beeps(1700f, 4, 0.012f, 0.2f);
                s_Murmur = ToneUtil.Beeps(190f, 5, 0.12f, 0.14f);
                s_Knock = ToneUtil.Knocks();
            }
            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 1f;
            m_Audio.rolloffMode = AudioRolloffMode.Linear;
            m_Audio.minDistance = 1f;
            m_Audio.maxDistance = 9f;
            m_Next = Time.time + (fake ? fakeGap : Random.Range(1f, maxGap));
        }

        void Update()
        {
            bool frozen = (FirmwareUpdate.Instance != null && FirmwareUpdate.Instance.IsFrozen) || ChapterDirector.IsNight;
            if (frozen) m_Until = 0f;

            if (!frozen && Time.time >= m_Next)
            {
                m_Until = Time.time + duration;
                m_Next = m_Until + (fake ? fakeGap : Random.Range(minGap, maxGap));
                PlayHabitSound();
            }

            m_Weight = Mathf.MoveTowards(m_Weight, IsPerforming ? 1f : 0f, Time.deltaTime * 3f);
            ApplyPose(m_Weight);

            if (m_KnockReplyAt > 0f && Time.time >= m_KnockReplyAt)
            {
                m_KnockReplyAt = -1f;
                m_Audio.pitch = 1f;
                m_Audio.PlayOneShot(s_Knock, AudioMix.S(0.7f));
            }

            if (fake) ServerBaitCheck();
        }

        void PlayHabitSound()
        {
            // 진짜 사람은 매번 조금씩 다르다. 가짜는 늘 똑같다.
            m_Audio.pitch = fake ? 1f : Random.Range(0.93f, 1.07f);
            switch (kind)
            {
                case Kind.Hum: m_Audio.PlayOneShot(s_Hum, AudioMix.S(0.35f)); break;
                case Kind.Tap: m_Audio.PlayOneShot(s_Tap, AudioMix.S(0.22f)); break;
                case Kind.NameMurmur: m_Audio.PlayOneShot(s_Murmur, AudioMix.S(0.4f)); break;
            }
        }

        void ApplyPose(float w)
        {
            if (m_Visual == null) return;
            float t = Time.time;
            float nod = 0f, tilt = 0f, arm = 0f;
            switch (kind)
            {
                case Kind.Hum: tilt = Mathf.Sin(t * 2.4f) * 9f * w; break;
                case Kind.Tap: arm = (22f + (Mathf.Repeat(t * 5f, 1f) < 0.5f ? 7f : 0f)) * w; nod = 8f * w; break;
                case Kind.Photo: arm = 70f * w; nod = 28f * w; break;
                case Kind.NameMurmur: nod = 14f * w; tilt = 7f * w; break;
                case Kind.SkyLook: nod = -32f * w; break;
            }
            m_Visual.habitHeadNod = nod;
            m_Visual.habitHeadTilt = tilt;
            m_Visual.habitArmRight = arm;
        }

        /// <summary>누군가 톡톡톡 두드렸다. 근처의 "원래 사람"만 대답한다.</summary>
        public static void HeardKnock(Vector3 from)
        {
            foreach (var h in All)
            {
                if (h.fake) continue;
                if ((h.transform.position - from).sqrMagnitude > 7f * 7f) continue;
                h.m_KnockReplyAt = Time.time + Random.Range(1.4f, 2.2f);
            }
        }

        /// <summary>서버: 가짜 습관을 가까이서 오래 바라보면 미끼에 걸린다.</summary>
        void ServerBaitCheck()
        {
            var nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return;
            var director = ChapterDirector.Instance;
            if (director == null || !director.IsPlaying) return;
            if (m_BaitCooldown > 0f) { m_BaitCooldown -= Time.deltaTime; return; }

            foreach (var p in RobotPlayer.All)
            {
                if (p == null || !p.IsSpawned) continue;
                ulong id = p.PlayerId;
                Vector3 to = transform.position - p.transform.position; to.y = 0f;
                bool watching = to.magnitude <= baitRange && Vector3.Angle(p.transform.forward, to) <= baitAngle;
                float v = 0f;
                m_Watch.TryGetValue(id, out v);
                v = watching ? v + Time.deltaTime : Mathf.Max(0f, v - Time.deltaTime);
                m_Watch[id] = v;
                if (v >= baitSeconds)
                {
                    m_Watch[id] = 0f;
                    m_BaitCooldown = 12f;
                    if (p.Suspicion != null) p.Suspicion.Add(baitPenalty);
                    if (RobotTalk.Instance != null) RobotTalk.Instance.ServerBroadcastLine("오르도", "미끼 반응 확인. 해당 개체를 추적합니다.", 4f);
                    break;
                }
            }
        }

        /// <summary>콧노래 소리 (재세뇌된 동료의 몸도 가끔 쓴다).</summary>
        public static AudioClip HumClip { get { if (s_Hum == null) s_Hum = Hum(); return s_Hum; } }

        /// <summary>짧은 콧노래 (사인파 음 몇 개).</summary>
        static AudioClip Hum()
        {
            const int rate = 22050;
            float[] notes = { 392f, 440f, 494f, 440f, 392f, 330f, 392f };
            float noteLen = 0.32f;
            int per = (int)(rate * noteLen);
            var data = new float[per * notes.Length];
            for (int n = 0; n < notes.Length; n++)
                for (int i = 0; i < per; i++)
                {
                    float tt = i / (float)rate;
                    float env = Mathf.Clamp01(i / (rate * 0.03f)) * Mathf.Clamp01((per - i) / (rate * 0.06f));
                    float s = Mathf.Sin(2f * Mathf.PI * notes[n] * tt) + 0.3f * Mathf.Sin(4f * Mathf.PI * notes[n] * tt);
                    data[n * per + i] = s * 0.22f * env;
                }
            var clip = AudioClip.Create("Hum", data.Length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
