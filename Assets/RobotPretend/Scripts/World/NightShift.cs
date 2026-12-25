using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 밤(절전 시간)의 모습: 공장 불을 천천히 줄이고, 경비 로봇에 손전등을 켜고, 밤에만 보이는 단서를 드러낸다.
    /// 규칙(카메라 끄기, 로봇 멈추기, 의심)은 ChapterDirector.IsNight를 보는 쪽에 있다. 여기는 이 컴퓨터의 화면만.
    /// 안개와 주변광은 RoomAtmosphere가 Brightness를 곱해서 맞춘다.
    /// </summary>
    public class NightShift : MonoBehaviour
    {
        const float NightBrightness = 0.3f;
        const float FadeSeconds = 2.5f;

        /// <summary>지금 공장 불의 밝기 (낮 1, 밤 0.3).</summary>
        public static float Brightness { get; private set; } = 1f;

        struct Dimmed { public Light light; public float intensity; }
        readonly List<Dimmed> m_Lights = new List<Dimmed>();
        readonly List<Light> m_Torches = new List<Light>();
        bool m_CluesShown = true;
        int m_ClueCount = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            Brightness = 1f;
            var go = new GameObject("NightShift");
            DontDestroyOnLoad(go);
            go.AddComponent<NightShift>();
        }

        void Update()
        {
            bool night = ChapterDirector.IsNight;
            ShowNightClues(night);
            if (CutscenePlayer.Playing) return; // 컷신은 자기 불빛을 쓰고 되돌린다. 끝난 뒤에 이어서 맞춘다

            float target = night ? NightBrightness : 1f;
            if (Mathf.Approximately(Brightness, target)) return;
            if (night && m_Lights.Count == 0) { CollectLights(); LightTorches(); }
            Brightness = Mathf.MoveTowards(Brightness, target, Time.deltaTime * (1f - NightBrightness) / FadeSeconds);
            foreach (var d in m_Lights) if (d.light != null) d.light.intensity = d.intensity * Brightness;
            if (Brightness >= 1f)
            {
                m_Lights.Clear();
                foreach (var t in m_Torches) if (t != null) Destroy(t.gameObject);
                m_Torches.Clear();
            }
        }

        /// <summary>공장의 불만 줄인다. 경비, 카메라, 탐조등, 단서, 플레이어의 불은 그대로 둔다.</summary>
        void CollectLights()
        {
            foreach (var l in FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (l.GetComponent<LightFlicker>() != null) continue; // 스스로 Brightness를 곱한다
                if (l.GetComponentInParent<SurveillanceEye>() != null || l.GetComponentInParent<GuardRobot>() != null
                    || l.GetComponentInParent<RobotPlayer>() != null || l.GetComponentInParent<ClueTrigger>() != null) continue;
                m_Lights.Add(new Dimmed { light = l, intensity = l.intensity });
            }
        }

        /// <summary>경비 로봇의 손전등: 보는 방향과 보이는 범위가 그대로 드러난다.</summary>
        void LightTorches()
        {
            foreach (var eye in SurveillanceEye.All)
            {
                if (!(eye is GuardEye)) continue;
                var go = new GameObject("NightTorch");
                go.transform.SetParent(eye.EyeTransform, false);
                var l = go.AddComponent<Light>();
                l.type = LightType.Spot;
                l.color = new Color(1f, 0.95f, 0.8f);
                l.range = eye.range;
                l.spotAngle = Mathf.Clamp(eye.fieldOfView, 20f, 120f);
                l.intensity = 6f;
                l.shadows = LightShadows.None;
                m_Torches.Add(l);
            }
        }

        void ShowNightClues(bool night)
        {
            var all = ClueTrigger.All;
            if (m_CluesShown == night && m_ClueCount == all.Count) return;
            m_CluesShown = night;
            m_ClueCount = all.Count;
            foreach (var c in all)
            {
                if (c == null || !c.nightOnly) continue;
                foreach (var r in c.GetComponentsInChildren<Renderer>(true)) r.enabled = night;
                foreach (var l in c.GetComponentsInChildren<Light>(true)) l.enabled = night;
            }
        }
    }
}
