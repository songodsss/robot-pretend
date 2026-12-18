using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace RobotPretend
{
    /// <summary>
    /// 경비 로봇이 길을 찾을 수 있도록 게임 시작 때 "걸을 수 있는 바닥 지도(NavMesh)"를 자동으로 만든다.
    /// 그래서 맵을 고쳐도 따로 굽기(Bake) 버튼을 누를 필요가 없다.
    /// </summary>
    public static class RuntimeNavMesh
    {
        static NavMeshDataInstance s_Instance;

        public static bool IsReady => s_Instance.valid;

        public static void EnsureBuilt(Bounds bounds)
        {
            if (s_Instance.valid) return;

            var sources = new List<NavMeshBuildSource>();
            var markups = new List<NavMeshBuildMarkup>();
            NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);

            // 움직이는 것(플레이어, 부품, 로봇)과 트리거 영역은 지도에서 뺀다
            sources.RemoveAll(s =>
            {
                var c = s.component;
                if (c == null) return false;
                if (c is Collider col && col.isTrigger) return true;
                if (c is CharacterController) return true;
                return c.GetComponentInParent<RobotPlayer>() != null
                    || c.GetComponentInParent<Part>() != null
                    || c.GetComponentInParent<GuardRobot>() != null
                    || c.GetComponentInParent<NpcWorker>() != null;
            });

            var settings = NavMesh.GetSettingsByID(0);
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (data == null)
            {
                Debug.LogWarning("[RobotPretend] NavMesh를 만들지 못했어요. 경비 로봇이 직선으로만 움직입니다.");
                return;
            }
            s_Instance = NavMesh.AddNavMeshData(data);
        }
    }
}
