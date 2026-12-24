using System.Collections.Generic;
using UnityEngine;

namespace RobotPretend
{
    /// <summary>
    /// 챕터 3~10 협동 장치 하나 (CoopControl이 상태를 맞춘다). 씬 만들기 메뉴가 놓는다.
    /// - Read: F로 보면 그 사람 화면에만 번호/정보가 뜬다. 같은 group의 Read를 필요한 만큼 읽으면 group이 풀린다.
    /// - Lock: group이 풀렸으면 F로 열어서 parts를 꺼낼 수 있게 한다.
    /// - Distract: 경비 로봇을 guardTarget으로 보내 seconds 동안 둘러보게 한다 (혼자면 soloDelay초 뒤).
    /// - Hold: 곁에 서 있는 동안 이 챕터의 부품 싣는 곳이 열린다. 떠나면 seconds초 뒤 닫힌다.
    /// - Switch: 같은 group의 스위치를 (인원수만큼) window초 안에 누르면 effect가 켜진다. window 0 = 시간 제한 없음.
    /// 4명 기준으로 짜고, 2~3명이면 필요한 개수를 인원수로 줄인다. 혼자면 시간 제한 없이 하나씩 해도 된다.
    /// </summary>
    public class CoopDevice : MonoBehaviour
    {
        public enum Kind { Read, Lock, Distract, Hold, Switch }
        public enum Effect { None, CamerasOff, RackCoolBonus, Ch10Ready }

        public Kind kind;
        public int chapter = 3;
        public string group = "";
        public string label = "장치";
        [TextArea] public string info = "";
        public Part[] parts;
        public Transform guardTarget;
        public float seconds = 10f;
        public float soloDelay = 5f;
        public float window = 3f;
        public Effect effect;
        public float range = 1.8f;

        static readonly List<CoopDevice> s_All = new List<CoopDevice>();
        static bool s_Sorted;
        public static List<CoopDevice> All
        {
            get
            {
                if (!s_Sorted) { s_All.Sort((a, b) => string.CompareOrdinal(a.name, b.name)); s_Sorted = true; }
                return s_All;
            }
        }
        void OnEnable() { s_All.Add(this); s_Sorted = false; }
        void OnDisable() { s_All.Remove(this); s_Sorted = false; }

        public bool Near(Vector3 p)
        {
            Vector3 d = transform.position - p;
            return d.x * d.x + d.z * d.z < range * range && d.y > -1.5f && d.y < 2.6f && RobotPlayer.LooksAt(transform.position);
        }
    }
}
