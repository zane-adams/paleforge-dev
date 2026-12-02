// PuzzleKit — PowerPanelPuzzle.cs: Puzzle (Asylum wing): generator panel that can only run 3 of 4 circuits.

using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using TMPro;

namespace PuzzleKit
{
    /// <summary>
    /// Generator power panel (Asylum Zero step 12): only 'capacity' circuits can run at once.
    /// Using the panel opens it on screen; click a circuit (or press its number) to switch it.
    /// Hook each circuit's onOn/onOff to doors (HingeOpener.Open/Close), seals, lights, etc.
    /// </summary>
    public class PowerPanelPuzzle : Interactable
    {
        [Serializable]
        public class Circuit
        {
            public string name = "Circuit";
            public bool on;
            [Tooltip("Can't be switched by the player (e.g. containment interlock).")]
            public bool locked;
            public string lockedReason = "Interlocked.";
            public UnityEvent onOn, onOff;
        }

        public string panelName = "GENERATOR";
        public int capacity = 3;
        public Circuit[] circuits;

        public int Load { get { int n = 0; foreach (var c in circuits) if (c.on) n++; return n; } }

        protected override bool ArrowByDefault => true;

        protected override void Awake()
        {
            base.Awake();
            icon = IconType.Use;
            prompt = "Use power panel";
        }

        void Start()
        {
            // Push the starting state out so doors/seals match it.
            foreach (var c in circuits) (c.on ? c.onOn : c.onOff)?.Invoke();
        }

        public override void Interact(PlayerInteractor player)
        {
            PowerPanelScreenUI.Open(this);
            base.Interact(player);
        }

        /// <summary>Returns an error message, or null if the switch worked.</summary>
        public string Toggle(int i)
        {
            var c = circuits[i];
            if (c.locked) { PuzzleAudio.Play(null, "error", transform.position); return c.lockedReason; }
            if (!c.on && Load >= capacity)
            {
                PuzzleAudio.Play(null, "error", transform.position);
                return $"OVERLOAD. Only {capacity} circuits can run. Switch one off first.";
            }
            c.on = !c.on;
            PuzzleAudio.Play(null, c.on ? "power_on" : "click", transform.position, 0.7f);
            (c.on ? c.onOn : c.onOff)?.Invoke();
            return null;
        }
    }
}
