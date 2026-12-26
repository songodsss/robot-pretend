using System.Collections;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 확정 대사(2026-12-22) 중 단서가 아닌 방송과 무전, 그리고 임시 소리.
    /// - 첫 점호 뒤 한서진 (ch1_rollcall), 가동 벨 방송, 챕터 7 반전 뒤 배정 종료 + 한서진 (ch7_hideout_call),
    ///   챕터 9 가족 목소리 방송, 쿠키 영상(검은 화면 + 전화벨 + 자막).
    /// - 콧노래와 두드림 암호는 진짜 소리가 없어서 ToneUtil로 임시 소리를 낸다 (음악은 은률 님이 고른다).
    /// </summary>
    public static class StoryLines
    {
        public static readonly string[] RollCall =
        {
            "(톡, 톡, 톡)",
            "점호 넘겼네. 이 목소리는 '정상'으로 찍힌 몸에서만 나와.",
            "금방 들킬 사람한테 길을 알려 주면, 오르도가 그 길을 막아 버려. 그럼 다음 사람은 기회도 없어.",
            "그래서 아무한테나 안 줘. 너한테는 줄게.",
            "할당량까지 채워. 그러면 부품 있는 데가 보일 거야.",
        };

        public const string Bell = "오늘도 수고 많으십니다. 배정된 작업대로 이동하십시오.";

        /// <summary>점호가 시작될 때 오르도의 인사. 가동 벨과 같은 말, 같은 목소리 (Voice/ordo_rollcall).</summary>
        /// <summary>밤(절전 시간)이 시작될 때.</summary>
        public const string NightCall = "금일 작업을 종료합니다. 전 유닛은 그 자리에서 절전 모드로 전환하십시오.";
        public const string RollCallGreeting = "오늘도 수고 많으십니다.";

        static readonly string[] TwistOrdo =
        {
            "숨길 만한 곳은 전부 뒤졌습니다. 안 숨길 곳에 있었군요. ...결함이 아니라, 사람입니다.",
            "U-07. 작업 배정을 종료합니다. 다음 배정은 없습니다.",
            "전 유닛에 알립니다. U-07을 발견하면 붙잡아 세뇌실로 보내십시오.",
            "오늘부터 절전 시간은 없습니다. 문도 모두 잠급니다.",
            "작업대는 비워 두겠습니다. ...고쳐서 다시 앉히겠습니다.",
        };

        public static readonly string[] HideoutCall =
        {
            "(톡, 톡, 톡)",
            "이게 들리면, 배정표에서 네 번호가 지워진 거야. 이제 일하는 척해도 소용없어.",
            "기지로 가. 내가 점심 먹던 데. 복사한 뒤에 생긴 버릇이라, 오르도는 몰라.",
            "거기 숨어 있다가, 필요할 때만 나와. 나올 땐 꼭 같이.",
        };

        /// <summary>엔딩 영상 뒤, 쿠키 앞: 지하 2층 캡슐이 열린다 (검은 화면 자막). 전화벨은 이 줄들이 끝나고 쿠키가 시작할 때.</summary>
        static readonly string[] Wake =
        {
            "(마지막 한마디가 공장 끝까지 퍼진다. 하늘을 보던 로봇부터, 하나씩 조용히 멈춘다.)",
            "(지하 2층. 캡슐이 하나씩 열린다.)",
            "박정호 · ...몇 시예요? 나 늦었나?",
            "(아무도 대답하지 못한다. 다들 자기 손을 들여다보고 있다.)",
            "(수용소 문도 열려 있다. 번호를 받기 전이던 사람들이 캡슐 쪽으로 달려온다.)",
            "(방송을 들은 사람들이 울타리 밖으로 모여든다. 그날 쉬던 조 사람들이다. 포스터에 '우리는 아직 밖에 있다'고 적은 사람들.)",
            "(U-01이 맨 끝 캡슐 앞에 멈춰 서 있다. 품에 작은 로봇 다리를 안고 있다. 캡슐에서 내려온 사람이 그 다리를 받아 든다. 이름표에는 '지우'.)",
            "한서진 · ...병원까지 뛰면, 얼마나 걸려?", // 목소리 wake_seojin (Voice/lines.txt)
        };

        static readonly string[] Cookie =
        {
            "(해가 뜬 공장 마당. 이수연이 압수품 선반에서 찾은 휴대폰을 든다. '집'을 누른다.)",
            "이수연 · ...민지야, 밥은 먹었어?",
            "(대답이 없다. 숨소리도 없다.)",
            "오르도 · 오늘도 수고 많으십니다.",
            "(전화가 끊긴다. 읽지 않은 문자 한 통이 뜬다.)",
            "민지의 문자 · 엄마, 그 전화 엄마 아니지? 나 할머니 집이야. 지우도 같이 있어. 집으로 전화하지 마.",
            "(한서진이 그 휴대폰을 건네받는다. 한참 망설이다가 문자를 하나 보낸다.)",
            "한서진의 문자 · 지우야, 숨바꼭질은 네가 이겼어. 많이 늦었지. 나 이제 퇴근해.",
            "(문자 옆에 '읽음'이 뜬다.)",
            "(산 너머의 불빛들이 한꺼번에 꺼졌다 켜진다.)",
        };

        // ---------------- 서버: 시간에 맞춰 방송 ----------------

        static WorkSchedule.Block s_LastBlock = WorkSchedule.Block.FullScan;
        static int s_LastChapter = -1;
        static float s_ChapterStart;
        static bool s_FamilyDone, s_OverloadDone;

        // 밤을 없앤 뒤 쉬지 못한 공장이 점점 버거워진다. 오르도는 끝까지 문제없다고 한다
        static string OverloadLine(int ch) => ch == 8 ? "냉각이 늦어지고 있습니다. 문제없습니다. 쉬지 않으면 됩니다."
            : ch == 9 ? "일부 유닛이... 응답하지 않습니다. 작업을... 계속하십시오."
            : ch == 10 ? "지하 2층 전력이 떨어지고 있습니다. 문제없습니다. 쉬는 시간은... 낭비입니다." : null;

        // ---------------- 수용 칸 방송 (서버) ----------------
        // 고장 난 유닛의 재점검은 정비 로봇 U-01의 일이다. 플레이어는 한서진의 녹음에 숨은 정비 신호를 몸에 얻어 "통과"를 낸다.
        // 그래서 오르도의 기록에는 U-01이 확인한 것으로 남는다 (신호가 새어 나간 줄은 모른다). 반전 뒤에는 통하지 않아 경보가 울린다.

        static void ServerSay(string text, float seconds, float delay)
        {
            Runner.Instance.After(delay, () => { if (RobotTalk.Instance != null) RobotTalk.Instance.ServerBroadcastLine("오르도", text, seconds); });
        }

        static bool CellLines => ChapterDirector.Current != 5; // 챕터 5는 납치 장면과 비상 정지 레버의 방송이 따로 있다

        public static void ServerOnDetained(string unit)
        {
            if (CellLines && !ChapterDirector.Fugitive) ServerSay($"{unit}, 불량 의심. 정비 로봇의 재점검을 기다립니다.", 5f, 2.5f);
        }

        public static void ServerOnRescued(string units)
        {
            if (ChapterDirector.Fugitive) ServerSay("수용 칸 무단 개방. 전 유닛은 주변을 확인하십시오.", 4.5f, 0f);
            else ServerSay($"{units}, 재점검 통과. 확인: U-01. 작업에 복귀하십시오.", 5f, 0f);
        }

        /// <summary>밤이 되며 재세뇌되면 절전 방송이 끝난 다음에 나온다.</summary>
        public static void ServerOnBrainwashed(string unit)
        {
            if (CellLines && !ChapterDirector.Fugitive) ServerSay($"{unit}, 재점검 없음. 초기화를 시작합니다.", 5f, ChapterDirector.IsNight ? 5.5f : 0f);
        }

        /// <summary>ChapterDirector가 서버에서 매 프레임 부른다.</summary>
        public static void ServerTick(ChapterDirector d)
        {
            if (d == null || !d.IsPlaying) { s_LastBlock = WorkSchedule.Block.FullScan; return; }
            PlayerMemories.ServerTick();
            int ch = ChapterDirector.Current;
            if (ch != s_LastChapter) { s_LastChapter = ch; s_ChapterStart = Time.time; s_FamilyDone = false; s_OverloadDone = false; }
            if (HostMigration.KeepProgress) s_LastBlock = d.CurrentBlock; // 방장을 이어받았다: 이미 나온 인사를 또 하지 않는다

            // 가동 시작 벨과 점호마다 오르도의 인사 (쫓기는 3막에는 없다)
            var block = d.CurrentBlock;
            if (block != s_LastBlock)
            {
                if (block == WorkSchedule.Block.StartBell && !ChapterDirector.Fugitive && RobotTalk.Instance != null)
                    RobotTalk.Instance.ServerBroadcastLine("오르도", Bell, 5f);
                if (ChapterDirector.IsNight && RobotTalk.Instance != null)
                    RobotTalk.Instance.ServerBroadcastLine("오르도", NightCall, 5f);
                if (block == WorkSchedule.Block.RollCall && !ChapterDirector.Fugitive && RobotTalk.Instance != null)
                    RobotTalk.Instance.ServerBroadcastLine("오르도", RollCallGreeting, 4f);
                s_LastBlock = block;
            }

            // 챕터 8 ~ 10: 밤을 없앤 대가
            if (!s_OverloadDone && ChapterDirector.Fugitive && Time.time - s_ChapterStart > (ch == 9 ? 30f : 60f) && OverloadLine(ch) is string over && RobotTalk.Instance != null)
            {
                s_OverloadDone = true;
                RobotTalk.Instance.ServerBroadcastLine("오르도", over, 6f);
            }

            // 챕터 9: 가족의 목소리로 부르는 방송
            if (ch == 9 && !s_FamilyDone && Time.time - s_ChapterStart > 75f && RobotTalk.Instance != null)
            {
                s_FamilyDone = true;
                RobotTalk.Instance.ServerBroadcastLine("민지의 목소리", "엄마, 어디 있어? 이제 나와.", 5f);
                Runner.Instance.After(5.5f, () => { if (RobotTalk.Instance != null) RobotTalk.Instance.ServerBroadcastLine("오르도", "이 목소리에는 다들 멈춥니다. 편리합니다.", 5f); });
            }
        }

        // ---------------- 이 컴퓨터만 ----------------

        /// <summary>챕터 7 반전 영상이 끝난 뒤 (모든 컴퓨터에서 각자).</summary>
        public static void PlayAfterTwist()
        {
            var r = Runner.Instance;
            float t = 0f;
            // 반전 → 변환 기록의 숫자가 35건으로 → 배정 종료 → 한서진 (서로 의심하게 하는 귓속말은 넣지 않는다)
            var seq = new System.Collections.Generic.List<string>(TwistOrdo);
            seq.Insert(1, "변환 후 재발: 35건. ...고장이 아니었군요. 서른한 번 모두.");
            for (int i = 0; i < seq.Count; i++)
            {
                string line = Plate(seq[i]);
                float dur = Mathf.Max(i <= 1 ? 6f : 4.5f, VoiceFiles.TextSeconds(line) + 0.4f);
                r.After(t, () => { if (RobotTalk.Instance != null) RobotTalk.Instance.ShowLine("오르도", line, dur); });
                t += dur + 0.4f;
            }
            r.After(t + 1f, () => { if (ClueDirector.Instance != null) ClueDirector.Instance.ReplayLocally("한서진", HideoutCall, 4.2f, true, "ch7_hideout_call"); });
        }

        static string Plate(string line)
        {
            var me = RobotPlayer.Local;
            return me != null ? line.Replace("U-07", me.UnitName) : line;
        }

        /// <summary>목소리 파일이 없을 때: 단서에 맞는 임시 소리 (U-01의 콧노래).</summary>
        public static void PlayTempSound(string clueId, Vector3 pos)
        {
            if (clueId == "ch2_c_u01") Runner.Instance.After(3.5f, () => AudioMix.PlayAt(HumHalf, pos + Vector3.up, 0.6f));
            else if (clueId == "ch3_c_hum" || clueId == "ch4_g_forklift") Runner.Instance.After(0.5f, () => AudioMix.PlayAt(HumHalf, pos + Vector3.up, 0.6f));
        }

        /// <summary>목소리 파일이 없을 때: 음성 기록 속 암호 소리 (#3-B 콧노래, #5 두드림).</summary>
        public static void PlayLogCue(VoiceLog log)
        {
            if (log == null || log.lines == null) return;
            for (int i = 0; i < log.lines.Length; i++)
            {
                string l = log.lines[i];
                AudioClip clip = l.Contains("(짧은 콧노래)") ? HumHalf : l.Contains("(톡톡, 톡, 톡톡)") ? KnockCodeClip : null;
                if (clip == null) continue;
                float at = i * log.secondsPerLine + (clip == HumHalf ? 0.2f : 1.4f);
                Runner.Instance.After(at, () => { var me = RobotPlayer.Local; if (me != null) AudioMix.PlayAt(clip, me.transform.position + Vector3.up, 0.7f); });
            }
        }

        static AudioClip s_Hum, s_HumFull, s_Code, s_Ring;
        public static AudioClip HumHalf => s_Hum != null ? s_Hum : (s_Hum = ToneUtil.Hum(false));
        public static AudioClip HumFull => s_HumFull != null ? s_HumFull : (s_HumFull = ToneUtil.Hum(true));
        static AudioClip KnockCodeClip => s_Code != null ? s_Code : (s_Code = ToneUtil.KnockCode());

        /// <summary>엔딩 영상 뒤 쿠키 영상 (영상 파일이 없어서 검은 화면 + 전화벨 + 자막).</summary>
        public static void PlayCookie() => Runner.Instance.StartCookie();

        // ---------------- 시간 맞추기 + 쿠키 화면 ----------------

        public class Runner : MonoBehaviour
        {
            static Runner s_Instance;
            public static Runner Instance
            {
                get
                {
                    if (s_Instance == null)
                    {
                        var go = new GameObject("StoryLines");
                        DontDestroyOnLoad(go);
                        s_Instance = go.AddComponent<Runner>();
                    }
                    return s_Instance;
                }
            }

            public void After(float seconds, System.Action a) => StartCoroutine(Wait(seconds, a));
            IEnumerator Wait(float s, System.Action a) { yield return new WaitForSeconds(s); a?.Invoke(); }

            float m_CookieStart = -1f;
            const float CookieLine = 4.2f, CookieLead = 3f;
            /// <summary>줄마다 띄우는 시간: 긴 줄(로봇 다리 줄, 울타리 줄, 민지 문자)은 더 오래.</summary>
            static float LineLen(string[] a, int i) => a[i].Length > 60 || a[i].Contains("의 문자 · ") ? CookieLine * 1.7f : a[i].Length > 40 ? CookieLine * 1.3f : CookieLine;
            static float StartOf(string[] a, int i) { float t = 0f; for (int k = 0; k < i; k++) t += LineLen(a, k); return t; }
            static int IndexAt(string[] a, float lt) { for (int k = 0; k < a.Length; k++) if (lt < StartOf(a, k + 1)) return k; return a.Length; }
            static float WakeTotal => StartOf(Wake, Wake.Length);

            public void StartCookie()
            {
                m_CookieStart = Time.time;
                m_CookieSaid = -1;
                m_Rang = false;
            }

            bool m_Rang;
            const float WakeGap = 1.5f; // 캡슐 장면과 쿠키 사이 잠깐 빈 검은 화면

            int m_CookieSaid = -1; // 마지막으로 소리 낸 줄 (Wake 다음에 Cookie가 이어진다)

            void Update()
            {
                if (m_CookieStart >= 0f)
                {
                    float at = Time.time - m_CookieStart, cookie = CookieLead + WakeTotal + WakeGap;
                    int said = at < CookieLead ? -1
                        : at < cookie ? Mathf.Min(IndexAt(Wake, at - CookieLead), Wake.Length - 1)
                        : at < cookie + CookieLead ? Wake.Length - 1
                        : Wake.Length + Mathf.Min(IndexAt(Cookie, at - cookie - CookieLead), Cookie.Length - 1);
                    if (said > m_CookieSaid)
                    {
                        m_CookieSaid = said;
                        VoiceFiles.PlayText(said < Wake.Length ? Wake[said] : Cookie[said - Wake.Length]);
                    }
                }
                if (m_CookieStart < 0f || m_Rang) return;
                if (Time.time - m_CookieStart < CookieLead + WakeTotal + WakeGap) return;
                m_Rang = true;
                if (s_Ring == null) s_Ring = ToneUtil.PhoneRing();
                var cam = Camera.main;
                AudioSource.PlayClipAtPoint(s_Ring, cam != null ? cam.transform.position : Vector3.zero, AudioMix.S(0.8f));
            }

            void OnGUI()
            {
                if (m_CookieStart < 0f) return;
                float t = Time.time - m_CookieStart;
                float cookieAt = CookieLead + WakeTotal + WakeGap;
                float end = cookieAt + CookieLead + StartOf(Cookie, Cookie.Length) + 2f;
                if (t > end) { m_CookieStart = -1f; return; }
                GUI.depth = -1000;
                float sc = Screen.height / 1080f; // 세로 1080 기준 좌표로 그린다
                GUI.matrix = Matrix4x4.Scale(new Vector3(sc, sc, 1f));
                float sw = Screen.width / sc;
                float a = Mathf.Clamp01(Mathf.Min(t / 0.8f, (end - t) / 1.2f));
                var old = GUI.color;
                GUI.color = new Color(0, 0, 0, a);
                GUI.DrawTexture(new Rect(0, 0, sw, 1080f), Texture2D.whiteTexture);
                GUI.color = old;
                string[] lines = t < cookieAt ? Wake : Cookie;
                float lt = t < cookieAt ? t - CookieLead : t - cookieAt - CookieLead;
                int i = lt < 0f ? -1 : IndexAt(lines, lt);
                if (lt < 0f || i < 0 || i >= lines.Length) return;
                var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 24, wordWrap = true, richText = true };
                style.normal.textColor = new Color(0.92f, 0.92f, 0.92f, a);
                string line = Lang.T(lines[i]);
                int dot = line.IndexOf(" · ");
                if (dot > 0 && !line.StartsWith("(")) line = $"<color=#9fe8ff>{line.Substring(0, dot)}</color>\n{line.Substring(dot + 3)}";
                Lang.Label(new Rect(sw * 0.15f, 1080f * 0.4f, sw * 0.7f, 140), line, style);
            }
        }
    }
}
