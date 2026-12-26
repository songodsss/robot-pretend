using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 시야 메모 (로봇 눈 위에 덧씌우는 개인 메모). 이 컴퓨터에서만 보이고, 네트워크로 보내지 않는다.
    /// - T: 바라보는 곳(또는 로봇)에 메모를 붙인다 → 1~4로 종류 고르기. 이미 메모가 있으면 지운다.
    /// - 로봇에 붙인 메모는 그 로봇을 따라다닌다.
    /// - 게임을 껐다 켜도 남는다 (save/memos.txt. Steam 클라우드로 각자 계정에 올라간다).
    /// </summary>
    public class VisionMemo : MonoBehaviour
    {
        public static VisionMemo Instance { get; private set; }

        public static readonly string[] KindNames = { "사람이었음?", "기계", "부품", "위험" };
        static readonly Color[] KindColors =
        {
            new Color(0.45f, 1f, 0.62f), new Color(0.7f, 0.75f, 0.8f), new Color(1f, 0.74f, 0.28f), new Color(1f, 0.35f, 0.3f),
        };

        const string PrefsKey = "rp_vision_memos";
        public float maxDistance = 40f;
        public float aimDistance = 30f;

        class Memo
        {
            public int kind, chapter;
            public string npc;   // 로봇 이름 (없으면 빈 문자열)
            public Vector3 pos;
        }

        readonly List<Memo> m_Memos = new List<Memo>();
        readonly Dictionary<string, Transform> m_NpcCache = new Dictionary<string, Transform>();
        bool m_Picking;
        public static bool Picking => Instance != null && Instance.m_Picking;
        string m_PickNpc;
        Vector3 m_PickPos;
        float m_ToastUntil;
        string m_Toast;
        GUIStyle m_Style;

        void Awake()
        {
            Instance = this;
            Load();
        }

        bool CanUse()
        {
            var d = ChapterDirector.Instance;
            if (d == null || !d.IsPlaying) return false;
            if (ClueJournal.IsOpen || CutscenePlayer.Playing || MemoryVisual.Holding) return false;
            if (RobotTalk.Instance != null && RobotTalk.Instance.IsAsking) return false;
            return RobotPlayer.Local != null;
        }

        Camera Cam => Camera.main;

        void Update()
        {
            if (!CanUse()) { m_Picking = false; return; }

            if (m_Picking)
            {
                int k = GameInput.Answer1Pressed ? 0 : GameInput.Answer2Pressed ? 1 : GameInput.Answer3Pressed ? 2 : GameInput.Answer4Pressed ? 3 : -1;
                if (k >= 0)
                {
                    m_Memos.Add(new Memo { kind = k, chapter = ChapterDirector.Current, npc = m_PickNpc ?? "", pos = m_PickPos });
                    m_Picking = false;
                    Save();
                    Toast("메모 저장: " + KindNames[k]);
                }
                else if (GameInput.MemoPressed || GameInput.EscapePressed) m_Picking = false;
                return;
            }

            if (!GameInput.MemoPressed) return;
            var cam = Cam;
            if (cam == null) return;

            var ray = new Ray(cam.transform.position, cam.transform.forward);
            if (!Physics.Raycast(ray, out var hit, aimDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                Toast("너무 멀어요");
                return;
            }

            // 로봇을 보고 있나? (작업 로봇은 몸에 충돌이 없는 경우도 있어서 가까운 로봇을 찾는다)
            string npc = null;
            var w = hit.collider.GetComponentInParent<NpcWorker>();
            if (w == null)
            {
                float best = 1.2f;
                foreach (var n in FindObjectsByType<NpcWorker>(FindObjectsSortMode.None))
                {
                    Vector3 p = n.transform.position + Vector3.up;
                    float dist = Vector3.Cross(ray.direction, p - ray.origin).magnitude; // 시선에서 떨어진 거리
                    if (Vector3.Dot(p - ray.origin, ray.direction) > 0f && dist < best && Vector3.Distance(p, ray.origin) < aimDistance)
                    { best = dist; w = n; }
                }
            }
            if (w != null) npc = w.name;

            // 이미 있으면 지우기
            int ch = ChapterDirector.Current;
            for (int i = m_Memos.Count - 1; i >= 0; i--)
            {
                var m = m_Memos[i];
                if (m.chapter != ch) continue;
                bool same = npc != null ? m.npc == npc : (m.npc == "" && Vector3.Distance(m.pos, hit.point) < 1.2f);
                if (same)
                {
                    m_Memos.RemoveAt(i);
                    Save();
                    Toast("메모 지움");
                    return;
                }
            }

            m_PickNpc = npc;
            m_PickPos = hit.point;
            m_Picking = true;
        }

        void Toast(string t)
        {
            m_Toast = t;
            m_ToastUntil = Time.time + 1.8f;
        }

        Transform FindNpc(string name)
        {
            if (m_NpcCache.TryGetValue(name, out var t) && t != null) return t;
            foreach (var n in FindObjectsByType<NpcWorker>(FindObjectsSortMode.None))
                if (n.name == name) { m_NpcCache[name] = n.transform; return n.transform; }
            return null;
        }

        void OnGUI()
        {
            var d = ChapterDirector.Instance;
            if (d == null || !d.IsPlaying || CutscenePlayer.Playing || MemoryVisual.Holding) return;
            var cam = Cam;
            if (cam == null) return;
            if (m_Style == null)
            {
                m_Style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, richText = false };
            }
            float ui = Screen.height / 1080f;
            m_Style.fontSize = Mathf.RoundToInt(20 * ui);

            int ch = ChapterDirector.Current;
            foreach (var m in m_Memos)
            {
                if (m.chapter != ch) continue;
                Vector3 world = m.pos + Vector3.up * 0.4f;
                if (m.npc != "")
                {
                    var t = FindNpc(m.npc);
                    if (t == null) continue;
                    world = t.position + Vector3.up * 2.25f;
                }
                Vector3 sp = cam.WorldToScreenPoint(world);
                if (sp.z <= 0.2f || sp.z > maxDistance) continue;
                float alpha = Mathf.Clamp01(1.3f - sp.z / maxDistance);
                var r = new Rect(sp.x - 110 * ui, Screen.height - sp.y - 18 * ui, 220 * ui, 36 * ui);
                Color c = KindColors[Mathf.Clamp(m.kind, 0, 3)];
                // 로봇 화면 덧씌우기 느낌: 꺾쇠 + 글자
                GUI.color = new Color(0f, 0f, 0f, 0.55f * alpha);
                Lang.Label(new Rect(r.x + 2, r.y + 2, r.width, r.height), "[ " + KindNames[m.kind] + " ]", m_Style);
                GUI.color = new Color(c.r, c.g, c.b, alpha);
                Lang.Label(r, "[ " + KindNames[m.kind] + " ]", m_Style);
            }
            GUI.color = Color.white;

            if (m_Picking)
            {
                var r = new Rect(Screen.width / 2f - 360 * ui, Screen.height * 0.6f, 720 * ui, 110 * ui);
                GUI.color = new Color(0f, 0f, 0f, 0.7f);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = TerminalStyle.Green;
                m_Style.fontSize = Mathf.RoundToInt(22 * ui);
                Lang.Label(new Rect(r.x, r.y + 8 * ui, r.width, 40 * ui), "시야 메모" + (m_PickNpc != null ? " (로봇)" : ""), m_Style);
                KeyCap.Label(new Rect(r.x, r.y + 52 * ui, r.width, 40 * ui), "[1] 사람이었음?   [2] 기계   [3] 부품   [4] 위험   [T] 취소", m_Style);
                GUI.color = Color.white;
            }
            else if (Time.time < m_ToastUntil)
            {
                m_Style.fontSize = Mathf.RoundToInt(20 * ui);
                GUI.color = TerminalStyle.Green;
                Lang.Label(new Rect(Screen.width / 2f - 200 * ui, Screen.height * 0.62f, 400 * ui, 40 * ui), m_Toast, m_Style);
                GUI.color = Color.white;
            }
        }

        // ---- 저장: "종류|챕터|로봇|x|y|z;" ----
        void Save()
        {
            var sb = new StringBuilder();
            foreach (var m in m_Memos)
            {
                sb.Append(m.kind).Append('|').Append(m.chapter).Append('|').Append(m.npc.Replace("|", "").Replace(";", "")).Append('|')
                  .Append(m.pos.x.ToString("0.##", CultureInfo.InvariantCulture)).Append('|')
                  .Append(m.pos.y.ToString("0.##", CultureInfo.InvariantCulture)).Append('|')
                  .Append(m.pos.z.ToString("0.##", CultureInfo.InvariantCulture)).Append(';');
            }
            SaveFiles.Write("memos", sb.ToString());
        }

        void Load()
        {
            m_Memos.Clear();
            string s = SaveFiles.Read("memos", PrefsKey);
            foreach (var row in s.Split(';'))
            {
                var f = row.Split('|');
                if (f.Length < 6) continue;
                if (!int.TryParse(f[0], out int k) || !int.TryParse(f[1], out int ch)) continue;
                float.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float x);
                float.TryParse(f[4], NumberStyles.Float, CultureInfo.InvariantCulture, out float y);
                float.TryParse(f[5], NumberStyles.Float, CultureInfo.InvariantCulture, out float z);
                m_Memos.Add(new Memo { kind = Mathf.Clamp(k, 0, 3), chapter = ch, npc = f[2], pos = new Vector3(x, y, z) });
            }
        }

        /// <summary>설정의 "저장 지우기"에서 같이 지운다.</summary>
        public static void ClearAll()
        {
            SaveFiles.Delete("memos", PrefsKey);
            if (Instance != null) Instance.m_Memos.Clear();
        }
    }
}
