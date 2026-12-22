using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// AI 동료가 챕터 5~10의 전용 장치도 사람처럼 쓰게 하는 목록 (서버).
    /// 5: 구출 레버 A/B (같이 당기기), 관제 콘솔 (카메라 정지 + 암호), 게이트 번호판 (아는 암호 넣기)
    /// 6: 금고 패널 (색인 단서를 팀이 찾은 뒤, 안 보이게 서 있기). 검문소는 BotMustWait로 피한다
    /// 7: 봉인 문 인증 자리 (안 보이게 서 있기), 케이블 소켓
    /// 8: 전용 장치 없음 (랙이 식는 동안만 부품을 집는 건 Part.CanBeGrabbed가 막아 준다)
    /// 9: 콘솔 3개 (불이 꺼지기 전에 셋 다 켜기), 승강기 (사람과 함께 탄다)
    /// 10: 제어실 지키기, 꺼진 중계기 되살리기, 방송이 끝나면 U-01 곁에서 두드리기
    /// </summary>
    public static class ChapterJobs
    {
        const int Ch5LeverA = -101, Ch5LeverB = -102, Ch5Console = -103, Ch5Keypad = -104;
        const int Ch6Vault = -111;
        const int Ch7Auth = -121, Ch7Socket = -130;
        const int Ch9Console = -140, Ch9Lift = -149;
        const int Ch10Room = -150, Ch10Knock = -159, Ch10Relay = -160;

        static CoopControl.BotJob J(CoopControl.BotJobKind k, int dev, Vector3 pos, string label, bool usable, bool shared = false, float maxY = float.MaxValue)
            => new CoopControl.BotJob { kind = k, dev = dev, pos = pos, label = label, usable = usable, shared = shared, maxY = maxY };

        public static void Add(List<CoopControl.BotJob> into)
        {
            switch (ChapterDirector.Current)
            {
                case 5:
                {
                    var c = Ch5Control.Instance;
                    if (c == null || !Ch5Control.Active) break;
                    bool detained = HoldingCell.AnyoneDetained();
                    if (c.LeverA != null) into.Add(J(CoopControl.BotJobKind.Repeat, Ch5LeverA, c.LeverA.position, "레버 A", detained));
                    if (c.LeverB != null) into.Add(J(CoopControl.BotJobKind.Repeat, Ch5LeverB, c.LeverB.position, "레버 B", detained));
                    if (c.console != null) into.Add(J(CoopControl.BotJobKind.Press, Ch5Console, c.console.position, "관제 콘솔", !c.GateOpen && !c.BotKnowsCode && c.FreezeReady));
                    if (c.keypad != null) into.Add(J(CoopControl.BotJobKind.Press, Ch5Keypad, c.keypad.position, "게이트 번호판", !c.GateOpen && c.BotKnowsCode));
                    break;
                }
                case 6:
                {
                    var c = Ch6Control.Instance;
                    if (c == null || !Ch6Control.Active || c.VaultPanel == null) break;
                    into.Add(J(CoopControl.BotJobKind.Stand, Ch6Vault, c.VaultPanel.position, "금고 패널", !c.VaultOpen && c.IndexFound));
                    break;
                }
                case 7:
                {
                    var c = Ch7Control.Instance;
                    if (c == null || !Ch7Control.Active) break;
                    if (c.AuthZone != null) into.Add(J(CoopControl.BotJobKind.Stand, Ch7Auth, c.AuthZone.position, "봉인 문 인증 자리", !c.SealOpen));
                    if (c.sockets != null && c.SealOpen && !c.Twisted)
                        for (int i = 0; i < c.sockets.Length; i++)
                            if (c.sockets[i] != null) into.Add(J(CoopControl.BotJobKind.Press, Ch7Socket - i, c.sockets[i].position, "케이블 소켓", !c.IsPlugged(i)));
                    break;
                }
                case 9:
                {
                    var c = Ch9Control.Instance;
                    if (c == null || !Ch9Control.Active) break;
                    if (c.consoles != null && !c.LiftUnlocked)
                        for (int i = 0; i < c.consoles.Length && i < 3; i++)
                            if (c.consoles[i] != null) into.Add(J(CoopControl.BotJobKind.Repeat, Ch9Console - i, c.consoles[i].position, "방송탑 콘솔", true));
                    if (c.LiftUnlocked && c.LiftZone != null && c.LiftTop != null && !c.Traveling)
                    {
                        // 사람이 승강기 곁에 있거나 이미 꼭대기에 다 올라갔을 때만 탄다 (혼자 먼저 올라가지 않게)
                        float topY = c.LiftTop.position.y - 3f;
                        bool humanNear = false, allHumansUp = true;
                        foreach (var p in RobotPlayer.All)
                        {
                            if (p == null || p.IsBot || p.Suspicion == null || p.Suspicion.IsDetained) continue;
                            if (p.transform.position.y < topY) allHumansUp = false;
                            if ((p.transform.position - c.LiftZone.position).sqrMagnitude < 7f * 7f) humanNear = true;
                        }
                        into.Add(J(CoopControl.BotJobKind.Stand, Ch9Lift, c.LiftZone.position, "승강기", humanNear || allHumansUp, shared: true, maxY: topY));
                    }
                    break;
                }
                case 10:
                {
                    var c = Ch10Control.Instance;
                    if (c == null || !Ch10Control.Active) break;
                    if (!c.BroadcastDone)
                    {
                        bool guarded = false;
                        foreach (var p in RobotPlayer.All) if (p != null && p.Suspicion != null && !p.Suspicion.IsDetained && c.InRoomPublic(p.transform.position)) guarded = true;
                        into.Add(J(CoopControl.BotJobKind.Stand, Ch10Room, c.roomCenter, "제어실", !guarded));
                        if (c.relays != null)
                            for (int i = 0; i < c.relays.Length; i++)
                                if (c.relays[i] != null) into.Add(J(CoopControl.BotJobKind.Press, Ch10Relay - i, c.relays[i].position, "중계기", c.RelayDown(i)));
                    }
                    else if (!Ch10Control.U01Awake && c.u01 != null)
                        into.Add(J(CoopControl.BotJobKind.Knock, Ch10Knock, c.u01.transform.position, "U-01", true));
                    break;
                }
            }
        }

        /// <summary>서버: AI가 장치 앞에서 쓴다. 동료에게 할 말 (없으면 null).</summary>
        public static string Use(RobotPlayer bot, CoopControl.BotJob job)
        {
            int dev = job.dev;
            if (dev == Ch5LeverA || dev == Ch5LeverB) { var c = Ch5Control.Instance; if (c != null) c.ServerBotLever(bot, dev == Ch5LeverA ? 0 : 1); return null; }
            if (dev == Ch5Console) { var c = Ch5Control.Instance; return c != null && c.ServerBotConsole(bot) ? $"카메라 10초 멈췄어. 게이트 암호는 {c.CodeText}야" : null; }
            if (dev == Ch5Keypad) { var c = Ch5Control.Instance; return c != null && c.ServerBotKeypad(bot) ? "게이트 열었어" : null; }
            if (dev == Ch6Vault) { var c = Ch6Control.Instance; return c != null && c.ServerBotStartPlay(bot) ? "금고 패널 돌리는 중. 6초만 아무도 안 보게 해 줘" : null; }
            if (dev == Ch7Auth || dev == Ch9Lift || dev == Ch10Room) return null; // 서 있기만 하면 된다
            // 소켓, 콘솔, 중계기: 사람이 F를 누른 것과 같은 길로 보낸다
            RobotPlayer.ActingBot = bot;
            try
            {
                if (dev <= Ch7Socket && dev > Ch7Socket - 10) { var c = Ch7Control.Instance; if (c != null) c.TryInteract(bot); return null; }
                if (dev <= Ch9Console && dev > Ch9Console - 3) { var c = Ch9Control.Instance; if (c != null) c.TryInteract(bot); return null; }
                if (dev <= Ch10Relay && dev > Ch10Relay - 10) { var c = Ch10Control.Instance; if (c != null) c.TryInteract(bot); return "중계기 다시 켰어"; }
            }
            finally { RobotPlayer.ActingBot = null; }
            return null;
        }

        public static string SayFor(CoopControl.BotJob j)
        {
            switch (j.dev)
            {
                case Ch5LeverA: case Ch5LeverB: return $"{j.label} 내가 잡을게. 같이 당기자";
                case Ch5Console: return "관제 콘솔 가서 암호 볼게";
                case Ch5Keypad: return "게이트 암호 내가 넣을게";
                case Ch6Vault: return "금고 패널 내가 해 볼게";
                case Ch7Auth: return "봉인 문 앞에 내가 서 있을게";
                case Ch9Lift: return "승강기 같이 타자";
                case Ch10Room: return "제어실은 내가 지킬게";
                case Ch10Knock: return "U-01한테 가서 두드려 볼게";
            }
            if (j.dev <= Ch7Socket && j.dev > Ch7Socket - 10) return "케이블 하나 내가 꽂을게";
            if (j.dev <= Ch9Console && j.dev > Ch9Console - 3) return "콘솔 하나 내가 맡을게. 같이 켜자";
            if (j.dev <= Ch10Relay && j.dev > Ch10Relay - 10) return "꺼진 중계기 내가 켤게";
            return null;
        }
    }
}
