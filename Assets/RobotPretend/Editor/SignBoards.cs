using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 글자판 정리 (게임 씬을 만들 때 마지막에 한 번).
    /// 예전 글자판은 글자만 공중에 떠 있었고, 뒤에서 보면 SignFlip이 돌려 주는데도 거울 글자로 보일 때가 있었다.
    /// 이제 글자판마다 실제 판을 붙인다.
    ///  - 0.6 m 안에 벽이 있으면: 벽에 붙은 판 + 바깥쪽 한 면 글자. 뒤에서는 벽에 가려 안 보인다.
    ///  - 벽이 없으면: 양면 판(판 앞뒤에 글자 한 장씩, 판이 가운데서 가려 준다) + 바닥 기둥이나 천장 줄.
    /// 어느 경우든 글자가 거꾸로 돌 일이 없어서 SignFlip을 뗀다.
    /// 방 이름: 방마다 문 틀(문 위 가로대)을 찾아, 문 바깥쪽 위에 큰 이름 판을 단다.
    /// </summary>
    public static class SignBoards
    {
        const string MatDir = "Assets/RobotPretend/Generated";
        const float EmPerUnit = 0.1f; // TextMesh 한 줄 높이 ≈ fontSize × characterSize × 0.1 m
        static Material s_Dark, s_Light, s_Pole;

        public static void Finish(Transform worldRoot, Dictionary<string, RoomAnchor> rooms)
        {
            if (worldRoot == null) return;
            Physics.SyncTransforms();
            s_Dark = SaveMat("SignBoard_Dark", new Color(0.07f, 0.075f, 0.085f));
            s_Light = SaveMat("SignBoard_Light", new Color(0.82f, 0.82f, 0.78f));
            s_Pole = SaveMat("SignBoard_Pole", new Color(0.18f, 0.19f, 0.21f));

            int plates = 0, boards = 0;
            if (rooms != null)
                foreach (var kv in rooms) plates += RoomPlates(kv.Value);

            Physics.SyncTransforms();
            var faces = new List<SignFlip>(worldRoot.GetComponentsInChildren<SignFlip>(true));
            foreach (var flip in faces)
            {
                if (flip == null) continue;
                var tm = flip.GetComponent<TextMesh>();
                if (tm == null || flip.transform.parent == null) continue;
                Object.DestroyImmediate(flip);
                Board(tm);
                boards++;
            }
            Debug.Log($"[글자판] 판 {boards}개, 방 이름 판 {plates}개를 달았어요.");
        }

        // ------------------------------------------------------------ 글자판에 판 붙이기
        static void Board(TextMesh tm)
        {
            var face = tm.transform;
            var root = face.parent;
            FixMirror(face);
            Vector3 c = face.position;
            Vector3 f = Flat(face.forward);
            if (f.sqrMagnitude < 0.01f) return;
            Vector2 size = TextSize(tm);
            float em = Mathf.Max(0.05f, tm.fontSize * tm.characterSize * EmPerUnit);
            Vector2 board = new Vector2(size.x + em * 0.8f, size.y + em * 0.5f);
            var mat = Luma(tm.color) < 0.45f ? s_Light : s_Dark;

            // 벽 찾기: 글자 뒤(+f) 또는 앞(-f)
            bool back = Wall(c, f, 0.6f, out var hb);
            bool front = Wall(c, -f, 0.6f, out var hf);
            if (back || front)
            {
                var h = back && (!front || hb.distance <= hf.distance) ? hb : hf;
                Vector3 n = Flat(h.normal); // 벽에서 방 쪽
                if (n.sqrMagnitude < 0.01f) n = back ? -f : f;
                // 보는 사람은 n 쪽. TextMesh는 -forward 쪽에서 바르게 읽히니 forward = -n
                var rot = Quaternion.LookRotation(-n, Vector3.up);
                Vector3 wallPt = new Vector3(h.point.x, c.y, h.point.z);
                Cube("Board", root, wallPt + n * 0.025f, rot, new Vector3(board.x, board.y, 0.04f), mat);
                face.SetPositionAndRotation(wallPt + n * 0.055f, rot);
                return;
            }

            // 벽 없음: 양면 판
            var r = Quaternion.LookRotation(f, Vector3.up);
            Cube("Board", root, c, r, new Vector3(board.x, board.y, 0.04f), mat);
            face.SetPositionAndRotation(c - f * 0.03f, r);
            var backFace = Object.Instantiate(face.gameObject, root);
            backFace.name = "FaceBack";
            backFace.transform.SetPositionAndRotation(c + f * 0.03f, Quaternion.LookRotation(-f, Vector3.up));
            backFace.transform.localScale = face.localScale;

            // 떠 있지 않게: 바닥 기둥, 아니면 천장에 매단 줄
            float bottom = c.y - board.y * 0.5f, top = c.y + board.y * 0.5f;
            bool down = Physics.Raycast(new Vector3(c.x, bottom, c.z), Vector3.down, out var hd, 4f, ~0, QueryTriggerInteraction.Ignore);
            bool up = Physics.Raycast(new Vector3(c.x, top, c.z), Vector3.up, out var hu, 3f, ~0, QueryTriggerInteraction.Ignore);
            Vector3 side = r * Vector3.right * (board.x * 0.5f - 0.08f);
            if (down && (hd.distance <= 1.8f || !up))
            {
                float len = hd.distance;
                if (len > 0.05f) Cube("Pole", root, new Vector3(c.x, bottom - len * 0.5f, c.z), r, new Vector3(0.07f, len, 0.07f), s_Pole);
                Cube("PoleFoot", root, new Vector3(c.x, hd.point.y + 0.02f, c.z), r, new Vector3(0.4f, 0.04f, 0.3f), s_Pole);
            }
            else if (up)
            {
                float len = hu.distance;
                foreach (float s in new[] { -1f, 1f })
                    Cube("Hanger", root, new Vector3(c.x, top + len * 0.5f, c.z) + side * s, r, new Vector3(0.025f, len, 0.025f), s_Pole);
            }
        }

        // ------------------------------------------------------------ 방 이름 판
        static readonly string[] SkipPrefix = { "hall_", "core_", "tunnel_", "crawl_", "pass_", "tram_" };

        static int RoomPlates(RoomAnchor a)
        {
            if (a == null || a.passage || string.IsNullOrEmpty(a.displayName) || a.id == "hideout") return 0;
            foreach (var p in SkipPrefix) if (a.id.StartsWith(p)) return 0;
            var geo = a.transform.Find("Geometry");
            if (geo == null) return 0;
            int n = 0;
            var done = new List<Vector3>();
            foreach (Transform t in geo)
            {
                if (t.name != "Mustard") continue;
                Vector3 s = t.localScale, p = t.localPosition;
                if (Mathf.Abs(s.y - 0.3f) > 0.02f || p.y < 2.4f || p.y > 4.5f) continue;
                Vector3 outDir;
                if (Mathf.Abs(s.z - 0.5f) < 0.02f && s.x >= 2.2f)
                {
                    if (Mathf.Abs(p.z) < 0.05f) outDir = Vector3.back;
                    else if (Mathf.Abs(p.z - a.size.z) < 0.05f) outDir = Vector3.forward;
                    else continue;
                }
                else if (Mathf.Abs(s.x - 0.5f) < 0.02f && s.z >= 2.2f)
                {
                    if (Mathf.Abs(p.x) < 0.05f) outDir = Vector3.left;
                    else if (Mathf.Abs(p.x - a.size.x) < 0.05f) outDir = Vector3.right;
                    else continue;
                }
                else continue;
                float lintelTop = p.y + 0.15f;
                if (a.size.y < lintelTop + 0.75f) continue; // 문 위에 벽이 없다
                float doorW = Mathf.Max(s.x, s.z);
                Vector3 outW = geo.TransformDirection(outDir).normalized;
                Vector3 baseW = geo.TransformPoint(new Vector3(p.x, lintelTop + 0.38f, p.z));
                bool dup = false;
                foreach (var d in done) if ((d - baseW).sqrMagnitude < 1f) dup = true;
                if (dup) continue;
                done.Add(baseW);

                // 문 바깥쪽 벽 면 찾기 (밖에서 안으로 쏜다)
                Vector3 wallPt = baseW + outW * 0.27f;
                if (Physics.Raycast(baseW + outW * 1.5f, -outW, out var h, 1.5f, ~0, QueryTriggerInteraction.Ignore))
                    wallPt = h.point;
                Plate(a.displayName, wallPt + outW * 0.01f, outW, doorW, a.transform);
                n++;
            }
            return n;
        }

        static void Plate(string text, Vector3 wallPt, Vector3 outW, float doorW, Transform parent)
        {
            var go = new GameObject("RoomPlate_" + text);
            go.transform.SetParent(parent, true);
            var rot = Quaternion.LookRotation(-outW, Vector3.up); // 보는 사람은 바깥(outW) 쪽
            go.transform.SetPositionAndRotation(wallPt, rot);
            float em = 0.3f;
            var face = new GameObject("Face");
            face.transform.SetParent(go.transform, false);
            face.transform.localPosition = new Vector3(0, 0, -0.05f);
            var tm = face.AddComponent<TextMesh>();
            tm.text = text;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.fontSize = 48;
            tm.characterSize = em / (48 * EmPerUnit);
            tm.color = new Color(0.95f, 0.93f, 0.86f);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font != null) { tm.font = font; face.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
            Vector2 size = TextSize(tm);
            float maxW = Mathf.Max(doorW + 1.6f, 3.2f);
            if (size.x + em > maxW)
            {
                float k = (maxW - em) / Mathf.Max(0.1f, size.x);
                tm.characterSize *= k; em *= k; size *= k;
            }
            Cube("Board", go.transform, wallPt + outW * 0.025f, rot, new Vector3(size.x + em * 1.2f, em * 1.7f, 0.04f), s_Dark);
            var stripe = Cube("Stripe", go.transform, wallPt + outW * 0.03f + Vector3.down * em * 0.78f, rot, new Vector3(size.x + em * 1.2f, 0.035f, 0.045f), s_Light);
            stripe.name = "Stripe";
            var range = face.AddComponent<SignRange>();
            range.fadeStart = 16f; range.fadeEnd = 24f;
        }

        // ------------------------------------------------------------ 도우미
        static bool Wall(Vector3 from, Vector3 dir, float max, out RaycastHit best)
        {
            best = default;
            bool found = false;
            foreach (var h in Physics.RaycastAll(from, dir, max, ~0, QueryTriggerInteraction.Ignore))
            {
                var r = h.collider.GetComponent<Renderer>();
                if (r == null || !r.enabled) continue; // 보이지 않는 막이 아니라 진짜 벽만
                if (!found || h.distance < best.distance) { best = h; found = true; }
            }
            return found;
        }

        /// <summary>부모 크기가 음수면(거울 뒤집힘) 글자가 거꾸로 보인다. 그 축을 되돌린다.</summary>
        static void FixMirror(Transform face)
        {
            var s = face.lossyScale;
            if (s.x * s.y * s.z < 0f) { var l = face.localScale; l.x = -l.x; face.localScale = l; }
        }

        static GameObject Cube(string name, Transform parent, Vector3 pos, Quaternion rot, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, true);
            go.transform.SetPositionAndRotation(pos, rot);
            // 부모가 늘어나 있어도 원하는 크기가 되게
            var ps = parent != null ? parent.lossyScale : Vector3.one;
            go.transform.localScale = new Vector3(size.x / Safe(ps.x), size.y / Safe(ps.y), size.z / Safe(ps.z));
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.isStatic = parent != null && parent.gameObject.isStatic;
            return go;
        }

        static float Safe(float v) => Mathf.Abs(v) < 0.0001f ? 1f : Mathf.Abs(v);

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 1e-6f ? v.normalized : Vector3.zero; }

        static float Luma(Color c) => 0.3f * c.r + 0.59f * c.g + 0.11f * c.b;

        /// <summary>글자 크기 추정 (m). 한글은 한 칸, 영문과 숫자는 반 칸 조금 넘게.</summary>
        static Vector2 TextSize(TextMesh tm)
        {
            float em = tm.fontSize * tm.characterSize * EmPerUnit;
            var lines = (tm.text ?? "").Split('\n');
            float w = 0f;
            foreach (var line in lines)
            {
                float lw = 0f;
                foreach (char ch in line)
                    lw += ch == ' ' ? 0.3f : ch >= 0x1100 ? 0.95f : 0.58f;
                w = Mathf.Max(w, lw);
            }
            return new Vector2(Mathf.Max(em, w * em), lines.Length * em * 1.15f);
        }

        static Material SaveMat(string name, Color c)
        {
            string path = MatDir + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m != null) return m;
            m = MaterialUtil.CreateLit(c, 0.25f, 0.2f);
            m.name = name;
            if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/RobotPretend", "Generated");
            AssetDatabase.CreateAsset(m, path);
            return m;
        }
    }
}
