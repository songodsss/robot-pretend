using UnityEngine;
using UnityEngine.AI;

namespace RobotPretend
{
    /// <summary>
    /// 계단에서 아직 갈 일이 없는 층(지하, 옥상)으로 가는 길을 막는 벽. 처음엔 평범한 벽처럼 보인다.
    /// openFromChapter부터 (또는 동료가 잡혀 갇히면) 센서가 켜져서, 가까이 오면 셔터처럼 위로 열리고 멀어지면 닫힌다.
    /// 지하 2층은 평소에 아무도 못 내려간다. rescueRoute를 켠 벽만 동료를 구하러 갈 때 열린다. 이미 안쪽에 있는 사람은 언제나 나올 수 있다 (insideDir).
    /// 처음 열릴 때는 파란 불빛과 소리로 "여기 길이 있었다"를 알려 준다.
    /// </summary>
    public class StairLock : MonoBehaviour
    {
        public int openFromChapter = 4;
        [Tooltip("동료가 잡혀 갇히면 구하러 갈 수 있게 연다 (지하 계단용)")]
        public bool openWhenDetained = true;
        [Tooltip("이 챕터의 조립이 끝나면 openFromChapter 전이라도 연다 (챕터 3: 지하 1층 배관 통로로 내려가기). 0이면 없음")]
        public int openAfterHatchOf;
        [Tooltip("지하 2층으로 구하러 가는 길: 챕터 5(세뇌실로 끌려간 동료) 내내, 그리고 반전 뒤 동료가 갇혀 있는 동안 연다")]
        public bool rescueRoute;
        [Tooltip("벽 안쪽(막아 둔 쪽) 방향. 안쪽에 있는 사람에게는 늘 열린다. 0이면 쓰지 않는다")]
        public Vector3 insideDir;
        [Tooltip("벽 가운데에서 insideDir 쪽으로 이만큼 넘어가 있어야 안쪽이다")]
        public float insideFrom = 0.15f;
        [Tooltip("AI 길을 막는 상자 크기 (닫힌 벽 가운데 기준)")]
        public Vector3 pathBlockSize = new Vector3(2.2f, 2.6f, 0.5f);
        [Tooltip("움직이는 벽 (옛 이름 grille)")]
        public Transform grille;
        public float openRise = 3.3f;
        public float sensorRange = 3.2f;
        public float speed = 2.6f;

        Vector3 m_Closed, m_Center;
        NavMeshObstacle m_PathBlock;
        bool m_Init, m_EverOpened;
        float m_FlashUntil, m_HoldUntil;
        Light m_Glow;
        static AudioClip s_Open, s_Reveal;

        void Start()
        {
            if (grille == null) grille = transform;
            m_Closed = grille.localPosition;
            m_Center = grille.position;
            m_PathBlock = gameObject.AddComponent<NavMeshObstacle>();
            m_PathBlock.shape = NavMeshObstacleShape.Box;
            m_PathBlock.center = transform.InverseTransformPoint(m_Center);
            m_PathBlock.size = pathBlockSize;
            m_PathBlock.carving = true;
            m_Glow = grille.GetComponentInChildren<Light>(true);
            m_Init = true;
        }

        void Update()
        {
            if (!m_Init) return;
            bool unlocked = Unlocked();
            bool someoneNear = false;
            // 닫힌 자리 기준으로 잰다: 올라간 벽을 기준으로 재면 다시 멀어진 걸로 보여 덜 열린 채 떨린다
            foreach (var p in RobotPlayer.All)
                if (p != null && (unlocked || Inside(p.transform.position)) && (p.transform.position - m_Center).sqrMagnitude < sensorRange * sensorRange) { someoneNear = true; break; }
            if (someoneNear) m_HoldUntil = Time.time + 0.8f; // 지나가는 사람 머리 위로 내려오지 않게
            else someoneNear = Time.time < m_HoldUntil;
            bool blocked = !unlocked && !someoneNear;
            if (m_PathBlock.enabled != blocked) m_PathBlock.enabled = blocked;

            Vector3 target = someoneNear ? m_Closed + Vector3.up * openRise : m_Closed;
            bool wasClosed = (grille.localPosition - m_Closed).sqrMagnitude < 0.0001f;
            grille.localPosition = Vector3.MoveTowards(grille.localPosition, target, speed * Time.deltaTime);
            if (someoneNear && wasClosed)
            {
                if (s_Open == null) s_Open = ToneUtil.Sweep(180f, 90f, 0.7f);
                AudioMix.PlayAt(s_Open, grille.position, 0.6f);
                if (!m_EverOpened)
                {
                    m_EverOpened = true;
                    m_FlashUntil = Time.time + 2.5f;
                    if (s_Reveal == null) s_Reveal = ToneUtil.Sweep(300f, 900f, 0.8f);
                    AudioMix.PlayAt(s_Reveal, grille.position, 0.7f);
                }
            }
            if (m_Glow != null)
            {
                bool flash = Time.time < m_FlashUntil;
                m_Glow.enabled = flash;
                if (flash) m_Glow.intensity = 2.5f + Mathf.Sin(Time.time * 12f) * 1.5f;
            }
        }

        bool Inside(Vector3 p) => insideDir != Vector3.zero && Vector3.Dot(p - m_Center, insideDir) > insideFrom;

        bool Unlocked()
        {
            var dir = ChapterDirector.Instance;
            if (dir == null) return false;
            if (dir.Chapter >= openFromChapter && dir.Chapter != ChapterDirector.TestChapter) return true;
            if (openAfterHatchOf > 0 && dir.Chapter == openAfterHatchOf && dir.HatchOpen) return true;
            if (rescueRoute && dir.Chapter == 5) return true;
            if (!openWhenDetained && !(rescueRoute && ChapterDirector.Fugitive)) return false;
            foreach (var p in RobotPlayer.All)
                if (p != null && p.Suspicion != null && (p.Suspicion.IsDetained)) return true;
            return false;
        }
    }
}
