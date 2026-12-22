#!/usr/bin/env python3
"""내장 모듈 검사: 코드가 쓰는 Unity 타입의 모듈이 Packages/manifest.json에 빠져 있으면 알려 준다 (CS1069 예방).
python3 Tools/check_modules.py  → 빠진 것이 있으면 종료 코드 1."""
import json, os, re, sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
NEEDS = {
    r"\bParticleSystem\w*": "com.unity.modules.particlesystem",
    r"\b(Rigidbody|CharacterController|Physics\.|Collider\b|BoxCollider|SphereCollider|MeshCollider|CapsuleCollider)": "com.unity.modules.physics",
    r"\b(Animator\b|AnimatorController|AnimationClip|RuntimeAnimatorController)": "com.unity.modules.animation",
    r"\b(AudioSource|AudioClip|AudioLowPassFilter|Microphone)\b": "com.unity.modules.audio",
    r"\b(VideoPlayer|VideoClip)\b": "com.unity.modules.video",
    r"\b(GUI\.|GUILayout|GUIStyle|OnGUI)\b": "com.unity.modules.imgui",
    r"\bJsonUtility\b": "com.unity.modules.jsonserialize",
    r"\b(NavMesh\w*)\b": "com.unity.modules.ai",
    r"\b(EncodeToPNG|EncodeToJPG|LoadImage)\b": "com.unity.modules.imageconversion",
    r"\bCloth\s*>|GetComponent<Cloth>|\bClothSkinningCoefficient": "com.unity.modules.cloth",
    r"\bUnityWebRequest\b": "com.unity.modules.unitywebrequest",
    r"\bTerrain\b": "com.unity.modules.terrain",
    r"\bWindZone\b": "com.unity.modules.wind",
    r"\bPhysics2D\b|\bRigidbody2D\b": "com.unity.modules.physics2d",
}
deps = json.load(open(os.path.join(ROOT, "Packages", "manifest.json")))["dependencies"]
missing = {}
for base, _, files in os.walk(os.path.join(ROOT, "Assets")):
    for f in files:
        if not f.endswith(".cs"): continue
        path = os.path.join(base, f)
        src = open(path, encoding="utf-8", errors="ignore").read()
        for pat, mod in NEEDS.items():
            if mod not in deps and re.search(pat, src):
                missing.setdefault(mod, os.path.relpath(path, ROOT))
for mod, where in missing.items():
    print(f"빠진 모듈: {mod}  (예: {where})")
sys.exit(1 if missing else 0)
