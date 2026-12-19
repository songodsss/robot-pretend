using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 방 디자인 씬용 간단한 움직임: 카메라/서치라이트 좌우 훑기, 드론 둥실, 승강기 오르내림, 글자 판이 나를 보게.
    /// 네트워크와 상관없는 보여주기용이다 (실제 감시 판정은 챕터 씬의 SecurityCamera 등이 맡는다).
    /// </summary>
    public class TourSpin : MonoBehaviour
    {
        public enum Mode { Sweep, Bob, Elevator, Billboard, Spin }
        public Mode mode = Mode.Sweep;
        public float amount = 40f;     // Sweep: 좌우 각도, Bob: 높이, Elevator: 이동 높이, Spin: 초당 각도
        public float speed = 0.4f;
        public float phase;

        Renderer[] m_Renderers;
        Vector3 m_StartPos;
        Quaternion m_StartRot;

        void Start()
        {
            m_StartPos = transform.localPosition;
            m_StartRot = transform.localRotation;
        }

        void Update()
        {
            float t = Time.time * speed + phase;
            switch (mode)
            {
                case Mode.Sweep:
                    transform.localRotation = m_StartRot * Quaternion.Euler(0, Mathf.Sin(t) * amount, 0);
                    break;
                case Mode.Bob:
                    transform.localPosition = m_StartPos + Vector3.up * Mathf.Sin(t * 2f) * amount;
                    break;
                case Mode.Elevator:
                    transform.localPosition = m_StartPos + Vector3.up * (Mathf.PingPong(t, 1f) * amount);
                    break;
                case Mode.Spin:
                    transform.localRotation = m_StartRot * Quaternion.Euler(0, Time.time * amount, 0);
                    break;
                case Mode.Billboard:
                    // 글자 판: 둘러보기에서 H 를 눌렀을 때만 보인다
                    if (m_Renderers == null) m_Renderers = GetComponentsInChildren<Renderer>(true);
                    foreach (var r in m_Renderers) if (r != null) r.enabled = RoomTour.ShowLabels;
                    if (!RoomTour.ShowLabels) break;
                    var cam = Camera.main;
                    if (cam != null)
                    {
                        Vector3 d = transform.position - cam.transform.position;
                        d.y = 0;
                        if (d.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(d);
                    }
                    break;
            }
        }
    }
}
