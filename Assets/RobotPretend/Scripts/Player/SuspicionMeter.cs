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

        /// <summary>갇힌 시각 (서버 시계).</summary>
        public double DetainedAt => m_DetainedAt.Value;
        /// <summary>밤사이 수용 칸 안에서 재세뇌되는 중인가. 아침에 로봇들 사이로 나온다.</summary>
        public bool IsBeingReformatted => m_Brainwashed.Value && ChapterDirector.IsNight && HoldingCell.AnyHolds(transform.position);

        void Awake()
        {
            m_Player = GetComponent<RobotPlayer>();
        }

        // 지금 의심이 오르는 가장 큰 이유 (HUD에 보여 준다: "왜 오르는지 모르겠다"는 피드백)
        public enum Reason : byte { None, Running, Jumping, Dashing, Talking, Carrying, Huddling, AwayFromBench, AwayAtClosing, RollCall, MovingInFreeze, CarryingBox, Sliding, MovingOnTram, WrongZone, HidingTooLong, Tracked, NightWalk }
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
                case Reason.HidingTooLong: return "자리에서 너무 오래 사라져 있음";
                case Reason.NightWalk: return "절전 시간에 돌아다니는 모습이 보임";
                case Reason.Tracked: return "감시 눈에 위치가 잡힘";
                default: return null;
            }
        }

        // ================= 붙잡혀 끌려가기 =================
        // 경비가 붙잡으면 몸이 잠기고 걸어서 끌려간다. 하늘이 열린 곳이면 비행 운반 로봇이 매달고 생산동 쪽 마당에 내려놓는다.
        // 동료는 소리로 경비를 떼어 놓은 틈에, 펌웨어 업데이트 중에, 또는 비행 로봇이 뜨기 전에 F를 누르고 3초 곁에 있으면 풀어 준다.
        // 통신 방해(G)는 뜨기 전이나 낮게 날 때 비행 로봇이 놓치게 한다.
        // ================= 숨는 칸 =================
        readonly NetworkVariable<int> m_Hidden = new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        float m_HiddenSince;
        [Tooltip("숨는 칸에 이만큼 넘게 있으면 의심이 천천히 오른다 (오래 숨어 있기만 하는 걸 막는다)")]
        public float hideFreeSeconds = 40f;
        /// <summary>숨죽이기(몸 부위 QuietLand)를 푼 몸은 숨는 칸에서 두 배 오래 버틴다.</summary>
        float HideFree => m_Player != null && m_Player.QuietLanding ? hideFreeSeconds * 2f : hideFreeSeconds;
        public float hideTooLongPerSecond = 2.5f;
        /// <summary>들어가 있는 숨는 칸 번호 (-1 = 없음).</summary>
        public int HiddenIn => m_Hidden.Value - 1;
        public bool IsHidden => m_Hidden.Value != 0;
        float m_HiddenLocalSince;
        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            m_Hidden.OnValueChanged += (a, b) => { if (b != 0) m_HiddenLocalSince = Time.time; };
            m_HiddenSince = Time.time;
        }
        public static bool LocalHidden => RobotPlayer.Local != null && RobotPlayer.Local.Suspicion != null && RobotPlayer.Local.Suspicion.IsHidden;

        [Rpc(SendTo.Server)]
        public void HideRpc(int lockerId) => ServerHide(lockerId);

        [Rpc(SendTo.Server)]
        public void UnhideRpc() => ServerUnhide();

        public void ServerHide(int lockerId)
        {
            if (!IsServer || IsHidden || IsCaptured || m_Detained.Value || m_Brainwashed.Value) return;
            var l = HideLocker.ById(lockerId);
            if (l == null || ChapterDirector.Current < HideLocker.FromChapter || l.Occupant != null) return;
            if (Vector3.Distance(l.FrontPosition, transform.position) > 2.4f) return;
            Part.ServerDropAllHeldBy(m_Player.PlayerId);
            // 들어가는 모습을 들켰거나 쫓기던 중이면 경비가 바로 와서 연다
            var g = GuardRobot.Instance;
            bool spotted = m_Seen.Value || (g != null && g.IsChasingPlayer(m_Player));
            m_Hidden.Value = lockerId + 1;
            m_HiddenSince = Time.time;
            m_Seen.Value = false;
            if (spotted && g != null) g.ServerOpenLocker(l, true);
        }

        public void ServerUnhide()
        {
            if (!IsServer || !IsHidden) return;
            m_Hidden.Value = 0;
        }

        public enum Escort : byte { None, Dragged, Dropped, Lift, Fly, Transfer }
        readonly NetworkVariable<byte> m_Escort = new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<ulong> m_Captor = new NetworkVariable<ulong>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<Vector3> m_FlyFrom = new NetworkVariable<Vector3>(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<Vector3> m_FlyTo = new NetworkVariable<Vector3>(Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<double> m_StageStart = new NetworkVariable<double>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        readonly NetworkVariable<float> m_StageLen = new NetworkVariable<float>(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        ulong m_FreeBy = ulong.MaxValue; float m_FreeSince;
        GameObject m_DroneVis;
        static float s_DetainFadeUntil;

        public Escort EscortStage => (Escort)m_Escort.Value;
        public bool IsCaptured => m_Escort.Value != 0;
        /// <summary>이 컴퓨터의 플레이어가 끌려가는 중인가 (지도 끄기, 방 기록 안 하기).</summary>
        public static bool LocalCaptured => RobotPlayer.Local != null && RobotPlayer.Local.Suspicion != null && RobotPlayer.Local.Suspicion.IsCaptured;
        public float StageT => m_StageLen.Value <= 0f ? 1f : Mathf.Clamp01((float)(GameClock.Now - m_StageStart.Value) / m_StageLen.Value);
        public Vector3 FlyFrom => m_FlyFrom.Value;
        public Vector3 FlyTo => m_FlyTo.Value;

        /// <summary>나를 끌고 가는 경비 (없으면 null).</summary>
        public GuardRobot Captor
        {
            get
            {
                if (m_Captor.Value == 0) return null;
                foreach (var g in GuardRobot.All) if (g != null && g.IsSpawned && g.NetworkObjectId + 1 == m_Captor.Value) return g;
                return null;
            }
        }

        static bool FirmwareFrozen => FirmwareUpdate.Instance != null && FirmwareUpdate.Instance.IsFrozen;

        /// <summary>동료가 지금 풀어 줄 수 있는 상태인가 (경비가 내려놓았거나, 펌웨어로 멈췄거나, 비행 로봇이 아직 안 떴다).</summary>
        public bool CanBeFreed => EscortStage == Escort.Dropped || EscortStage == Escort.Lift || (EscortStage == Escort.Dragged && FirmwareFrozen);

        void SetStage(Escort e, float len)
        {
            m_Escort.Value = (byte)e;
            m_StageStart.Value = GameClock.Now;
            m_StageLen.Value = len;
        }

        /// <summary>서버: 경비에게 붙잡혔다. 몸이 잠기고 끌려간다.</summary>
        public void ServerCapture(GuardRobot guard)
        {
            if (!IsServer || m_Detained.Value || IsCaptured) return;
            m_Hidden.Value = 0;
            Part.ServerDropAllHeldBy(m_Player.PlayerId);
            m_Value.Value = Max;
            m_Captor.Value = guard != null ? guard.NetworkObjectId + 1 : 0;
            m_FreeBy = ulong.MaxValue;
            SetStage(Escort.Dragged, 0f);
        }

        /// <summary>서버: 경비가 소리를 확인하러 가며 잠깐 내려놓았다 / 다시 끌고 간다.</summary>
        public void ServerSetDown(bool down)
        {
            if (!IsServer) return;
            if (down && EscortStage == Escort.Dragged) SetStage(Escort.Dropped, 0f);
            else if (!down && EscortStage == Escort.Dropped) SetStage(Escort.Dragged, 0f);
        }

        /// <summary>서버: 경비가 걸어서 갈 수 있는 데까지 끌고 왔다. 하늘이 열려 있으면 비행 로봇, 아니면 어두운 화면으로 넘긴다.</summary>
        public void ServerEndWalk()
        {
            if (!IsServer || !IsCaptured) return;
            m_Captor.Value = 0;
            bool openSky = !Physics.Raycast(transform.position + Vector3.up * 2.2f, Vector3.up, 40f, ~0, QueryTriggerInteraction.Ignore);
            var yard = RoomAnchor.Get("yard");
            if (openSky && yard != null) SetStage(Escort.Lift, 3.5f);
            else SetStage(Escort.Transfer, 2.5f);
        }

        /// <summary>서버: 풀려났다. 게이지는 가득 찬 채가 아니라 조금 아래에서 다시 시작한다.</summary>
        public void ServerReleaseCapture(string why)
        {
            if (!IsServer || !IsCaptured) return;
            var g = Captor;
            m_Escort.Value = 0;
            m_Captor.Value = 0;
            m_FreeBy = ulong.MaxValue;
            m_Value.Value = Mathf.Max(m_Record.Value, Max * 0.75f);
            if (g != null) g.ServerLostCaptive(m_Player);
            ReleasedRpc(why);
        }

        [Rpc(SendTo.Everyone)]
        void ReleasedRpc(string why)
        {
            if (RobotPlayer.Local == m_Player) s_Toast = "풀려났어요! " + why;
            else s_Toast = $"{m_Player.TeamName} 풀려남 · {why}";
            s_ToastUntil = Time.time + 4f;
        }
        static string s_Toast; static float s_ToastUntil;

        /// <summary>동료가 F를 눌렀다: 3초 곁에 있으면 풀린다.</summary>
        [Rpc(SendTo.Server)]
        public void FreeRpc(RpcParams rpcParams = default)
        {
            if (!CanBeFreed) return;
            m_FreeBy = RobotPlayer.SenderId(rpcParams.Receive.SenderClientId);
            m_FreeSince = Time.time;
        }

        /// <summary>서버: AI 동료가 풀어 주기 시작한다.</summary>
        public void ServerBotFree(RobotPlayer bot)
        {
            if (!IsServer || !CanBeFreed || bot == null) return;
            if (m_FreeBy != bot.PlayerId) { m_FreeBy = bot.PlayerId; m_FreeSince = Time.time; }
        }

        void ServerEscortTick()
        {
            // 동료가 풀어 주는 중
            if (m_FreeBy != ulong.MaxValue)
            {
                RobotPlayer freer = null;
                foreach (var p in RobotPlayer.All) if (p != null && p.PlayerId == m_FreeBy) { freer = p; break; }
                bool ok = freer != null && freer != m_Player && freer.Suspicion != null && !freer.Suspicion.IsCaptured && !freer.Suspicion.IsDetained
                          && Vector3.Distance(freer.transform.position, transform.position) < 2.4f && CanBeFreed;
                if (!ok) m_FreeBy = ulong.MaxValue;
                else if (Time.time - m_FreeSince >= 3f) { ServerReleaseCapture("동료가 잠긴 몸을 풀었어요"); return; }
            }

            var stage = EscortStage;
            float t = StageT;
            switch (stage)
            {
                case Escort.Dragged:
                case Escort.Dropped:
                    if (Captor == null) SetStage(Escort.Transfer, 2.5f); // 경비가 사라졌다 (챕터가 바뀌었거나): 멈추지 않게
                    break;
                case Escort.Lift:
                    if (JamField.Covers(transform.position)) { ServerReleaseCapture("통신 방해로 비행 로봇이 놓쳤어요"); return; }
                    if (t >= 1f)
                    {
                        var yard = RoomAnchor.Get("yard");
                        Vector3 to = yard != null ? yard.transform.position + Vector3.up * 0.3f : transform.position;
                        m_FlyFrom.Value = transform.position;
                        m_FlyTo.Value = to;
                        SetStage(Escort.Fly, Mathf.Clamp(Vector3.Distance(transform.position, to) / 16f, 5f, 10f));
                    }
                    break;
                case Escort.Fly:
                    if (t < 0.2f && JamField.Covers(transform.position)) { ServerReleaseCapture("통신 방해로 비행 로봇이 놓쳤어요"); return; }
                    if (t >= 1f) SetStage(Escort.Transfer, 2f); // 마당에 내려놓고, 거기서부터는 수용 구역 경비가 데려간다
                    break;
                case Escort.Transfer:
                    if (t >= 1f) ServerDetain();
                    break;
            }
        }

        /// <summary>모든 컴퓨터: 비행 운반 로봇 모습. 끌려가는 본인에게는 안내와 어두운 화면.</summary>
        void UpdateEscortVisual()
        {
            var st = EscortStage;
            bool drone = st == Escort.Lift || st == Escort.Fly;
            if (drone && m_DroneVis == null) m_DroneVis = MakeCarrierDrone();
            if (!drone && m_DroneVis != null) { Destroy(m_DroneVis); m_DroneVis = null; }
            if (m_DroneVis != null)
            {
                float h = st == Escort.Lift ? Mathf.Lerp(14f, 2.3f, Mathf.SmoothStep(0f, 1f, StageT)) : 2.3f;
                m_DroneVis.transform.position = transform.position + Vector3.up * h;
                m_DroneVis.transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
                foreach (Transform r in m_DroneVis.transform) if (r.name == "Rotor") r.Rotate(0f, 1400f * Time.deltaTime, 0f, Space.Self);
            }
        }

        static GameObject MakeCarrierDrone()
        {
            var root = new GameObject("CarrierDrone");
            GameObject P(PrimitiveType t, Vector3 lp, Vector3 sc, Color c, string name = "Part")
            {
                var g = GameObject.CreatePrimitive(t);
                g.name = name;
                Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(root.transform, false);
                g.transform.localPosition = lp; g.transform.localScale = sc;
                var r = g.GetComponent<Renderer>();
                r.material = new Material(r.sharedMaterial) { color = c };
                return g;
            }
            var body = new Color(0.22f, 0.23f, 0.25f);
            P(PrimitiveType.Cube, Vector3.zero, new Vector3(1.4f, 0.4f, 1.4f), body);
            P(PrimitiveType.Cube, new Vector3(0, -0.25f, 0.72f), new Vector3(0.3f, 0.12f, 0.06f), new Color(1f, 0.15f, 0.1f));
            foreach (var d in new[] { new Vector3(1, 0, 1), new Vector3(-1, 0, 1), new Vector3(1, 0, -1), new Vector3(-1, 0, -1) })
            {
                P(PrimitiveType.Cube, d * 0.55f, new Vector3(0.9f, 0.08f, 0.12f), body).transform.localRotation = Quaternion.LookRotation(d);
                P(PrimitiveType.Cylinder, d * 0.95f + Vector3.up * 0.12f, new Vector3(0.9f, 0.02f, 0.9f), new Color(0.6f, 0.62f, 0.65f), "Rotor");
            }
            // 매다는 줄과 집게
            P(PrimitiveType.Cylinder, new Vector3(0, -0.6f, 0), new Vector3(0.04f, 0.45f, 0.04f), Color.black);
            P(PrimitiveType.Cube, new Vector3(0, -1.05f, 0), new Vector3(0.7f, 0.1f, 0.25f), body);
            return root;
        }

        void OnGUI()
        {
            if (m_Player == null || RobotPlayer.Local != m_Player) return;
            float sc = Screen.height / 1080f; // 세로 1080 기준 좌표로 그린다
            GUI.matrix = Matrix4x4.Scale(new Vector3(sc, sc, 1f));
            float w = Screen.width / sc, h = 1080f;
            var st = EscortStage;
            if (IsHidden && st == Escort.None)
            {
                // 문틈: 위아래는 막히고 가로 틈 사이로만 밖이 보인다
                GUI.color = new Color(0.03f, 0.03f, 0.035f, 1f);
                GUI.DrawTexture(new Rect(0, 0, w, h * 0.36f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0, h * 0.64f, w, h * 0.36f), Texture2D.whiteTexture);
                for (int i = 0; i < 4; i++) GUI.DrawTexture(new Rect(0, h * (0.36f + i * 0.07f) + h * 0.035f, w, h * 0.035f), Texture2D.whiteTexture);
                GUI.color = Color.white;
                var hs = new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleCenter, richText = true };
                float left = HideFree - (float)(Time.time - m_HiddenLocalSince);
                KeyCap.Label(new Rect(0, h * 0.7f, w, 60), "[F] 나가기   [K] 두드리기 · 경비도 들어요" +
                    (ChapterDirector.Fugitive ? "\n<size=15><color=#aaaaaa>숨어 있으면 추적이 빨리 내려가요</color></size>"
                    : left < 0f ? "\n<color=#ffb050>너무 오래 숨었어요 · 의심 상승 중</color>" : $"\n<size=15><color=#aaaaaa>안에서는 멈추지 않아도 돼요 · {Mathf.CeilToInt(left)}초</color></size>"), hs);
            }
            float black = 0f;
            string line = null;
            if (st == Escort.Transfer) { black = Mathf.Clamp01(StageT * 4f); line = DragLine; }
            else if (st == Escort.Fly && StageT > 0.85f) { black = (StageT - 0.85f) / 0.15f; }
            else if (Time.time < s_DetainFadeUntil) { black = Mathf.Clamp01((s_DetainFadeUntil - Time.time) / 0.8f); line = DragLine; }
            // 붙잡힌 동안: 눈 덮개가 내려온 듯 거의 까맣고 지직거린다. 몇 초에 한 번 아주 잠깐 흐릿하게 보인다.
            // (재세뇌 때의 완전한 검은 화면과 구별되게, 지직거림과 깜빡 보이는 틈이 있다. 소리와 목소리는 그대로.)
            if (st != Escort.None && black < 1f)
            {
                float cycle = Mathf.Repeat(Time.time + m_Player.Slot * 0.7f, 4.2f);
                float glimpse = cycle < 0.45f ? Mathf.Sin(cycle / 0.45f * Mathf.PI) : 0f;
                GUI.color = new Color(0.02f, 0.03f, 0.03f, Mathf.Lerp(0.94f, 0.55f, glimpse));
                GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
                // 지직거리는 줄
                for (int i = 0; i < 14; i++)
                {
                    float y = Mathf.Repeat(Mathf.PerlinNoise(i * 3.1f, Time.time * 6f) * h * 1.3f, h);
                    GUI.color = new Color(0.6f, 0.75f, 0.75f, 0.05f + 0.07f * Mathf.PerlinNoise(Time.time * 20f, i));
                    GUI.DrawTexture(new Rect(0, y, w, 1f + (i % 3)), Texture2D.whiteTexture);
                }
                GUI.color = Color.white;
            }
            if (black > 0f)
            {
                GUI.color = new Color(0, 0, 0, black);
                GUI.DrawTexture(new Rect(0, 0, w, h), Texture2D.whiteTexture);
                GUI.color = Color.white;
            }
            var style = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter, richText = true };
            if (line != null) Lang.Label(new Rect(0, h * 0.45f, w, 40), line, style);
            else if (st == Escort.Dragged) Lang.Label(new Rect(0, h - 170, w, 60), "경비에게 붙잡혀 끌려가는 중\n<size=17>동료가 소리로 경비를 떼어 놓거나, 펌웨어 업데이트 때 풀어 줄 수 있어요</size>", style);
            else if (st == Escort.Dropped) Lang.Label(new Rect(0, h - 170, w, 60), "경비가 잠깐 내려놓았어요\n<size=17>동료가 곁에서 F를 누르고 3초 있으면 풀려요</size>", style);
            else if (st == Escort.Lift) Lang.Label(new Rect(0, h - 170, w, 60), "비행 운반 로봇이 내려와요\n<size=17>뜨기 전에 동료가 풀어 주거나 통신 방해(G)를 쓰면 놓쳐요</size>", style);
            if (s_Toast != null && Time.time < s_ToastUntil) Lang.Label(new Rect(0, h * 0.3f, w, 40), s_Toast, style);
        }

        void Update()
        {
            if (!IsSpawned) return;
            UpdateEscortVisual();
            if (!IsServer) return;
            if (IsCaptured) { ServerEscortTick(); return; }
            if (IsHidden)
            {
                // 숨는 칸 안: 보이지 않고, 펌웨어 업데이트 때 멈추지 않아도 된다. 너무 오래 있으면 의심이 천천히 오른다.
                SetSeen(false);
                if (ChapterDirector.Fugitive) { if (m_Record.Value > 0f) m_Record.Value = 0f; Add(-trackDecayPerSecond * 2f * Time.deltaTime); if (m_Reason.Value != 0) m_Reason.Value = 0; return; } // 쫓기는 몸: 숨으면 추적이 빨리 끊긴다
                // 점호에는 오르도가 인원을 센다: 숨어 있어도 줄에 없으면 의심이 오른다
                var dir = ChapterDirector.Instance;
                if (dir != null && dir.IsPlaying && MissesRollCall(dir))
                {
                    Add(missingRollCallPerSecond * Time.deltaTime);
                    if (m_Reason.Value != (byte)Reason.RollCall) m_Reason.Value = (byte)Reason.RollCall;
                    return;
                }
                float over = Time.time - m_HiddenSince - HideFree;
                if (over > 0f) { Add(hideTooLongPerSecond * Time.deltaTime); m_Best = Reason.HidingTooLong; if (m_Reason.Value != (byte)Reason.HidingTooLong) m_Reason.Value = (byte)Reason.HidingTooLong; }
                else { if (m_Reason.Value != 0) m_Reason.Value = 0; if (m_Value.Value > m_Record.Value) Add(-decayPerSecondUnseen * Time.deltaTime); } // 보이지 않는 곳처럼 천천히 내려간다
                return;
            }

            if (m_Detained.Value || m_Brainwashed.Value) return; // 케이지 안이거나 재세뇌된 몸: 판정하지 않는다

            var director = ChapterDirector.Instance;
            if (director != null && !director.IsPlaying) { SetSeen(false); return; }

            if (m_Player.Has(RobotPlayer.Flag.InTutorial) || m_Player.IsBusyScreen)
            {
                // 오프닝 튜토리얼, 이름 적기, 영상 보는 중에는 판정하지 않는다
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
            bool night = ChapterDirector.IsNight;
            bool walkingAllowed = night || block == WorkSchedule.Block.StartBell || block == WorkSchedule.Block.Delivery
                                  || block == WorkSchedule.Block.Charging || block == WorkSchedule.Block.RollCall || onTram;

            // 추적 게이지 (반전 뒤): 보이기만 해도 오르고, 시야에서 벗어나면 비교적 빨리 내려간다. 기록선은 없다.
            if (fugitive)
            {
                if (m_Record.Value > 0f) m_Record.Value = 0f;
                if (seen) { rate += trackSeenPerSecond * seenMul; Consider(Reason.Tracked, trackSeenPerSecond); }
                else rate -= trackDecayPerSecond;
            }
            if (seen)
            {
                // 밤: 다른 로봇은 모두 멈춰 있다. 가만히 서 있으면 절전 중인 로봇으로 보인다
                if (night && m_Player.Has(RobotPlayer.Flag.Moving)) { rate += nightWalkingPerSecond; Consider(Reason.NightWalk, nightWalkingPerSecond); }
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

                // 점호 줄은 발판이 1.5 m 간격이라 붙어 설 수밖에 없다: 점호 중 줄 안에서는 모여 있음을 세지 않는다
                bool inRollLine = !fugitive && block == WorkSchedule.Block.RollCall && RollCallZone.AnyContains(transform.position);
                if (!inRollLine && !night && IsHuddling()) { rate += huddlingPerSecond; Consider(Reason.Huddling, huddlingPerSecond); }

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
            else if (!fugitive)
            {
                rate -= decayPerSecondUnseen;
            }

            // 점호: 통로에 한 줄로 서 있어야 한다 (오르도가 인원을 센다)
            if (director != null && MissesRollCall(director)) { rate += missingRollCallPerSecond; Consider(Reason.RollCall, missingRollCallPerSecond * 10f); }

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

        [Tooltip("밤(절전 시간)에 경비 앞에서 움직이면 초당 오르는 의심")]
        public float nightWalkingPerSecond = 25f;
        [Tooltip("추적 게이지 (반전 뒤): 카메라, 드론, 경비에게 보이는 동안 초당 오르는 양")]
        public float trackSeenPerSecond = 9f;
        [Tooltip("추적 게이지: 시야 밖에서 초당 내려가는 양 (숨는 칸 안은 두 배)")]
        public float trackDecayPerSecond = 5f;
        [Tooltip("반전 뒤 숨은 기지에서 쉴 때 초당 내려가는 의심 (기록선도 절반 속도로 내려간다)")]
        public float hideoutRestPerSecond = 6f;
        static RoomAnchor s_Hideout;
        public static bool InHideout(Vector3 pos)
        {
            if (Ch8Raid.HideoutLost) return false; // 챕터 8 끝에 들켰다
            if (s_Hideout == null) s_Hideout = RoomAnchor.Get("hideout");
            return s_Hideout != null && s_Hideout.Contains(pos);
        }
        bool InHideout() => InHideout(transform.position);

        /// <summary>점호가 시작되고 8초가 지났는데 점호 줄에 없다.</summary>
        bool MissesRollCall(ChapterDirector d) => !ChapterDirector.Fugitive && d.CurrentBlock == WorkSchedule.Block.RollCall && d.CycleElapsed > 8f * 60f + 8f
            && RollCallZone.AnyActive && !RollCallZone.AnyContains(transform.position);

        /// <summary>동료와 2 m 안에 모여 있는가. 붙을 수밖에 없는 일(무거운 부품을 같이 들기, 잡힌 동료 풀어 주기)은 세지 않는다.
        /// 재세뇌된 동료도 세지 않는다: 세면 의심 이유만 보고 누가 동료인지 알 수 있다.</summary>
        bool IsHuddling()
        {
            if (HoldsHeavy(m_Player)) return false;
            foreach (var other in RobotPlayer.All)
            {
                if (other == m_Player || other.IsBrainwashed || HoldsHeavy(other)) continue;
                if (other.Suspicion != null && other.Suspicion.IsCaptured) continue;
                if (Vector3.Distance(other.transform.position, transform.position) < 2f) return true;
            }
            return false;
        }

        static bool HoldsHeavy(RobotPlayer p) => p.Carry == CarryKind.HeavyAlone || p.Carry == CarryKind.HeavyPair;

        void SetSeen(bool seen)
        {
            if (m_Seen.Value != seen) m_Seen.Value = seen;
        }

        /// <summary>서버 전용: 게이지를 더하거나 뺀다.</summary>
        public void Add(float amount)
        {
            if (!IsServer) return;
            if (amount > 0f && m_Player.IsBusyScreen) return; // 영상이나 기억을 보느라 움직일 수 없는 사람은 어떤 이유로도 의심이 오르지 않는다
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
        [Tooltip("챕터 1에서 사이클마다 만들어야 하는 부품 수 (나사 4개 = 부품 1개)")]
        public int workQuota = 6;
        /// <summary>이번 챕터의 할당량: 1막에서 2막으로 갈수록 늘어난다 (6 → 8 → 10 → 12). 반전 뒤에는 할당량이 없다.</summary>
        public int Quota { get { int ch = ChapterDirector.Current; return workQuota + (ch >= 6 ? 6 : ch >= 4 ? 4 : ch >= 2 ? 2 : 0); } }
        [Tooltip("전수 검사 때 할당량을 못 채웠으면 오르는 의심")]
        public float quotaMissPenalty = 20f;
        readonly NetworkVariable<byte> m_QuotaDone = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        public int QuotaDone => m_QuotaDone.Value;
        public bool QuotaMet => m_QuotaDone.Value >= Quota;

        /// <summary>작업대에서 부품 하나를 끝냈다 (조립 블록 중에만 할당량에 센다).</summary>
        [Rpc(SendTo.Server)]
        public void ReportWorkCycleRpc()
        {
            var dir = ChapterDirector.Instance;
            if (dir == null || !dir.IsPlaying || m_Detained.Value) return;
            if (dir.CurrentSlot.kind != WorkSchedule.Kind.Work) return;
            if (Workstation.FindNear(transform.position) == null) return;
            if (!WorkAssignment.AtBench(WorkAssignment.AssignedBench(m_Player.PlayerId), transform.position)) return; // 남의 작업대에서 만든 건 세지 않는다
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
            m_Escort.Value = 0;
            m_Captor.Value = 0;
            m_Hidden.Value = 0;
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
            m_Escort.Value = 0;
            m_Captor.Value = 0;
            m_Hidden.Value = 0;
            DetainFadeRpc();
            m_Detained.Value = true;
            m_DetainedAt.Value = GameClock.Now;
            m_Value.Value = Max;
            var cell = HoldingCell.Instance;
            if (cell != null) m_Player.TeleportRpc(cell.InsidePosition, cell.transform.eulerAngles.y);
            StoryLines.ServerOnDetained(m_Player.UnitName);
        }

        [Rpc(SendTo.Owner)]
        void DetainFadeRpc() { if (RobotPlayer.Local == m_Player) s_DetainFadeUntil = Time.time + 2.2f; }

        /// <summary>서버 전용: 동료가 구출했다. 케이지 앞으로 내보낸다.</summary>
        public void ServerRescue()
        {
            if (!IsServer || !m_Detained.Value) return;
            m_Detained.Value = false;
            m_Value.Value = suspicionAfterRelease;
            var cell = HoldingCell.Instance;
            if (cell != null) m_Player.TeleportRpc(cell.ReleasePosition, cell.transform.eulerAngles.y + 180f);
        }

        /// <summary>서버 전용: 세뇌실에서 시간이 다 됐다. 평범한 로봇이 되어 무리 속으로 보낸다.</summary>
        public void ServerBrainwash()
        {
            if (!IsServer || m_Brainwashed.Value) return;
            Part.ServerDropAllHeldBy(m_Player.PlayerId);
            if (m_Detained.Value) StoryLines.ServerOnBrainwashed(m_Player.UnitName); // 새 번호판을 받기 전 이름으로
            m_Detained.Value = false;
            m_Brainwashed.Value = true;
            m_Value.Value = 0f;
            m_Record.Value = 0f; // 새 번호판 = 새 기록
            m_Seen.Value = false;
            m_Plate.Value = (byte)Random.Range(20, 100);
            m_LeaveCellAt = Time.time + 2f;
            if (!ChapterDirector.IsNight) { ServerPlaceAmongRobots(); return; }
            // 밤이면 지하 세뇌실로 옮겨져 아침까지 있는다
            var reset = HoldingCell.NightReset;
            if (reset != null) m_Player.TeleportRpc(reset.InsidePosition, reset.transform.eulerAngles.y);
        }

        static string DragLine => HoldingCell.Instance != null ? $"{HoldingCell.Instance.place}로 끌려가는 중..." : "끌려가는 중...";
        float m_LeaveCellAt, m_MoveCellAt;
        /// <summary>서버 전용: 갇힌 사이에 가두는 곳이 바뀌었다 (챕터가 넘어갔거나 반전). 지금 쓰는 칸으로 옮긴다.</summary>
        public void ServerFollowCell()
        {
            if (!IsServer || !m_Detained.Value || GameClock.Now - m_DetainedAt.Value < 3 || Time.time < m_MoveCellAt) return;
            var cell = HoldingCell.Instance;
            if (cell == null || (cell.InsidePosition - transform.position).sqrMagnitude < 16f) return;
            m_MoveCellAt = Time.time + 3f;
            DetainFadeRpc();
            m_Player.TeleportRpc(cell.InsidePosition, cell.transform.eulerAngles.y);
        }
        /// <summary>서버 전용: 밤사이 재세뇌된 몸이 아직 수용 칸에 있으면 로봇들 사이에 세운다. 옮겼으면 true.</summary>
        public bool ServerLeaveCellAtMorning()
        {
            if (!IsServer || !m_Brainwashed.Value || Time.time < m_LeaveCellAt || !HoldingCell.AnyHolds(transform.position)) return false;
            m_LeaveCellAt = Time.time + 3f; // 자리를 옮긴 것이 네트워크로 돌아올 때까지 또 옮기지 않는다
            return ServerPlaceAmongRobots();
        }

        bool ServerPlaceAmongRobots()
        {
            // 가까운 작업 로봇들 사이에 세운다 (세뇌실에서 너무 가깝지 않은 곳)
            var cell = HoldingCell.Instance;
            Vector3 from = cell != null ? cell.transform.position : transform.position;
            var npcs = FindObjectsByType<NpcWorker>(FindObjectsSortMode.None);
            var picks = new System.Collections.Generic.List<NpcWorker>();
            foreach (var n in npcs)
            {
                float d = Vector3.Distance(n.transform.position, from);
                if (ChapterDirector.Current < 4 && n.transform.position.y < -1f) continue; // 1막에는 지하 계단이 막혀 있어 동료가 찾아갈 수 없다
                if (d < 70f && d > 6f && !HoldingCell.AnyHolds(n.transform.position, 5.5f)) picks.Add(n);
            }
            if (picks.Count == 0) return false;
            var pick = picks[Random.Range(0, picks.Count)];
            Vector3 side = pick.transform.right * (Random.value < 0.5f ? 1.4f : -1.4f);
            m_Player.TeleportRpc(pick.transform.position + side, pick.transform.eulerAngles.y);
            return true;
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
            m_Escort.Value = 0;
            m_Captor.Value = 0;
            m_Hidden.Value = 0;
            m_Value.Value = 0f;
            m_Record.Value = 0f;
            m_Seen.Value = false;
        }
    }
}
