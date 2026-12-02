// PuzzleKit — CallButton.cs: One nurse call button; its lamp stays lit for a while.

using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace PuzzleKit
{
    /// <summary>One nurse call button (step 16): its lamp stays lit for a while after pressing.</summary>
    public class CallButton : Interactable
    {
        public Renderer lamp;
        public Light lampLight;
        [HideInInspector] public CallButtonPuzzle puzzle;
        public float LitUntil { get; private set; } = -1f;
        public bool IsLit => puzzle && (puzzle.IsSolved || Time.time < LitUntil);
        MaterialPropertyBlock mpb;

        protected override bool ArrowByDefault => true;

        protected override void Awake()
        {
            base.Awake();
            icon = IconType.Interact;
            prompt = "Press call button";
        }

        public override bool CanInteract(PlayerInteractor p) => base.CanInteract(p) && puzzle && !puzzle.IsSolved;

        public override void Interact(PlayerInteractor player)
        {
            LitUntil = Time.time + puzzle.litSeconds;
            PuzzleAudio.Play(null, "beep", transform.position);
            base.Interact(player);
            puzzle.ButtonPressed();
        }

        void Update()
        {
            bool on = IsLit;
            bool blink = on && !puzzle.IsSolved && LitUntil - Time.time < 10f && Mathf.Repeat(Time.time * 3f, 1f) < 0.5f;
            var c = on && !blink ? new Color(1f, 0.75f, 0.2f) : new Color(0.2f, 0.12f, 0.05f);
            if (lamp)
            {
                mpb ??= new MaterialPropertyBlock();
                lamp.GetPropertyBlock(mpb);
                mpb.SetColor("_BaseColor", c); mpb.SetColor("_Color", c);
                mpb.SetColor("_EmissionColor", on ? c * 2f : Color.black);
                lamp.SetPropertyBlock(mpb);
            }
            if (lampLight) lampLight.enabled = on && !blink;
        }
    }
}
