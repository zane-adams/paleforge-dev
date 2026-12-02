// PuzzleKit — RotateTile.cs: One tile that turns 90 degrees per use. Used by the Puzzle Test Room.

using System.Collections;
using UnityEngine;

namespace PuzzleKit
{
    /// <summary>A tile that turns 90° clockwise (as seen from the front) each time it's used.</summary>
    public class RotateTile : Interactable
    {
        [Range(0, 3)] public int startState;
        public float turnSpeed = 12f;
        public AudioClip turnSound;
        [HideInInspector] public RotationPuzzle puzzle;

        public int State { get; private set; }
        Quaternion baseRot;

        protected override void Awake()
        {
            base.Awake();
            icon = IconType.Use;
            prompt = "Turn";
            baseRot = transform.localRotation;
            State = startState;
            transform.localRotation = Target();
        }

        public override bool CanInteract(PlayerInteractor p) => base.CanInteract(p) && (!puzzle || !puzzle.IsSolved);

        public override void Interact(PlayerInteractor player)
        {
            State = (State + 1) % 4;
            PuzzleAudio.Play(turnSound, "slide", transform.position, 0.8f);
            StopAllCoroutines();
            StartCoroutine(Turn());
            base.Interact(player);
            if (puzzle) puzzle.Check();
        }

        Quaternion Target() => baseRot * Quaternion.Euler(0, 0, State * 90f);

        IEnumerator Turn()
        {
            var goal = Target();
            while (Quaternion.Angle(transform.localRotation, goal) > 0.5f)
            {
                transform.localRotation = Quaternion.Slerp(transform.localRotation, goal, Time.deltaTime * turnSpeed);
                yield return null;
            }
            transform.localRotation = goal;
        }
    }
}
