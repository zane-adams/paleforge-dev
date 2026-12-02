// PuzzleKit — HingeOpener.cs: Swings or slides something open (doors, safe doors, cabinets, drawers). Can say
//   why it's locked. Used by the Puzzle Test Room.

using System.Collections;
using UnityEngine;

namespace PuzzleKit
{
    /// <summary>
    /// Swings or slides something open: safe doors, cabinet doors, drawers, exit doors.
    /// Put it on the pivot. Call Open() from a puzzle's onSolved, or tick 'openOnInteract' for a plain door/drawer.
    /// With openOnInteract off, set 'lockedMessage' so the player gets feedback when they try it.
    /// </summary>
    public class HingeOpener : Interactable
    {
        public enum Mode { Rotate, Slide }
        public Mode mode = Mode.Rotate;
        public Vector3 openRotation = new Vector3(0, -100, 0);
        public Vector3 openOffset = new Vector3(0, 0, -0.3f);
        public float duration = 0.9f;
        public AnimationCurve curve = AnimationCurve.EaseInOut(0, 0, 1, 1);
        public bool openOnInteract = false;
        public bool canClose = true;
        [Tooltip("Shown when the player tries it while it's locked (openOnInteract off).")]
        public string lockedMessage = "";
        [Tooltip("Leave empty to use the built-in creak / slide sounds.")]
        public AudioClip openSound, closeSound;

        Quaternion closedRot; Vector3 closedPos;
        public bool IsOpen { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            closedRot = transform.localRotation; closedPos = transform.localPosition;
        }

        bool ShowsLocked => !openOnInteract && !IsOpen && !string.IsNullOrEmpty(lockedMessage);

        public override bool CanInteract(PlayerInteractor p) =>
            base.CanInteract(p) && (openOnInteract ? (!IsOpen || canClose) : ShowsLocked);

        public override IconType GetIcon(PlayerInteractor p) => ShowsLocked ? IconType.Locked : icon;
        public override string GetPrompt(PlayerInteractor p) => ShowsLocked ? "Locked" : IsOpen ? "Close" : "Open";

        public override void Interact(PlayerInteractor player)
        {
            if (ShowsLocked)
            {
                PuzzleAudio.Play(null, "locked", transform.position);
                PuzzleMessages.Show(lockedMessage);
                return;
            }
            if (IsOpen) Close(); else Open();
            base.Interact(player);
        }

        public void Open()
        {
            if (IsOpen) return;
            IsOpen = true;
            PuzzleAudio.Play(openSound, mode == Mode.Rotate ? "creak" : "slide", transform.position);
            Animate(1);
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            PuzzleAudio.Play(closeSound, mode == Mode.Rotate ? "click" : "slide", transform.position);
            Animate(0);
        }

        void Animate(float target) { StopAllCoroutines(); StartCoroutine(Run(target)); }

        float progress;
        IEnumerator Run(float target)
        {
            float start = progress;
            for (float t = 0; t < 1; t += Time.deltaTime / duration)
            {
                Apply(Mathf.Lerp(start, target, curve.Evaluate(t)));
                yield return null;
            }
            Apply(target);
        }

        void Apply(float p)
        {
            progress = p;
            if (mode == Mode.Rotate) transform.localRotation = closedRot * Quaternion.Euler(openRotation * p);
            else transform.localPosition = closedPos + openOffset * p;
        }
    }
}
