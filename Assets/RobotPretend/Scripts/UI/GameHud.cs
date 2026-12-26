using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 게임 화면 표시 (배터리, 의심 게이지, 목표, 펌웨어 경고, 자막 등).
    /// 프로토타입이라 Unity의 간단한 OnGUI로 그린다. 정식 UI는 나중에 따로 만든다.
    /// 화면 크기와 상관없이 1920x1080 기준으로 배치한다.
    /// </summary>
    public class GameHud : MonoBehaviour
    {
        bool m_ShowHelp = true;
        float m_HelpAutoHideAt = -1f;
        Texture2D m_White;
        Texture2D m_Noise;
        Color32[] m_NoisePixels;

        const float W = 1920f, H = 1080f;

        void Awake()
        {
            m_White = Texture2D.whiteTexture;
            m_Noise = new Texture2D(160, 90, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            m_NoisePixels = new Color32[160 * 90];
        }

        void Update()
        {
            if (GameInput.HelpPressed) m_ShowHelp = !m_ShowHelp;
            // OnGUI는 한 프레임에 여러 번 불려서 거기서 누름을 세면 폈다가 바로 접힌다
            if (GameInput.Pressed(GameInput.Act.Objective) && !BodyUnlock.Typing && !PlayerMemories.Runner.NamingOpen)
            {
                m_ObjOpen = !(m_ObjOpen || Time.time < m_ObjPeekUntil); // 잠깐 펴져 있을 때 누르면 접는다
                m_ObjPeekUntil = 0f;
            }

            var local = RobotPlayer.Local;
            if (local != null && m_HelpAutoHideAt < 0f) m_HelpAutoHideAt = Time.time + 20f;
            if (m_HelpAutoHideAt > 0f && Time.time > m_HelpAutoHideAt) { m_ShowHelp = false; m_HelpAutoHideAt = float.MaxValue; }

            var director = ChapterDirector.Instance;
            var nm = NetworkManager.Singleton;
            bool resultScreen = director != null && director.IsSpawned && !director.IsPlaying && !director.IsInLobby;
            if (resultScreen && !director.AutoContinues && nm != null && nm.IsHost)
            {
                if (GameInput.RestartPressed) director.RestartRpc();
                else if (GameInput.ReturnToBasePressed) director.ReturnToLobbyRpc();
            }
        }

        static Texture2D s_Black;
        /// <summary>모두 잡혀 챕터 시작으로 돌아갈 때: 암전 → 기록 복원 문구 → 서서히 밝아짐 (3.5초).</summary>
        static void DrawRestartFx()
        {
            float t = Time.time - ChapterDirector.RestartFxAt;
            if (t < 0f || t > 3.5f) return;
            if (s_Black == null) { s_Black = new Texture2D(1, 1); s_Black.SetPixel(0, 0, Color.black); s_Black.Apply(); }
            float a = t < 2.2f ? 1f : 1f - (t - 2.2f) / 1.3f;
            var prev = GUI.color;
            GUI.depth = -20;
            GUI.color = new Color(1f, 1f, 1f, a);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), s_Black);
            int dots = Mathf.Min(3, (int)(t * 3f));
            string line = $"<color=#ff6a5a>개체 기록 손상</color>\n챕터 {ChapterDirector.RestartFxChapter} 시작 지점 기록으로 복원 중" + new string('.', dots);
            ConnectionMenu.Label(new Rect(0, Screen.height * 0.42f, Screen.width, 120), line, 30, TextAnchor.MiddleCenter, new Color(0.6f, 1f, 0.75f, a));
            GUI.color = prev;
        }

        void OnGUI()
        {
            DrawRestartFx();
            if (CutscenePlayer.Playing)
            {
                // 컷신 동안엔 챕터 완료 카드를 멈춰 두었다가 컷신이 끝나면 보여 준다
                if (Time.time - m_ClearShownAt < 7f) m_ClearShownAt = Time.time;
                return;
            }
            var local = RobotPlayer.Local;
            if (local == null || !local.IsSpawned) return;

            float scale = Screen.height / H;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float w = Screen.width / scale; // 화면 비율이 16:9가 아니어도 가로 전체를 쓴다

            // 재세뇌됨: 화면이 까맣다. 소리만 먹먹하게 들린다 (말도, 두드리기도 못 한다)
            if (local.IsBrainwashed)
            {
                GUI.color = Color.black;
                GUI.DrawTexture(new Rect(0, 0, w, H), Texture2D.whiteTexture);
                GUI.color = Color.white;
                Label(new Rect(0, H / 2 - 60, w, 40), "…………", 30, TextAnchor.MiddleCenter, new Color(0.4f, 0.4f, 0.45f));
                if (ChapterDirector.Instance != null && ChapterDirector.Instance.CycleIndex > 0 && ChapterDirector.Instance.CycleElapsed < 8f)
                    Label(new Rect(0, H / 2 - 130, w, 40), "하루가 지났어요. 새 작업이 시작돼요.", 24, TextAnchor.MiddleCenter, new Color(0.6f, 0.6f, 0.65f));
                if (ChapterDirector.IsNight && local.Suspicion != null && local.Suspicion.IsBeingReformatted)
                    Label(new Rect(0, H / 2, w, 70), $"재세뇌되고 있어요. 먹먹한 소리만 들려요.\n아침까지 {WorkSchedule.Clock(ChapterDirector.Instance.SecondsLeft)}", 20, TextAnchor.MiddleCenter, new Color(0.5f, 0.5f, 0.55f));
                else
                    Label(new Rect(0, H / 2, w, 70), "재세뇌됐어요. 먹먹한 소리만 들려요.\n동료가 깨워 줄 때까지 기다려요.", 20, TextAnchor.MiddleCenter, new Color(0.5f, 0.5f, 0.55f));
                return;
            }

            var director = ChapterDirector.Instance;
            var fw = FirmwareUpdate.Instance;
            var guard = GuardRobot.Instance;
            var sus = local.Suspicion;
            var tutorial = TutorialDirector.Instance;
            bool inTutorial = tutorial != null && !tutorial.IsComplete;

            // 기억을 보는 중: 그림과 자막만 남긴다
            if (MemoryVisual.Holding) { DrawCaptions(w, director, ClueDirector.Instance, null); return; }

            if (inTutorial)
            {
                DrawTutorial(tutorial, w, local);
                // 걷기가 풀리기 전에는 다른 화면 표시를 숨긴다
                if (!local.Can(Ability.Move)) return;
            }

            if (inTutorial) tutorial.DrawGuide(local, w, H);

            float topUsed = 0f; // 위쪽 칸들이 차지한 곳의 아래 끝 (알림은 그 아래부터 쌓는다)
            // ---- 위: 숨은 기지 (로비) ----
            if (director != null && director.IsSpawned && director.IsInLobby)
            {
                DrawLobby(w, director);
            }
            // ---- 위: 챕터 / 목표 / 남은 시간 ----
            else if (director != null && director.IsSpawned && !inTutorial)
            {
                // 목표 칸: 평소엔 접혀서 한두 줄, 지시서 키(기본 O)로 펴고 접는다. 내용이 바뀌면 잠깐 펴서 보여 준다
                string fullObjective = director.GetObjectiveText() ?? "";
                string key = System.Text.RegularExpressions.Regex.Replace(fullObjective, @"\d+:\d\d|\(\d+/\d+\)|\d+%", "");
                if (key != m_ObjLastKey) { if (m_ObjLastKey != null) m_ObjPeekUntil = Time.time + 6f; m_ObjLastKey = key; }
                bool open = m_ObjOpen || Time.time < m_ObjPeekUntil;
                string objective = open ? ExpandedObjective(fullObjective) : CollapsedObjective(fullObjective);
                const float panelW = 760f, fs = 16f, lh = 22f;
                objective = Lang.T(objective); // 접고 펴는 셈은 한국어 글로 하고, 그다음에 바꾼다
                int objLines = CountLines(objective, Lang.IsEnglish ? 88 : 48);
                float objH = objLines * lh + 4f;
                float px = w / 2 - panelW / 2;
                ConnectionMenu.PanelBox(new Rect(px, 10, panelW, 58 + objH + 22));
                Label(new Rect(px + 16, 14, 440, 28), director.ChapterTitle, 20, TextAnchor.MiddleLeft, new Color(1f, 0.85f, 0.35f));
                int scan = Mathf.CeilToInt(director.SecondsToScan);
                if (ChapterDirector.IsNight)
                    Label(new Rect(px + panelW - 316, 14, 300, 28), $"아침까지 {WorkSchedule.Clock(director.SecondsLeft)}", 18, TextAnchor.MiddleRight, new Color(0.6f, 0.75f, 1f));
                else
                Label(new Rect(px + panelW - 316, 14, 300, 28), $"전수 검사까지 {scan / 60:0}:{scan % 60:00}", 18, TextAnchor.MiddleRight,
                    scan < 60 ? new Color(1f, 0.4f, 0.3f) : Color.white);
                var slot = director.CurrentSlot;
                int nxt = Mathf.CeilToInt(director.SecondsToNextBlock);
                Label(new Rect(px + 16, 40, panelW - 32, 24),
                    $"<color=#7FE8FF>[{slot.name}]</color> {(ChapterDirector.Fugitive ? FugitiveHint(slot) : slot.task)}  <color=#888888>(다음까지 {nxt / 60:0}:{nxt % 60:00})</color>", 16, TextAnchor.MiddleLeft);
                Label(new Rect(px + 16, 64, panelW - 32, objH), objective, (int)fs, TextAnchor.UpperLeft);
                Label(new Rect(px + 16, 64 + objH, panelW - 32, 20),
                    open ? "<color=#999999>[O] 접기</color>" : "<color=#999999>[O] 펴기</color>", 13, TextAnchor.MiddleRight);
                float objBottom = 64 + objH + 24;
                topUsed = objBottom + (director.IsAssembling ? 22f : 4f);

                if (director.IsAssembling)
                    Bar(new Rect(w / 2 - 300, objBottom + 4, 600, 14), director.Assembly01, new Color(0.3f, 1f, 0.5f));

                // 중요한 일정이 다가오면 크게 (점호, 펌웨어 정지, 마감, 전수 검사)
                if (director.IsPlaying)
                {
                    int ni = WorkSchedule.IndexAt(director.CycleElapsed) + 1;
                    if (ni < WorkSchedule.Slots.Length)
                    {
                        var upNext = WorkSchedule.Slots[ni];
                        bool duty = !ChapterDirector.Fugitive;
                        bool important = upNext.block == WorkSchedule.Block.Firmware1 || upNext.block == WorkSchedule.Block.Firmware2
                            || (duty && (upNext.block == WorkSchedule.Block.RollCall || upNext.block == WorkSchedule.Block.Closing || upNext.block == WorkSchedule.Block.FullScan || upNext.block == WorkSchedule.Block.Night));
                        float left = director.SecondsToNextBlock;
                        if (important && left <= 45f)
                        {
                            int sec = Mathf.CeilToInt(left);
                            bool urgent = left <= 15f;
                            float pulse = urgent ? 0.65f + 0.35f * Mathf.Abs(Mathf.Sin(Time.time * 5f)) : 1f;
                            Color c = urgent ? new Color(1f, 0.35f, 0.25f, pulse) : new Color(1f, 0.8f, 0.3f);
                            var box = new Rect(w / 2 - 380, objBottom + 22, 760, 78);
                            topUsed = box.yMax;
                            ConnectionMenu.PanelBox(box);
                            Label(new Rect(box.x, box.y + 4, box.width, 42), $"{upNext.name}까지 {sec / 60:0}:{sec % 60:00}", 34, TextAnchor.MiddleCenter, c);
                            Label(new Rect(box.x, box.y + 46, box.width, 26), upNext.block == WorkSchedule.Block.RollCall ? RollCallGuide.StatusText(local, out _) : upNext.task, 19, TextAnchor.MiddleCenter, new Color(0.9f, 0.9f, 0.9f));
                        }
                    }
                    if (RollCallGuide.InCall)
                    {
                        // 점호 중: 줄 안에 있는지 바로 알 수 있게
                        int sec = Mathf.CeilToInt(director.SecondsToNextBlock);
                        string status = RollCallGuide.StatusText(local, out bool inside);
                        var box = new Rect(w / 2 - 380, objBottom + 22, 760, 78);
                            topUsed = box.yMax;
                        ConnectionMenu.PanelBox(box);
                        Label(new Rect(box.x, box.y + 4, box.width, 42), $"점호 중 {sec / 60:0}:{sec % 60:00}", 34, TextAnchor.MiddleCenter, inside ? new Color(0.45f, 1f, 0.6f) : new Color(1f, 0.35f, 0.25f));
                        Label(new Rect(box.x, box.y + 46, box.width, 26), status, 19, TextAnchor.MiddleCenter, new Color(0.9f, 0.9f, 0.9f));
                    }
                    RollCallGuide.DrawMarker(local, w, H);
                    BenchGuide.Draw(local, w, H);
                }

                DrawChapterClear(w, director);
            }

            // ---- 왼쪽 아래: 내 상태 ----
            float bx = 30, by = H - 190;
            ConnectionMenu.PanelBox(new Rect(bx - 12, by - 12, 440, 182));
            if (sus != null && director != null && director.IsPlaying && !inTutorial && !ChapterDirector.Fugitive)
            {
                // 이번 사이클 작업 할당량 (조립 블록에 작업대에서 작업 동작 한 번 = 1개)
                ConnectionMenu.PanelBox(new Rect(bx - 12, by - 56, 440, 38));
                string q = sus.QuotaMet ? $"<color=#88ff99>작업 할당량 {sus.QuotaDone}/{sus.Quota} 완료</color>"
                                        : $"작업 할당량 <color=#ffd36b>{sus.QuotaDone}/{sus.Quota}</color>  <color=#aaaaaa>· 조립 블록에 내 작업대에서</color>";
                Label(new Rect(bx, by - 52, 420, 30), q, 17, TextAnchor.MiddleLeft);
            }
            Label(new Rect(bx, by, 400, 30), $"나: {local.TeamName}", 22, TextAnchor.MiddleLeft, new Color(0.6f, 1f, 1f));
            var voice = local.GetComponent<VoiceChat>();
            if (voice != null)
            {
                string mic = !voice.HasMicrophone ? "<color=#888888>마이크 없음</color>"
                    : voice.IsSpeaking ? "<color=#ff7766>● 말하는 중</color>"
                    : (voice.pushToTalk ? "<color=#88aa99>[V] 말하기</color>" : "<color=#88aa99>자동 음성</color>");
                Label(new Rect(bx + 200, by, 200, 30), mic, 18, TextAnchor.MiddleRight);
            }
            Label(new Rect(bx, by + 36, 120, 26), "배터리", 20, TextAnchor.MiddleLeft);
            Bar(new Rect(bx + 110, by + 42, 290, 16), local.Battery01, new Color(0.2f, 0.9f, 1f));
            if (sus != null)
            {
                Label(new Rect(bx, by + 72, 120, 26), GaugeStage.Current, 20, TextAnchor.MiddleLeft);
                Color sc = Color.Lerp(new Color(1f, 0.85f, 0.2f), new Color(1f, 0.15f, 0.1f), sus.Value01);
                Bar(new Rect(bx + 110, by + 78, 290, 16), sus.Value01, sc);
                if (sus.Record01 > 0.005f)
                {
                    // 오르도의 기록선: 게이지가 여기 밑으로는 안 내려간다
                    var oc = GUI.color;
                    GUI.color = new Color(0.25f, 0.02f, 0.02f, 0.85f);
                    GUI.DrawTexture(new Rect(bx + 110, by + 78, 290 * Mathf.Clamp01(sus.Record01), 16), m_White);
                    GUI.color = Color.white;
                    GUI.DrawTexture(new Rect(bx + 110 + 290 * Mathf.Clamp01(sus.Record01) - 1, by + 74, 2, 24), m_White);
                    GUI.color = oc;
                }
                string seen = sus.IsSeen ? (sus.SeenByGuard ? "<color=#ff5544>경비 로봇이 보고 있음!</color>" : "<color=#ff5544>감시 카메라에 찍히는 중!</color>") : "<color=#88aa99>안 보이는 곳</color>";
                string why = SuspicionMeter.ReasonText(sus.CurrentReason);
                if (why != null) Label(new Rect(bx, by + 134, 420, 28), ChapterDirector.Fugitive ? $"<color=#ffb070>▲ 추적 상승: {why}</color>" : $"<color=#ffb070>▲ 의심 상승: {why}</color>", 18, TextAnchor.MiddleLeft);
                float jam = local.JamSecondsHere;
                if (local.IsDisguised) seen += $"  <color=#7fffd4>스캔 위장 {Mathf.CeilToInt(local.DisguiseSecondsLeft)}초</color>";
                else if (jam > 0f) seen += $"  <color=#66e6ff>통신 방해 {Mathf.CeilToInt(jam)}초</color>";
                Label(new Rect(bx, by + 106, 400, 30), seen, 20, TextAnchor.MiddleLeft);
            }

            // ---- 오른쪽 위: 동료가 잡혔거나 잡히기 직전일 때만 크게 ----
            // 게이지를 늘 보여 주지 않는다: 평소 상태는 서로 말로 알려야 한다
            float py = 140;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || p == local || p.Suspicion == null) continue;
                bool caught = p.Suspicion.IsCaptured || p.Suspicion.IsDetained;
                // 경계에서 깜빡거리지 않게, 켜지는 값과 꺼지는 값을 다르게
                if (p.Suspicion.Value01 >= DangerOn) m_InDanger.Add(p);
                else if (p.Suspicion.Value01 < DangerOff) m_InDanger.Remove(p);
                if (p.IsBrainwashed || (!caught && !m_InDanger.Contains(p))) continue;
                float beat = 0.6f + 0.4f * Mathf.Abs(Mathf.Sin(Time.time * (caught ? 2.5f : 5f)));
                Color c = caught ? new Color(1f, 0.3f, 0.25f) : new Color(1f, 0.65f, 0.2f);
                var box = new Rect(w - 360, py, 340, 72);
                ConnectionMenu.PanelBox(box);
                var oldColor = GUI.color;
                GUI.color = new Color(c.r, c.g, c.b, beat);
                GUI.DrawTexture(new Rect(box.x, box.y, 8, box.height), m_White);
                GUI.color = oldColor;
                Label(new Rect(box.x + 22, box.y, 190, box.height), p.TeamName, 26, TextAnchor.MiddleLeft);
                Label(new Rect(box.x + 212, box.y, 114, box.height), caught ? "잡힘" : "위험", 32, TextAnchor.MiddleRight, new Color(c.r, c.g, c.b, beat));
                py += 80;
            }
            m_InDanger.RemoveWhere(p => p == null);

            // ---- 가운데: 경고 · 알림 ----
            // 알림들은 위에서부터 차례로 쌓는다 (예전엔 칸마다 높이를 정해 둬서 둘이 동시에 뜨면 겹쳤다)
            m_StackY = Mathf.Max(150f, topUsed + 8f);
            if (fw != null && fw.IsWarning)
                Banner(w, 0, $"펌웨어 업데이트 {Mathf.CeilToInt(fw.SecondsLeftInPhase)}초 전 - 멈출 준비!", new Color(1f, 0.85f, 0.2f));
            else if (fw != null && fw.IsFrozen)
                Banner(w, 0, $"펌웨어 업데이트 중 - 움직이지 마세요! ({Mathf.CeilToInt(fw.SecondsLeftInPhase)})", new Color(1f, 0.35f, 0.25f));

            float rescue = director != null ? director.RescueProgress : -1f;
            bool someoneBrainwashed = false;
            bool reformatting = false; // 밤사이 수용 칸에서 재세뇌되는 중: 아침에야 찾으러 갈 수 있다
            foreach (var p in RobotPlayer.All)
                if (p != local && p.IsBrainwashed)
                {
                    if (p.Suspicion != null && p.Suspicion.IsBeingReformatted) reformatting = true;
                    else someoneBrainwashed = true;
                }

            if (director != null && director.IsCheckpointPending)
                Banner(w, 0, "움직일 수 있는 동료가 없어요! 이 챕터의 시작 지점으로 돌아가요...", new Color(1f, 0.4f, 0.4f));
            else if (sus != null && sus.IsDetained)
            {
                if (rescue >= 0f)
                    Banner(w, 0, $"동료가 구하는 중... {Mathf.RoundToInt(rescue * 100f)}%", new Color(0.5f, 1f, 0.7f));
                else if (director != null && director.BotRescueSecondsLeft >= 0f)
                    Banner(w, 0, $"재세뇌까지 {Mathf.CeilToInt(director.BotRescueSecondsLeft)}초!\nAI 동료가 구하러 오고 있어요", new Color(1f, 0.3f, 0.3f), 96);
                else if (director != null && director.SecondsToBrainwash(sus) >= 0f)
                    Banner(w, 0, $"재세뇌까지 {WorkSchedule.Clock(director.SecondsToBrainwash(sus))}\n그 전에 동료가 제어판에서 구할 수 있어요", new Color(1f, 0.3f, 0.3f), 96);
                else
                    Banner(w, 0, $"{CellPlace}에 갇혔어요\n동료가 옆 패널에서 구할 수 있어요", new Color(1f, 0.4f, 0.4f), 96);
            }
            else if (rescue >= 0f)
                Banner(w, 0, $"구하는 중... {Mathf.RoundToInt(rescue * 100f)}% · 떠나지 마세요", new Color(0.5f, 1f, 0.7f));
            else if (someoneBrainwashed && !local.IsBrainwashed)
                Banner(w, 0, sus != null && sus.KeyCharged
                    ? "동료가 재세뇌됐어요! 습관 없는 로봇 앞에서 [Y]\n엉뚱한 로봇에 틀면 큰 소리가 나요"
                    : Ch8Raid.HideoutLost ? "동료가 재세뇌됐어요!\n녹음기부터 충전기에서 충전하세요" : "동료가 재세뇌됐어요!\n녹음기부터 숨은 기지에서 충전하세요", new Color(1f, 0.55f, 0.35f), 96);
            else if (HoldingCell.AnyoneDetained())
            {
                float soonest = -1f;
                foreach (var p in RobotPlayer.All)
                {
                    float left = director != null ? director.SecondsToBrainwash(p.Suspicion) : -1f;
                    if (left >= 0f && (soonest < 0f || left < soonest)) soonest = left;
                }
                if (soonest >= 0f)
                    Banner(w, 0, $"동료가 {CellPlace}에 갇혔어요!\n재세뇌까지 {WorkSchedule.Clock(soonest)} · 제어판 [F]", new Color(1f, 0.45f, 0.3f), 96);
                else
                    Banner(w, 0, $"동료가 {CellPlace}에 갇혔어요! 제어판 [F]", new Color(1f, 0.6f, 0.3f));
            }
            else if (reformatting && !(guard != null && guard.IsChasing))
                Banner(w, 0, "동료가 재세뇌되고 있어요\n아침에 로봇들 사이로 돌아와요", new Color(1f, 0.55f, 0.35f), 96);
            else if (guard != null && guard.IsChasing)
                Banner(w, 0, sus != null && sus.Value >= SuspicionMeter.Max
                    ? "경비가 쫓아와요! 시야에서 벗어나세요"
                    : "경비가 누군가를 쫓고 있어요", new Color(1f, 0.55f, 0.3f));
            else if (WorkAssignment.Banner != null)
                Banner(w, 0, WorkAssignment.Banner, new Color(0.55f, 0.9f, 1f), 96);
            else if (guard != null && guard.IsCharging)
                Banner(w, 0, $"경비 로봇 충전 중 · 약 {Mathf.CeilToInt(guard.ChargeSecondsLeft)}초", new Color(0.55f, 0.9f, 1f));

            // ---- 새 능력 알림 ----
            string toast = director != null ? director.Toast : null;
            if (toast != null) Banner(w, 0, toast, new Color(0.5f, 1f, 1f), 96);
            var clues = ClueDirector.Instance;
            string clueToast = clues != null ? clues.Toast : null;
            if (clueToast != null) Banner(w, 0, clueToast, new Color(1f, 0.85f, 0.45f), 72);

            TopFree = m_StackY;

            // ---- 아래 가운데: 상호작용 / 작업 안내 ----
            string hint = local.Can(Ability.Interact) ? local.GetInteractHint() : null;
            int workStep = -1;
            if (local.NextWorkKey != '\0')
            {
                hint = (hint != null ? hint + "\n" : "") + (local.Has(RobotPlayer.Flag.InTutorial) ? $"{local.WorkKeysText} 조이기" : !local.AtMyBench ? $"{local.WorkKeysText} 내 작업대가 아니라 안 세요" : $"{local.WorkKeysText} 나사 {local.ScrewNumber}/{RobotPlayer.ScrewsPerPart}");
                workStep = local.WorkStep;
            }
            if (local.Has(RobotPlayer.Flag.Charging)) hint = "<color=#66eeff>충전 중...</color>" + (hint != null ? "\n" + hint : "");
            bool asking = RobotTalk.Instance != null && RobotTalk.Instance.IsAsking;
            if (hint != null && !asking) DrawInteractPrompt(w, hint, workStep);

            // ---- 맨 아래 가운데: 소지품 칸 1~5 ----
            DrawHotbar(w, local, director);

            DrawCaptions(w, director, clues, inTutorial ? tutorial : null);

            // ---- 결과 ----
            bool clearCard = director != null && director.AutoContinues && Time.time - m_ClearShownAt < ClearSeconds; // 챕터 완료 카드가 떠 있는 동안은 겹치지 않게
            if (director != null && director.IsSpawned && !director.IsPlaying && !director.IsInLobby && !clearCard)
            {
                bool win = director.CurrentState == ChapterDirector.State.Escaped;
                ConnectionMenu.PanelBox(new Rect(w / 2 - 420, 400, 840, 220));
                Label(new Rect(w / 2 - 400, 420, 800, 80), win ? $"{director.ChapterTitle} 완료" : "전수 검사에 걸렸어요", 54, TextAnchor.MiddleCenter,
                    win ? new Color(0.5f, 1f, 0.6f) : new Color(1f, 0.45f, 0.4f));
                var nm = NetworkManager.Singleton;
                string sub = win && director.AutoContinues
                    ? director.Chapter == 3 ? "저장됐어요 · 동료가 영상을 다 보면 이어서 갑니다..." : "저장됐어요 · 다음 구역으로 이어서 갑니다..."
                    : nm != null && nm.IsHost ? "[R] 다시 하기   [B] 숨은 기지로" : "호스트가 고르길 기다리는 중...";
                Label(new Rect(w / 2 - 400, 520, 800, 60), sub, 24, TextAnchor.MiddleCenter);
            }

            // ---- 마우스 / 도움말 ----
            if (PlayerCamera.Instance != null && !PlayerCamera.Instance.InputEnabled && !PauseMenu.IsOpen)
                Label(new Rect(w / 2 - 400, H / 2 - 20, 800, 40), "화면을 클릭하면 시작해요", 24, TextAnchor.MiddleCenter, new Color(1f, 1f, 0.7f));

            if (inTutorial) return;
            if (m_ShowHelp) DrawHelp(w, local, someoneBrainwashed && sus != null && sus.KeyCharged);
            else Label(new Rect(w - 260, H - 40, 240, 30), "[H] 조작법", 18, TextAnchor.MiddleRight, new Color(1f, 1f, 1f, 0.7f));
        }

        void DrawCaptions(float w, ChapterDirector director, ClueDirector clues, TutorialDirector tutorial)
        {
            // ---- 자막 (음성 기록) ----
            string line = director != null ? director.GetVoiceLogLine() : null;
            string speaker = "한서진";
            if (line == null && clues != null && clues.CurrentLine != null)
            {
                line = clues.CurrentLine;
                speaker = clues.CurrentSpeaker;
            }
            if (line != null)
            {
                // 튜토리얼 목소리 자막이 떠 있으면 그 위로 (오르도 방송 칸보다도 위)
                float capY = tutorial != null && tutorial.VoiceLine != null ? H - 366f : H - 190f;
                var cap = CaptionRect(w, capY, 70);
                ConnectionMenu.PanelBox(cap);
                string who = string.IsNullOrEmpty(speaker) ? "" : $"<color=#ffd36b>{speaker}:</color> ";
                Label(new Rect(cap.x + 20, capY + 4, cap.width - 40, 62), who + line, CaptionSize(speaker + line, cap.width, 24), TextAnchor.MiddleCenter);
            }

            // ---- 로봇 말투 시험 / 오르도 방송 ----
            if (RobotTalk.Instance != null) RobotTalk.Instance.Draw(w, H);
        }

        /// <summary>조작법: 지금 쓸 수 있는 키만, 키 그림과 한 단어로. 못 푼 능력은 보여 주지 않는다 (뒷이야기도 안 새게).</summary>
        void DrawHelp(float w, RobotPlayer local, bool canWake)
        {
            var keys = m_HelpKeys;
            keys.Clear();
            keys.Add("[WASD] 걷기");
            keys.Add("[Space] 점프");
            keys.Add("[F] 손 쓰기");
            keys.Add("[Q] [E] 작업");
            keys.Add("[V] 말하기");
            keys.Add("[K] 두드리기");
            keys.Add("[T] 메모");
            keys.Add("[J] 수첩");
            keys.Add("[Tab] 지도");
            keys.Add("[O] 목표");
            keys.Add("[M] 음악");
            keys.Add("[Esc] 메뉴");
            if (SteamLobby.Instance != null && SteamLobby.Instance.InLobby && NetworkManager.Singleton != null && NetworkManager.Singleton.IsHost) keys.Add("[I] 친구 초대");
            int basic = keys.Count;
            if (local.Can(Ability.Run)) keys.Add("[Shift] 질주");
            if (local.Can(Ability.Dash)) keys.Add("[Ctrl] 대시");
            if (local.Can(Ability.SuperJump)) keys.Add("[Shift] + [Space] 슈퍼점프");
            if (local.Can(Ability.Jam)) keys.Add("[G] 통신 방해");
            if (local.Can(Ability.Disguise)) keys.Add("[X] 스캔 위장");
            if (canWake) keys.Add("[Y] 동료 깨우기");

            const float row = 36f, col = 225f;
            int basicRows = (basic + 1) / 2, powers = keys.Count - basic;
            float height = 56f + basicRows * row + (powers > 0 ? 10f + powers * row : 0f) + 46f;
            var r = new Rect(w - 500, H - 30 - height, 480, height);
            ConnectionMenu.PanelBox(r);
            Label(new Rect(r.x + 20, r.y + 10, 240, 36), "조작법", 22, TextAnchor.MiddleLeft, new Color(1f, 0.85f, 0.35f));
            Label(new Rect(r.xMax - 180, r.y + 10, 160, 36), "[H] 닫기", 17, TextAnchor.MiddleRight, new Color(1f, 1f, 1f, 0.7f));
            float y = r.y + 54f;
            for (int i = 0; i < basic; i++)
                Label(new Rect(r.x + 20 + i % 2 * col, y + i / 2 * row, col - 10f, row), keys[i], 19, TextAnchor.MiddleLeft);
            y += basicRows * row + 10f;
            for (int i = basic; i < keys.Count; i++, y += row)
                Label(new Rect(r.x + 20, y, r.width - 40, row), keys[i], 19, TextAnchor.MiddleLeft, new Color(0.6f, 1f, 1f));
            Label(new Rect(r.x + 20, r.yMax - 42, r.width - 40, 32), "카메라 앞에서는 평범한 로봇처럼!", 18, TextAnchor.MiddleLeft, new Color(0.67f, 0.8f, 1f));
        }
        readonly System.Collections.Generic.List<string> m_HelpKeys = new System.Collections.Generic.List<string>();

        void DrawLobby(float w, ChapterDirector director)
        {
            var nm = NetworkManager.Singleton;
            bool host = nm != null && nm.IsHost;
            bool resume = host && SaveGame.ResumeRequested;
            float height = resume ? 146f : 116f;
            ConnectionMenu.PanelBox(new Rect(w / 2 - 400, 12, 800, height));
            Label(new Rect(w / 2 - 380, 18, 400, 34), "숨은 기지", 26, TextAnchor.MiddleLeft, new Color(1f, 0.75f, 0.45f));
            Label(new Rect(w / 2 + 80, 18, 300, 34), $"모인 동료 {RobotPlayer.All.Count}/4", 22, TextAnchor.MiddleRight);
            var steam = SteamLobby.Instance;
            string todo = !host ? "방장이 출발하길 기다리는 중"
                : steam != null && steam.InLobby ? "단말기에서 [F] 출발   [I] 친구 초대" : "단말기에서 [F] 출발";
            float y = 54f;
            Label(new Rect(w / 2 - 380, y, 760, 36), todo, 22, TextAnchor.MiddleLeft);
            y += 36f;
            if (resume) { Label(new Rect(w / 2 - 380, y, 760, 30), "<color=#7FE8FF>작업 재개: " + SaveGame.Summary() + "</color>", 18, TextAnchor.MiddleLeft); y += 30f; }
            Label(new Rect(w / 2 - 380, y, 760, 32), $"<color=#7fd8ff>AI 동료: {(CoopBots.Enabled ? "켜짐" : "꺼짐")}</color>" + (host ? "   <color=#888888>[Esc] 바꾸기</color>" : ""), 17, TextAnchor.MiddleLeft);
        }

        float m_StackY = 150f;
        /// <summary>위쪽에서 목표 칸과 알림이 끝나고 비어 있는 첫 높이 (세로 1080 기준). 챕터별 안내 글은 여기부터 쓴다.</summary>
        public static float TopFree { get; private set; } = 150f;

        /// <summary>아래 가운데 자막 칸. 왼쪽 아래 내 상태 칸(오른쪽 끝 458)과 겹치지 않는 너비로.</summary>
        public static Rect CaptionRect(float w, float y, float height)
        {
            float width = Mathf.Clamp(w - 2f * 470f, 800f, 1120f);
            return new Rect(w / 2f - width / 2f, y, width, height);
        }

        /// <summary>자막 글씨 크기: 두 줄에 안 들어갈 만큼 길면 조금 작게.</summary>
        public static int CaptionSize(string text, float width, int size) =>
            !Lang.IsEnglish && text != null && text.Length * size > (width - 40f) * 1.9f ? Mathf.RoundToInt(size * 0.82f) : size;

        // 동료 위험 표시: 의심이 이만큼 차면 켜지고, 이 아래로 내려가면 꺼진다
        const float DangerOn = 0.8f, DangerOff = 0.7f;
        readonly System.Collections.Generic.HashSet<RobotPlayer> m_InDanger = new System.Collections.Generic.HashSet<RobotPlayer>();

        /// <summary>
        /// 상호작용 안내: 화면 가운데 조준점 아래에 (대화창과 안 겹치게). 칸 너비는 글 길이에 맞춘다.
        /// workStep: 0 이상이면 마지막 줄이 작업대 안내이고, 그 차례의 키만 밝다.
        /// </summary>
        static GUIStyle s_Measure;
        void DrawInteractPrompt(float w, string hint, int workStep)
        {
            if (s_Measure == null) s_Measure = new GUIStyle(GUI.skin.label) { richText = true, alignment = TextAnchor.MiddleCenter };
            string[] lines = Lang.T(hint).Split('\n');
            const float MaxW = 820f;
            var heights = new float[lines.Length];
            float innerW = 200f, boxH = 20f;
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0) lines[i] = "<color=#bbbbbb>" + lines[i] + "</color>";
                lines[i] = GameInput.Localize(lines[i]);
                s_Measure.fontSize = i == 0 ? 26 : 19;
                s_Measure.wordWrap = false;
                var content = new GUIContent(lines[i]);
                float need = KeyCap.Width(lines[i], s_Measure);
                if (need < 0f) need = s_Measure.CalcSize(content).x + 4f;
                innerW = Mathf.Max(innerW, Mathf.Min(MaxW, need));
                // 한 줄에 안 들어가는 글은 두 줄로 넘어가도 잘리지 않게
                s_Measure.wordWrap = true;
                heights[i] = need > MaxW ? s_Measure.CalcHeight(content, MaxW) + 4f : i == 0 ? 42f : 32f;
                boxH += heights[i];
            }
            var r = new Rect(w / 2 - innerW / 2 - 24f, H * 0.58f, innerW + 48f, boxH);
            ConnectionMenu.PanelBox(r);
            // 왼쪽 강조 띠 (살짝 깜빡인다)
            var oc = GUI.color;
            GUI.color = new Color(1f, 0.8f, 0.25f, 0.75f + 0.25f * Mathf.Sin(Time.time * 5f));
            GUI.DrawTexture(new Rect(r.x, r.y, 6, r.height), m_White);
            GUI.color = oc;
            float ly = r.y + 10f;
            for (int i = 0; i < lines.Length; i++)
            {
                var line = new Rect(r.x + 24f, ly, innerW, heights[i]);
                s_Measure.fontSize = i == 0 ? 26 : 19;
                s_Measure.normal.textColor = Color.white;
                int step = workStep >= 0 && i == lines.Length - 1 ? workStep : -1;
                if (!KeyCap.Draw(line, lines[i], s_Measure, step)) Lang.Label(line, lines[i], s_Measure);
                ly += heights[i];
            }
        }

        /// <summary>소지품 칸 1~5. 작은 부품을 넣어 두는 곳. 열쇠 물건(출입 해킹기)은 빈 칸에 금색으로 보인다.</summary>
        void DrawHotbar(float w, RobotPlayer local, ChapterDirector director)
        {
            const float size = 72f, gap = 8f;
            float total = Part.SlotCount * size + (Part.SlotCount - 1) * gap;
            float x0 = w / 2 - total / 2, y = H - size - 16f;
            string held = null;
            foreach (var p in Part.All) if (p.IsHeldBy(local.PlayerId)) { held = p.DisplayName; break; }
            bool keyItem = director != null && director.Chapter == 1 && director.HatchOpen && !director.GateKeyUsed && ChapterGate.For(1) != null && ChapterGate.For(1).NeedsKey;
            bool keyShown = false;
            for (int i = 0; i < Part.SlotCount; i++)
            {
                var r = new Rect(x0 + i * (size + gap), y, size, size);
                ConnectionMenu.PanelBox(r);
                Label(new Rect(r.x + 5, r.y + 2, 20, 20), (i + 1).ToString(), 15, TextAnchor.UpperLeft, new Color(1f, 1f, 1f, 0.6f));
                var part = Part.StashedIn(local.PlayerId, i);
                string name = part != null ? part.DisplayName : null;
                Color c = Color.white;
                if (name == null && keyItem && !keyShown) { name = "출입\n해킹기"; c = new Color(1f, 0.83f, 0.35f); keyShown = true; }
                if (name != null) Label(new Rect(r.x + 3, r.y + 18, size - 6, size - 22), name, 15, TextAnchor.MiddleCenter, c);
            }
            if (held != null)
                Label(new Rect(x0, y - 30, total, 26), $"손: <color=#ffd36b>{held}</color>", 18, TextAnchor.MiddleCenter);
        }

        static string CellPlace => HoldingCell.Instance != null ? HoldingCell.Instance.place : "정비실";

        void Banner(float w, float y, string text, Color color, float height = 70f)
        {
            y = m_StackY;
            m_StackY += height + 8f;
            ConnectionMenu.PanelBox(new Rect(w / 2 - 520, y, 1040, height));
            Label(new Rect(w / 2 - 500, y + 4, 1000, height - 8), text, height > 70f ? 26 : 30, TextAnchor.MiddleCenter, color);
        }

        /// <summary>오프닝 튜토리얼 화면: 깜깜한 화면, 지직 잡음, 시스템 글자, 머릿속 목소리, 할 일.</summary>
        void DrawTutorial(TutorialDirector tut, float w, RobotPlayer local)
        {
            var full = new Rect(0, 0, w, H);
            var old = GUI.color;

            if (tut.BlackAlpha > 0.001f)
            {
                GUI.color = new Color(0f, 0f, 0f, tut.BlackAlpha);
                GUI.DrawTexture(full, m_White);
            }
            if (tut.StaticAmount > 0.001f)
            {
                for (int i = 0; i < m_NoisePixels.Length; i++)
                {
                    byte v = (byte)Random.Range(0, 256);
                    m_NoisePixels[i] = new Color32(v, v, v, 255);
                }
                m_Noise.SetPixels32(m_NoisePixels);
                m_Noise.Apply(false);
                GUI.color = new Color(1f, 1f, 1f, tut.StaticAmount * 0.55f);
                GUI.DrawTexture(full, m_Noise);
                // 가로 줄무늬 (화면이 찢어지는 느낌)
                GUI.color = new Color(0.6f, 1f, 1f, tut.StaticAmount * 0.35f);
                for (int i = 0; i < 4; i++)
                    GUI.DrawTexture(new Rect(0, Random.Range(0f, H), w, Random.Range(2f, 14f)), m_White);
            }
            GUI.color = old;

            if (tut.SystemText != null)
                Label(new Rect(80, 80, 1000, 300), $"<color=#7fe7ff>{tut.SystemText}</color>", 24, TextAnchor.UpperLeft);

            if (tut.VoiceLine != null)
            {
                var cap = CaptionRect(w, H - 206, 96);
                ConnectionMenu.PanelBox(cap);
                Label(new Rect(cap.x + 20, H - 202, cap.width - 40, 30), $"<color=#ffd36b>{tut.VoiceSpeaker}</color>  <color=#888888>· 나에게만 들림</color>", 18, TextAnchor.MiddleCenter);
                Label(new Rect(cap.x + 20, H - 172, cap.width - 40, 58), tut.VoiceLine, CaptionSize(tut.VoiceLine, cap.width, 26), TextAnchor.MiddleCenter);
            }

            float promptH = 60f;
            if (tut.Prompt != null)
            {
                promptH = tut.Prompt.IndexOf('\n') >= 0 ? 88f : 60f;
                ConnectionMenu.PanelBox(new Rect(w / 2 - 420, 40, 840, promptH));
                Label(new Rect(w / 2 - 400, 44, 800, promptH - 8f), tut.Prompt, 26, TextAnchor.MiddleCenter, new Color(1f, 0.9f, 0.5f));
            }

            if (tut.ShowVisionGuide)
            {
                // 로봇 시야 표시 설명: 실제 표시와 같은 그림 + 뜻
                var g = new Rect(w / 2 - 420, 50 + promptH, 840, 92);
                ConnectionMenu.PanelBox(g);
                RobotVision.DrawSample(new Rect(g.x + 24, g.y + 20, 52, 52), true);
                Label(new Rect(g.x + 92, g.y + 6, 310, 80), "<color=#7ffff0>청록 괄호</color>\n지금 쓸 수 있어요", 20, TextAnchor.MiddleLeft);
                RobotVision.DrawSample(new Rect(g.x + 434, g.y + 20, 52, 52), false);
                Label(new Rect(g.x + 502, g.y + 6, 326, 80), "<color=#c0c0c8>회색 자물쇠</color>\n아직 못 써요 · 이유가 아래에 떠요", 20, TextAnchor.MiddleLeft);
            }

            if (tut.UnlockToast != null)
                Label(new Rect(w / 2 - 400, 50 + promptH, 800, 40), $"<color=#66eeff>{tut.UnlockToast}</color>", 22, TextAnchor.MiddleCenter);

            Label(new Rect(w - 360, H - 40, 340, 30), "[Enter] 튜토리얼 건너뛰기", 20, TextAnchor.MiddleRight, new Color(1f, 1f, 1f, 0.8f));
        }

        void Bar(Rect r, float t, Color c)
        {
            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(r, m_White);
            GUI.color = c;
            GUI.DrawTexture(new Rect(r.x, r.y, r.width * Mathf.Clamp01(t), r.height), m_White);
            GUI.color = old;
        }

        /// <summary>대충 몇 줄이 될지 센다 (줄바꿈 + 한 줄 글자 수). 색 태그는 빼고 센다.</summary>
        bool m_ObjOpen;
        float m_ObjPeekUntil;
        string m_ObjLastKey;

        /// <summary>펼친 목표: 끝낸 일(✓)은 빼고 보여 준다.</summary>
        static string ExpandedObjective(string full)
        {
            var sb = new System.Text.StringBuilder();
            int done = 0;
            foreach (var line in full.Split('\n'))
            {
                if (line.Contains("✓")) { done++; continue; }
                if (sb.Length > 0) sb.Append('\n');
                sb.Append(line);
            }
            if (done > 0) sb.Append($"\n<color=#777777>끝낸 일 {done}개</color>");
            return sb.ToString();
        }

        /// <summary>접은 목표: 첫 줄(지금 큰 목표) + "다음 할 일" 한 줄.</summary>
        static string CollapsedObjective(string full)
        {
            string first = null, next = null;
            foreach (var raw in full.Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (first == null && !line.Contains("✓")) first = line;
                if (line.Contains("다음 할 일")) next = line;
            }
            if (first == null) return "";
            return next != null && next != first ? first + "\n" + next : first;
        }

        static int CountLines(string text, int perLine)
        {
            if (string.IsNullOrEmpty(text)) return 1;
            string plain = System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", "");
            int n = 0;
            foreach (var line in plain.Split('\n')) n += Mathf.Max(1, Mathf.CeilToInt(line.Length / (float)perLine));
            return n;
        }

        // ---------------- 챕터 전환 카드 ----------------
        // 챕터를 끝내면 화면 가운데에 "저장됨 + 한 줄 이야기 + 다음 목표"가 몇 초 떴다가 사라진다.
        // 순간이동 없이 그 자리에서 이어지니, 이 카드가 챕터가 바뀌었다는 표시다.
        static readonly string[] ClearLine =
        {
            "",
            "계단실 문이 열렸다. 작업대 하나가 비었지만, 아직 아무도 세어 보지 않았다.",
            "부품을 실어 보냈다. 한서진은 왜 자기가 싫어하는 곳에만 다녀갔을까.",
            "지하에 불 켜진 방이 하나 있었다. 누군가 오래 쓰던 방이다.",
            "관제실 문이 열렸다. 선반 위 물건들은 아직 주인을 기다린다.",
            "관제실을 빠져나왔다. 오르도는 오늘도 고장 없이 U-01을 불렀다.",
            "릴을 손에 넣었다. 아침마다 듣던 인사말이 이제 다르게 들린다.",
            "오르도는 한서진이었다. 복사한 그날까지의.",
            "기지의 불이 꺼졌다. 남은 것은 깨움 장치와, 위로 가는 길뿐이다.",
            "장치가 꼭대기에 올라갔다. 이제 이름을 부를 차례다.",
        };
        static readonly string[] NextGoal =
        {
            "",
            "",
            "3층 부품 보관실에서 부품을 훔쳐 화물 적재대에 싣기",
            "2층 감독관 캣워크에서 비상 통로 해제 장치 만들기",
            "마당을 건너 물류 창고의 부품을 화물 적재대에 싣기",
            "오르도 관제실에 숨어들기. 잡혀 간 동료를 꼭 구하기",
            "관리동 기록 보관소 금고에서 음성 원본 릴 찾기",
            "3층 연구실의 봉인을 풀고 안전장치 설계도 찾기",
            "지하 서버실, 랙이 식을 때 꺼낸 부품을 비밀기지의 깨움 장치로",
            "깨움 장치를 들고 옥상 방송탑으로 가기",
            "방송탑 꼭대기에서 열쇠 목소리 방송 지키기",
        };
        float m_ClearShownAt = -100f;
        const float ClearSeconds = 7f;
        int m_ClearChapter;
        bool m_WasEscaped;

        void DrawChapterClear(float w, ChapterDirector director)
        {
            bool escaped = director.CurrentState == ChapterDirector.State.Escaped;
            if (escaped && !m_WasEscaped) { m_ClearShownAt = Time.time; m_ClearChapter = director.Chapter; }
            m_WasEscaped = escaped;
            int ch = m_ClearChapter;
            if (ch < 1 || ch >= ChapterDirector.ChapterCount) return; // 마지막 챕터는 엔딩 컷신이 맡는다
            float t = Time.time - m_ClearShownAt;
            const float Show = ClearSeconds;
            if (t < 0f || t > Show) return;
            float a = Mathf.Clamp01(t / 0.6f) * Mathf.Clamp01((Show - t) / 0.8f);

            var old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, a);
            float y = H * 0.30f;
            ConnectionMenu.PanelBox(new Rect(0, y, w, 210));
            Label(new Rect(0, y + 14, w, 44), $"{director.TitleOf(ch)} · 완료", 34, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.35f, a));
            Label(new Rect(0, y + 58, w, 24), "기록 저장됨", 16, TextAnchor.MiddleCenter, new Color(0.6f, 0.95f, 1f, a));
            Label(new Rect(w / 2 - 560, y + 88, 1120, 34), ch < ClearLine.Length ? ClearLine[ch] : "", 22, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, a));
            int next = ch + 1;
            Label(new Rect(w / 2 - 560, y + 136, 1120, 30), $"다음 · {director.TitleOf(next)}", 22, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.35f, a));
            Label(new Rect(w / 2 - 560, y + 168, 1120, 30), next < NextGoal.Length ? NextGoal[next] : "", 19, TextAnchor.MiddleCenter, new Color(0.85f, 0.85f, 0.85f, a));
            GUI.color = old;
        }

        static void Label(Rect r, string text, int size, TextAnchor anchor, Color? color = null)
            => ConnectionMenu.Label(r, text, size, anchor, color);
        /// <summary>반전 뒤: 우리에게는 작업 의무가 없다. 다른 로봇들이 무엇을 하는지와 그게 우리에게 어떤 뜻인지.</summary>
        static string FugitiveHint(WorkSchedule.Slot slot)
        {
            switch (slot.block)
            {
                case WorkSchedule.Block.RollCall: return "로봇들이 점호 줄에 섰어요 · 복도가 비지만 경비가 빈 곳을 뒤져요";
                case WorkSchedule.Block.Closing:
                case WorkSchedule.Block.FullScan: return "로봇들이 검사를 받아요 · 경비가 빈 곳을 뒤져요";
                case WorkSchedule.Block.Delivery: return "운반 교대 · 로봇들이 복도를 오가서 섞여 움직이기 좋아요";
                case WorkSchedule.Block.Charging: return "충전 시간 · 경비도 충전하러 가요";
                default: return slot.kind == WorkSchedule.Kind.Stop ? slot.task
                    : Ch8Raid.HideoutLost ? "로봇들은 작업 중 · 우리는 작업 의무 없음 (안 보이는 곳에 있으면 추적이 내려가요)"
                    : "로봇들은 작업 중 · 우리는 작업 의무 없음 (기지에서 쉬면 추적이 내려가요)";
            }
        }

    }
}
