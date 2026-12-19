using UnityEngine;

namespace RobotPretend
{
    /// <summary>경비 로봇의 눈. 경비 로봇 머리 쪽 자식에 붙인다.</summary>
    public class GuardEye : SurveillanceEye
    {
        public GuardRobot guard;

        public override Transform EyeTransform => transform;

        protected override Transform OwnBody => guard != null ? guard.transform : transform;

        public override bool IsActive => base.IsActive && guard != null && guard.IsSpawned;

        public override bool Jammable => false; // 경비 로봇은 맨눈으로 본다
    }
}
