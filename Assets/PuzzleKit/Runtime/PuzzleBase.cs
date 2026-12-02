// PuzzleKit — PuzzleBase.cs: Base class for every puzzle: solved/failed state, On Solved / On Failed events,
//   sounds, on-screen messages, status light, and 'requires' (puzzles that must be solved first). Used by the
//   Puzzle Test Room.

using System.Collections;
using UnityEngine;
using UnityEngine.Events;

namespace PuzzleKit
{
    /// <summary>Shared solved/failed handling, sounds, messages and events for every puzzle.</summary>
    public abstract class PuzzleBase : MonoBehaviour
    {
        public string puzzleName = "Puzzle";
        [Tooltip("Shown on screen when solved, e.g. 'The cabinet unlocked.'")]
        public string solvedMessage = "";
        [Tooltip("Shown on screen on a wrong attempt. Leave empty for none.")]
        public string failMessage = "";
        [Tooltip("Leave empty to use the built-in PuzzleKit sounds.")]
        public AudioClip solvedSound, failSound;
        [Tooltip("Optional light/renderer that turns green when solved and flashes red on a wrong attempt.")]
        public Renderer statusLight;
        public Color idleColor = new Color(0.5f, 0.05f, 0.03f), solvedColor = new Color(0.1f, 0.8f, 0.2f), failColor = Color.red;

        [Tooltip("Puzzles that must be solved before this one works (e.g. breaker switches need the fuse first).")]
        public PuzzleBase[] requires;
        public string notReadyMessage = "";

        public UnityEvent onSolved, onFailed;
        public bool IsSolved { get; private set; }

        public bool IsReady
        {
            get
            {
                if (requires != null) foreach (var r in requires) if (r && !r.IsSolved) return false;
                return true;
            }
        }

        /// <summary>Shows notReadyMessage and returns false if a required puzzle isn't solved yet.</summary>
        public bool CheckReady()
        {
            if (IsReady) return true;
            PuzzleAudio.Play(null, "click", transform.position);
            PuzzleMessages.Show(string.IsNullOrEmpty(notReadyMessage) ? "Nothing happens." : notReadyMessage);
            return false;
        }

        MaterialPropertyBlock mpb;

        protected virtual string DefaultFailSound => "error";

        protected virtual void Start() => SetLight(idleColor);

        protected void Solve()
        {
            if (IsSolved) return;
            IsSolved = true;
            SetLight(solvedColor);
            PuzzleAudio.Play(solvedSound, "solved", transform.position);
            PuzzleMessages.Show(solvedMessage);
            OnSolved();
            onSolved?.Invoke();
        }

        protected void Fail()
        {
            PuzzleAudio.Play(failSound, DefaultFailSound, transform.position);
            PuzzleMessages.Show(failMessage, 2f);
            onFailed?.Invoke();
            if (statusLight && isActiveAndEnabled) StartCoroutine(FlashFail());
        }

        protected virtual void OnSolved() { }

        IEnumerator FlashFail()
        {
            for (int i = 0; i < 3; i++)
            {
                SetLight(failColor); yield return new WaitForSeconds(0.12f);
                SetLight(IsSolved ? solvedColor : idleColor); yield return new WaitForSeconds(0.12f);
            }
        }

        protected void SetLight(Color c)
        {
            if (!statusLight) return;
            mpb ??= new MaterialPropertyBlock();
            statusLight.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", c);  // URP
            mpb.SetColor("_Color", c);      // Built-in
            mpb.SetColor("_EmissionColor", c * 1.5f);
            statusLight.SetPropertyBlock(mpb);
        }
    }
}
