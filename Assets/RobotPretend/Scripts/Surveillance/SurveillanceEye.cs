using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// "감시의 눈" 공통 기능. 감시 카메라와 경비 로봇이 이걸 물려받는다.
    /// 시야각(부채꼴) 안에 있고, 거리 안이고, 벽에 가리지 않으면 "보인다".
    /// </summary>
    public abstract class SurveillanceEye : MonoBehaviour
    {
        public static readonly List<SurveillanceEye> All = new List<SurveillanceEye>();

        [Header("시야")]
        [Tooltip("시야각 전체 (도)")]
        public float fieldOfView = 55f;
        [Tooltip("볼 수 있는 거리 (m)")]
        public float range = 13f;

        [Header("난이도")]
        [Tooltip("이 눈에 보일 때 불량 의심이 오르는 속도 배율. 튜토리얼 직후 구역은 0.5처럼 낮게")]
        public float suspicionMultiplier = 1f;

        static readonly RaycastHit[] s_Hits = new RaycastHit[16];

        /// <summary>눈의 위치와 바라보는 방향.</summary>
        public abstract Transform EyeTransform { get; }

        /// <summary>지금 눈이 켜져 있는가 (꺼진 카메라, 쉬는 경비 로봇 등).</summary>
        public virtual bool IsActive => isActiveAndEnabled;

        /// <summary>통신 방해(G)에 끊기는가. 경비 로봇의 맨눈은 안 끊긴다.</summary>
        public virtual bool Jammable => true;

        /// <summary>이 오브젝트 아래의 충돌체는 시야를 가리지 않는다 (자기 몸).</summary>
        protected virtual Transform OwnBody => transform;

        protected virtual void OnEnable() { All.Add(this); }
        protected virtual void OnDisable() { All.Remove(this); }

        public bool CanSee(RobotPlayer player)
        {
            if (!IsActive || player == null) return false;
            if (Jammable && ChapterDirector.IsNight) return false; // 밤에는 카메라와 드론이 꺼지고 경비 눈만 남는다
            if (Jammable && (JamField.Covers(EyeTransform.position) || JamField.Covers(player.transform.position))) return false;
            return CanSeePoint(player.ChestPoint, player) || CanSeePoint(player.HeadPoint, player);
        }

        public bool CanSeePoint(Vector3 point, RobotPlayer target)
        {
            Transform eye = EyeTransform;
            Vector3 origin = eye.position;
            Vector3 to = point - origin;
            float dist = to.magnitude;
            if (dist > range || dist < 0.01f) return false;
            if (Vector3.Angle(eye.forward, to) > fieldOfView * 0.5f) return false;
            // 도장 안개 속은 카메라가 못 본다 (경비 로봇 눈은 아주 가까우면 본다)
            if (PaintMist.Hides(point) && !(this is GuardEye && dist < 3f)) return false;

            // 사이에 벽이 있는지 확인. 부품과 내 몸, 다른 눈(카메라 몸체)은 무시한다.
            int count = Physics.RaycastNonAlloc(origin, to / dist, s_Hits, dist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var col = s_Hits[i].collider;
                if (col.transform.IsChildOf(OwnBody)) continue;
                if (col.GetComponentInParent<Part>() != null) continue;
                var p = col.GetComponentInParent<RobotPlayer>();
                if (p == target) continue;
                if (col.GetComponentInParent<NpcWorker>() != null) continue; // NPC 로봇 몸은 너무 얇아서 무시
                return false; // 벽이나 다른 물체에 가림
            }
            return true;
        }

        public static bool AnyCanSee(RobotPlayer player) => SeenMultiplier(player) > 0f;

        /// <summary>경비 로봇 눈이 이 플레이어를 보고 있는가 (HUD 표시용).</summary>
        public static bool SeenByGuard(RobotPlayer player)
        {
            for (int i = 0; i < All.Count; i++)
                if (All[i] is GuardEye && All[i].CanSee(player)) return true;
            return false;
        }

        /// <summary>이 플레이어를 보고 있는 눈 중 가장 큰 배율. 아무도 안 보면 0.</summary>
        public static float SeenMultiplier(RobotPlayer player)
        {
            float best = 0f;
            for (int i = 0; i < All.Count; i++)
                if (All[i].suspicionMultiplier > best && All[i].CanSee(player)) best = All[i].suspicionMultiplier;
            if (best > 0f && Ch6Control.Alarm) best *= Ch6Control.Instance.alarmSuspicionMultiplier; // 챕터 6 경보 중
            return best;
        }
    }
}
