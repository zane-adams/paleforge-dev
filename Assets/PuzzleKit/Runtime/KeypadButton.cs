// PuzzleKit — KeypadButton.cs: One key of a keypad; using it opens the big on-screen keypad. Used by the Puzzle
//   Test Room.

using System.Collections;
using UnityEngine;

namespace PuzzleKit
{
    /// <summary>One key on a keypad. Use 0-9, C (clear) or E (enter). Give it a small BoxCollider.</summary>
    public class KeypadButton : Interactable
    {
        public char key = '1';
        public KeypadPuzzle keypad;
        public float pressDepth = 0.004f;

        Vector3 restPos;

        protected override Transform ArrowHost => keypad ? keypad.transform : transform;

        protected override void Awake()
        {
            base.Awake();
            icon = IconType.Interact;
            maxDistance = 1.5f;
            if (!keypad) keypad = GetComponentInParent<KeypadPuzzle>();
            restPos = transform.localPosition;
        }

        public override string GetPrompt(PlayerInteractor p)
        {
            if (!keypad.Powered) return "No power";
            if (keypad.useScreenUI) return "Use keypad";
            return key == 'C' ? "Clear" : key == 'E' ? "Enter" : key.ToString();
        }

        public override bool CanInteract(PlayerInteractor p) => base.CanInteract(p) && keypad && !keypad.IsSolved;

        public override void Interact(PlayerInteractor player)
        {
            if (!keypad.Powered)
            {
                PuzzleAudio.Play(null, "click", transform.position);
                PuzzleMessages.Show("The keypad is dead. It needs power.");
                return;
            }
            if (!keypad.CheckReady()) return;
            if (keypad.useScreenUI)
            {
                KeypadScreenUI.Open(keypad);
                base.Interact(player);
                return;
            }
            keypad.Press(key);
            StopAllCoroutines();
            StartCoroutine(PressAnim());
            base.Interact(player);
        }

        IEnumerator PressAnim()
        {
            transform.localPosition = restPos + Vector3.forward * pressDepth;
            yield return new WaitForSeconds(0.08f);
            transform.localPosition = restPos;
        }
    }
}
