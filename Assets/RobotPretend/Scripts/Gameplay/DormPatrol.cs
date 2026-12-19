using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 충전 숙소의 충전 칸. playerIndex번째 플레이어(접속 순서) 자리.
    /// </summary>
    public class DormBooth : MonoBehaviour
    {
        public static readonly List<DormBooth> All = new List<DormBooth>();
        public int chapter = 1;
        public int playerIndex;
        public float radius = 0.9f;

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public bool IsOccupied()
        {
            foreach (var p in RobotPlayer.All)
            {
                if (p == null || !p.IsSpawned) continue;
                Vector3 d = p.transform.position - transform.position; d.y = 0f;
                if (d.magnitude <= radius) return true;
            }
            return false;
        }

        void OnDrawGizmos()
        {
            Gizmos.color = new Color(0.3f, 1f, 1f, 0.5f);
            Gizmos.DrawWireCube(transform.position + Vector3.up, new Vector3(radius * 2f, 2f, radius * 2f));
        }
    }

    /// <summary>
    /// 밤 숙소 탈출 미션 (나중 챕터용 뼈대).
    /// 충전 시간 동안 순찰 빛이 충전 칸을 하나씩 훑고 지나간다.
    /// - 빛이 칸에 왔을 때 그 칸 주인이 없고 아무도 칸을 가리고 있지 않으면 → 주인의 불량 의심 크게 오름
    ///   (동료가 빈 칸 앞에 서서 몸으로 가려 줄 수 있다)
    /// - 칸 밖에서 빛에 비치면 → 계속 오름
    /// 빛이 지나간 틈에 한 명이 빠져나가 부품을 가지러 가고, 나머지는 빈 칸을 가린다.
    /// 빛 위치는 사이클 시계로 계산하므로 모든 화면에서 같다.
    /// </summary>
    public class DormPatrol : MonoBehaviour
    {
        public static readonly List<DormPatrol> All = new List<DormPatrol>();

        [Tooltip("이 챕터에서만 켜진다 (99 = 시험장)")]
        public int chapter = 4;
        public DormBooth[] booths = new DormBooth[0];
        public Transform lightRoot;
        public float secondsPerBooth = 2.6f;
        public float lightRadius = 1.6f;
        public float emptyPenalty = 25f;
        public float outsidePerSecond = 12f;

        int m_LastBooth = -1;

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        /// <summary>이 챕터에 순찰 숙소가 있나 (있으면 절전 빨리감기를 안 한다).</summary>
        public static bool ActiveFor(int chapter)
        {
            foreach (var d in All) if (d.chapter == chapter) return true;
            return false;
        }

        bool Running(out float t)
        {
            t = 0f;
            var dir = ChapterDirector.Instance;
            if (dir == null || !dir.IsPlaying || dir.Chapter != chapter) return false;
            if (dir.CurrentBlock != WorkSchedule.Block.Charging) return false;
            if (booths == null || booths.Length == 0) return false;
            t = dir.CycleElapsed - dir.CurrentSlot.start * 60f;
            return true;
        }

        void Update()
        {
            bool on = Running(out float t);
            if (lightRoot != null && lightRoot.gameObject.activeSelf != on) lightRoot.gameObject.SetActive(on);
            if (!on) { m_LastBooth = -1; return; }

            // 첫 칸 → 끝 칸 → 다시 첫 칸 (왕복)
            int n = booths.Length;
            float pos = t / secondsPerBooth;
            int period = Mathf.Max(1, (n - 1) * 2);
            float p = Mathf.Repeat(pos, period);
            float idx = p <= n - 1 ? p : period - p;
            int a = Mathf.Clamp(Mathf.FloorToInt(idx), 0, n - 1);
            int b = Mathf.Clamp(a + 1, 0, n - 1);
            Vector3 lightPos = Vector3.Lerp(booths[a].transform.position, booths[b].transform.position, idx - a);
            if (lightRoot != null) lightRoot.position = new Vector3(lightPos.x, lightRoot.position.y, lightPos.z);

            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return;

            int nearest = Mathf.Clamp(Mathf.RoundToInt(idx), 0, n - 1);
            if (nearest != m_LastBooth && Mathf.Abs(idx - nearest) < 0.15f)
            {
                m_LastBooth = nearest;
                ServerCheckBooth(booths[nearest]);
            }

            // 칸 밖에서 빛에 비친 사람
            foreach (var pl in RobotPlayer.All)
            {
                if (pl == null || !pl.IsSpawned || pl.Suspicion == null || pl.Suspicion.IsDetained) continue;
                Vector3 d = pl.transform.position - lightPos; d.y = 0f;
                if (d.magnitude > lightRadius) continue;
                bool inBooth = false;
                foreach (var bo in booths)
                {
                    Vector3 e = pl.transform.position - bo.transform.position; e.y = 0f;
                    if (e.magnitude <= bo.radius) { inBooth = true; break; }
                }
                if (!inBooth) pl.Suspicion.Add(outsidePerSecond * Time.deltaTime);
            }
        }

        void ServerCheckBooth(DormBooth booth)
        {
            var players = new List<RobotPlayer>();
            foreach (var p in RobotPlayer.All) if (p != null && p.IsSpawned) players.Add(p);
            players.Sort((x, y) => x.OwnerClientId.CompareTo(y.OwnerClientId));
            if (booth.playerIndex < 0 || booth.playerIndex >= players.Count) return; // 빈 칸 (사람 수보다 많은 칸)
            var owner = players[booth.playerIndex];
            if (owner.Suspicion == null || owner.Suspicion.IsDetained) return;
            if (booth.IsOccupied()) return; // 주인이 있거나 동료가 가려 주고 있다
            owner.Suspicion.Add(emptyPenalty);
            if (RobotTalk.Instance != null)
                RobotTalk.Instance.ServerBroadcastLine("오르도", $"충전 칸 {booth.playerIndex + 1}번 공백 감지. 개체 위치를 확인합니다.", 3.5f);
        }
    }
}
