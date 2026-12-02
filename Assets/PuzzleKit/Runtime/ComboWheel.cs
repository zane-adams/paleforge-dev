// PuzzleKit — ComboWheel.cs: One digit wheel; using it opens the big on-screen number lock. Used by the Puzzle
//   Test Room.

using System.Collections;
using UnityEngine;

namespace PuzzleKit
{
    /// <summary>
    /// One digit wheel (0-9), rotating on its local X. Using it opens the on-screen number lock
    /// (or, with the lock's useScreenUI off, turns it one step).
    /// </summary>
    public class ComboWheel : Interactable
    {
        [Range(0, 9)] public int startValue;
        public float turnSpeed = 14f;
        public AudioClip tickSound;
        [HideInInspector] public ComboLockPuzzle lockPuzzle;

        public int Value { get; private set; }
        Quaternion baseRot;

        protected override Transform ArrowHost
        {
            get
            {
                var l = lockPuzzle ? lockPuzzle : GetComponentInParent<ComboLockPuzzle>();
                return l ? l.transform : transform;
            }
        }

        protected override void Awake()
        {
            base.Awake();
            icon = IconType.Use;
            maxDistance = 1.8f;
            baseRot = transform.localRotation;
            Value = startValue;
            transform.localRotation = Target();
        }

        bool ScreenUI => lockPuzzle && lockPuzzle.useScreenUI;

        public override string GetPrompt(PlayerInteractor p) => ScreenUI ? "Use number lock" : "Turn (" + Value + ")";
        public override bool CanInteract(PlayerInteractor p) => base.CanInteract(p) && (!lockPuzzle || !lockPuzzle.IsSolved);

        public override void Interact(PlayerInteractor player)
        {
            if (lockPuzzle && !lockPuzzle.CheckReady()) return;
            if (ScreenUI) ComboScreenUI.Open(lockPuzzle);
            else Step(1);
            base.Interact(player);
        }

        public void Step(int delta) => SetValue((Value + delta + 10) % 10);

        public void SetValue(int v)
        {
            v = Mathf.Clamp(v, 0, 9);
            if (v == Value) return;
            Value = v;
            PuzzleAudio.Play(tickSound, "tick", transform.position);
            StopAllCoroutines();
            if (isActiveAndEnabled) StartCoroutine(Turn()); else transform.localRotation = Target();
            if (lockPuzzle) lockPuzzle.Check();
        }

        Quaternion Target() => baseRot * Quaternion.Euler(Value * 36f, 0, 0);

        IEnumerator Turn()
        {
            var goal = Target();
            while (Quaternion.Angle(transform.localRotation, goal) > 0.5f)
            {
                transform.localRotation = Quaternion.Slerp(transform.localRotation, goal, Time.unscaledDeltaTime * turnSpeed);
                yield return null;
            }
            transform.localRotation = goal;
        }
    }
}
