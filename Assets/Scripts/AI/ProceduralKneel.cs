using UnityEngine;

// Procedural "take a knee" pose for a humanoid, layered on top of whatever the Animator is playing.
// CreatureAI drives 'amount' (0 = standing, 1 = fully down on one knee) and adds this automatically.
// The left foot plants forward, the right knee goes to the floor, the left hand braces on the knee,
// the right hand presses on the ground, and the upper body hunches and heaves as if winded.
// Needs IK Pass ticked on the Animator's base layer (the creature animator builder does this).
[RequireComponent(typeof(Animator))]
public class ProceduralKneel : MonoBehaviour
{
    [Range(0f, 1f)] public float amount;

    [Tooltip("How far the hips drop, as a fraction of leg length.")]
    public float hipDrop = 0.5f;
    [Tooltip("How far forward the planted (left) foot steps, as a fraction of leg length.")]
    public float frontFootStep = 0.35f;
    [Tooltip("How far back the kneeling (right) foot goes, as a fraction of leg length.")]
    public float backFootStep = 0.4f;
    [Tooltip("Forward hunch of the spine (degrees).")]
    public float hunch = 30f;
    [Tooltip("Head bows this much (degrees).")]
    public float headBow = 20f;
    [Tooltip("Heavy breathing: how much the chest heaves (degrees) and how fast.")]
    public float breathAmount = 5f;
    public float breathSpeed = 2.4f;
    [Tooltip("Braces the left hand on the knee and the right hand on the floor.")]
    [Range(0f, 1f)] public float handBrace = 0.85f;

    private Animator anim;
    private Transform hips, spine, chest, neck, head, lKnee;
    private float legLength = 1f;
    private float breath;

    void Awake()
    {
        anim = GetComponent<Animator>();
        if (!anim || !anim.isHuman) { enabled = false; return; }

        hips = anim.GetBoneTransform(HumanBodyBones.Hips);
        spine = anim.GetBoneTransform(HumanBodyBones.Spine);
        chest = anim.GetBoneTransform(HumanBodyBones.Chest);
        neck = anim.GetBoneTransform(HumanBodyBones.Neck);
        head = anim.GetBoneTransform(HumanBodyBones.Head);
        lKnee = anim.GetBoneTransform(HumanBodyBones.LeftLowerLeg);

        Transform foot = anim.GetBoneTransform(HumanBodyBones.LeftFoot);
        Transform upper = anim.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        if (foot && upper && lKnee)
            legLength = Vector3.Distance(upper.position, lKnee.position) + Vector3.Distance(lKnee.position, foot.position);
    }

    void OnAnimatorIK(int layerIndex)
    {
        if (layerIndex != 0 || amount <= 0.001f) return;

        float a = amount;
        float ground = transform.position.y;
        Vector3 fwd = transform.forward, right = transform.right;
        Vector3 basePos = transform.position;

        // hips sink
        anim.bodyPosition += Vector3.down * (hipDrop * legLength * a);

        // left foot: planted flat, a step forward
        Vector3 lFoot = anim.GetIKPosition(AvatarIKGoal.LeftFoot);
        Vector3 lTarget = basePos + fwd * (frontFootStep * legLength) - right * (0.12f * legLength);
        lTarget.y = Mathf.Max(lFoot.y, ground + 0.08f * legLength);
        Set(AvatarIKGoal.LeftFoot, Vector3.Lerp(lFoot, lTarget, a), Quaternion.LookRotation(fwd, Vector3.up), a);
        anim.SetIKHintPositionWeight(AvatarIKHint.LeftKnee, a);
        anim.SetIKHintPosition(AvatarIKHint.LeftKnee, lTarget + Vector3.up * (0.5f * legLength) + fwd * (0.25f * legLength));

        // right leg: knee on the floor under the hips, shin back along the floor, toes tucked
        Vector3 rFoot = anim.GetIKPosition(AvatarIKGoal.RightFoot);
        Vector3 rTarget = basePos - fwd * (backFootStep * legLength) + right * (0.12f * legLength);
        rTarget.y = ground + 0.1f * legLength;
        Quaternion laces = Quaternion.LookRotation((Vector3.down - fwd * 0.15f).normalized, -fwd); // toes tucked under, heel up
        Set(AvatarIKGoal.RightFoot, Vector3.Lerp(rFoot, rTarget, a), Quaternion.Slerp(anim.GetIKRotation(AvatarIKGoal.RightFoot), laces, a), a);
        Vector3 rKnee = basePos + fwd * (0.05f * legLength) + right * (0.12f * legLength);
        rKnee.y = ground + 0.05f * legLength;
        anim.SetIKHintPositionWeight(AvatarIKHint.RightKnee, a);
        anim.SetIKHintPosition(AvatarIKHint.RightKnee, rKnee);

        // hands brace: left on the raised knee, right pressing on the floor
        float h = a * handBrace;
        if (h > 0.001f)
        {
            if (lKnee) Set(AvatarIKGoal.LeftHand, lKnee.position + Vector3.up * (0.06f * legLength) + fwd * (0.05f * legLength), anim.GetIKRotation(AvatarIKGoal.LeftHand), h);
            Vector3 floor = basePos + fwd * (0.45f * legLength) + right * (0.35f * legLength);
            floor.y = ground + 0.04f * legLength;
            Set(AvatarIKGoal.RightHand, floor, Quaternion.LookRotation(fwd, Vector3.up), h * 0.9f);
        }
    }

    void Set(AvatarIKGoal goal, Vector3 pos, Quaternion rot, float w)
    {
        anim.SetIKPositionWeight(goal, w);
        anim.SetIKRotationWeight(goal, w);
        anim.SetIKPosition(goal, pos);
        anim.SetIKRotation(goal, rot);
    }

    // After the Animator (and IK): hunch over and heave with heavy breaths.
    void LateUpdate()
    {
        if (amount <= 0.001f) { breath = 0f; return; }
        breath += Time.deltaTime * breathSpeed;
        float heave = Mathf.Sin(breath * Mathf.PI) * breathAmount * amount;

        Vector3 axis = transform.right;
        Rotate(spine, (hunch * 0.45f + heave * 0.5f) * amount, axis);
        Rotate(chest, (hunch * 0.55f - heave) * amount, axis);
        Rotate(neck, headBow * 0.4f * amount, axis);
        Rotate(head, (headBow * 0.6f + heave * 0.5f) * amount, axis);
    }

    static void Rotate(Transform bone, float degrees, Vector3 axis)
    {
        if (bone) bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
    }
}
