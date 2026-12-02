using System.Collections;
using UnityEngine;

// Put this on a roll-up gate (like a garage door) that opens upward from the bottom
// when triggered by FuseBox.OnPowerOn (or by calling OpenGate() from anywhere).
//
// How "rolling up from the bottom" works:
//   - If you assign a rolling shutter/slat mesh (gatePanel) or scale a bottom-pivoted mesh:
//     By default, it lifts the gate upward by `openHeight` and/or scales its Y/height if `scaleFromBottom`
//     is enabled (adjusting position so the bottom edge rises upward).
//   - You can also optionally spin a roller drum (`rollerDrum`) while the gate opens.
public class RollUpGate : MonoBehaviour
{
    [Header("Gate Motion")]
    [Tooltip("The moving gate mesh/transform. Defaults to this GameObject if left empty.")]
    public Transform gatePanel;
    [Tooltip("How far upward (in local Y or world Y depending on space) the gate opens.")]
    public float openHeight = 3.0f;
    [Tooltip("Seconds it takes to roll open.")]
    public float openDuration = 2.0f;
    [Tooltip("Optional delay after being triggered before the gate starts rolling up.")]
    public float openDelay = 0.0f;
    [Tooltip("Use local space for movement. Turn off if the gate parent is rotated weirdly.")]
    public bool useLocalSpace = true;

    [Header("Roll-Up From Bottom Options")]
    [Tooltip("When true, shrinks vertical scale toward 0 while keeping the top edge anchored (or lifts from bottom). " +
             "Leave false if your gate mesh rolls up into a housing or slides up along tracks.")]
    public bool rollUpScale = false;
    [Tooltip("Optional roller cylinder/drum at the top of the gate that spins as the gate opens.")]
    public Transform rollerDrum;
    [Tooltip("Degrees per second the roller drum spins while opening.")]
    public float drumSpinSpeed = 360f;
    [Tooltip("Axis in the roller drum's local space around which it spins.")]
    public Vector3 drumSpinAxis = Vector3.right;

    [Header("Audio (Optional)")]
    public AudioSource audioSource;
    public AudioClip openStartClip;
    public AudioClip openLoopClip;
    public AudioClip openStopClip;
    [Range(0f, 1f)] public float volume = 0.9f;

    public bool IsOpen { get; private set; }
    public bool IsOpening { get; private set; }

    private Vector3 closedPos;
    private Vector3 openPos;
    private Vector3 closedScale;
    private Quaternion drumClosedRot;
    private Coroutine openRoutine;

    void Awake()
    {
        if (!gatePanel) gatePanel = transform;

        if (useLocalSpace)
        {
            closedPos = gatePanel.localPosition;
            openPos = closedPos + Vector3.up * openHeight;
        }
        else
        {
            closedPos = gatePanel.position;
            openPos = closedPos + Vector3.up * openHeight;
        }

        closedScale = gatePanel.localScale;
        if (rollerDrum) drumClosedRot = rollerDrum.localRotation;

        if (!audioSource)
        {
            audioSource = GetComponent<AudioSource>();
            if (!audioSource && (openStartClip || openLoopClip || openStopClip))
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
            }
        }
    }

    // Hook FuseBox's "On Power On" UnityEvent to this method.
    public void OpenGate()
    {
        if (IsOpen || IsOpening) return;
        if (openRoutine != null) StopCoroutine(openRoutine);
        openRoutine = StartCoroutine(OpenSequence());
    }

    IEnumerator OpenSequence()
    {
        IsOpening = true;

        if (openDelay > 0f)
            yield return new WaitForSeconds(openDelay);

        if (audioSource && openStartClip)
            audioSource.PlayOneShot(openStartClip, volume);

        if (audioSource && openLoopClip)
        {
            audioSource.clip = openLoopClip;
            audioSource.loop = true;
            audioSource.volume = volume;
            audioSource.Play();
        }

        float elapsed = 0f;
        float duration = Mathf.Max(0.01f, openDuration);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            // Smooth ease-in-out
            float smooth = t * t * (3f - 2f * t);

            ApplyMotion(smooth, Time.deltaTime);
            yield return null;
        }

        ApplyMotion(1f, 0f);

        if (audioSource && openLoopClip && audioSource.clip == openLoopClip)
        {
            audioSource.Stop();
            audioSource.loop = false;
        }

        if (audioSource && openStopClip)
            audioSource.PlayOneShot(openStopClip, volume);

        IsOpening = false;
        IsOpen = true;
        openRoutine = null;
    }

    void ApplyMotion(float progress, float dt)
    {
        if (!rollUpScale)
        {
            if (useLocalSpace)
                gatePanel.localPosition = Vector3.Lerp(closedPos, openPos, progress);
            else
                gatePanel.position = Vector3.Lerp(closedPos, openPos, progress);
        }
        else
        {
            // Keeps the top edge fixed while the bottom rolls upward:
            // center shifts up by half of (closedHeight - currentHeight).
            float remainingRatio = Mathf.Clamp01(1f - progress);
            Vector3 nextScale = new Vector3(
                closedScale.x,
                closedScale.y * remainingRatio,
                closedScale.z
            );
            gatePanel.localScale = nextScale;

            float deltaY = (closedScale.y - nextScale.y) * 0.5f;
            if (useLocalSpace)
                gatePanel.localPosition = closedPos + Vector3.up * deltaY;
            else
                gatePanel.position = closedPos + Vector3.up * deltaY;
        }

        if (rollerDrum && dt > 0f)
        {
            rollerDrum.Rotate(drumSpinAxis.normalized, drumSpinSpeed * dt, Space.Self);
        }
    }

    [ContextMenu("Reset Gate (Closed)")]
    public void ResetGate()
    {
        if (openRoutine != null)
        {
            StopCoroutine(openRoutine);
            openRoutine = null;
        }

        IsOpening = false;
        IsOpen = false;

        if (audioSource && audioSource.isPlaying)
        {
            audioSource.Stop();
            audioSource.loop = false;
        }

        if (gatePanel)
        {
            gatePanel.localScale = closedScale;
            if (useLocalSpace) gatePanel.localPosition = closedPos;
            else gatePanel.position = closedPos;
        }

        if (rollerDrum)
            rollerDrum.localRotation = drumClosedRot;
    }
}