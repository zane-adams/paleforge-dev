using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Tools > Creature > Add Upper-Body Hit Layer
// Adds a layer to the creature's Animator Controller that plays a hit animation on the upper body only,
// so he flinches while his legs keep walking. CreatureAI fires it (the "Hit" trigger) on weak-point shots.
public class CreatureHitLayerBuilder : ScriptableWizard
{
    [Tooltip("The Enforcer's Animator Controller.")]
    public AnimatorController controller;
    [Tooltip("The hit / damage animation. Left empty, it uses the clip from the controller's Stagger state.")]
    public AnimationClip hitClip;
    [Tooltip("Plays the hit animation faster (1 = normal).")]
    public float speed = 1.3f;

    [MenuItem("Tools/Creature/Add Upper-Body Hit Layer")]
    static void Open()
    {
        var w = DisplayWizard<CreatureHitLayerBuilder>("Add Upper-Body Hit Layer", "Add");
        // guess the controller from the selection
        if (Selection.activeObject is AnimatorController c) w.controller = c;
        else if (Selection.activeGameObject)
        {
            Animator a = Selection.activeGameObject.GetComponentInChildren<Animator>();
            if (a && a.runtimeAnimatorController is AnimatorController ac) w.controller = ac;
        }
        w.FindClip();
        w.OnWizardUpdate();
    }

    void FindClip()
    {
        if (hitClip || !controller) return;
        foreach (AnimatorControllerLayer layer in controller.layers)
            foreach (ChildAnimatorState s in layer.stateMachine.states)
                if (s.state.name == "Stagger" && s.state.motion is AnimationClip clip) { hitClip = clip; return; }
    }

    void OnWizardUpdate()
    {
        FindClip();
        isValid = controller && hitClip;
        errorString = !controller ? "Pick the Enforcer's Animator Controller (or select the Enforcer first)."
                    : !hitClip ? "Pick the hit animation clip." : "";
        helpString = "Adds an upper-body layer so the hit animation plays while he keeps walking.";
    }

    void OnWizardCreate()
    {
        string path = AssetDatabase.GetAssetPath(controller);

        // upper body only: arms, spine, head (legs and root keep the walk)
        AvatarMask mask = new AvatarMask { name = "UpperBody" };
        for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
        {
            var part = (AvatarMaskBodyPart)i;
            bool on = part == AvatarMaskBodyPart.Body || part == AvatarMaskBodyPart.Head
                   || part == AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.RightArm
                   || part == AvatarMaskBodyPart.LeftFingers || part == AvatarMaskBodyPart.RightFingers;
            mask.SetHumanoidBodyPartActive(part, on);
        }
        string maskPath = AssetDatabase.GenerateUniqueAssetPath(
            Path.Combine(Path.GetDirectoryName(path) ?? "Assets", Path.GetFileNameWithoutExtension(path) + "_UpperBody.mask"));
        AssetDatabase.CreateAsset(mask, maskPath);

        // replace an old Hit layer if there is one
        AnimatorControllerLayer[] layers = controller.layers;
        for (int i = layers.Length - 1; i >= 0; i--)
            if (layers[i].name == "Hit") controller.RemoveLayer(i);

        bool hasParam = false;
        foreach (AnimatorControllerParameter p in controller.parameters) if (p.name == "Hit") hasParam = true;
        if (!hasParam) controller.AddParameter("Hit", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine sm = new AnimatorStateMachine { name = "Hit", hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(sm, path);

        AnimatorState empty = sm.AddState("Empty", new Vector3(300f, 0f, 0f));
        sm.defaultState = empty;

        AnimatorState hit = sm.AddState("Hit", new Vector3(300f, 100f, 0f));
        hit.motion = hitClip;
        hit.speed = speed;

        AnimatorStateTransition enter = sm.AddAnyStateTransition(hit);
        enter.AddCondition(AnimatorConditionMode.If, 0f, "Hit");
        enter.hasExitTime = false;
        enter.duration = 0.08f;
        enter.canTransitionToSelf = true; // every shot restarts it

        AnimatorStateTransition exit = hit.AddTransition(empty);
        exit.hasExitTime = true;
        exit.exitTime = 0.85f;
        exit.duration = 0.25f;

        controller.AddLayer(new AnimatorControllerLayer
        {
            name = "Hit",
            stateMachine = sm,
            avatarMask = mask,
            blendingMode = AnimatorLayerBlendingMode.Override,
            defaultWeight = 1f
        });

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Debug.Log($"Added an upper-body 'Hit' layer to {controller.name} using '{hitClip.name}'.", controller);
    }
}
