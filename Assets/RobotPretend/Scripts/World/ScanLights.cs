using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 점호 · 전수 검사 자리의 불빛만 바꾼다 (판정은 건드리지 않는다).
    ///  - 점호줄 조명과 번호 발판: 평소엔 은은하고, 점호 1분 전부터 밝아지며, 점호 중엔 켜져 있다.
    ///    점호 중 내가 선 번호 발판은 초록.
    ///  - 작업대 앞 검사 고리: 평소엔 은은하고, 마감 경보부터 밝아지며, 전수 검사 중 내가 그 자리에 서 있으면 초록.
    /// 각자 자기 화면에서만 초록이 보인다. 에디터의 ArtPass.DressRollCall이 목록을 채운다.
    /// </summary>
    public class ScanLights : MonoBehaviour
    {
        public List<Renderer> lines = new List<Renderer>();
        public List<RollCallZone> lineZone = new List<RollCallZone>();
        public List<Renderer> pads = new List<Renderer>();
        public List<RollCallZone> padZone = new List<RollCallZone>();
        public List<Renderer> rings = new List<Renderer>();
        public List<float> ringRadius = new List<float>();

        static readonly Color Amber = new Color(1f, 0.74f, 0.24f);
        static readonly Color Green = new Color(0.3f, 1f, 0.45f);
        const float Dim = 0.15f, Bright = 1.4f;

        MaterialPropertyBlock m_Block;
        float m_Next;
        float m_RollStart = 480f, m_CallEnd = 510f, m_ClosingStart = 648f, m_ScanStart = 720f;
        readonly Dictionary<Renderer, Color> m_Last = new Dictionary<Renderer, Color>();

        void Awake()
        {
            m_Block = new MaterialPropertyBlock();
            foreach (var s in WorkSchedule.Slots)
            {
                if (s.block == WorkSchedule.Block.RollCall) { m_RollStart = s.start * 60f; m_CallEnd = s.end * 60f; }
                if (s.block == WorkSchedule.Block.Closing) m_ClosingStart = s.start * 60f;
                if (s.block == WorkSchedule.Block.FullScan) m_ScanStart = s.start * 60f;
            }
        }

        void Update()
        {
            if (Time.time < m_Next) return;
            m_Next = Time.time + 0.2f;

            var d = ChapterDirector.Instance;
            bool playing = d != null && d.IsPlaying;
            float e = playing ? d.CycleElapsed : -1f;
            var block = playing ? d.CurrentBlock : WorkSchedule.Block.StartBell;
            int ch = ChapterDirector.Current;
            var me = RobotPlayer.Local;
            Vector3 myPos = me != null ? me.transform.position : new Vector3(0, -9999f, 0);

            // 점호줄 밝기
            float call = Dim;
            bool inCall = playing && block == WorkSchedule.Block.RollCall;
            if (inCall) call = Bright * (0.85f + 0.15f * Mathf.Sin(Time.time * 4f));
            else if (playing && e < m_RollStart && e > m_RollStart - 60f) call = Mathf.Lerp(Dim, Bright, 1f - (m_RollStart - e) / 60f);

            for (int i = 0; i < lines.Count; i++)
            {
                var z = i < lineZone.Count ? lineZone[i] : null;
                Set(lines[i], Amber * (Active(z, ch) ? call : Dim));
            }

            // 번호 발판: 점호 중 내가 선 발판만 초록
            Renderer myPad = null;
            if (inCall && me != null)
            {
                float best = 0.6f * 0.6f;
                for (int i = 0; i < pads.Count; i++)
                {
                    if (pads[i] == null || !Active(i < padZone.Count ? padZone[i] : null, ch)) continue;
                    Vector3 dv = pads[i].transform.position - myPos;
                    if (Mathf.Abs(dv.y) > 1.5f) continue;
                    dv.y = 0;
                    if (dv.sqrMagnitude < best) { best = dv.sqrMagnitude; myPad = pads[i]; }
                }
            }
            for (int i = 0; i < pads.Count; i++)
            {
                var z = i < padZone.Count ? padZone[i] : null;
                Set(pads[i], pads[i] == myPad ? Green * Bright : Amber * (Active(z, ch) ? call : Dim) * 0.8f);
            }

            // 작업대 앞 검사 고리
            bool inScan = playing && block == WorkSchedule.Block.FullScan;
            float scan = Dim;
            if (inScan) scan = Bright;
            else if (playing && e >= m_ClosingStart && e < m_ScanStart) scan = Mathf.Lerp(0.4f, Bright, (e - m_ClosingStart) / Mathf.Max(1f, m_ScanStart - m_ClosingStart));
            for (int i = 0; i < rings.Count; i++)
            {
                var r = rings[i];
                if (r == null) continue;
                bool mine = false;
                if (inScan && me != null)
                {
                    Vector3 dv = r.transform.position - myPos;
                    float rad = i < ringRadius.Count ? ringRadius[i] : 1.2f;
                    mine = Mathf.Abs(dv.y) < 1.5f && new Vector2(dv.x, dv.z).sqrMagnitude <= rad * rad;
                }
                Set(r, mine ? Green * Bright : Amber * scan);
            }
        }

        static bool Active(RollCallZone z, int ch) =>
            z == null || z.chapter == ch || (z.fromChapter > 0 && ch >= z.fromChapter);

        void Set(Renderer r, Color emission)
        {
            if (r == null) return;
            if (m_Last.TryGetValue(r, out var last) && (last - emission).maxColorComponent < 0.02f && (emission - last).maxColorComponent < 0.02f) return;
            m_Last[r] = emission;
            r.GetPropertyBlock(m_Block);
            m_Block.SetColor("_EmissionColor", emission);
            m_Block.SetColor("_BaseColor", emission.maxColorComponent > 0.5f ? emission / emission.maxColorComponent * 0.9f : new Color(0.35f, 0.3f, 0.2f));
            m_Block.SetColor("_Color", emission.maxColorComponent > 0.5f ? emission / emission.maxColorComponent * 0.9f : new Color(0.35f, 0.3f, 0.2f));
            r.SetPropertyBlock(m_Block);
        }
    }
}
