using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace RobotPretend.EditorTools
{
    /// <summary>
    /// Mixamo 애니메이션(Art/Animations/U07/*.fbx)을 U-07 로봇에 연결한다.
    /// - 가져오기 설정: Humanoid, 반복할 동작은 loop, 몸 회전은 고정
    /// - Animator Controller를 만든다: 아래층(idle/walk/run, 공중, 슬라이딩, 둘러보기) + 위층(상체만: 들기, 줍기, 작업, 버튼)
    /// 파일이 하나라도 없으면 null을 돌려주고, 로봇은 예전처럼 코드로 팔다리를 흔든다.
    /// </summary>
    public class U07Animation : AssetPostprocessor
    {
        public const string AnimDir = "Assets/RobotPretend/Art/Animations/U07";
        public const string ModelPath = "Assets/RobotPretend/Art/Models/U07/U07.fbx";
        const string ControllerPath = "Assets/RobotPretend/Generated/U07_Anim.controller";
        const string MaskPath = "Assets/RobotPretend/Generated/U07_UpperBody.mask";

        static readonly string[] Names = { "idle", "walk", "run", "jump", "fall", "slide", "carry", "pickup", "typing", "button", "look" };
        static readonly HashSet<string> Looping = new HashSet<string> { "idle", "walk", "run", "fall", "carry", "typing", "look" };

        static bool IsAnimFile(string path) => path.Replace('\\', '/').StartsWith(AnimDir + "/");

        void OnPreprocessModel()
        {
            var importer = assetImporter as ModelImporter;
            if (importer == null) return;
            string path = assetPath.Replace('\\', '/');
            if (path == ModelPath || IsAnimFile(path))
            {
                importer.animationType = ModelImporterAnimationType.Human;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            }
            if (IsAnimFile(path)) importer.importAnimation = true;
        }

        void OnPreprocessAnimation()
        {
            var importer = assetImporter as ModelImporter;
            if (importer == null || !IsAnimFile(assetPath)) return;
            string file = System.IO.Path.GetFileNameWithoutExtension(assetPath).ToLowerInvariant();
            var clips = importer.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;
            foreach (var c in clips)
            {
                c.name = file;
                c.loopTime = Looping.Contains(file);
                // 몸 방향은 고정 (애니메이션이 몸을 돌리지 않게). 앞으로 나가는 움직임은 루트 모션으로 빼고 버린다 = 제자리 동작.
                c.lockRootRotation = true;
                c.keepOriginalOrientation = true;
                c.lockRootHeightY = file != "jump" && file != "slide";
                c.keepOriginalPositionY = true;
                c.lockRootPositionXZ = false;
            }
            importer.clipAnimations = clips;
        }

        /// <summary>U-07 모델이 Humanoid로 들어왔는지 확인하고, 아니면 다시 가져온다.</summary>
        static void EnsureImported()
        {
            var paths = new List<string> { ModelPath };
            foreach (var n in Names) paths.Add($"{AnimDir}/{n}.fbx");
            foreach (var p in paths)
            {
                var imp = AssetImporter.GetAtPath(p) as ModelImporter;
                if (imp == null) continue;
                if (imp.animationType != ModelImporterAnimationType.Human || imp.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
                {
                    imp.animationType = ModelImporterAnimationType.Human;
                    imp.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                    imp.SaveAndReimport();
                }
            }
        }

        static AnimationClip LoadClip(string name)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath($"{AnimDir}/{name}.fbx"))
                if (o is AnimationClip clip && !clip.name.StartsWith("__preview__")) return clip;
            return null;
        }

        public static Avatar LoadU07Avatar()
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(ModelPath))
                if (o is Avatar a && a.isHuman) return a;
            return null;
        }

        static RuntimeAnimatorController s_Built;

        /// <summary>씬을 만들 때 한 번 부른다. 준비가 안 되면 null.</summary>
        public static RuntimeAnimatorController GetController()
        {
            if (s_Built != null) return s_Built;
            EnsureImported();
            var clips = new Dictionary<string, AnimationClip>();
            foreach (var n in Names)
            {
                var c = LoadClip(n);
                if (c == null) { Debug.LogWarning($"[RobotPretend] 애니메이션 파일이 없음: {AnimDir}/{n}.fbx (코드 동작으로 대신함)"); return null; }
                clips[n] = c;
            }
            if (LoadU07Avatar() == null) { Debug.LogWarning("[RobotPretend] U-07 Humanoid 아바타를 못 만듦 (코드 동작으로 대신함)"); return null; }

            AssetDatabase.DeleteAsset(ControllerPath);
            AssetDatabase.DeleteAsset(MaskPath);

            // 상체 마스크
            var mask = new AvatarMask();
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
            {
                var part = (AvatarMaskBodyPart)i;
                bool upper = part == AvatarMaskBodyPart.Body || part == AvatarMaskBodyPart.Head
                    || part == AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.RightArm
                    || part == AvatarMaskBodyPart.LeftFingers || part == AvatarMaskBodyPart.RightFingers
                    || part == AvatarMaskBodyPart.LeftHandIK || part == AvatarMaskBodyPart.RightHandIK;
                mask.SetHumanoidBodyPartActive(part, upper);
            }
            AssetDatabase.CreateAsset(mask, MaskPath);

            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Air", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Slide", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Look", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Carry", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Work", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Pickup", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Button", AnimatorControllerParameterType.Trigger);

            // ---- 아래층: 이동 ----
            var baseSm = ctrl.layers[0].stateMachine;
            var move = ctrl.CreateBlendTreeInController("Move", out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(clips["idle"], 0f);
            tree.AddChild(clips["walk"], 2.2f);
            tree.AddChild(clips["run"], 5.5f);
            baseSm.defaultState = move;

            var fall = baseSm.AddState("Fall");
            fall.motion = clips["fall"];
            var slide = baseSm.AddState("Slide");
            slide.motion = clips["slide"];
            var look = baseSm.AddState("Look");
            look.motion = clips["look"];

            Cond(move.AddTransition(fall), 0.15f, (AnimatorConditionMode.If, 0f, "Air"));
            Cond(fall.AddTransition(move), 0.1f, (AnimatorConditionMode.IfNot, 0f, "Air"));
            Cond(move.AddTransition(slide), 0.08f, (AnimatorConditionMode.If, 0f, "Slide"));
            Cond(fall.AddTransition(slide), 0.08f, (AnimatorConditionMode.If, 0f, "Slide"));
            Cond(slide.AddTransition(move), 0.2f, (AnimatorConditionMode.IfNot, 0f, "Slide"));
            Cond(move.AddTransition(look), 0.3f, (AnimatorConditionMode.If, 0f, "Look"), (AnimatorConditionMode.Less, 0.3f, "Speed"));
            Cond(look.AddTransition(move), 0.25f, (AnimatorConditionMode.IfNot, 0f, "Look"));
            Cond(look.AddTransition(move), 0.25f, (AnimatorConditionMode.Greater, 0.5f, "Speed"));

            // ---- 위층: 상체 동작 ----
            ctrl.AddLayer("Upper");
            var layers = ctrl.layers;
            layers[1].avatarMask = mask;
            layers[1].defaultWeight = 1f;
            layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            ctrl.layers = layers;
            var up = ctrl.layers[1].stateMachine;
            var empty = up.AddState("Empty");
            up.defaultState = empty;
            var carry = up.AddState("Carry"); carry.motion = clips["carry"];
            var pickup = up.AddState("Pickup"); pickup.motion = clips["pickup"]; pickup.speed = 2.5f;
            var work = up.AddState("Work"); work.motion = clips["typing"];
            var button = up.AddState("Button"); button.motion = clips["button"]; button.speed = 1.4f;

            Cond(up.AddAnyStateTransition(pickup), 0.1f, (AnimatorConditionMode.If, 0f, "Pickup"));
            var pickToCarry = pickup.AddTransition(carry); pickToCarry.hasExitTime = true; pickToCarry.exitTime = 0.55f; pickToCarry.duration = 0.15f;
            Cond(empty.AddTransition(carry), 0.2f, (AnimatorConditionMode.If, 0f, "Carry"));
            Cond(carry.AddTransition(empty), 0.2f, (AnimatorConditionMode.IfNot, 0f, "Carry"));
            Cond(empty.AddTransition(work), 0.25f, (AnimatorConditionMode.If, 0f, "Work"));
            Cond(work.AddTransition(empty), 0.25f, (AnimatorConditionMode.IfNot, 0f, "Work"));
            Cond(empty.AddTransition(button), 0.1f, (AnimatorConditionMode.If, 0f, "Button"));
            Cond(work.AddTransition(button), 0.1f, (AnimatorConditionMode.If, 0f, "Button"));
            var buttonBack = button.AddTransition(empty); buttonBack.hasExitTime = true; buttonBack.exitTime = 0.85f; buttonBack.duration = 0.2f;

            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            s_Built = ctrl;
            return ctrl;
        }

        static void Cond(AnimatorStateTransition t, float duration, params (AnimatorConditionMode mode, float threshold, string param)[] conds)
        {
            t.hasExitTime = false;
            t.duration = duration;
            foreach (var c in conds) t.AddCondition(c.mode, c.threshold, c.param);
        }

        /// <summary>씬 빌드가 끝나면 다음 빌드 때 다시 만들도록 비운다.</summary>
        public static void Reset() => s_Built = null;

        /// <summary>모델에 Animator를 붙인다 (준비가 안 됐으면 아무것도 안 함).</summary>
        public static void Attach(GameObject model)
        {
            var ctrl = GetController();
            if (ctrl == null || model == null) return;
            var anim = model.GetComponent<Animator>();
            if (anim == null) anim = model.AddComponent<Animator>();
            anim.avatar = LoadU07Avatar();
            anim.runtimeAnimatorController = ctrl;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        }
    }
}
