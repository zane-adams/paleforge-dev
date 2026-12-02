// PuzzleKit — PuzzleLever.cs: One lever (rotates its handle). Used by the Puzzle Test Room.

using System.Collections;
using UnityEngine;

namespace PuzzleKit
{
    /// <summary>A wall lever. Assign the handle (LeverHandle from lever.obj) and it rotates on its local X.</summary>
    public class PuzzleLever : Interactable
    {
        public Transform handle;
        public float upAngle = -35f, downAngle = 35f, speed = 6f;
        public AudioClip pullSound;

        [HideInInspector] public LeverSequencePuzzle puzzle;
        [HideInInspector] public int index;
        public bool IsDown { get; private set; }

        protected override void Awake()
        {
            base.Awake();
            prompt = "Pull";
            if (handle) handle.localRotation = Quaternion.Euler(upAngle, 0, 0);
        }

        public override bool CanInteract(PlayerInteractor p) =>
            base.CanInteract(p) && !IsDown && (!puzzle || !puzzle.IsSolved);

        public override void Interact(PlayerInteractor player)
        {
            if (puzzle && !puzzle.CheckReady()) return;
            IsDown = true;
            PuzzleAudio.Play(pullSound, "lever", transform.position);
            StopAllCoroutines();
            StartCoroutine(Rotate(downAngle, 0f));
            base.Interact(player);
            if (puzzle) puzzle.LeverPulled(index);
        }

        public void ResetLever(float delay)
        {
            IsDown = false;
            StopAllCoroutines();
            StartCoroutine(Rotate(upAngle, delay));
        }

        IEnumerator Rotate(float target, float delay)
        {
            if (!handle) yield break;
            if (delay > 0) yield return new WaitForSeconds(delay);
            var goal = Quaternion.Euler(target, 0, 0);
            while (Quaternion.Angle(handle.localRotation, goal) > 0.5f)
            {
                handle.localRotation = Quaternion.Slerp(handle.localRotation, goal, Time.deltaTime * speed);
                yield return null;
            }
            handle.localRotation = goal;
        }
    }
}
