using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 불량 의심 게이지 (1막 이름). 플레이어마다 하나씩 있고, 호스트(서버)만 값을 바꾼다.
    ///
    /// 원칙: "인간스러운 행동은 의심을 산다."
    /// 감시의 눈(카메라, 경비 로봇)에 보이는 동안에만 오르고, 안 보이면 천천히 내려간다.
    /// 100%가 되면 경비 로봇이 잡으러 온다.
    /// 숫자는 모두 Inspector에서 바꿀 수 있다 (밸런스 조절용).
    /// </summary>
    [RequireComponent(typeof(RobotPlayer))]
    public class SuspicionMeter : NetworkBehaviour
    {
        public const float Max = 100f;

        [Header("보일 때 초당 오르는 양")]
        public float runningPerSecond = 40f;
        public float airbornePerSecond = 55f;
        [Tooltip("대시 (질주보다 훨씬 수상하다)")]
        public float dashingPerSecond = 160f;
        [Tooltip("슬라이딩하는 모습이 보이면 (달리다가 대시)")]
        public float slidingPerSecond = 110f;
        public float talkingPerSecond = 15f;
        public float carryingSmallPerSecond = 6f;   // 포장 안 한 부품을 그대로 들고 다님
        public float carryingHeavyPerSecond = 9f;
        [Tooltip("포장대에서 상자에 담은 부품은 이 배율 (운반 교대 시간엔 0)")]
        public float packedMultiplier = 0.5f;
        [Tooltip("두 명이 2 m 안에 붙어 있을 때")]
        public float huddlingPerSecond = 6f;
        [Tooltip("카메라에 보이는데 달리는 트램 안에서 걸어 다니면 초당")]
        public float movingOnTramPerSecond = 8f;
        [Tooltip("작업대도 아닌데 어슬렁거릴 때 (작업대 이탈)")]
        public float loiteringPerSecond = 3f;
        [Tooltip("작업대에서 Q→E→Q 동작을 제대로 하고 있으면 오히려 내려간다")]
        public float workingPerSecond = -6f;

        [Header("시간표 (12분 사이클)")]
        [Tooltip("점호 때 통로 줄에 없으면 (안 보여도 오른다)")]
        public float missingRollCallPerSecond = 25f;
        [Tooltip("마감 경보 때 작업대 밖에서 보이면")]
        public float awayAtClosingPerSecond = 8f;
        [Tooltip("충전 시간에는 말소리가 충전 소음에 묻힌다 (배율)")]
        public float talkingDuringChargingMultiplier = 0.3f;

        [Header("한 번에 오르는 양")]
        public float workMistakeBump = 12f;

        [Header("펌웨어 업데이트 중 움직이면 (안 보여도 오른다)")]
        public float movingDuringFreezeAnywhere = 30f;
        public float movingDuringFreezeSeen = 70f;
        [Tooltip("정지 신호 직후 반응할 여유 시간 (초)")]
        public float freezeGraceSeconds = 0.35f;

        [Header("내려가는 양")]
        [Tooltip("안 보일 때 초당 내려가는 양. 기록선 밑으로는 안 내려간다")]
        public float decayPerSecondUnseen = 1.5f;
        [Tooltip("오른 만큼의 이 비율은 오르도의 기록으로 남는다 (기록선)")]
        public float recordFraction = 0.4f;
        [Tooltip("전수 검사를 통과하면 기록선이 이 비율만큼 남는다")]
        public float recordKeptAfterScan = 0.5f;

        [Header("잡혔을 때")]
        public float suspicionAfterRelease = 50f;

        readonly NetworkVariable<float> m_Value = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>오르도의 기록. 게이지는 이 선 밑으로 내려가지 않는다. 챕터가 바뀌어도 남는다.</summary>
        readonly NetworkVariable<float> m_Record = new NetworkVariable<float>(0f,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<bool> m_Seen = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<bool> m_Detained = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        readonly NetworkVariable<bool> m_Brainwashed = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<byte> m_Plate = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<bool> m_KeyCharged = new NetworkVariable<bool>(true,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        RobotPlayer m_Player;

        /// <summary>
        /// 재세뇌됨: 몸은 평범한 작업 로봇이 되어 무리 속에 서 있다 (번호판도 바뀜, 습관 없음).
        /// 본인은 화면이 까맣고 소리만 먹먹하게 들린다. 말도, 두드리기도, 아무것도 못 한다.
        /// 동료가 열쇠 목소리 녹음기(Y)를 이 몸에 틀어야 깨어난다.
        /// </summary>
        public bool IsBrainwashed => m_Brainwashed.Value;
        /// <summary>재세뇌 뒤 새 번호판 (0이면 원래 번호).</summary>
        public int Plate => m_Plate.Value;
        /// <summary>열쇠 목소리 녹음기가 충전돼 있는가 (한 번 쓰면 숨은 기지에서 다시 충전).</summary>
        public bool KeyCharged => m_KeyCharged.Value;

        public float Value => m_Value.Value;
        public float Value01 => m_Value.Value / Max;
        /// <summary>기록선 (0~1). 게이지가 여기까지만 내려간다.</summary>
        public float Record01 => m_Record.Value / Max;
        /// <summary>지금 감시의 눈에 찍히고 있는가.</summary>
        public bool IsSeen => m_Seen.Value;
        /// <summary>잡혀서 수용 케이지에 갇혀 있는가.</summary>
        public bool IsDetained => m_Detained.Value;
        readonly NetworkVariable<double> m_DetainedAt = new NetworkVariable<double>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        /// <summary>갇힌 지 몇 초 지났나.</summary>
        public float DetainedSeconds => m_Detained.Value ? (float)(GameClock.Now - m_DetainedAt.Value) : 0f;

        void Awake()
        {
            m_Player = GetComponent<RobotPlayer>();
        }

        // 지금 의심이 오르는 가장 큰 이유 (HUD에 보여 준다: "왜 오르는지 모르겠다"는 피드백)
        public enum Reason : byte { None, Running, Jumping, Dashing, Talking, Carrying, Huddling, AwayFromBench, AwayAtClosing, RollCall, MovingInFreeze, CarryingBox, Sliding, MovingOnTram, WrongZone }
        readonly NetworkVariable<byte> m_Reason = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<bool> m_SeenByGuard = new NetworkVariable<bool>(false,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public Reason CurrentReason => (Reason)m_Reason.Value;
        public bool SeenByGuard => m_SeenByGuard.Value;
        float m_BestRate; Reason m_Best;
        void Consider(Reason r, float v) { if (v > m_BestRate) { m_BestRate = v; m_Best = r; } }

        public static string ReasonText(Reason r)
        {
            switch (r)
            {
                case Reason.Running: return "달리는 모습이 보임";
                case Reason.Jumping: return "뛰어오르는 모습이 보임";
                case Reason.Dashing: return "대시가 보임";
                case Reason.Talking: return "말하는 모습이 보임";
                case Reason.Carrying: return "포장 안 한 부품을 들고 다니는 모습이 보임";
                case Reason.Sliding: return "바닥을 미끄러지는 모습이 보임!";
                case Reason.CarryingBox: return "운반 시간이 아닌데 상자를 나르는 모습이 보임";
                case Reason.WrongZone: return "배정받은 작업 구역이 아닌 곳에서 어슬렁거림";
                case Reason.MovingOnTram: return "트램 안에서 걸어 다니는 모습이 보임 (로봇은 가만히 타요)";
                case Reason.Huddling: return "동료와 붙어 있는 모습이 보임";
                case Reason.AwayFromBench: return "작업 시간인데 작업대를 비움";
                case Reason.AwayAtClosing: return "마감 시간인데 작업대를 비움";
                case Reason.RollCall: return "점호 줄에 없음";
                case Reason.MovingInFreeze: return "업데이트 중에 움직임";
                default: return null;
            }
        }

        void Update()
        {
            if (!IsSpawned || !IsServer) return;

            if (m_Detained.Value || m_Brainwashed.Value) return; // 케이지 안이거나 재세뇌된 몸: 판정하지 않는다

            var director = ChapterDirector.Instance;
            if (director != null && !director.IsPlaying) { SetSeen(false); return; }

            if (m_Player.Has(RobotPlayer.Flag.InTutorial))
            {
                // 오프닝 튜토리얼 중에는 판정하지 않는다
                SetSeen(false);
                if (m_Value.Value > 0f) Add(-decayPerSecondUnseen * Time.deltaTime);
                return;
            }

            float seenMul = SurveillanceEye.SeenMultiplier(m_Player);
            bool seen = seenMul > 0f;
            SetSeen(seen);
            bool byGuard = seen && SurveillanceEye.SeenByGuard(m_Player);
            if (m_SeenByGuard.Value != byGuard) m_SeenByGuard.Value = byGuard;
            m_BestRate = 0f; m_Best = Reason.None;

            float rate = 0f;
            float dt = Time.deltaTime;
            var block = director != null ? director.CurrentBlock : WorkSchedule.Block.Assembly1;
            bool onTram = TramCar.Riding(transform.position);
            bool fugitive = ChapterDirector.Fugitive;

            // 쫓기는 몸 (반전 뒤): 숨은 기지에 있으면 쉬면서 게이지와 오르도의 기록이 함께 내려간다
            if (fugitive && !seen && InHideout())
            {
                float down = hideoutRestPerSecond * dt;
                m_Record.Value = Mathf.Max(0f, m_Record.Value - down * 0.5f);
                m_Value.Value = Mathf.Max(m_Record.Value, m_Value.Value - down);
                if (m_Reason.Value != 0) m_Reason.Value = 0;
                return;
            }
            bool walkingAllowed = block == WorkSchedule.Block.StartBell || block == WorkSchedule.Block.Delivery
                                  || block == WorkSchedule.Block.Charging || block == WorkSchedule.Block.RollCall || onTram;

            if (seen)
            {
                if (m_Player.Has(RobotPlayer.Flag.Running)) { rate += runningPerSecond; Consider(Reason.Running, runningPerSecond); }
                if (m_Player.Has(RobotPlayer.Flag.Airborne)) { rate += airbornePerSecond; Consider(Reason.Jumping, airbornePerSecond); }
                if (m_Player.Has(RobotPlayer.Flag.Dashing)) { rate += dashingPerSecond; Consider(Reason.Dashing, dashingPerSecond); }
                if (m_Player.Has2(RobotPlayer.Flag2.Sliding)) { rate += slidingPerSecond; Consider(Reason.Sliding, slidingPerSecond); }
                if (m_Player.Has(RobotPlayer.Flag.Talking))
                {
                    float t = talkingPerSecond * (block == WorkSchedule.Block.Charging ? talkingDuringChargingMultiplier : 1f);
                    rate += t; Consider(Reason.Talking, t);
                }

                var carry = m_Player.Carry;
                var heldPart = carry != CarryKind.None ? Part.HeldBy(m_Player.PlayerId) : null;
                bool packed = heldPart != null && heldPart.IsPacked;
                float carryMul = 1f;
                if (packed) carryMul = block == WorkSchedule.Block.Delivery || onTram ? 0f : packedMultiplier; // 운반 교대나 트램에서 상자 나르기 = 평범한 일
                else if (onTram) carryMul = packedMultiplier; // 트램 위 맨 부품도 덜 수상하다
                if (onTram && TramCar.Instance.Moving && m_Player.Has(RobotPlayer.Flag.Moving)) { rate += movingOnTramPerSecond; Consider(Reason.MovingOnTram, movingOnTramPerSecond); }
                var carryReason = packed ? Reason.CarryingBox : Reason.Carrying;
                if (carry == CarryKind.Small && carryMul > 0f) { rate += carryingSmallPerSecond * carryMul; Consider(carryReason, carryingSmallPerSecond * carryMul); }
                else if ((carry == CarryKind.HeavyAlone || carry == CarryKind.HeavyPair) && carryMul > 0f) { rate += carryingHeavyPerSecond * carryMul; Consider(carryReason, carryingHeavyPerSecond * carryMul); }

                if (IsHuddling()) { rate += huddlingPerSecond; Consider(Reason.Huddling, huddlingPerSecond); }

                // 작업 배정 (챕터 2부터): 배정 구역의 작업대만 인정. 구역 안을 걷는 건 덜, 구역 밖은 더 수상하다.
                string assigned = WorkAssignment.AssignedRoom(m_Player.PlayerId);
                bool inZone = WorkAssignment.InAssigned(assigned, transform.position);
                bool atWorkstation = Workstation.FindNear(transform.position) != null && inZone;
                if (m_Player.Has(RobotPlayer.Flag.Working)) rate += workingPerSecond;
                else if (!fugitive && !atWorkstation && carry == CarryKind.None && !m_Player.Has(RobotPlayer.Flag.Charging) && !walkingAllowed)
                {
                    bool closing = block == WorkSchedule.Block.Closing;
                    float a = closing ? awayAtClosingPerSecond : loiteringPerSecond;
                    if (assigned != null && !closing) a *= inZone ? 0.5f : 1.4f;
                    rate += a; Consider(closing ? Reason.AwayAtClosing : (assigned != null && !inZone ? Reason.WrongZone : Reason.AwayFromBench), a);
                }

                // 고정 카메라처럼 순한 눈은 천천히 오른다
                if (rate > 0f) rate *= seenMul;

                // 조립 중에는 감시 AI가 가장 공격적이다
                if (director != null && director.IsAssembling) rate *= rate > 0f ? 1.5f : 1f;
            }
            else
            {
                rate -= decayPerSecondUnseen;
            }

            // 점호: 통로에 한 줄로 서 있어야 한다 (오르도가 인원을 센다)
            if (!fugitive && block == WorkSchedule.Block.RollCall && director.CycleElapsed > 8f * 60f + 8f)
            {
                if (RollCallZone.AnyActive && !RollCallZone.AnyContains(transform.position)) { rate += missingRollCallPerSecond; Consider(Reason.RollCall, missingRollCallPerSecond * 10f); }
            }

            // 펌웨어 업데이트: 모두 멈춰야 한다
            var fw = FirmwareUpdate.Instance;
            if (fw != null && fw.IsFrozen && fw.FrozenElapsed > freezeGraceSeconds && m_Player.Has(RobotPlayer.Flag.Moving))
            {
                rate += seen ? movingDuringFreezeSeen : movingDuringFreezeAnywhere;
                Consider(Reason.MovingInFreeze, 1000f);
            }

            if (Mathf.Abs(rate) > 0.0001f) Add(rate * dt);
            byte reason = rate > 0f ? (byte)m_Best : (byte)0;
            if (m_Reason.Value != reason) m_Reason.Value = reason;

            if (m_Value.Value >= Max && GuardRobot.Instance != null)
                GuardRobot.Instance.ServerAlert(m_Player);
        }

        [Tooltip("반전 뒤 숨은 기지에서 쉴 때 초당 내려가는 의심 (기록선도 절반 속도로 내려간다)")]
        public float hideoutRestPerSecond = 6f;
        static RoomAnchor s_Hideout;
        public static bool InHideout(Vector3 pos)
        {
            if (s_Hideout == null) s_Hideout = RoomAnchor.Get("hideout");
            return s_Hideout != null && s_Hideout.Contains(pos);
        }
        bool InHideout() => InHideout(transform.position);

        bool IsHuddling()
        {
            foreach (var other in RobotPlayer.All)
            {
                if (other == m_Player) continue;
                if (Vector3.Distance(other.transform.position, transform.position) < 2f) return true;
            }
            return false;
        }

        void SetSeen(bool seen)
        {
            if (m_Seen.Value != seen) m_Seen.Value = seen;
        }

        /// <summary>서버 전용: 게이지를 더하거나 뺀다.</summary>
        public void Add(float amount)
        {
            if (!IsServer) return;
            float v = Mathf.Clamp(m_Value.Value + amount, m_Record.Value, Max);
            m_Value.Value = v;
            float rec = v * recordFraction;
            if (rec > m_Record.Value) m_Record.Value = rec;
        }

        /// <summary>서버 전용: 전수 검사를 통과했다. 오르도의 기록이 조금 지워진다.</summary>
        public void ServerScanPassed()
        {
            if (!IsServer) return;
            m_Record.Value *= recordKeptAfterScan;
            if (m_Value.Value < m_Record.Value) m_Value.Value = m_Record.Value;
        }

        /// <summary>서버 전용: 체크포인트에서 다시. 게이지는 기록선으로 돌아가고 기록은 남는다.</summary>
        // ---- 작업 할당량: 사이클마다 조립 블록에 작업대에서 정해진 개수 이상 만들어야 한다 ----
        [Tooltip("사이클마다 만들어야 하는 부품 수 (Q→E→Q 한 번 = 1개)")]
        public int workQuota = 6;
        [Tooltip("전수 검사 때 할당량을 못 채웠으면 오르는 의심")]
        public float quotaMissPenalty = 20f;
        readonly NetworkVariable<byte> m_QuotaDone = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public int QuotaDone => m_QuotaDone.Value;
        public bool QuotaMet => m_QuotaDone.Value >= workQuota;

        /// <summary>작업대에서 Q→E→Q를 한 번 끝냈다 (조립 블록 중에만 할당량에 센다).</summary>
        [Rpc(SendTo.Server)]
        public void ReportWorkCycleRpc()
        {
            var dir = ChapterDirector.Instance;
            if (dir == null || !dir.IsPlaying || m_Detained.Value) return;
            if (dir.CurrentSlot.kind != WorkSchedule.Kind.Work) return;
            if (Workstation.FindNear(transform.position) == null) return;
            if (m_QuotaDone.Value < 250) m_QuotaDone.Value++;
        }

        public void ServerResetQuota() { if (IsServer) m_QuotaDone.Value = 0; }
        public void ServerSetQuota(int done) { if (IsServer) m_QuotaDone.Value = (byte)Mathf.Clamp(done, 0, 250); }

        public void ServerResetToRecord()
        {
            if (!IsServer) return;
            m_QuotaDone.Value = 0;
            m_Brainwashed.Value = false;
            m_Plate.Value = 0;
            m_KeyCharged.Value = true;
            m_Detained.Value = false;
            m_Value.Value = m_Record.Value;
            m_Seen.Value = false;
        }

        /// <summary>작업 동작을 틀렸다고 소유자가 알린다. 보이는 중일 때만 오른다.</summary>
        [Rpc(SendTo.Server)]
        public void ReportWorkMistakeRpc()
        {
            if (m_Seen.Value) Add(workMistakeBump);
        }

        /// <summary>서버 전용: 경비 로봇에게 잡혔다. 수용 케이지로 보낸다.</summary>
        public void ServerDetain()
        {
            if (!IsServer || m_Detained.Value) return;
            Part.ServerDropAllHeldBy(m_Player.PlayerId);
            m_Detained.Value = true;
            m_DetainedAt.Value = GameClock.Now;
            m_Value.Value = Max;
            var cell = HoldingCell.Instance;
            if (cell != null) m_Player.TeleportRpc(cell.InsidePosition, cell.transform.eulerAngles.y);
        }

        /// <summary>서버 전용: 동료가 구출했다. 케이지 앞으로 내보낸다.</summary>
        public void ServerRescue()
        {
            if (!IsServer || !m_Detained.Value) return;
            m_Detained.Value = false;
            m_Value.Value = suspicionAfterRelease;
            var cell = HoldingCell.Instance;
            if (cell != null) m_Player.TeleportRpc(cell.ReleasePosition, cell.transform.eulerAngles.y + 180f);
        }

        /// <summary>서버 전용: 재세뇌실에서 시간이 다 됐다. 평범한 로봇이 되어 무리 속으로 보낸다.</summary>
        public void ServerBrainwash()
        {
            if (!IsServer || m_Brainwashed.Value) return;
            Part.ServerDropAllHeldBy(m_Player.PlayerId);
            m_Detained.Value = false;
            m_Brainwashed.Value = true;
            m_Value.Value = 0f;
            m_Record.Value = 0f; // 새 번호판 = 새 기록
            m_Seen.Value = false;
            m_Plate.Value = (byte)Random.Range(20, 100);

            // 가까운 작업 로봇들 사이에 세운다 (재세뇌실에서 너무 가깝지 않은 곳)
            var cell = HoldingCell.Instance;
            Vector3 from = cell != null ? cell.transform.position : transform.position;
            var npcs = FindObjectsByType<NpcWorker>(FindObjectsSortMode.None);
            var picks = new System.Collections.Generic.List<NpcWorker>();
            foreach (var n in npcs)
            {
                float d = Vector3.Distance(n.transform.position, from);
                if (d < 70f && d > 6f) picks.Add(n);
            }
            if (picks.Count > 0)
            {
                var n = picks[Random.Range(0, picks.Count)];
                Vector3 side = n.transform.right * (Random.value < 0.5f ? 1.4f : -1.4f);
                m_Player.TeleportRpc(n.transform.position + side, n.transform.eulerAngles.y);
            }
        }

        /// <summary>서버 전용: 열쇠 목소리를 들었다. 정신이 돌아온다.</summary>
        public void ServerWake()
        {
            if (!IsServer || !m_Brainwashed.Value) return;
            m_Brainwashed.Value = false;
            m_Plate.Value = 0;
            m_Value.Value = 30f;
            m_Record.Value = 30f * recordFraction;
        }

        public void ServerSetKeyCharged(bool charged)
        {
            if (IsServer && m_KeyCharged.Value != charged) m_KeyCharged.Value = charged;
        }

        /// <summary>서버 전용: 처음 상태로 (재시작).</summary>
        /// <summary>챕터 시작 때 값으로 되돌린다 (모두 잡혀 챕터 처음으로 돌아갈 때, 이어 하기).</summary>
        public void ServerRestore(float value, float record)
        {
            if (!IsServer) return;
            ServerResetAll();
            m_Record.Value = Mathf.Clamp(record, 0f, Max);
            m_Value.Value = Mathf.Clamp(Mathf.Max(value, record), 0f, Max);
        }

        public float RecordValue => m_Record.Value;

        public void ServerResetAll()
        {
            if (!IsServer) return;
            m_QuotaDone.Value = 0;
            m_Brainwashed.Value = false;
            m_Plate.Value = 0;
            m_KeyCharged.Value = true;
            m_Detained.Value = false;
            m_Value.Value = 0f;
            m_Record.Value = 0f;
            m_Seen.Value = false;
        }
    }
}
