using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 오르도의 목소리 흉내 (녹음 재생) - 기본 뼈대.
    ///
    /// 호스트가 가끔(40~80초마다) 최근에 말한 플레이어 한 명을 골라,
    /// 엉뚱한 곳(함정 근처 스피커나 NPC 로봇)에서 그 사람의 녹음을 틀게 한다.
    /// 각 컴퓨터는 자기가 들었던 그 사람의 말 중 하나를 같은 기계음 필터로 튼다.
    /// 그래서 "진짜 동료 목소리인지, 오르도가 튼 녹음인지" 소리만으로는 알 수 없다.
    ///
    /// 나중에 할 것: 함정으로 유도하는 위치 고르기, "그럴듯한 대답", 통신 방해 구간.
    /// </summary>
    public class OrdoMimic : NetworkBehaviour
    {
        [Tooltip("첫 흉내까지 기다리는 시간 (초). 튜토리얼이 끝난 뒤에 시작하도록 넉넉히")]
        public float firstDelay = 150f;
        public float minInterval = 40f;
        public float maxInterval = 80f;
        [Tooltip("이 시간 안에 말한 적 있는 플레이어만 흉내 낸다 (초)")]
        public float recentSpeakerWindow = 90f;
        [Tooltip("녹음을 틀 수 있는 곳들 (비우면 NPC 로봇 위치를 쓴다)")]
        public Transform[] speakerPoints;
        public float playVolume = 1f;
        [Header("통신 잡음 점검")]
        [Tooltip("녹음을 튼 뒤 오르도가 응답을 듣는 시간 (초). 이때 말하면 불량 의심이 오른다")]
        public float listenSeconds = 6f;
        public float talkWhileListeningPerSecond = 14f;
        double m_ListenUntil;

        double m_NextAt;
        readonly Dictionary<ulong, float> m_LastTalked = new Dictionary<ulong, float>();
        readonly RobotVoiceFilter m_Filter = new RobotVoiceFilter();

        public override void OnNetworkSpawn()
        {
            if (IsServer) m_NextAt = GameClock.Now + firstDelay;
        }

        void Update()
        {
            if (!IsSpawned || !IsServer) return;

            foreach (var p in RobotPlayer.All)
                if (p.Has(RobotPlayer.Flag.Talking) && !JamField.Covers(p.transform.position)) m_LastTalked[p.OwnerClientId] = Time.time; // 통신 방해 안에서는 녹음 못 함

            // 통신 잡음 점검 중: 오르도가 "응답"을 듣고 있다. 이때 말하는 유닛은 의심받는다
            if (GameClock.Now < m_ListenUntil)
                foreach (var p in RobotPlayer.All)
                    if (p.Has(RobotPlayer.Flag.Talking) && p.Suspicion != null && !JamField.Covers(p.transform.position))
                        p.Suspicion.Add(talkWhileListeningPerSecond * Time.deltaTime);

            var director = ChapterDirector.Instance;
            if (director != null && !director.IsPlaying) return;
            if (GameClock.Now < m_NextAt) return;
            // 3막 (챕터 7 반전 뒤, 챕터 8~): 오르도가 사람을 사냥한다. 흉내가 훨씬 잦아진다
            float hunt = Ch7Control.TwistDone || ChapterDirector.Current >= 8 && ChapterDirector.Current != ChapterDirector.TestChapter ? 0.4f : 1f;
            m_NextAt = GameClock.Now + Random.Range(minInterval, maxInterval) * hunt;

            var candidates = new List<ulong>();
            foreach (var kv in m_LastTalked)
                if (Time.time - kv.Value < recentSpeakerWindow) candidates.Add(kv.Key);
            if (candidates.Count == 0) return;

            ulong speaker = candidates[Random.Range(0, candidates.Count)];
            Vector3 pos = PickPlace(speaker);
            m_ListenUntil = GameClock.Now + 2.5f + listenSeconds + VoiceFiles.TextSeconds(Notice);
            PlayMimicRpc(speaker, pos, Random.Range(0, int.MaxValue));
        }

        /// <summary>말한 사람에게서 떨어진 곳을 고른다.</summary>
        Vector3 PickPlace(ulong speaker)
        {
            var places = new List<Vector3>();
            if (speakerPoints != null)
                foreach (var t in speakerPoints) if (t != null) places.Add(t.position);
            if (places.Count == 0)
                foreach (var npc in FindObjectsByType<NpcWorker>(FindObjectsSortMode.None))
                    places.Add(npc.transform.position + Vector3.up * 1.6f);
            if (places.Count == 0) return Vector3.up * 2f;

            Vector3 speakerPos = Vector3.zero;
            foreach (var p in RobotPlayer.All) if (p.OwnerClientId == speaker) speakerPos = p.transform.position;
            // 말한 사람에게서 6 m 이상 떨어진 곳 중 하나
            var far = places.FindAll(v => Vector3.Distance(v, speakerPos) > 6f);
            var pool = far.Count > 0 ? far : places;
            return pool[Random.Range(0, pool.Count)];
        }

        const string Notice = "통신 잡음 점검. 재생되는 음성에 응답하지 마십시오. 응답 유닛은 기록됩니다.";

        [Rpc(SendTo.Everyone)]
        void PlayMimicRpc(ulong speaker, Vector3 position, int seed)
        {
            // 오르도 방송: "통신 잡음 점검" (녹음을 틀기 전에 모두에게 알린다)
            if (RobotTalk.Instance != null)
                RobotTalk.Instance.ShowLine("오르도", Notice, 2.5f + listenSeconds);
            float lead = VoiceFiles.TextSeconds(Notice); // 방송이 끝난 다음에 흉내 낸 목소리가 나온다
            var phrase = VoiceMemory.Pick(speaker, seed);
            if (phrase == null) return; // 이 컴퓨터는 그 사람 목소리를 아직 못 들었음

            var data = (float[])phrase.Clone();
            m_Filter.Process(data, data.Length, VoiceMemory.SampleRate);
            var clip = AudioClip.Create("OrdoMimic", data.Length, 1, VoiceMemory.SampleRate, false);
            clip.SetData(data, 0);

            var go = new GameObject("OrdoMimicVoice");
            go.transform.position = position;
            var src = go.AddComponent<AudioSource>();
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 1.5f;
            src.maxDistance = 16f;
            src.volume = playVolume * AudioMix.Voice;
            src.clip = clip;
            src.PlayDelayed(lead);
            Destroy(go, lead + clip.length + 0.5f);
        }
    }
}
