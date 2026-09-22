using UnityEngine;

// Procedural ducking, layered on top of whatever animation is playing.
// Humanoid rigs: bends the spine forward, tilts the head back up to keep looking ahead,
// hunches the shoulders and tucks the arms in, and (with IK Pass on) lowers the hips
// while keeping feet planted so the knees bend.
// Other rigs: leans and lowers the whole model.
// CreatureAI adds this to the Animator's object automatically and drives 'amount'.
[DefaultExecutionOrder(200)]
public class ProceduralDuck : MonoBehaviour
{
    [Range(0f, 1f)] public float amount;

    [Header("Humanoid")]
    [Tooltip("Total forward bend across spine, chest and neck at full duck.")]
    public float maxBend = 65f;
    [Tooltip("Head tilts back up by this much so it keeps looking forward.")]
    public float headCompensation = 40f;
    [Tooltip("How far the hips drop at full duck (needs IK Pass on the Animator layer).")]
    public float hipDrop = 0.45f;

    [Header("Arm Tuck (humanoid)")]
    [Tooltip("0 = arms move normally, 1 = fully tucked at full duck.")]
    [Range(0f, 1f)] public float armTuck = 1f;
    [Tooltip("Shoulders roll forward and in.")]
    public float shoulderHunch = 15f;
    [Tooltip("Upper arms pull in against the body.")]
    public float upperArmIn = 25f;
    [Tooltip("Upper arms swing forward.")]
    public float upperArmForward = 30f;
    [Tooltip("Elbows bend, bringing the forearms up toward the chest.")]
    public float elbowBend = 75f;
    [Tooltip("Forearms angle inward across the body.")]
    public float forearmIn = 20f;

    [Header("Other rigs")]
    public float fallbackLean = 25f;
    public float fallbackDrop = 0.2f;

    private Animator anim;
    private bool humanoid;
    private Transform spine, chest, upperChest, neck, head;
    private Transform lShoulder, rShoulder, lUpperArm, rUpperArm, lLowerArm, rLowerArm;
    private Vector3 baseLocalPos;
    private Quaternion baseLocalRot;

    void Awake()
    {
        anim = GetComponent<Animator>();
        humanoid = anim && anim.isHuman;

        if (humanoid)
        {
            spine = anim.GetBoneTransform(HumanBodyBones.Spine);
            chest = anim.GetBoneTransform(HumanBodyBones.Chest);
            upperChest = anim.GetBoneTransform(HumanBodyBones.UpperChest);
            neck = anim.GetBoneTransform(HumanBodyBones.Neck);
            head = anim.GetBoneTransform(HumanBodyBones.Head);

            lShoulder = anim.GetBoneTransform(HumanBodyBones.LeftShoulder);
            rShoulder = anim.GetBoneTransform(HumanBodyBones.RightShoulder);
            lUpperArm = anim.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            rUpperArm = anim.GetBoneTransform(HumanBodyBones.RightUpperArm);
            lLowerArm = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            rLowerArm = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
        }

        baseLocalPos = transform.localPosition;
        baseLocalRot = transform.localRotation;
    }

    // Lower the body and pin the feet where the animation put them, so the knees bend.
    void OnAnimatorIK(int layerIndex)
    {
        if (!humanoid || layerIndex != 0 || amount <= 0.001f) return;

        Vector3 lPos = anim.GetIKPosition(AvatarIKGoal.LeftFoot);
        Vector3 rPos = anim.GetIKPosition(AvatarIKGoal.RightFoot);
        Quaternion lRot = anim.GetIKRotation(AvatarIKGoal.LeftFoot);
        Quaternion rRot = anim.GetIKRotation(AvatarIKGoal.RightFoot);

        anim.bodyPosition += Vector3.down * (hipDrop * amount);

        anim.SetIKPositionWeight(AvatarIKGoal.LeftFoot, amount);
        anim.SetIKRotationWeight(AvatarIKGoal.LeftFoot, amount);
        anim.SetIKPosition(AvatarIKGoal.LeftFoot, lPos);
        anim.SetIKRotation(AvatarIKGoal.LeftFoot, lRot);

        anim.SetIKPositionWeight(AvatarIKGoal.RightFoot, amount);
        anim.SetIKRotationWeight(AvatarIKGoal.RightFoot, amount);
        anim.SetIKPosition(AvatarIKGoal.RightFoot, rPos);
        anim.SetIKRotation(AvatarIKGoal.RightFoot, rRot);
    }

    // Runs after the Animator has posed the bones, so the bend adds on top.
    void LateUpdate()
    {
        if (!humanoid)
        {
            transform.localRotation = baseLocalRot * Quaternion.Euler(fallbackLean * amount, 0f, 0f);
            transform.localPosition = baseLocalPos + Vector3.down * (fallbackDrop * amount);
            return;
        }

        if (amount <= 0.001f) return;

        Vector3 axis = transform.right; // bend around the creature's side axis
        Bend(spine, 0.3f, axis);
        Bend(chest, upperChest ? 0.25f : 0.35f, axis);
        Bend(upperChest, 0.15f, axis);
        Bend(neck, 0.2f, axis);

        if (head) head.rotation = Quaternion.AngleAxis(-headCompensation * amount, axis) * head.rotation;

        TuckArms();
    }

    // Parent to child order, so each bone's change carries down the arm.
    void TuckArms()
    {
        // arms tuck a little ahead of the body bend so they're in before the frame
        float t = Mathf.Clamp01(amount * 1.3f) * armTuck;
        if (t <= 0.001f) return;

        Vector3 up = transform.up, fwd = transform.forward, side = transform.right;

        // shoulders roll forward and in
        Rotate(lShoulder, shoulderHunch * t, up);
        Rotate(rShoulder, -shoulderHunch * t, up);

        // upper arms: pull in against the body, then swing forward
        Rotate(lUpperArm, upperArmIn * t, fwd);
        Rotate(rUpperArm, -upperArmIn * t, fwd);
        Rotate(lUpperArm, -upperArmForward * t, side);
        Rotate(rUpperArm, -upperArmForward * t, side);

        // elbows bend up toward the chest, forearms cross inward
        Rotate(lLowerArm, -elbowBend * t, side);
        Rotate(rLowerArm, -elbowBend * t, side);
        Rotate(lLowerArm, forearmIn * t, up);
        Rotate(rLowerArm, -forearmIn * t, up);
    }

    static void Rotate(Transform bone, float degrees, Vector3 axis)
    {
        if (bone) bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
    }

    void Bend(Transform bone, float share, Vector3 axis)
    {
        if (bone) bone.rotation = Quaternion.AngleAxis(maxBend * share * amount, axis) * bone.rotation;
    }
}