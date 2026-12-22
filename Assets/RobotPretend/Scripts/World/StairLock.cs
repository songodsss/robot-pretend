using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 계단에서 아직 갈 일이 없는 층(지하, 옥상)으로 가는 길을 막는 벽. 처음엔 평범한 벽처럼 보인다.
    /// openFromChapter부터 (또는 동료가 잡혀 갇히면) 센서가 켜져서, 가까이 오면 셔터처럼 위로 열리고 멀어지면 닫힌다.
    /// 처음 열릴 때는 파란 불빛과 소리로 "여기 길이 있었다"를 알려 준다.
    /// </summary>
    public class StairLock : MonoBehaviour
    {
        public int openFromChapter = 4;
        [Tooltip("동료가 잡혀 갇히면 구하러 갈 수 있게 연다 (지하 계단용)")]
        public bool openWhenDetained = true;
        [Tooltip("움직이는 벽 (옛 이름 grille)")]
        public Transform grille;
        public float openRise = 3.3f;
        public float sensorRange = 3.2f;
        public float speed = 2.6f;

        Vector3 m_Closed;
        bool m_Init, m_EverOpened;
        float m_FlashUntil;
        Light m_Glow;
        static AudioClip s_Open, s_Reveal;

        void Start()
        {
            if (grille == null) grille = transform;
            m_Closed = grille.localPosition;
            m_Glow = grille.GetComponentInChildren<Light>(true);
            m_Init = true;
        }

        void Update()
        {
            if (!m_Init) return;
            bool unlocked = Unlocked();
            bool someoneNear = false;
            if (unlocked)
                foreach (var p in RobotPlayer.All)
                    if (p != null && (p.transform.position - grille.position).sqrMagnitude < sensorRange * sensorRange) { someoneNear = true; break; }

            Vector3 target = someoneNear ? m_Closed + Vector3.up * openRise : m_Closed;
            bool wasClosed = (grille.localPosition - m_Closed).sqrMagnitude < 0.0001f;
            grille.localPosition = Vector3.MoveTowards(grille.localPosition, target, speed * Time.deltaTime);
            if (someoneNear && wasClosed)
            {
                if (s_Open == null) s_Open = ToneUtil.Sweep(180f, 90f, 0.7f);
                AudioSource.PlayClipAtPoint(s_Open, grille.position, 0.6f);
                if (!m_EverOpened)
                {
                    m_EverOpened = true;
                    m_FlashUntil = Time.time + 2.5f;
                    if (s_Reveal == null) s_Reveal = ToneUtil.Sweep(300f, 900f, 0.8f);
                    AudioSource.PlayClipAtPoint(s_Reveal, grille.position, 0.7f);
                }
            }
            if (m_Glow != null)
            {
                bool flash = Time.time < m_FlashUntil;
                m_Glow.enabled = flash;
                if (flash) m_Glow.intensity = 2.5f + Mathf.Sin(Time.time * 12f) * 1.5f;
            }
        }

        bool Unlocked()
        {
            var dir = ChapterDirector.Instance;
            if (dir == null) return false;
            if (dir.Chapter >= openFromChapter && dir.Chapter != ChapterDirector.TestChapter) return true;
            if (!openWhenDetained) return false;
            foreach (var p in RobotPlayer.All)
                if (p != null && p.Suspicion != null && (p.Suspicion.IsDetained)) return true;
            return false;
        }
    }
}
