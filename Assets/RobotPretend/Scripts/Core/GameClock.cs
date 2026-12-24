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
        /// <summary>방장을 이어받았을 때, 예전 방장의 시계에서 이어 가게 더하는 값 (보통 0). 손님은 ChapterDirector에서 받는다.</summary>
        public static double ServerOffset;

        public static double Now
        {
            get
            {
                var nm = NetworkManager.Singleton;
                if (nm != null && nm.IsListening)
                {
                    if (nm.IsServer) return nm.ServerTime.Time + ServerOffset;
                    if (nm.IsConnectedClient && ChapterDirector.Instance != null && ChapterDirector.Instance.IsSpawned)
                        return nm.ServerTime.Time + ChapterDirector.Instance.ClockOffset;
                    return HostMigration.Active ? HostMigration.FrozenNow : nm.ServerTime.Time;
                }
                return HostMigration.Active ? HostMigration.FrozenNow : Time.timeAsDouble;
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
