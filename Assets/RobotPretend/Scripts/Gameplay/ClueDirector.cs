using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 챕터의 단서를 관리한다 (Director 오브젝트에 붙는다).
    ///
    /// - 근접/시선 단서는 각자 컴퓨터가 내 로봇 기준으로 확인하고, 호스트에게 "찾았어요"를 보낸다.
    /// - 조사 단서는 F를 누르면 보낸다.
    /// - 호스트가 거리와 조건을 다시 확인한 뒤 발견 표시를 켠다. 표시는 모두에게 동기화된다.
    /// - 새로 켜진 단서는 모든 컴퓨터에서 자막과 소리로 재생된다. 능력과 업그레이드는 팀 전체에게 적용된다.
    /// </summary>
    public class ClueDirector : NetworkBehaviour
    {
        public static ClueDirector Instance { get; private set; }

        /// <summary>단서 칸 수. 64개씩 두 묶음 (m_Found = 0~63, m_Found2 = 64~127).</summary>
        public const int Max = 128;
        readonly NetworkVariable<ulong> m_Found = new NetworkVariable<ulong>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<ulong> m_Found2 = new NetworkVariable<ulong>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        // 네 자리의 이름 ("\u001f"로 나눔, 빈 칸 = 아직 안 정함). PlayerMemories.NameOf
        readonly NetworkVariable<Unity.Collections.FixedString128Bytes> m_Names = new NetworkVariable<Unity.Collections.FixedString128Bytes>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public string SlotNamesRaw => m_Names.Value.ToString();

        /// <summary>내 이름을 정했다 (내 자리에).</summary>
        public void SendMyName(string name) => SetNameRpc(PlayerMemories.Clean(name));

        [Rpc(SendTo.Server)]
        void SetNameRpc(string name, RpcParams rpcParams = default)
        {
            ulong id = RobotPlayer.SenderId(rpcParams.Receive.SenderClientId);
            foreach (var p in RobotPlayer.All)
                if (p != null && p.PlayerId == id) { ServerSetNames(PlayerMemories.ServerWithName(SlotNamesRaw, p.Slot, PlayerMemories.Clean(name))); return; }
        }

        /// <summary>서버: 이름 묶음을 통째로 (이어하기).</summary>
        public void ServerSetNames(string raw)
        {
            if (!IsServer) return;
            raw = raw ?? "";
            while (System.Text.Encoding.UTF8.GetByteCount(raw) > 120 && raw.Length > 0) raw = raw.Substring(0, raw.Length - 1);
            m_Names.Value = new Unity.Collections.FixedString128Bytes(raw);
        }

        /// <summary>챕터 7 기억 재생 건너뛰기에 동의.</summary>
        public void SkipReelVote() => SkipReelRpc();

        [Rpc(SendTo.Server)]
        void SkipReelRpc(RpcParams rpcParams = default) => PlayerMemories.ServerSkipVote(RobotPlayer.SenderId(rpcParams.Receive.SenderClientId));

        readonly NetworkVariable<ushort> m_Upgrades = new NetworkVariable<ushort>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        // 이 컴퓨터에서 재생할 자막 줄
        struct Line { public string speaker; public string text; public float seconds; public string voice; }
        readonly Queue<Line> m_Lines = new Queue<Line>();
        Line m_Current;
        float m_CurrentUntil;

        string m_Toast;
        float m_ToastUntil;

        // 근접/시선 판정용 (내 로봇)
        readonly HashSet<int> m_Reported = new HashSet<int>();
        readonly Dictionary<int, float> m_LookTime = new Dictionary<int, float>();
        float m_StillTime;
        float m_ReportCooldownUntil;

        AudioSource m_Audio;
        AudioClip m_KnockClip, m_MurmurClip, m_RecorderClip, m_FoundClip;

        public static float BatteryMultiplier =>
            Instance == null ? 1f : 1f + ((Instance.Upgrades & ClueUpgrade.BatteryPlus20) != 0 ? 0.2f : 0f) + ((Instance.Upgrades & ClueUpgrade.BatteryPlus20b) != 0 ? 0.2f : 0f);

        public static bool SuperJumpQuiet =>
            RobotPlayer.Local != null && RobotPlayer.Local.QuietLanding; // 내 몸 기준 // 암호를 듣고 몸 화면에서 풀어야

        public static bool JamLonger =>
            Instance != null && (Instance.Upgrades & ClueUpgrade.JamLonger) != 0;

        public static bool DisguiseLonger =>
            Instance != null && (Instance.Upgrades & ClueUpgrade.DisguiseLonger) != 0;

        public static bool HeatResist =>
            Instance != null && (Instance.Upgrades & ClueUpgrade.HeatResist) != 0;

        /// <summary>이 id의 단서를 찾았는가 (문 열기 등).</summary>
        public static bool IsFoundId(string id)
        {
            if (Instance == null) return false;
            var all = ClueTrigger.All;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null && all[i].id == id) return Instance.IsFound(i);
            return false;
        }

        public ClueUpgrade Upgrades => (ClueUpgrade)m_Upgrades.Value;
        /// <summary>지금 챕터의 단서 수.</summary>
        public int Total => Count(ChapterMask(ChapterDirector.Current)) + Count(ChapterMask2(ChapterDirector.Current));
        /// <summary>지금 챕터에서 찾은 단서 수.</summary>
        public int FoundCount => Count(m_Found.Value & ChapterMask(ChapterDirector.Current)) + Count(m_Found2.Value & ChapterMask2(ChapterDirector.Current));

        static int Count(ulong v) { int n = 0; while (v != 0) { n += (int)(v & 1UL); v >>= 1; } return n; }

        /// <summary>그 챕터 단서들의 비트 묶음.</summary>
        public static ulong ChapterMask(int chapter)
        {
            ulong m = 0;
            var all = ClueTrigger.All;
            for (int i = 0; i < all.Count && i < 64; i++) if (all[i].chapter == chapter) m |= 1UL << i;
            return m;
        }

        /// <summary>그 챕터 단서들의 비트 묶음 (64~127번).</summary>
        public static ulong ChapterMask2(int chapter)
        {
            ulong m = 0;
            var all = ClueTrigger.All;
            for (int i = 64; i < all.Count && i < Max; i++) if (all[i].chapter == chapter) m |= 1UL << (i - 64);
            return m;
        }

        public bool IsFound(int index)
        {
            if (index < 0 || index >= Max) return false;
            return index < 64 ? (m_Found.Value & (1UL << index)) != 0 : (m_Found2.Value & (1UL << (index - 64))) != 0;
        }

        /// <summary>HUD 자막: (이름, 내용). 없으면 null.</summary>
        public string CurrentSpeaker => Time.time < m_CurrentUntil ? m_Current.speaker : null;
        public string CurrentLine => Time.time < m_CurrentUntil ? m_Current.text : null;
        public string Toast => Time.time < m_ToastUntil ? m_Toast : null;
        /// <summary>자막이 나오는 중이거나 남아 있다 (기억이 단서 자막을 끊지 않게).</summary>
        public bool LinesPlaying => Time.time < m_CurrentUntil || m_Lines.Count > 0;

        /// <summary>나오던 자막을 지울 때마다 바뀌는 번호 (기억 대사가 도중에 끊겼는지 알게).</summary>
        public int LinesTicket { get; private set; }

        void Awake()
        {
            Instance = this;
            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 0f;
            m_Audio.volume = 0.8f;
            m_KnockClip = ToneUtil.Knocks();
            m_MurmurClip = ToneUtil.Beeps(210f, 4, 0.09f, 0.16f);
            m_RecorderClip = ToneUtil.Beeps(1240f, 2, 0.05f, 0.08f);
            m_FoundClip = ToneUtil.Sweep(520f, 880f, 0.25f);
        }

        public override void OnNetworkSpawn()
        {
            if (!HostMigration.Active)
            {
                // 앞 판의 단서가 남지 않게
                m_Reported.Clear(); m_LookTime.Clear();
                if (IsServer) ServerReset();
            }
            m_Found.OnValueChanged += OnFoundChanged;
            m_Found2.OnValueChanged += OnFound2Changed;
        }

        public override void OnNetworkDespawn()
        {
            m_Found.OnValueChanged -= OnFoundChanged;
            m_Found2.OnValueChanged -= OnFound2Changed;
        }

        public override void OnDestroy()
        {
            base.OnDestroy();
            if (Instance == this) Instance = null;
        }

        void OnFoundChanged(ulong previous, ulong current) => OnChanged(0, previous, current);
        void OnFound2Changed(ulong previous, ulong current) => OnChanged(64, previous, current);

        void OnChanged(int offset, ulong previous, ulong current)
        {
            ulong added = current & ~previous;
            ulong removed = previous & ~current;
            for (int i = 0; i < 64; i++)
                if ((removed & (1UL << i)) != 0) { m_Reported.Remove(offset + i); m_LookTime.Remove(offset + i); }
            if (m_Found.Value == 0 && m_Found2.Value == 0)
            {
                // 처음부터 다시: 이 컴퓨터의 기록도 지운다
                m_Reported.Clear();
                m_LookTime.Clear();
                m_Lines.Clear();
                m_CurrentUntil = 0f;
                LinesTicket++;
                return;
            }
            // 저장에서 여러 개가 한꺼번에 돌아왔다: 자막 없이 조용히 기록만 (수첩에는 보인다)
            bool restored = m_Restoring || (added & (added - 1)) != 0;
            var all = ClueTrigger.All;
            for (int i = 0; i < 64 && offset + i < all.Count; i++)
            {
                if ((added & (1UL << i)) == 0) continue;
                if (restored) { m_Reported.Add(offset + i); continue; }
                if (!all[offset + i].Personal) PlayLocally(all[offset + i]); // 직접 듣는 녹음은 HearRpc가 들은 사람에게만 틀어 준다
            }
            if (!restored) SaveLocalProgress();
        }

        void PlayLocally(ClueTrigger clue)
        {
            m_Toast = (clue.main ? "단서 발견: " : "숨은 단서 발견: ") + clue.title + (clue.anyChapter ? "" : $"  ({FoundCount}/{Total})");
            if ((clue.upgrade & ClueUpgrade.BatteryPlus20) != 0) m_Toast += "\n업그레이드: 배터리 용량 +20%";
            if (!string.IsNullOrEmpty(clue.foundToast)) m_Toast = clue.foundToast;
            if (!clue.IsUse) m_Toast += "\n<size=20>[J] 다시 보기</size>";
            m_ToastUntil = Time.time + 5f;

            // 새 목소리가 나오면 앞 목소리는 끊기니까, 남은 자막도 같이 치운다
            if (VoiceFiles.Find(clue.id) != null) { m_Lines.Clear(); m_CurrentUntil = 0f; LinesTicket++; VoiceFiles.StopMemory(); }
            // 맨 앞의 괄호 설명 줄은 목소리 파일에 없다: 이름 없이 보여 주고, 그만큼 목소리를 늦춘다
            float voiceDelay = 0f;
            bool lead = true;
            if (clue.lines != null)
                for (int i = 0; i < clue.lines.Length; i++)
                {
                    string l = clue.lines[i];
                    bool narr = lead && clue.sound == ClueTrigger.Sound.Recorder && l.StartsWith("(") && !l.StartsWith("(톡");
                    float seconds = narr ? clue.secondsPerLine : VoiceFiles.LineSeconds(clue.id, i, clue.lines.Length, clue.secondsPerLine);
                    if (narr) voiceDelay += seconds; else lead = false;
                    m_Lines.Enqueue(new Line { speaker = narr ? "" : clue.speaker, text = l, seconds = seconds });
                }

            bool voiced = VoiceFiles.Play(clue.id, true, voiceDelay); // Resources/Voice/{id} 가 있으면 진짜 목소리
            if (!voiced) StoryLines.PlayTempSound(clue.id, clue.Position);

            AudioClip clip = null;
            switch (clue.sound)
            {
                case ClueTrigger.Sound.Knocks: clip = m_KnockClip; break;
                case ClueTrigger.Sound.Murmur: clip = voiced ? null : m_MurmurClip; break; // 진짜 목소리가 있으면 웅얼거리는 소리는 뺀다
                case ClueTrigger.Sound.Recorder: clip = m_RecorderClip; break;
            }
            if (clip != null)
            {
                Vector3 at = clue.soundPoint != null ? clue.soundPoint.position : clue.Position;
                AudioMix.PlayAt(clip, at, 1f);
            }
            m_Audio.PlayOneShot(m_FoundClip, AudioMix.S(0.4f));
        }

        void Update()
        {
            // 자막 진행
            if (Time.time >= m_CurrentUntil && m_Lines.Count > 0)
            {
                m_Current = m_Lines.Dequeue();
                m_CurrentUntil = Time.time + m_Current.seconds;
                if (m_Current.voice != null) VoiceFiles.PlayMemory(m_Current.voice);
            }

            if (!IsSpawned) return;
            var me = RobotPlayer.Local;
            if (me == null || me.Has(RobotPlayer.Flag.InTutorial)) return;
            if (!me.CanAct || me.IsBusyScreen) return; // 끌려가는 중이나 영상을 보는 중에 스쳐 지나간 단서는 찾은 게 아니다

            m_StillTime = me.Has(RobotPlayer.Flag.Moving) ? 0f : m_StillTime + Time.deltaTime;
            if (Time.time < m_ReportCooldownUntil) return;

            var cam = Camera.main;
            var all = ClueTrigger.All;
            for (int i = 0; i < all.Count && i < Max; i++)
            {
                var clue = all[i];
                if (clue.mode == ClueTrigger.Mode.Interact || IsFound(i) || m_Reported.Contains(i)) continue;
                if (!LocalConditionsMet(clue, me)) { m_LookTime.Remove(i); continue; }

                bool ok = false;
                if (clue.mode == ClueTrigger.Mode.Proximity)
                {
                    ok = Vector3.Distance(me.transform.position, clue.Position) <= clue.radius;
                }
                else if (clue.mode == ClueTrigger.Mode.Look && cam != null)
                {
                    Vector3 to = clue.Position - cam.transform.position;
                    bool looking = to.magnitude <= clue.lookDistance && Vector3.Angle(cam.transform.forward, to) <= clue.lookAngle;
                    float t = looking ? (m_LookTime.TryGetValue(i, out float v) ? v : 0f) + Time.deltaTime : 0f;
                    m_LookTime[i] = t;
                    ok = t >= clue.lookSeconds;
                }

                if (ok)
                {
                    m_Reported.Add(i);
                    m_ReportCooldownUntil = Time.time + 0.5f;
                    ReportRpc(i);
                    break;
                }
            }
        }

        bool LocalConditionsMet(ClueTrigger clue, RobotPlayer me)
        {
            if (!clue.InChapter) return false;
            if (clue.nightOnly && !ChapterDirector.IsNight) return false;
            if (clue.LockedFor(me)) return false;
            if (clue.requireStill && m_StillTime < clue.stillSeconds) return false;
            if (clue.requireUnseen && SurveillanceEye.AnyCanSee(me)) return false;
            if (clue.requireVoiceLog1 && (ChapterDirector.Instance == null || !ChapterDirector.Instance.VoiceLogHeard)) return false;
            return true;
        }

        // ------------------------------------------------------------------
        // 조사 (F)
        // ------------------------------------------------------------------

        ClueTrigger FindInteractable(RobotPlayer me, out int index)
        {
            index = -1;
            ClueTrigger best = null;
            float bestDist = float.MaxValue;
            var all = ClueTrigger.All;
            for (int i = 0; i < all.Count && i < Max; i++)
            {
                var c = all[i];
                if (c.mode != ClueTrigger.Mode.Interact || c.byPickup || (c.Personal ? (me.Body & ChapterDirector.RepairSignal) != 0 : IsFound(i)) || !c.InChapter || (c.nightOnly && !ChapterDirector.IsNight)) continue;
                float d = Vector3.Distance(me.transform.position, c.Position);
                if (d <= c.radius && d < bestDist && RobotPlayer.LooksAt(c.Position)) { bestDist = d; best = c; index = i; }
            }
            return best;
        }

        /// <summary>F를 눌렀을 때. 조사할 단서가 있으면 true.</summary>
        public bool TryInteract(RobotPlayer me)
        {
            var clue = FindInteractable(me, out int index);
            if (clue == null) return false;
            if (!LocalConditionsMet(clue, me))
            {
                if (clue.LockedFor(me))
                    m_Toast = "잠겨 있어요 · " + clue.needText;
                else if (clue.requireVoiceLog1 && (ChapterDirector.Instance == null || !ChapterDirector.Instance.VoiceLogHeard))
                    m_Toast = "녹음기가 잠겨 있어요. 보급실의 첫 음성 기록을 먼저 들어야 할 것 같아요.";
                else if (clue.requireUnseen)
                    m_Toast = "지금은 카메라가 보고 있어요. 시야 밖에서 꺼내세요.";
                else
                    m_Toast = "아직은 아무 일도 일어나지 않아요.";
                m_ToastUntil = Time.time + 2.5f;
                return true;
            }
            ReportRpc(index);
            return true;
        }

        /// <summary>들고 있는 물건을 쓸 자리 앞인가 (그러면 F는 내려놓기가 아니라 열기).</summary>
        public bool CanUseHere(RobotPlayer me, Part item)
        {
            if (item == null || !item.IsItem) return false;
            var clue = FindInteractable(me, out _);
            return clue != null && clue.requireClue == item.itemClue;
        }

        public string GetInteractHint(RobotPlayer me)
        {
            var clue = FindInteractable(me, out _);
            if (clue == null) return null;
            if (clue.LockedFor(me)) return $"{clue.title} · {clue.needText}";
            string hint = $"[F] {clue.title} {clue.interactVerb}";
            if (clue.requireUnseen && SurveillanceEye.AnyCanSee(me)) hint += "  <color=#ff8866>(카메라가 보고 있어요)</color>";
            return hint;
        }

        // ------------------------------------------------------------------
        // 서버 판정
        // ------------------------------------------------------------------

        [Rpc(SendTo.Server)]
        void ReportRpc(int index, RpcParams rpcParams = default)
        {
            var all = ClueTrigger.All;
            if (index < 0 || index >= all.Count || index >= Max || (IsFound(index) && !all[index].Personal)) return;
            var clue = all[index];

            RobotPlayer player = null;
            foreach (var p in RobotPlayer.All)
                if (p.PlayerId == RobotPlayer.SenderId(rpcParams.Receive.SenderClientId)) { player = p; break; }
            if (player == null) return;

            // 거리 확인 (네트워크 지연을 감안해 여유를 둔다)
            float limit = (clue.mode == ClueTrigger.Mode.Look ? clue.lookDistance : clue.radius) + 1.5f;
            if (Vector3.Distance(player.transform.position, clue.Position) > limit) return;
            if (clue.requireUnseen && SurveillanceEye.AnyCanSee(player)) return;
            if (clue.nightOnly && !ChapterDirector.IsNight) return;
            if (clue.byPickup || clue.LockedFor(player) || !clue.InChapter) return;
            if (clue.requireVoiceLog1 && (ChapterDirector.Instance == null || !ChapterDirector.Instance.VoiceLogHeard)) return;

            if (clue.Personal)
            {
                // 녹음 앞에 있는 사람이 같이 듣는다. 멀리 있는 동료는 따로 와서 들어야 한다
                foreach (var p in RobotPlayer.All)
                {
                    if (p == null || !p.CanAct || (p.Body & ChapterDirector.RepairSignal) != 0) continue;
                    if (p != player && Vector3.Distance(p.transform.position, clue.Position) > HearRange) continue;
                    if (ChapterDirector.Instance != null) ChapterDirector.Instance.ServerGiveRepairSignal(p);
                    if (!p.IsBot) HearRpc(index, p.PlayerId);
                }
            }

            if (index < 64) m_Found.Value |= 1UL << index;
            else m_Found2.Value |= 1UL << (index - 64);
            if (clue.upgrade != ClueUpgrade.None) m_Upgrades.Value |= (ushort)clue.upgrade;
            if (clue.unlocks != Ability.None && ChapterDirector.Instance != null) ChapterDirector.Instance.ServerUnlock(clue.unlocks);
            if ((clue.upgrade & ClueUpgrade.SuperJumpQuiet) != 0 && ChapterDirector.Instance != null) ChapterDirector.Instance.ServerHear(ChapterDirector.QuietLand);
        }

        /// <summary>서버: 물건을 처음 주웠다. 그 물건의 단서를 찾은 것으로 표시한다.</summary>
        public void ServerFind(string id)
        {
            if (!IsServer) return;
            var all = ClueTrigger.All;
            for (int i = 0; i < all.Count && i < Max; i++)
            {
                if (all[i] == null || all[i].id != id) continue;
                if (i < 64) m_Found.Value |= 1UL << i;
                else m_Found2.Value |= 1UL << (i - 64);
                return;
            }
        }

        const float HearRange = 4f;

        [Rpc(SendTo.Everyone)]
        void HearRpc(int index, ulong playerId)
        {
            var all = ClueTrigger.All;
            if (RobotPlayer.Local != null && RobotPlayer.Local.PlayerId == playerId && index >= 0 && index < all.Count) PlayLocally(all[index]);
        }

        /// <summary>서버: 모두에게 목소리 메시지를 들려준다 (단서는 아니다: 방송, 무전 등).</summary>
        public void ServerSay(string voiceId, string speaker, string[] lines, float secondsPerLine)
        {
            if (!IsServer || lines == null) return;
            SayRpc(voiceId ?? "", speaker ?? "", string.Join("\n", lines), secondsPerLine);
        }

        [Rpc(SendTo.Everyone)]
        void SayRpc(string voiceId, string speaker, string joined, float secondsPerLine)
        {
            var lines = joined.Split('\n');
            bool noFile = string.IsNullOrEmpty(voiceId);
            ReplayLocally(speaker, lines, secondsPerLine, true, noFile ? null : voiceId, noFile ? PlayerMemories.SharedVoiceKeys(lines) : null);
        }

        /// <summary>아무 컴퓨터: 내 기억을 무전기로 모두에게 (서버를 거쳐).</summary>
        public void Share(string speaker, string[] lines)
        {
            if (lines == null || lines.Length == 0) return;
            ShareRpc(speaker ?? "", string.Join("\n", lines));
        }

        [Rpc(SendTo.Server)]
        void ShareRpc(string speaker, string joined) => SayRpc("", speaker, joined, 4f);

        /// <summary>서버: 정해진 장면을 모두에게 (PlayerMemories.PlayScene).</summary>
        public void ServerScene(int id) { if (IsServer) SceneRpc(id); }

        [Rpc(SendTo.Everyone)]
        void SceneRpc(int id) => PlayerMemories.PlayScene(id);

        /// <summary>단서 수첩에서 "다시 듣기": 이 컴퓨터에서만 자막을 다시 띄운다.</summary>
        /// <param name="voiceKeys">줄마다 따로 있는 목소리 (플레이어 네 사람의 기억). lines.txt에서 찾는 글이고, 목소리가 없는 줄은 자막만 나온다.</param>
        public void ReplayLocally(string speaker, string[] lines, float secondsPerLine, bool recorderSound, string voiceId = null, string[] voiceKeys = null)
        {
            m_Lines.Clear();
            LinesTicket++;
            VoiceFiles.StopMemory();
            m_CurrentUntil = 0f;
            float voiceDelay = 0f; // 맨 앞의 괄호 설명 줄만큼 (PlayLocally와 같다)
            bool lead = VoiceFiles.Find(voiceId) != null;
            if (lines != null)
                for (int i = 0; i < lines.Length; i++)
                {
                    bool narr = lead && lines[i].StartsWith("(") && !lines[i].StartsWith("(톡");
                    float seconds = narr ? secondsPerLine : VoiceFiles.LineSeconds(voiceId, i, lines.Length, secondsPerLine);
                    if (narr) voiceDelay += seconds; else lead = false;
                    string key = voiceKeys != null && i < voiceKeys.Length ? voiceKeys[i] : null;
                    if (key != null) seconds = VoiceFiles.MemorySeconds(key, seconds);
                    m_Lines.Enqueue(new Line { speaker = narr ? "" : speaker, text = lines[i], seconds = seconds, voice = key });
                }
            VoiceFiles.Play(voiceId, true, voiceDelay);
            if (recorderSound) m_Audio.PlayOneShot(m_RecorderClip, AudioMix.S(0.6f));
        }

        bool m_Restoring;

        /// <summary>저장된 단서와 업그레이드를 되살린다 (서버 전용, 이어하기).</summary>
        public void ServerRestore(ulong found, ushort upgrades, ulong found2 = 0)
        {
            if (!IsServer) return;
            m_Restoring = true; // 호스트 자신의 화면에서도 자막을 다시 띄우지 않는다
            m_Found.Value = found;
            m_Found2.Value = found2;
            m_Upgrades.Value = upgrades;
            m_Restoring = false; // 값이 그대로여서 알림이 안 온 묶음이 있어도, 다음에 찾는 단서는 자막이 나오게
        }

        public ulong FoundMask => m_Found.Value;
        public ulong FoundMask2 => m_Found2.Value;

        /// <summary>새 단서를 찾았다: 이 컴퓨터의 저장에도 남긴다 (방장은 진행 전체, 친구는 수첩용).</summary>
        void SaveLocalProgress()
        {
            var d = SaveGame.Load();
            d.foundClues |= m_Found.Value;
            d.foundClues2 |= m_Found2.Value;
            if (!string.IsNullOrEmpty(SlotNamesRaw)) d.slotNames = SlotNamesRaw;
            d.upgrades |= m_Upgrades.Value;
            var director = ChapterDirector.Instance;
            if (director != null)
            {
                d.abilities |= (int)director.TeamAbilities;
                d.heard |= director.HeardCodes;
                d.voiceLogHeard |= director.VoiceLogHeard;
            }
            SaveGame.Write(d);
        }

        /// <summary>그 챕터를 처음부터: 그 챕터 단서만 지우고, 업그레이드는 남은 단서로 다시 계산한다 (서버 전용).</summary>
        public void ServerResetChapter(int chapter)
        {
            if (!IsServer) return;
            ulong keep = m_Found.Value & ~ChapterMask(chapter);
            ulong keep2 = m_Found2.Value & ~ChapterMask2(chapter);
            m_Found.Value = keep;
            m_Found2.Value = keep2;
            ushort up = 0;
            var all = ClueTrigger.All;
            for (int i = 0; i < all.Count && i < Max; i++)
                if (i < 64 ? (keep & (1UL << i)) != 0 : (keep2 & (1UL << (i - 64))) != 0) up |= (ushort)all[i].upgrade;
            m_Upgrades.Value = up;
        }

        /// <summary>처음부터 다시 (서버 전용).</summary>
        public void ServerReset()
        {
            if (!IsServer) return;
            m_Found.Value = 0;
            m_Found2.Value = 0;
            m_Upgrades.Value = 0;
            m_Names.Value = default;
        }
    }
}
