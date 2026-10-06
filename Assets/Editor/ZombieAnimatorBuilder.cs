using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.AI;

// Tools > Zombie > Build Zombie Animator
// Finds the zombie animations in your project by name (fill or change any slot yourself),
// builds an Animator Controller for ZombieAI, and sets up the selected zombie.
public class ZombieAnimatorBuilder : ScriptableWizard
{
    [Header("Walks (use the In Place versions)")]
    public AnimationClip forward;
    public AnimationClip forwardRight;
    public AnimationClip right;
    public AnimationClip backwardRight;
    public AnimationClip backward;
    public AnimationClip backwardLeft;
    public AnimationClip left;
    public AnimationClip forwardLeft;

    [Header("Runs (optional: leave empty for a zombie that only walks)")]
    [Tooltip("Forward, ForwardRight, Right, BackRight, Back, BackLeft, Left, ForwardLeft (In Place versions). " +
             "Used when the zombie moves faster than walking, e.g. the straitjacket zombie.")]
    public AnimationClip[] runs = new AnimationClip[0];

    [Header("Idles (the zombie drifts between them)")]
    public AnimationClip idle1;
    public AnimationClip idle2;
    public AnimationClip idle3;
    [Tooltip("Used when it's searching for the player.")]
    public AnimationClip searchIdle;

    [Header("Attacks (Attack1 to Attack5 in ZombieAI)")]
    public AnimationClip[] attacks = new AnimationClip[5];

    [Header("Hit Reactions")]
    public AnimationClip hitHead;
    public AnimationClip hitLeftArm;
    public AnimationClip hitRightArm;
    public AnimationClip hitLeftLeg;
    public AnimationClip hitRightLeg;

    [Header("Death and Getting Up")]
    public AnimationClip death;
    [Tooltip("Played when a dead zombie gets back up (it starts on hands and knees).")]
    public AnimationClip getUp;

    [Header("Feeding on a dead player")]
    public AnimationClip eatStart;
    public AnimationClip eatLoop;

    [Header("Selected zombie")]
    [Tooltip("Assigns the controller to the selected zombie and adds ZombieAI and a NavMeshAgent if missing.")]
    public bool setUpSelected = true;

    const float D = 0.7071f;

    [MenuItem("Tools/Zombie/Build Zombie Animator")]
    static void Open()
    {
        var w = DisplayWizard<ZombieAnimatorBuilder>("Build Zombie Animator", "Build");
        w.AutoFill(false);
    }

    // Same as above, but also fills in the run clips (for StraitjacketZombie or any zombie that runs).
    [MenuItem("Tools/Zombie/Build Runner Animator")]
    static void OpenRunner()
    {
        var w = DisplayWizard<ZombieAnimatorBuilder>("Build Runner Animator", "Build");
        w.AutoFill(true);
    }

    static readonly string[] Directions = { "Forward", "ForwardRight", "Right", "BackRight", "Back", "BackLeft", "Left", "ForwardLeft" };
    static readonly Vector2[] DirPositions =
    {
        new Vector2(0f, 1f), new Vector2(D, D), new Vector2(1f, 0f), new Vector2(D, -D),
        new Vector2(0f, -1f), new Vector2(-D, -D), new Vector2(-1f, 0f), new Vector2(-D, D)
    };
    bool runner;

    void AutoFill(bool withRuns)
    {
        runner = withRuns;
        runs = new AnimationClip[withRuns ? 8 : 0];
        for (int i = 0; i < runs.Length; i++) runs[i] = Find("Zombie_Run_01_" + Directions[i] + "_InPlace");

        forward = Find("Zombie_Walk_01_Forward_InPlace");
        forwardRight = Find("Zombie_Walk_01_ForwardRight_InPlace");
        right = Find("Zombie_Walk_01_Right_InPlace");
        backwardRight = Find("Zombie_Walk_01_BackRight_InPlace");
        backward = Find("Zombie_Walk_01_Back_InPlace");
        backwardLeft = Find("Zombie_Walk_01_BackLeft_InPlace");
        left = Find("Zombie_Walk_01_Left_InPlace");
        forwardLeft = Find("Zombie_Walk_01_ForwardLeft_InPlace");

        idle1 = Find("Zombie_Idle_01");
        idle2 = Find("Zombie_Idle_02");
        idle3 = Find("Zombie_Idle_03");
        searchIdle = Find("Zombie_Idle_Search");

        attacks = new[]
        {
            Find("Zombie_Attack01_InPlace"), Find("Zombie_Attack02_InPlace"), Find("Zombie_Attack03_InPlace"),
            Find("Zombie_Attack04_InPlace"), Find("Zombie_Attack05_InPlace")
        };

        hitHead = Find("Zombie_HitReact_Head");
        hitLeftArm = Find("Zombie_HitReact_LeftArm");
        hitRightArm = Find("Zombie_HitReact_RightArm");
        hitLeftLeg = Find("Zombie_HitReact_LeftLeg");
        hitRightLeg = Find("Zombie_HitReact_RightLeg");

        death = Find("Zombie_Idle_Death");
        getUp = Find("Zombie_Crawl_CrawlIdle_To_Stand");
        eatStart = Find("Zombie_Idle_CrouchEating_Enter");
        eatLoop = Find("Zombie_Idle_CrouchEating_Loop");
        OnWizardUpdate();
    }

    // Finds a clip by name inside the project's FBX files, skipping the Legacy copies
    // (those only work with the old Animation component).
    static AnimationClip Find(string clipName)
    {
        AnimationClip fallback = null;
        foreach (string guid in AssetDatabase.FindAssets(clipName))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (!(o is AnimationClip clip) || clip.name.StartsWith("__preview__")) continue;
                if (clip.name != clipName && System.IO.Path.GetFileNameWithoutExtension(path) != clipName) continue;
                if (clip.legacy || path.Replace('\\', '/').Contains("/Legacy/")) continue;
                if (clip.name == clipName) return clip;
                fallback = fallback ? fallback : clip;
            }
        }
        return fallback;
    }

    void OnWizardUpdate()
    {
        isValid = forward && (idle1 || idle2 || idle3);
        errorString = isValid ? "" : "At least the forward walk and one idle are needed.";
        helpString = "Clips were filled in automatically from your project. Change any you like, then press Build.";
    }

    void OnWizardCreate()
    {
        string path = EditorUtility.SaveFilePanelInProject("Save Zombie Animator", runner ? "ZombieRunner" : "Zombie", "controller",
                                                           "Choose where to save the zombie's Animator Controller");
        if (string.IsNullOrEmpty(path)) return;

        AnimatorController c = AnimatorController.CreateAnimatorControllerAtPath(path);
        AddFloat(c, "MoveX", 0f);
        AddFloat(c, "MoveZ", 0f);
        AddFloat(c, "LocoSpeed", 1f);
        AddFloat(c, "IdleVariant", 0f);
        AddFloat(c, "HitSpeed", 1.3f);
        AddFloat(c, "AttackSpeed", 1f);

        AnimatorStateMachine sm = c.layers[0].stateMachine;

        // ---- Locomotion: idles in the middle, 8 walk directions around them ----
        AnimatorState loco = c.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
        loco.speedParameter = "LocoSpeed";
        loco.speedParameterActive = true;
        sm.defaultState = loco;
        tree.blendType = BlendTreeType.FreeformDirectional2D;
        tree.blendParameter = "MoveX";
        tree.blendParameterY = "MoveZ";

        BlendTree idles = tree.CreateBlendTreeChild(Vector2.zero);
        idles.name = "Idles";
        idles.blendType = BlendTreeType.Simple1D;
        idles.blendParameter = "IdleVariant";
        idles.useAutomaticThresholds = false;
        AnimationClip anyIdle = idle1 ? idle1 : (idle2 ? idle2 : idle3);
        idles.AddChild(idle1 ? idle1 : anyIdle, 0f);
        idles.AddChild(idle2 ? idle2 : anyIdle, 1f);
        idles.AddChild(idle3 ? idle3 : anyIdle, 2f);
        idles.AddChild(searchIdle ? searchIdle : anyIdle, 3f);

        Add(tree, forward, new Vector2(0f, 1f));
        Add(tree, forwardRight, new Vector2(D, D));
        Add(tree, right, new Vector2(1f, 0f));
        Add(tree, backwardRight, new Vector2(D, -D));
        Add(tree, backward, new Vector2(0f, -1f));
        Add(tree, backwardLeft, new Vector2(-D, -D));
        Add(tree, left, new Vector2(-1f, 0f));
        Add(tree, forwardLeft, new Vector2(-D, D));

        // runs on an outer ring: ZombieAI pushes MoveX/MoveZ out past 1 when it's going faster than a walk
        for (int i = 0; runs != null && i < runs.Length && i < 8; i++)
            Add(tree, runs[i], DirPositions[i] * 2f);

        // ---- One-shots (ZombieAI cross-fades into these by name) ----
        float y = 0f;
        for (int i = 0; attacks != null && i < attacks.Length; i++)
        {
            if (!attacks[i]) continue;
            AnimatorState a = OneShot(sm, "Attack" + (i + 1), attacks[i], "Attack", loco, new Vector3(500f, y += 60f, 0f));
            a.speedParameter = "AttackSpeed";
            a.speedParameterActive = true;
        }

        y = 0f;
        HitState(sm, "HitHead", hitHead, loco, ref y);
        HitState(sm, "HitLeftArm", hitLeftArm, loco, ref y);
        HitState(sm, "HitRightArm", hitRightArm, loco, ref y);
        HitState(sm, "HitLeftLeg", hitLeftLeg, loco, ref y);
        HitState(sm, "HitRightLeg", hitRightLeg, loco, ref y);

        if (death)
        {
            AnimatorState d = sm.AddState("Death", new Vector3(250f, -200f, 0f));
            d.motion = death;
            d.tag = "Death";
        }
        if (getUp) OneShot(sm, "GetUp", getUp, "GetUp", loco, new Vector3(250f, -280f, 0f), 0.95f, 0.25f);

        if (eatLoop || eatStart)
        {
            AnimatorState loop = sm.AddState("EatLoop", new Vector3(0f, -280f, 0f));
            loop.motion = eatLoop ? eatLoop : eatStart;
            loop.tag = "Eat";
            if (eatStart)
            {
                AnimatorState start = sm.AddState("Eat", new Vector3(0f, -200f, 0f));
                start.motion = eatStart;
                start.tag = "Eat";
                AnimatorStateTransition t = start.AddTransition(loop);
                t.hasExitTime = true;
                t.exitTime = 0.95f;
                t.duration = 0.2f;
            }
            else loop.name = "Eat";
        }

        EditorUtility.SetDirty(c);
        AssetDatabase.SaveAssets();

        if (setUpSelected) SetUpSelected(c);
        Selection.activeObject = c;
        EditorGUIUtility.PingObject(c);
    }

    void HitState(AnimatorStateMachine sm, string stateName, AnimationClip clip, AnimatorState loco, ref float y)
    {
        if (!clip) return;
        AnimatorState s = OneShot(sm, stateName, clip, "Hit", loco, new Vector3(750f, y += 60f, 0f), 0.85f, 0.25f);
        s.speedParameter = "HitSpeed";
        s.speedParameterActive = true;
    }

    static AnimatorState OneShot(AnimatorStateMachine sm, string stateName, AnimationClip clip, string tag,
                                 AnimatorState back, Vector3 pos, float exitTime = 0.92f, float duration = 0.15f)
    {
        AnimatorState s = sm.AddState(stateName, pos);
        s.motion = clip;
        s.tag = tag;
        AnimatorStateTransition t = s.AddTransition(back);
        t.hasExitTime = true;
        t.exitTime = exitTime;
        t.duration = duration;
        return s;
    }

    static void SetUpSelected(AnimatorController c)
    {
        GameObject go = Selection.activeGameObject;
        if (!go || EditorUtility.IsPersistent(go)) return;

        Animator anim = go.GetComponentInChildren<Animator>();
        if (!anim)
        {
            Debug.LogWarning("Zombie animator built, but the selected object has no Animator. Drag the controller onto your zombie's Animator.");
            return;
        }

        Undo.RecordObject(anim, "Assign Zombie Animator");
        anim.runtimeAnimatorController = c;
        anim.applyRootMotion = false;
        if (!anim.isHuman) Debug.LogWarning($"'{anim.name}' isn't using a Humanoid rig. Set the model's Rig > Animation Type to Humanoid so the zombie animations and ragdoll work.", anim);

        GameObject root = anim.gameObject;
        if (!root.GetComponent<NavMeshAgent>())
        {
            NavMeshAgent a = Undo.AddComponent<NavMeshAgent>(root);
            a.radius = 0.3f;
            a.height = 1.8f;
            a.speed = 0.7f;
        }
        if (!root.GetComponent<ZombieAI>()) Undo.AddComponent<ZombieAI>(root);
        EditorUtility.SetDirty(root);
    }

    static void Add(BlendTree tree, AnimationClip clip, Vector2 position)
    {
        if (clip) tree.AddChild(clip, position);
    }

    static void AddFloat(AnimatorController c, string name, float value)
    {
        c.AddParameter(new AnimatorControllerParameter
        {
            name = name,
            type = AnimatorControllerParameterType.Float,
            defaultFloat = value
        });
    }
}
