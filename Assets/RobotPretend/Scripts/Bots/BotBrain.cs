using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// AI 동료의 두뇌 (호스트에서만 돈다). 외부 AI 없이 게임 안 규칙으로만 움직인다.
    /// 명령을 받지 않고 사람처럼 스스로 할 일을 고른다: 갇힌 동료 구하기, 점호, 의심이 오르면 일하는 척,
    /// 혼자 무거운 부품을 든 사람 돕기, 붙잡기 장치, 경비 시선 끌기, 단말기 번호 보고 알려 주기, 잠금 열기,
    /// 부품 가져오기 (사람 몫은 남긴다), 할당량, 그 밖엔 사람 곁에서 두리번거리기.
    /// 사람처럼 불완전하다: 망설이고, 멈춰서 두리번거리고, 펌웨어 업데이트에 늦게 멈추기도 한다. AI마다 성격이 조금 다르다.
    /// 단서와 음성 기록은 사람이 먼저 찾도록 건드리지 않는다.
    /// </summary>
    public class BotBrain : MonoBehaviour
    {
        enum Task { Routine, Rescue, ActNormal, RollCall, Part, HelpCarry, Job, Accompany }

        // RobotPlayer가 읽는 입력
        public Vector3 Wish { get; private set; }
        public float Yaw { get; private set; }
        public bool Run { get; private set; }
        bool m_Jump;
        public bool ConsumeJump() { bool j = m_Jump; m_Jump = false; return j; }

        RobotPlayer m_Me;
        Task m_Task = Task.Routine;
        Part m_Part;
        CoopControl.BotJob m_Job;
        RobotPlayer m_Buddy;
        float m_TaskSince, m_NextThink, m_NextUse, m_NextWork, m_NextBench;
        float m_PauseUntil, m_NextPauseAt, m_LookBase;
        float m_FrozeAt = -1f;
        float m_KnockAt = -1f;
        bool m_SaidDoor;
        Workstation m_Bench;

        // 성격 (AI마다 다르다)
        float m_Caution;   // 높을수록 의심에 일찍 몸을 사린다
        float m_Reaction;  // 반응이 늦은 정도 (초)
        float m_Haste;     // 높을수록 잘 뛰고 덜 망설인다

        Vector3 m_LastPos;
        float m_StuckFor, m_SideUntil;
        // 길 찾기 (공장 전체 길 지도)
        readonly List<Vector3> m_Path = new List<Vector3>();
        int m_PathIdx;
        Vector3 m_PathGoal;
        float m_PathAt = -99f;
        float m_Side = 1f;

        static readonly Dictionary<Part, BotBrain> s_PartClaims = new Dictionary<Part, BotBrain>();
        static readonly Dictionary<int, BotBrain> s_JobClaims = new Dictionary<int, BotBrain>();
        static readonly List<CoopControl.BotJob> s_Jobs = new List<CoopControl.BotJob>();

        public void Init(RobotPlayer me)
        {
            m_Me = me;
            Yaw = me.transform.eulerAngles.y;
            m_LastPos = me.transform.position;
            var rng = new System.Random((int)(me.PlayerId * 7919 + 13));
            m_Caution = 0.3f + (float)rng.NextDouble() * 0.6f;
            m_Reaction = 0.15f + (float)rng.NextDouble() * 0.55f;
            m_Haste = (float)rng.NextDouble();
            m_NextPauseAt = Time.time + Random.Range(8f, 20f);
        }

        void OnDestroy() { Unclaim(); }

        /// <summary>서버: 곁의 사람이 두드렸다. 조금 있다가 똑같이 두드려 대답한다.</summary>
        public void HeardKnock(RobotPlayer who)
        {
            if (m_KnockAt < 0f) m_KnockAt = Time.time + 0.8f + m_Reaction * 2f;
        }

        void Update()
        {
            if (m_Me == null || !m_Me.IsSpawned) return;
            Wish = Vector3.zero; Run = false;
            var d = ChapterDirector.Instance;
            var sus = m_Me.Suspicion;
            if (d == null || !d.IsPlaying || sus == null || sus.IsDetained || sus.IsCaptured || m_Me.IsBrainwashed) { Unclaim(); m_LastPos = m_Me.transform.position; return; }

            // 펌웨어 업데이트: 멈춘다. 반응이 늦은 AI는 아주 잠깐 더 움직이기도 한다
            if (FirmwareUpdate.Instance != null && FirmwareUpdate.Instance.IsFrozen)
            {
                if (m_FrozeAt < 0f) m_FrozeAt = Time.time;
                if (Time.time - m_FrozeAt < m_Reaction * 0.6f) { Wish = m_Me.transform.forward * 0.6f; return; }
                m_LastPos = m_Me.transform.position; return;
            }
            m_FrozeAt = -1f;

            // 누가 아직 튜토리얼 중이면: 앞질러 부품을 나르거나 장치를 만지지 않고, 다른 로봇처럼 자기 작업대에서 일만 한다
            if (d.TutorialHold) { m_NextThink = Time.time + m_Reaction; DoBench(d, true); Finish(); return; }

            // 두드림에 대답
            if (m_KnockAt > 0f && Time.time >= m_KnockAt)
            {
                m_KnockAt = -1f;
                if (!sus.IsSeen) { m_Me.BotKnock(); CoopBots.Say(m_Me, Pick("똑똑똑. 나 여기 있어", "똑똑똑. 응, 나야", "들었어. 똑똑똑")); }
            }

            // 챕터 8 끝 기지 습격: 장치를 든 사람이 없으면 내가 들고 구멍으로, 들고 있는 사람이 있으면 서쪽 문을 막는다
            var raid = Ch8Raid.Instance;
            if (!sus.IsHidden && Ch8Raid.DeviceFree && raid != null && raid.device != null)
            {
                var dev = raid.device;
                if (dev.IsHeldBy(m_Me.PlayerId)) { Run = true; MoveTo(raid.escape.position, 0.4f); Finish(); return; }
                if (!dev.IsHeld && NearestBotTo(dev.transform.position) == m_Me && NoHumanCloserThan(dev.transform.position, 4f))
                {
                    if (MoveTo(dev.transform.position, m_Me.interactRange * 0.7f) && Time.time >= m_NextUse) { m_NextUse = Time.time + 1f; m_Me.BotGrab(dev); CoopBots.Say(m_Me, "장치는 내가 들게. 가!"); }
                    Finish(); return;
                }
                if (raid.doorBlock != null && NearestBotTo(raid.doorBlock.position) == m_Me)
                {
                    if (MoveTo(raid.doorBlock.position, 0.6f)) FaceToward(raid.guardEntry != null ? raid.guardEntry.position : raid.doorBlock.position);
                    Finish(); return;
                }
                Run = true; MoveTo(raid.escape.position, 0.6f); Finish(); return;
            }

            // 숨는 칸: 쫓기면 보이지 않을 때 가까운 칸에 숨었다가 잠시 뒤 나온다
            if (sus.IsHidden)
            {
                if (Time.time >= m_HideUntil) { m_Me.BotUnhide(); CoopBots.Say(m_Me, Pick("이제 나가도 되겠지", "조용해졌다. 나갈게")); }
                Finish(); return;
            }
            var guard = GuardRobot.Instance;
            if (guard != null && guard.IsChasingPlayer(m_Me) && !sus.IsSeen)
            {
                var hide = HideLocker.FreeNear(m_Me.transform.position, 7f);
                if (hide != null)
                {
                    if (MoveTo(hide.FrontPosition, 1.2f)) { m_Me.BotHide(hide); m_HideUntil = Time.time + Random.Range(10f, 20f); CoopBots.Say(m_Me, Pick("숨을게! 사물함", "잠깐 숨는다")); }
                    Finish(); return;
                }
            }

            // 붙잡혀 잠긴 동료가 가까이 있고 지금 풀 수 있으면: 달려가 F를 누르고 곁에 있는다
            var captive = FreeableCaptive();
            if (captive != null)
            {
                if (m_FreeTarget != captive) { m_FreeTarget = captive; CoopBots.Say(m_Me, Pick("지금이야, 내가 풀게!", "잠깐만, 풀어 줄게")); }
                Run = !sus.IsSeen;
                if (MoveTo(captive.transform.position, 1.4f)) { FaceToward(captive.transform.position); m_Me.BotInteract(); }
                Finish(); return;
            }
            m_FreeTarget = null;

            // 밤: 경비가 보고 있으면 절전 중인 로봇처럼 멈춰 선다
            if (ChapterDirector.IsNight && sus.IsSeen && (guard == null || !guard.IsChasingPlayer(m_Me))) { m_LastPos = m_Me.transform.position; return; }

            // 사람이 모두 재세뇌됐다: 열쇠 목소리로 깨우러 간다. 녹음기가 비었으면 충전부터
            var asleep = SleepingHuman();
            if (asleep != null)
            {
                Unclaim();
                Run = !sus.IsSeen;
                if (!sus.KeyCharged) { MoveTo(KeyChargeSpot(), 1f); Finish(); return; }
                if (MoveTo(asleep.transform.position, 2f))
                {
                    FaceToward(asleep.transform.position);
                    if (Time.time >= m_NextUse) { m_NextUse = Time.time + 1.2f; m_Me.BotKeyVoice(); }
                }
                Finish(); return;
            }

            if (Time.time >= m_NextThink) { m_NextThink = Time.time + Random.Range(1.2f, 2.4f) + m_Reaction; Decide(d); }

            // 가끔 멈춰서 두리번거린다 (급한 일 중에는 덜)
            bool urgent = m_Task == Task.Rescue || m_Task == Task.RollCall || (m_Task == Task.Job && m_Job.kind == CoopControl.BotJobKind.Hold);
            if (!urgent && Time.time >= m_NextPauseAt)
            {
                m_NextPauseAt = Time.time + Random.Range(10f, 28f);
                m_PauseUntil = Time.time + Random.Range(0.6f, 2.2f) * (1.2f - m_Haste * 0.6f);
                m_LookBase = Yaw;
            }
            if (Time.time < m_PauseUntil)
            {
                Yaw = m_LookBase + Mathf.Sin(Time.time * 1.7f) * 55f;
                Finish(); return;
            }

            switch (m_Task)
            {
                case Task.Rescue: DoRescue(); break;
                case Task.RollCall: DoRollCall(); break;
                case Task.ActNormal: if (ChapterDirector.Fugitive) DoHide(); else DoBench(d, true); break;
                case Task.Part: DoPart(); break;
                case Task.HelpCarry: DoHelpCarry(); break;
                case Task.Job: DoJob(); break;
                case Task.Accompany: DoAccompany(); break;
                default: if (ChapterDirector.Fugitive) DoHide(); else DoBench(d, false); break;
            }
            Finish();
        }

        // ---------------- 할 일 고르기 ----------------

        void Decide(ChapterDirector d)
        {
            var sus = m_Me.Suspicion;
            Task before = m_Task;

            // 1. 갇힌 동료: 가장 가까운 자유로운 AI 하나가 간다
            if (ShouldRescue()) { Set(Task.Rescue); if (before != Task.Rescue) CoopBots.Say(m_Me, Pick("누가 잡혔어. 내가 풀러 갈게", "구속실 갈게. 버텨")); return; }
            // 2. 점호
            bool fugitive = ChapterDirector.Fugitive; // 반전 뒤: 점호도 작업대도 없다
            // 점호 50초 전부터 미리 줄로 간다 (점호는 30초뿐이라 멀리 있으면 늦는다)
            bool callSoon = d.CurrentBlock == WorkSchedule.Block.RollCall
                || (d.CurrentBlock == WorkSchedule.Block.Charging && d.SecondsToNextBlock < 50f + m_Reaction * 10f);
            if (!fugitive && callSoon && RollCallZone.AnyActive) { DropIfCarrying(); Set(Task.RollCall); return; }
            // 3. 의심이 많이 올랐으면: 들고 있던 걸 내려놓고 작업대에서 일하는 척
            float hi = 0.7f - m_Caution * 0.25f;
            if (sus.Value01 > hi || (m_Task == Task.ActNormal && sus.Value01 > hi - 0.25f))
            {
                if (m_Task != Task.ActNormal) { DropIfCarrying(); CoopBots.Say(m_Me, fugitive ? Pick("나 너무 찍혔어. 기지 가서 좀 쉬고 올게", "들킬 것 같아. 기지로 빠질게") : Pick("의심 너무 올랐어. 잠깐 일하는 척할게", "나 찍힌 것 같아. 좀 숨죽일게")); }
                Set(Task.ActNormal); return;
            }
            // 4. 하던 일이 아직 유효하면 계속 (자꾸 바꾸지 않는다)
            if (m_Task == Task.Part && m_Part != null && !m_Part.IsDelivered && (m_Part.IsHeldBy(m_Me.PlayerId) || m_Part.CanBeGrabbed)) return;
            if (m_Task == Task.HelpCarry && m_Part != null && m_Part.IsHeldBy(m_Me.PlayerId)) return;
            if (m_Task == Task.Job && JobStillWanted()) return;

            Unclaim();
            // 5. 무거운 부품을 혼자 든 사람을 돕는다
            foreach (var part in Part.All)
            {
                if (part == null || !part.heavy || part.HolderCount != 1 || part.IsDelivered) continue;
                var holder = HolderOf(part);
                if (holder == null || holder.IsBot || Dist(holder.transform.position) > 30f) continue;
                m_Part = part; m_Buddy = holder; Set(Task.HelpCarry);
                CoopBots.Say(m_Me, Pick("그거 무겁지? 같이 들게", "잠깐, 반대쪽 내가 잡을게"));
                return;
            }
            // 6. 장치 일
            CoopControl.BotJobs(s_Jobs);
            if (PickJob(out var job)) { m_Job = job; if (!job.shared) s_JobClaims[job.dev] = this; Set(Task.Job); SayJob(job); return; }
            // 7. 부품 가져오기 (사람 몫은 남긴다)
            var cb = CoopBots.Instance;
            if (cb != null && cb.MayTakePart() && PickPart(out var p))
            {
                m_Part = p; s_PartClaims[p] = this; Set(Task.Part); m_SaidDoor = false;
                CoopBots.Say(m_Me, Pick($"{p.DisplayName} 내가 가져올게", $"{p.DisplayName}는 내가 맡을게", $"저 {p.DisplayName} 내가 챙길게"));
                return;
            }
            // 8. 일하는 시간이고 할당량이 모자라면 작업대
            if (!fugitive && d.CurrentSlot.kind == WorkSchedule.Kind.Work && !sus.QuotaMet) { if (before != Task.Routine && Random.value < 0.3f) CoopBots.Say(m_Me, "할당량 좀 채우고 올게"); Set(Task.Routine); return; }
            // 9. 그 밖엔 사람 곁에
            m_Buddy = NearestHuman();
            Set(m_Buddy != null ? Task.Accompany : Task.Routine);
        }

        void Set(Task t)
        {
            if (t == m_Task) return;
            m_Task = t; m_TaskSince = Time.time; m_NextUse = 0f;
            // 새 일을 시작할 때 살짝 망설인다
            if (t != Task.Rescue && t != Task.RollCall) m_PauseUntil = Mathf.Max(m_PauseUntil, Time.time + Random.Range(0.2f, 1.0f) * (1f - m_Haste * 0.7f));
            m_LookBase = Yaw;
        }

        bool PickJob(out CoopControl.BotJob best)
        {
            best = default; float bestScore = float.MaxValue; bool found = false;
            var cb = CoopBots.Instance;
            bool someoneCarrying = false, guardNearCarrier = false;
            foreach (var part in Part.All)
            {
                if (part == null || part.IsItem || !part.IsHeld) continue;
                someoneCarrying = true;
                foreach (var g in GuardRobot.All)
                    if (g != null && g.IsActiveChapter && (g.transform.position - part.transform.position).sqrMagnitude < 14f * 14f) guardNearCarrier = true;
            }
            foreach (var j in s_Jobs)
            {
                if (!j.shared && s_JobClaims.TryGetValue(j.dev, out var who) && who != this && who != null) continue;
                if (j.done || !j.usable) continue;
                if (j.maxY != 0f && m_Me.transform.position.y > j.maxY) continue;
                if (!j.shared && AnyoneNear(j.pos, 2.2f)) continue; // 누가 이미 하고 있다
                float score;
                switch (j.kind)
                {
                    case CoopControl.BotJobKind.Repeat: score = 0f; break;   // 같이 당기는 레버, 같이 켜는 콘솔
                    case CoopControl.BotJobKind.Stand: score = 4f; break;    // 인증 자리, 금고, 제어실, 승강기
                    case CoopControl.BotJobKind.Knock: score = 3f; break;
                    case CoopControl.BotJobKind.Press: score = 6f; break;    // 소켓, 중계기, 콘솔, 번호판
                    case CoopControl.BotJobKind.Hold:
                        if (j.busy || !someoneCarrying) continue;
                        score = 0f; break;
                    case CoopControl.BotJobKind.Distract:
                        if (j.busy || !guardNearCarrier) continue;
                        score = 5f; break;
                    case CoopControl.BotJobKind.Switch:
                        // 같은 묶음의 다른 스위치를 누가 누르고 있으면 맞춰 누른다
                        bool partner = false;
                        foreach (var o in s_Jobs) if (o.kind == CoopControl.BotJobKind.Switch && o.group == j.group && o.dev != j.dev && AnyoneNear(o.pos, 2.2f)) partner = true;
                        if (!partner) continue;
                        score = 2f; break;
                    case CoopControl.BotJobKind.Read:
                        // 사람이 먼저 찾아볼 시간을 준다
                        if (cb == null || cb.ChapterSeconds < 75f + m_Caution * 40f) continue;
                        score = 20f; break;
                    case CoopControl.BotJobKind.Lock:
                        score = 10f; break;
                    default: continue;
                }
                score += Dist(j.pos) * 0.3f;
                if (score < bestScore) { bestScore = score; best = j; found = true; }
            }
            return found;
        }

        bool JobStillWanted()
        {
            CoopControl.BotJobs(s_Jobs);
            foreach (var j in s_Jobs)
            {
                if (j.dev != m_Job.dev) continue;
                m_Job = j;
                switch (j.kind)
                {
                    case CoopControl.BotJobKind.Hold:
                        // 들고 가는 사람이 있는 동안, 또는 막 시작했으면 잡고 있는다
                        foreach (var part in Part.All) if (part != null && !part.IsItem && part.IsHeld) return true;
                        return Time.time - m_TaskSince < 12f;
                    case CoopControl.BotJobKind.Switch: return !j.done && Time.time - m_TaskSince < 25f;
                    case CoopControl.BotJobKind.Repeat:
                    case CoopControl.BotJobKind.Stand:
                        return j.usable && !j.done && (j.maxY == 0f || m_Me.transform.position.y <= j.maxY) && Time.time - m_TaskSince < 120f;
                    case CoopControl.BotJobKind.Distract: return j.usable && Time.time - m_TaskSince < 40f;
                    default: return !j.done && j.usable && Time.time - m_TaskSince < 60f;
                }
            }
            return false;
        }

        void SayJob(CoopControl.BotJob j)
        {
            switch (j.kind)
            {
                case CoopControl.BotJobKind.Hold: CoopBots.Say(m_Me, Pick($"{j.label} 내가 잡고 있을게", $"{j.label} 쪽 내가 맡을게. 얼른 실어")); break;
                case CoopControl.BotJobKind.Distract: CoopBots.Say(m_Me, Pick("경비 온다. 내가 시선 끌게", "잠깐, 경비 저쪽으로 돌려 볼게")); break;
                case CoopControl.BotJobKind.Switch: CoopBots.Say(m_Me, Pick("반대쪽 스위치 내가 누를게", "같이 누르자. 내가 이쪽")); break;
                case CoopControl.BotJobKind.Read: CoopBots.Say(m_Me, Pick($"{j.label} 내가 보고 올게", $"{j.label}에 뭐 있는지 볼게")); break;
                case CoopControl.BotJobKind.Lock: CoopBots.Say(m_Me, Pick($"{j.label} 내가 열게", $"{j.label} 쪽 내가 갈게")); break;
                default: CoopBots.Say(m_Me, ChapterJobs.SayFor(j)); break;
            }
        }

        bool PickPart(out Part best)
        {
            best = null; float bd = float.MaxValue;
            int ch = ChapterDirector.Current;
            bool humanNear = NearestHuman() != null && Dist(NearestHuman().transform.position) < 12f;
            foreach (var part in Part.All)
            {
                if (part == null || part.chapter != ch || !part.CanBeGrabbed || part.IsHeld) continue;
                if (s_PartClaims.TryGetValue(part, out var who) && who != this && who != null) continue;
                if (part.heavy && !humanNear) continue; // 무거운 건 사람과 같이 든다
                if (AnyHumanNear(part.transform.position, 3f)) continue; // 사람이 가지러 가는 중
                float dist = Dist(part.transform.position) + Mathf.Abs(part.transform.position.y - m_Me.transform.position.y) * 6f;
                if (dist < bd) { bd = dist; best = part; }
            }
            return best != null;
        }

        // ---------------- 하기 ----------------

        void DoRescue()
        {
            var cell = HoldingCell.Instance;
            if (cell == null || cell.panel == null || !HoldingCell.AnyoneDetained()) { m_Task = Task.Routine; return; }
            Run = !m_Me.Suspicion.IsSeen;
            if (MoveTo(cell.panel.position, 1.0f) && Time.time >= m_NextUse) { m_NextUse = Time.time + 1.2f; m_Me.BotInteract(); }
        }

        void DoRollCall()
        {
            var zone = RollCallZone.Nearest(m_Me.transform.position);
            if (zone == null) return;
            if (m_Me.Suspicion != null && !m_Me.Suspicion.IsSeen) Run = true; // 보는 눈이 없으면 서둘러
            float half = Mathf.Max(0.5f, zone.size.x * 0.5f - 1f);
            Vector3 spot = zone.transform.position + zone.transform.right * Mathf.Clamp((m_Me.Slot - 1.5f) * 2.2f, -half, half);
            if (MoveTo(spot, 0.6f)) FaceToward(zone.transform.position + zone.transform.forward * 5f);
        }

        void DoBench(ChapterDirector d, bool hiding)
        {
            if (m_Bench == null || Time.time >= m_NextBench) { m_Bench = PickBench(); m_NextBench = Time.time + 8f; }
            if (m_Bench == null) return;
            if (MoveTo(m_Bench.StandPosition, 0.5f))
            {
                FaceToward(m_Bench.transform.position + (m_Bench.transform.position - m_Bench.StandPosition));
                if ((hiding || d.CurrentSlot.kind == WorkSchedule.Kind.Work) && Time.time >= m_NextWork)
                {
                    m_NextWork = Time.time + Random.Range(0.55f, 0.95f) + m_Reaction * 0.3f;
                    m_Me.BotWorkStep();
                }
            }
        }

        void DoPart()
        {
            if (m_Part == null || m_Part.IsDelivered) { Unclaim(); m_Task = Task.Routine; return; }
            bool mine = m_Part.IsHeldBy(m_Me.PlayerId);
            if (!mine)
            {
                if (!m_Part.CanBeGrabbed || m_Part.IsHeld) { Unclaim(); m_Task = Task.Routine; return; }
                Run = !m_Me.Suspicion.IsSeen && m_Haste > 0.5f;
                if (MoveTo(m_Part.transform.position, m_Me.interactRange * 0.7f) && Time.time >= m_NextUse) { m_NextUse = Time.time + 1f; m_Me.BotGrab(m_Part); }
                return;
            }
            if (m_Part.heavy) { FollowBuddy(); return; }
            var zone = ExitZone.Instance;
            if (zone == null) { FollowBuddy(); return; }
            Vector3 target = zone.transform.position;
            // 실을 수 없으면 (적재대 문 등) 근처에서 기다리며 부탁한다
            if (!CoopControl.CanDeliver(ChapterDirector.Current) && Dist(target) < 8f)
            {
                if (!m_SaidDoor) { m_SaidDoor = true; CoopBots.Say(m_Me, Pick("문이 닫혀 있어. 누가 좀 잡아 줘", "여기 누가 문 좀 열어 줘")); }
                FaceToward(target); return;
            }
            if (MoveTo(target, 1.0f) && Time.time >= m_NextUse)
            {
                m_NextUse = Time.time + 1f;
                m_Me.BotInteract(); // 내려놓기 → 조합대 안이면 실린다
                if (m_Part.IsDelivered || !m_Part.IsHeldBy(m_Me.PlayerId))
                {
                    if (m_Part.IsDelivered && CoopBots.Instance != null) CoopBots.Instance.ServerBotDelivered();
                    CoopBots.Say(m_Me, Pick("하나 실었어", "실었어. 다음 거 보자"));
                    Unclaim(); m_Task = Task.Routine;
                }
            }
        }

        void DoHelpCarry()
        {
            if (m_Part == null || m_Part.IsDelivered) { m_Task = Task.Routine; return; }
            if (!m_Part.IsHeldBy(m_Me.PlayerId))
            {
                if (!m_Part.CanBeGrabbed || m_Part.HolderCount == 0) { m_Task = Task.Routine; return; }
                if (MoveTo(m_Part.transform.position, m_Me.interactRange * 0.7f) && Time.time >= m_NextUse) { m_NextUse = Time.time + 1f; m_Me.BotGrab(m_Part); }
                return;
            }
            FollowBuddy();
        }

        void DoJob()
        {
            float arrive = m_Job.kind == CoopControl.BotJobKind.Knock ? 2.5f : m_Job.kind == CoopControl.BotJobKind.Stand ? 0.7f : 1.0f;
            if (!MoveTo(m_Job.pos, arrive)) return;
            if (m_Job.kind != CoopControl.BotJobKind.Stand) FaceToward(m_Job.pos);
            if (Time.time < m_NextUse) return;
            switch (m_Job.kind)
            {
                case CoopControl.BotJobKind.Hold: m_NextUse = Time.time + 1.4f; break;
                case CoopControl.BotJobKind.Switch:
                case CoopControl.BotJobKind.Repeat: m_NextUse = Time.time + 1.2f; break;
                case CoopControl.BotJobKind.Stand: m_NextUse = Time.time + 2f; break;
                default: m_NextUse = Time.time + 3f; break;
            }
            if (m_Job.kind == CoopControl.BotJobKind.Knock)
            {
                m_Me.BotKnock();
                Unclaim(); m_Task = Task.Routine; m_NextThink = Time.time + 2f;
                return;
            }
            string say = CoopControl.ServerBotUse(m_Me, m_Job);
            if (!string.IsNullOrEmpty(say)) CoopBots.Say(m_Me, say, true);
            if (m_Job.kind == CoopControl.BotJobKind.Read || m_Job.kind == CoopControl.BotJobKind.Lock || m_Job.kind == CoopControl.BotJobKind.Distract || m_Job.kind == CoopControl.BotJobKind.Press)
            { Unclaim(); m_Task = Task.Routine; m_NextThink = Time.time + 0.5f; }
        }

        /// <summary>반전 뒤: 작업대 대신 숨은 기지로 가서 쉰다 (기지가 없으면 그 자리에서 숨죽인다).</summary>
        void DoHide()
        {
            var h = RoomAnchor.Get("hideout");
            // 비밀기지가 멀면 (챕터 9~10 방송탑 쪽 등) 오래 자리를 비우지 않게 가까운 숨는 칸에서 잠깐 쉰다
            if (h != null && Ch8Raid.HideoutLost) h = null; // 기지는 들켰다
            if (h == null || (!h.Contains(m_Me.transform.position) && Dist(h.transform.position) > 60f))
            {
                var spot = HideLocker.FreeNear(m_Me.transform.position, 30f);
                if (spot != null)
                {
                    if (MoveTo(spot.FrontPosition, 1.2f) && !m_Me.Suspicion.IsSeen) { m_Me.BotHide(spot); m_HideUntil = Time.time + Random.Range(15f, 25f); }
                    return;
                }
            }
            if (h == null || h.Contains(m_Me.transform.position)) { if (Random.value < 0.01f) { m_LookBase = Yaw; m_PauseUntil = Time.time + Random.Range(1f, 2.5f); } return; }
            Run = !m_Me.Suspicion.IsSeen && m_Haste > 0.6f;
            MoveTo(h.transform.position + new Vector3((m_Me.Slot - 1.5f) * 1.6f, 0f, -2f), 1.5f, allowWarpTo: h.transform.position);
        }

        void DoAccompany()
        {
            if (m_Buddy == null || m_Buddy.Suspicion == null || m_Buddy.Suspicion.IsDetained) { m_Task = Task.Routine; return; }
            Vector3 bp = m_Buddy.transform.position;
            float dist = Dist(bp);
            bool sameFloor = Mathf.Abs(bp.y - m_Me.transform.position.y) < 1.6f;
            if (dist > 5f || !sameFloor) MoveTo(bp - m_Buddy.transform.forward * 2f + m_Buddy.transform.right * (m_Me.Slot % 2 == 0 ? 1.5f : -1.5f), 1.5f, allowWarpTo: bp);
            else if (Random.value < 0.01f) { m_LookBase = Yaw; m_PauseUntil = Time.time + Random.Range(0.8f, 1.8f); }
            else FaceToward(bp + m_Buddy.transform.forward * 4f);
        }

        void FollowBuddy()
        {
            var other = m_Part != null ? OtherHolder(m_Part) : null;
            var lead = other ?? m_Buddy ?? NearestHuman();
            if (lead == null) return;
            Vector3 lp = lead.transform.position;
            if (Dist(lp) > 1.6f) MoveTo(lp, 1.4f); else FaceToward(lp);
        }

        void DropIfCarrying()
        {
            var held = Part.HeldBy(m_Me.PlayerId);
            if (held != null) m_Me.BotInteract();
            Unclaim();
        }

        /// <summary>지금 스스로 움직여 갈 수 있는가 (끌려가거나 갇혔거나 숨었거나 재세뇌된 AI에게 일을 미루지 않게).</summary>
        static bool CanGo(RobotPlayer p) => p.Suspicion != null && !p.Suspicion.IsCaptured && !p.Suspicion.IsDetained && !p.Suspicion.IsHidden && !p.IsBrainwashed;

        RobotPlayer NearestBotTo(Vector3 pos)
        {
            RobotPlayer best = null; float bd = float.MaxValue;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || !p.IsBot || !CanGo(p)) continue;
                float d = (p.transform.position - pos).sqrMagnitude;
                if (d < bd) { bd = d; best = p; }
            }
            return best;
        }

        bool NoHumanCloserThan(Vector3 pos, float r)
        {
            foreach (var p in RobotPlayer.All)
                if (p != null && !p.IsBot && (p.transform.position - pos).sqrMagnitude < r * r) return false;
            return true;
        }

        RobotPlayer m_FreeTarget;
        float m_HideUntil;
        RobotPlayer FreeableCaptive()
        {
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || p == m_Me || p.Suspicion == null || !p.Suspicion.CanBeFreed) continue;
                if (Dist(p.transform.position) > 22f || Mathf.Abs(p.transform.position.y - m_Me.transform.position.y) > 2f) continue;
                return p;
            }
            return null;
        }

        /// <summary>내가 깨우러 갈 사람: 스스로 움직일 수 있는 사람이 하나도 없을 때만 (있으면 찾는 건 사람 몫). 녹음기가 찬 AI 가운데 가장 가까운 하나가 간다.</summary>
        RobotPlayer SleepingHuman()
        {
            RobotPlayer target = null;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || p.IsBot) continue;
                if (!p.IsBrainwashed) return null; // 아직 구할 수 있거나 움직일 수 있는 사람이 있다
                if (target == null) target = p;
            }
            if (target == null) return null;
            float mine = WakeCost(m_Me, target);
            foreach (var p in RobotPlayer.All)
                if (p != m_Me && p != null && p.IsBot && CanGo(p) && WakeCost(p, target) < mine) return null;
            return target;
        }

        static float WakeCost(RobotPlayer bot, RobotPlayer target) =>
            Vector3.Distance(bot.transform.position, target.transform.position) + (bot.Suspicion.KeyCharged ? 0f : 1000f);

        /// <summary>녹음기를 충전하는 곳: 숨은 기지, 기지를 잃은 뒤에는 가까운 공장 충전기.</summary>
        Vector3 KeyChargeSpot()
        {
            var me = m_Me.transform.position;
            if (!Ch8Raid.HideoutLost)
            {
                var h = RoomAnchor.Get("hideout");
                return h != null ? h.transform.position : me;
            }
            Vector3 best = me; float bd = float.MaxValue;
            foreach (var c in FindObjectsByType<ChargingStation>(FindObjectsSortMode.None))
            {
                float d = (c.transform.position - me).sqrMagnitude;
                if (d < bd) { bd = d; best = c.transform.position; }
            }
            return best;
        }

        bool ShouldRescue()
        {
            var cell = HoldingCell.Instance;
            if (cell == null || cell.panel == null || !HoldingCell.AnyoneDetained()) return false;
            float mine = (cell.panel.position - m_Me.transform.position).sqrMagnitude;
            foreach (var p in RobotPlayer.All)
                if (p != m_Me && p != null && p.IsBot && CanGo(p)
                    && (cell.panel.position - p.transform.position).sqrMagnitude < mine) return false;
            return true;
        }

        Workstation PickBench()
        {
            var own = WorkAssignment.AssignedBench(m_Me.PlayerId);
            if (own != null) return own; // 자기 작업대에서 만든 것만 할당량에 들어간다
            string room = WorkAssignment.AssignedRoom(m_Me.PlayerId);
            Workstation best = null; float bestD = float.MaxValue;
            Vector3 me = m_Me.transform.position;
            foreach (var w in Workstation.All)
            {
                if (w == null) continue;
                if (room != null && !WorkAssignment.InAssigned(room, w.StandPosition)) continue;
                bool taken = false;
                foreach (var p in RobotPlayer.All)
                    if (p != m_Me && p != null && (p.transform.position - w.StandPosition).sqrMagnitude < 1.2f) taken = true;
                if (taken) continue;
                float dist = (w.StandPosition - me).sqrMagnitude + Mathf.Abs(w.StandPosition.y - me.y) * 400f;
                if (dist < bestD) { bestD = dist; best = w; }
            }
            if (best == null && room != null) { foreach (var w in Workstation.All) { float dist = (w.StandPosition - me).sqrMagnitude; if (dist < bestD) { bestD = dist; best = w; } } }
            return best;
        }

        void Unclaim()
        {
            if (m_Part != null && s_PartClaims.TryGetValue(m_Part, out var a) && a == this) s_PartClaims.Remove(m_Part);
            if (s_JobClaims.TryGetValue(m_Job.dev, out var b) && b == this) s_JobClaims.Remove(m_Job.dev);
        }

        // ---------------- 걷기 ----------------

        /// <summary>목표 쪽으로 걷는다. 다 왔으면 true. 막히면 옆으로 비켜 보고, 낮은 턱은 넘는다.
        /// 오래 막혀 있으면 사람 눈에 안 보일 때만 목표 근처로 슬며시 옮긴다. 카메라에 보이면 뛰지 않는다.</summary>
        bool MoveTo(Vector3 target, float arrive, Vector3? allowWarpTo = null)
        {
            Vector3 me = m_Me.transform.position;
            Vector3 to = Flat(target - me);
            if (to.magnitude <= arrive && Mathf.Abs(target.y - me.y) < 1.8f) { m_StuckFor = 0f; return true; }
            if (m_Me.Suspicion != null && m_Me.Suspicion.IsSeen) Run = false;
            // 6챕터 검문소: 운반 교대가 아니면 앞에서 기다린다
            if (Ch6Control.BotMustWait(me, target)) { m_StuckFor = 0f; FaceToward(target); return false; }
            Vector3 dir = to.normalized;
            // 벽 너머 목표는 길 지도로 문과 계단을 따라 간다
            RuntimeNavMesh.EnsureWorld();
            if (RuntimeNavMesh.WorldReady)
            {
                if ((target - m_PathGoal).sqrMagnitude > 4f || Time.time - m_PathAt > 4f || m_StuckFor > 1.5f || m_PathIdx >= m_Path.Count)
                {
                    m_PathGoal = target; m_PathAt = Time.time;
                    if (RuntimeNavMesh.FindPath(me, target, m_Path)) m_PathIdx = 1; else m_Path.Clear();
                }
                while (m_PathIdx < m_Path.Count && Flat(m_Path[m_PathIdx] - me).magnitude < 0.6f && Mathf.Abs(m_Path[m_PathIdx].y - me.y) < 1.4f) m_PathIdx++;
                if (m_PathIdx < m_Path.Count)
                {
                    Vector3 step = Flat(m_Path[m_PathIdx] - me);
                    if (step.sqrMagnitude > 0.0001f) dir = step.normalized;
                }
            }
            Vector3 eyeLow = me + Vector3.up * 0.45f, eyeHigh = me + Vector3.up * 1.5f;
            bool lowBlocked = Physics.Raycast(eyeLow, dir, 0.9f, ~0, QueryTriggerInteraction.Ignore);
            bool highBlocked = Physics.Raycast(eyeHigh, dir, 0.9f, ~0, QueryTriggerInteraction.Ignore);
            if (lowBlocked && !highBlocked) m_Jump = true; // 컨베이어 같은 낮은 턱
            else if (highBlocked || Time.time < m_SideUntil)
            {
                if (Time.time >= m_SideUntil) { m_SideUntil = Time.time + 0.8f; m_Side = Random.value < 0.5f ? -1f : 1f; }
                dir = Quaternion.Euler(0f, 70f * m_Side, 0f) * dir;
            }
            Wish = dir;
            FaceToward(me + dir);

            float moved = Flat(me - m_LastPos).magnitude;
            m_StuckFor = moved < 0.4f * Time.deltaTime ? m_StuckFor + Time.deltaTime : Mathf.Max(0f, m_StuckFor - Time.deltaTime * 2f);
            if (m_StuckFor > 6f)
            {
                m_StuckFor = 0f;
                Vector3 dest = allowWarpTo ?? target;
                Vector3 spot = dest - Flat(dest - me).normalized * 1.5f;
                if (!AnyHumanSees(me) && !AnyHumanSees(spot)) m_Me.TeleportRpc(spot + Vector3.up * 0.3f, Yaw);
            }
            return false;
        }

        void Finish() { m_LastPos = m_Me.transform.position; }

        void FaceToward(Vector3 p)
        {
            Vector3 d = Flat(p - m_Me.transform.position);
            if (d.sqrMagnitude < 0.01f) return;
            float want = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            Yaw = Mathf.MoveTowardsAngle(Yaw, want, 300f * Time.deltaTime);
        }

        // ---------------- 도움 ----------------

        float Dist(Vector3 p) => Flat(p - m_Me.transform.position).magnitude;

        RobotPlayer NearestHuman()
        {
            RobotPlayer best = null; float bd = float.MaxValue;
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || p.IsBot || p.Suspicion == null || p.Suspicion.IsDetained) continue;
                float d = (p.transform.position - m_Me.transform.position).sqrMagnitude;
                if (d < bd) { bd = d; best = p; }
            }
            return best;
        }

        static RobotPlayer HolderOf(Part part)
        {
            foreach (var p in RobotPlayer.All) if (p != null && part.IsHeldBy(p.PlayerId)) return p;
            return null;
        }

        RobotPlayer OtherHolder(Part part)
        {
            foreach (var p in RobotPlayer.All) if (p != null && p != m_Me && part.IsHeldBy(p.PlayerId)) return p;
            return null;
        }

        bool AnyoneNear(Vector3 pos, float r)
        {
            foreach (var p in RobotPlayer.All)
                if (p != null && p != m_Me && (p.transform.position - pos).sqrMagnitude < r * r && Mathf.Abs(p.transform.position.y - pos.y) < 2.2f) return true;
            return false;
        }

        static bool AnyHumanNear(Vector3 pos, float r)
        {
            foreach (var p in RobotPlayer.All)
                if (p != null && !p.IsBot && (p.transform.position - pos).sqrMagnitude < r * r) return true;
            return false;
        }

        static bool AnyHumanSees(Vector3 p)
        {
            foreach (var h in RobotPlayer.All)
            {
                if (h == null || h.IsBot) continue;
                Vector3 e = h.transform.position + Vector3.up * 1.6f;
                if ((e - p).sqrMagnitude > 40f * 40f) continue;
                if (!Physics.Linecast(e, p + Vector3.up * 1.2f, ~0, QueryTriggerInteraction.Ignore)) return true;
            }
            return false;
        }

        static string Pick(params string[] lines) => lines[Random.Range(0, lines.Length)];

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
