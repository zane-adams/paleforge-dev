using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

// Tools > Creature > Build Locomotion Animator
// Drag your clips into the slots and it builds a ready-to-use Animator Controller.
// Any empty direction slot is skipped and neighbours blend to cover it.
// To add attacks to a controller you already built, drag it into "Add To Existing"
// and fill only the Attacks list.
public class CreatureAnimatorBuilder : ScriptableWizard
{
    [Tooltip("Optional. Adds the attacks to this controller instead of building a new one.")]
    public AnimatorController addToExisting;

    public AnimationClip idle;

    [Header("Walks")]
    public AnimationClip forward;
    public AnimationClip forwardRight;
    public AnimationClip right;
    public AnimationClip backwardRight;
    public AnimationClip backward;
    public AnimationClip backwardLeft;
    public AnimationClip left;
    public AnimationClip forwardLeft;

    [Header("Attacks (order matches CreatureAI > Attacks)")]
    public AnimationClip[] attacks;

    [Header("Reactions")]
    [Tooltip("Played now and then while searching.")]
    public AnimationClip confused;
    [Tooltip("Played when he's shot in a weak point.")]
    public AnimationClip stagger;

    const float D = 0.7071f; // diagonal position on the unit circle

    [MenuItem("Tools/Creature/Build Locomotion Animator")]
    static void Open()
    {
        DisplayWizard<CreatureAnimatorBuilder>("Build Creature Animator", "Build");
    }

    void OnWizardUpdate()
    {
        if (addToExisting)
        {
            isValid = (attacks != null && attacks.Length > 0) || confused || stagger;
            errorString = isValid ? "" : "Add at least one attack, confused or stagger clip.";
        }
        else
        {
            isValid = idle && forward;
            errorString = isValid ? "" : "Idle and Forward are required.";
        }
    }

    void OnWizardCreate()
    {
        AnimatorController controller = addToExisting;

        if (!controller)
        {
            string path = EditorUtility.SaveFilePanelInProject(
                "Save Animator Controller", "CreatureLocomotion", "controller", "Choose where to save the controller");
            if (string.IsNullOrEmpty(path)) return;

            controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            BuildLocomotion(controller);
        }

        EnableIKPass(controller); // lets ProceduralDuck bend the knees
        BuildAttacks(controller);
        BuildReaction(controller, "Confused", confused, true);
        BuildReaction(controller, "Stagger", stagger, false);

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Selection.activeObject = controller;
        EditorGUIUtility.PingObject(controller);
    }

    void BuildLocomotion(AnimatorController controller)
    {
        EnsureParam(controller, "MoveX", AnimatorControllerParameterType.Float);
        EnsureParam(controller, "MoveZ", AnimatorControllerParameterType.Float);
        if (!HasParam(controller, "AnimSpeed"))
        {
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "AnimSpeed",
                type = AnimatorControllerParameterType.Float,
                defaultFloat = 1f
            });
        }

        AnimatorState state = controller.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        state.speedParameter = "AnimSpeed";
        state.speedParameterActive = true;

        tree.blendType = BlendTreeType.FreeformDirectional2D;
        tree.blendParameter = "MoveX";
        tree.blendParameterY = "MoveZ";

        Add(tree, idle, new Vector2(0f, 0f));
        Add(tree, forward, new Vector2(0f, 1f));
        Add(tree, forwardRight, new Vector2(D, D));
        Add(tree, right, new Vector2(1f, 0f));
        Add(tree, backwardRight, new Vector2(D, -D));
        Add(tree, backward, new Vector2(0f, -1f));
        Add(tree, backwardLeft, new Vector2(-D, -D));
        Add(tree, left, new Vector2(-1f, 0f));
        Add(tree, forwardLeft, new Vector2(-D, D));
    }

    // Any State -> Attack i (when Attack trigger fires and AttackIndex == i) -> back to Locomotion.
    void BuildAttacks(AnimatorController controller)
    {
        if (attacks == null || attacks.Length == 0) return;

        EnsureParam(controller, "Attack", AnimatorControllerParameterType.Trigger);
        EnsureParam(controller, "AttackIndex", AnimatorControllerParameterType.Int);

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState locomotion = sm.defaultState;

        for (int i = 0; i < attacks.Length; i++)
        {
            AnimationClip clip = attacks[i];
            if (!clip) continue;

            string stateName = "Attack " + i;
            foreach (ChildAnimatorState existing in sm.states)
                if (existing.state.name == stateName) sm.RemoveState(existing.state);

            AnimatorState attack = sm.AddState(stateName, new Vector3(500f, 60f * i, 0f));
            attack.motion = clip;

            AnimatorStateTransition enter = sm.AddAnyStateTransition(attack);
            enter.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
            enter.AddCondition(AnimatorConditionMode.Equals, i, "AttackIndex");
            enter.hasExitTime = false;
            enter.duration = 0.1f;
            enter.canTransitionToSelf = false;

            if (locomotion)
            {
                AnimatorStateTransition exit = attack.AddTransition(locomotion);
                exit.hasExitTime = true;
                exit.exitTime = 0.9f;
                exit.duration = 0.15f;
            }
        }
    }

    // Any State -> reaction (on its trigger) -> back to Locomotion.
    // Interruptible reactions also snap back to Locomotion on the Interrupt trigger.
    void BuildReaction(AnimatorController controller, string name, AnimationClip clip, bool interruptible)
    {
        if (!clip) return;

        EnsureParam(controller, name, AnimatorControllerParameterType.Trigger);
        if (interruptible) EnsureParam(controller, "Interrupt", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine sm = controller.layers[0].stateMachine;
        AnimatorState locomotion = sm.defaultState;

        foreach (ChildAnimatorState existing in sm.states)
            if (existing.state.name == name) sm.RemoveState(existing.state);

        AnimatorState state = sm.AddState(name, new Vector3(500f, -120f - (interruptible ? 60f : 0f), 0f));
        state.motion = clip;

        AnimatorStateTransition enter = sm.AddAnyStateTransition(state);
        enter.AddCondition(AnimatorConditionMode.If, 0f, name);
        enter.hasExitTime = false;
        enter.duration = 0.15f;
        enter.canTransitionToSelf = false;

        if (!locomotion) return;

        AnimatorStateTransition exit = state.AddTransition(locomotion);
        exit.hasExitTime = true;
        exit.exitTime = 0.9f;
        exit.duration = 0.2f;

        if (interruptible)
        {
            AnimatorStateTransition cut = state.AddTransition(locomotion);
            cut.AddCondition(AnimatorConditionMode.If, 0f, "Interrupt");
            cut.hasExitTime = false;
            cut.duration = 0.15f;
        }
    }

    static void EnableIKPass(AnimatorController controller)
    {
        AnimatorControllerLayer[] layers = controller.layers;
        layers[0].iKPass = true;
        controller.layers = layers;
    }

    static void Add(BlendTree tree, AnimationClip clip, Vector2 position)
    {
        if (clip) tree.AddChild(clip, position);
    }

    static bool HasParam(AnimatorController c, string name)
    {
        foreach (AnimatorControllerParameter p in c.parameters)
            if (p.name == name) return true;
        return false;
    }

    static void EnsureParam(AnimatorController c, string name, AnimatorControllerParameterType type)
    {
        if (!HasParam(c, name)) c.AddParameter(name, type);
    }
}