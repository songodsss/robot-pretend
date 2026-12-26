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
        static readonly List<(Bounds bounds, NavMeshDataInstance inst)> s_Built = new List<(Bounds, NavMeshDataInstance)>();

        public static bool IsReady { get { foreach (var b in s_Built) if (b.inst.valid) return true; return false; } }

        // ---- 공장 전체 길 지도 (AI 동료가 벽을 돌아 문과 계단으로 다니게) ----
        static NavMeshData s_World;
        static NavMeshDataInstance s_WorldInst;
        static AsyncOperation s_WorldOp;
        static NavMeshQueryFilter s_Filter;
        public static bool WorldReady => s_World != null && s_WorldInst.valid && (s_WorldOp == null || s_WorldOp.isDone);

        /// <summary>서버: 모든 방(RoomAnchor)을 덮는 길 지도를 한 번, 나눠서(비동기) 만든다.</summary>
        public static void EnsureWorld()
        {
            if (s_World != null && s_WorldInst.valid) return;
            var rooms = Object.FindObjectsByType<RoomAnchor>(FindObjectsSortMode.None);
            if (rooms.Length == 0) return;
            var b = new Bounds(rooms[0].Center, Vector3.zero);
            foreach (var r in rooms)
            {
                var sz = new Vector3(Mathf.Max(r.size.x, 2f), Mathf.Max(r.size.y, 6f), Mathf.Max(r.size.z, 2f));
                b.Encapsulate(new Bounds(r.Center + Vector3.up * sz.y * 0.5f, sz));
            }
            b.Expand(new Vector3(4f, 4f, 4f));
            var sources = Collect(b);
            var settings = NavMesh.CreateSettings(); // 경비 로봇 지도와 섞이지 않게 따로
            s_Filter = new NavMeshQueryFilter { agentTypeID = settings.agentTypeID, areaMask = NavMesh.AllAreas };
            settings.agentRadius = 0.4f;
            settings.agentHeight = 1.9f;
            settings.agentClimb = 0.45f;
            settings.agentSlope = 46f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = 0.15f;
            s_World = new NavMeshData(settings.agentTypeID);
            s_WorldInst = NavMesh.AddNavMeshData(s_World);
            s_WorldOp = NavMeshBuilder.UpdateNavMeshDataAsync(s_World, settings, sources, b);
        }

        static List<NavMeshBuildSource> Collect(Bounds bounds)
        {
            var sources = new List<NavMeshBuildSource>();
            var markups = new List<NavMeshBuildMarkup>();
            NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0, markups, sources);
            sources.RemoveAll(s =>
            {
                var c = s.component;
                if (c == null) return false;
                if (c is Collider col && col.isTrigger) return true;
                if (c is CharacterController) return true;
                return c.GetComponentInParent<RobotPlayer>() != null
                    || c.GetComponentInParent<Part>() != null
                    || c.GetComponentInParent<GuardRobot>() != null
                    || c.GetComponentInParent<NightDoor>() != null // 밤에 열리는 문: 길은 이어 둔다
                    || c.GetComponentInParent<StairLock>() != null // 열리는 벽과 문: 닫혀 있는 동안은 StairLock이 길을 막는다
                    || c.GetComponentInParent<SealedUntil>() != null // 덮개: 밑의 구멍은 처음부터 길이 아니다
                    || KeyDoor.LeavesPath(c) // 열쇠로 여는 문: 길은 이어 두고, 닫혀 있는 동안은 문이 막는다
                    || c.GetComponentInParent<NpcWorker>() != null;
            });
            return sources;
        }

        static readonly NavMeshPath s_Path = new NavMeshPath();
        /// <summary>공장 지도로 길을 찾는다. 길(끝까지 못 가면 갈 수 있는 데까지)의 꺾이는 점들, 못 찾으면 false.</summary>
        public static bool FindPath(Vector3 from, Vector3 to, List<Vector3> corners)
        {
            corners.Clear();
            if (!WorldReady) return false;
            if (!NavMesh.SamplePosition(from, out var a, 2.5f, s_Filter)) return false;
            if (!NavMesh.SamplePosition(to, out var z, 3f, s_Filter)) return false;
            if (!NavMesh.CalculatePath(a.position, z.position, s_Filter, s_Path)) return false;
            if (s_Path.status == NavMeshPathStatus.PathInvalid) return false;
            corners.AddRange(s_Path.corners);
            return corners.Count > 0;
        }

        /// <summary>이 범위의 길 지도를 만든다. 이미 만든 범위와 겹치면 건너뛴다 (챕터마다 경비 로봇이 하나씩).</summary>
        public static void EnsureBuilt(Bounds bounds)
        {
            s_Built.RemoveAll(b => !b.inst.valid);
            foreach (var b in s_Built) if (b.bounds.Intersects(bounds)) return;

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
                    || c.GetComponentInParent<NightDoor>() != null
                    || c.GetComponentInParent<StairLock>() != null // 열리는 벽과 문: 닫혀 있는 동안은 StairLock이 길을 막는다
                    || c.GetComponentInParent<SealedUntil>() != null // 덮개: 밑의 구멍은 처음부터 길이 아니다
                    || KeyDoor.LeavesPath(c)
                    || c.GetComponentInParent<NpcWorker>() != null;
            });

            var settings = NavMesh.GetSettingsByID(0);
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (data == null)
            {
                Debug.LogWarning("[RobotPretend] NavMesh를 만들지 못했어요. 경비 로봇이 직선으로만 움직입니다.");
                return;
            }
            s_Built.Add((bounds, NavMesh.AddNavMeshData(data)));
        }
    }
}
