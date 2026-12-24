using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 챕터 8 · 슈트 아래 (지하 2층 중앙 서버실, 3막 시작).
    /// - 서버 랙 냉각 주기: coolCycle초마다 coolSeconds초 동안 랙이 식는다(파란 불). 그때만 랙 부품을 꺼낼 수 있다.
    /// - 주조실 열기: 열기 구역 안에 있으면 배터리가 닳는다 (숨은 기록 8-C "과열 견디기"면 1/3).
    /// - 오르도 코어: 가까이 가면 코어 불빛이 숨 쉬듯 밝아진다 (대사는 단서 "오르도가 말을 건다"가 맡는다).
    /// 냉각 시계는 GameClock 기준이라 모든 컴퓨터에서 똑같이 돈다.
    /// ChapterDirector와 같은 네트워크 오브젝트에 붙는다.
    /// </summary>
    public class Ch8Control : NetworkBehaviour
    {
        public const int Chapter = 8;
        public static Ch8Control Instance { get; private set; }

        [Header("서버 랙 냉각")]
        public float coolCycle = 40f;
        public float coolSeconds = 12f;
        public Light[] rackLights;
        public Renderer[] rackLeds;

        [Header("주조실 열기 (씬 만들기 메뉴가 채운다)")]
        public Vector3 heatCenter;
        public Vector3 heatSize = new Vector3(14f, 4f, 12f);
        public float heatDrainPerSecond = 6f;

        [Header("오르도 코어")]
        public Light coreLight;
        public Transform core;

        bool m_WasCooling;
        static AudioClip s_Hiss;
        GUIStyle m_Style;

        public static bool Active => Instance != null && Instance.IsSpawned && ChapterDirector.Current == Chapter
            && ChapterDirector.Instance != null && ChapterDirector.Instance.IsPlaying;

        /// <summary>지금 랙이 식는 중인가 (부품을 꺼낼 수 있다).</summary>
        public static bool RacksCooling => Active && (Instance.CoolPhase < Instance.coolSeconds || CoopControl.RackCoolBonus);

        /// <summary>다음 냉각까지 남은 초.</summary>
        public float SecondsToCool => RacksCooling ? 0f : coolCycle - CoolPhase;

        float CoolPhase => (float)(GameClock.Now % coolCycle);

        void Awake() { Instance = this; }
        public override void OnDestroy() { if (Instance == this) Instance = null; base.OnDestroy(); }

        public void ServerReset() { }

        /// <summary>이 자리에서 초당 닳는 배터리 (주조실 열기).</summary>
        public static float HeatDrainAt(Vector3 pos)
        {
            if (!Active) return 0f;
            var c = Instance;
            Vector3 d = pos - c.heatCenter;
            if (Mathf.Abs(d.x) > c.heatSize.x / 2f || Mathf.Abs(d.y) > c.heatSize.y / 2f || Mathf.Abs(d.z) > c.heatSize.z / 2f) return 0f;
            return c.heatDrainPerSecond * (ClueDirector.HeatResist ? 0.33f : 1f);
        }

        public string GetHint(RobotPlayer me)
        {
            if (!Active || me == null || RacksCooling || me.Carry != CarryKind.None) return null;
            foreach (var p in Part.All)
            {
                if (p == null || !p.rackLocked || p.IsHeld || p.IsDelivered) continue;
                if ((p.transform.position - me.transform.position).magnitude <= 2.2f && RobotPlayer.LooksAt(p.transform.position))
                    return $"랙이 뜨거워요 · 냉각까지 {Mathf.CeilToInt(SecondsToCool)}초";
            }
            return null;
        }

        public bool TryInteract(RobotPlayer me) => false;

        void Update()
        {
            bool on = Active;
            bool cooling = RacksCooling;
            if (on && cooling != m_WasCooling)
            {
                if (s_Hiss == null) s_Hiss = ToneUtil.Sweep(cooling ? 900f : 400f, cooling ? 300f : 200f, 0.9f);
                if (rackLights != null && rackLights.Length > 0 && rackLights[0] != null)
                    AudioMix.PlayAt(s_Hiss, rackLights[0].transform.position, 0.7f);
            }
            m_WasCooling = cooling;

            Color c = cooling ? new Color(0.35f, 0.75f, 1f) : new Color(1f, 0.35f, 0.15f);
            if (rackLights != null) foreach (var l in rackLights) if (l != null) l.color = c;
            if (rackLeds != null) foreach (var r in rackLeds) if (r != null) r.enabled = !cooling || Mathf.Repeat(Time.time * 2f, 1f) > 0.3f;

            if (coreLight != null && core != null)
            {
                float near = 0f;
                if (RobotPlayer.Local != null) near = Mathf.InverseLerp(30f, 6f, Vector3.Distance(RobotPlayer.Local.transform.position, core.position));
                coreLight.intensity = 1.2f + near * (2f + Mathf.Sin(Time.time * 2.2f) * 1.2f);
            }
        }

        void OnGUI()
        {
            if (!Active || CutscenePlayer.Playing || RobotPlayer.Local == null) return;
            if (m_Style == null) m_Style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = true };
            float ui = Screen.height / 1080f;
            m_Style.fontSize = Mathf.RoundToInt(22 * ui);
            float w = 760 * ui, x = (Screen.width - w) / 2f;
            if (HeatDrainAt(RobotPlayer.Local.transform.position) > 0f)
            {
                GUI.color = new Color(1f, 0.6f, 0.3f);
                Lang.Label(new Rect(x, 620 * ui, w, 36 * ui), ClueDirector.HeatResist ? "열기 · 과열 견디기로 버티는 중" : "열기! 배터리가 빨리 닳아요", m_Style);
                GUI.color = Color.white;
            }
        }
    }
}
