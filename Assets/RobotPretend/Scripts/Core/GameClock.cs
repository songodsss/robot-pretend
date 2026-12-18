using Unity.Netcode;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 모든 컴퓨터가 같은 시계를 보도록 서버 시간을 돌려준다.
    /// 접속 전(메뉴 화면)에는 그냥 내 컴퓨터 시간을 쓴다.
    /// 감시 카메라 회전처럼 "모두가 똑같이 봐야 하는 움직임"에 쓴다.
    /// </summary>
    public static class GameClock
    {
        public static double Now
        {
            get
            {
                var nm = NetworkManager.Singleton;
                if (nm != null && nm.IsListening) return nm.ServerTime.Time;
                return Time.timeAsDouble;
            }
        }

        public static bool IsOnline
        {
            get
            {
                var nm = NetworkManager.Singleton;
                return nm != null && nm.IsListening;
            }
        }

        /// <summary>이 컴퓨터가 게임 규칙을 계산하는 쪽(호스트)인가.</summary>
        public static bool IsServer
        {
            get
            {
                var nm = NetworkManager.Singleton;
                return nm != null && nm.IsListening && nm.IsServer;
            }
        }
    }
}
