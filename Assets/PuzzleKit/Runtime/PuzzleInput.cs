// PuzzleKit — PuzzleInput.cs: Reads keys/buttons for PuzzleKit's own screens (numbers, Enter, Esc, arrows) with
//   the Input System. Used by the Puzzle Test Room.

using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PuzzleKit
{
    /// <summary>Reads PuzzleKit controls from whichever input backend is active (new Input System or old Input Manager).</summary>
    public static class PuzzleInput
    {
        /// <summary>E / left mouse / gamepad South.</summary>
        public static bool InteractPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; var mouse = Mouse.current; var pad = Gamepad.current;
            return (kb != null && kb.eKey.wasPressedThisFrame)
                || (mouse != null && mouse.leftButton.wasPressedThisFrame)
                || (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame));
#else
            return Input.GetKeyDown(KeyCode.E) || Input.GetMouseButtonDown(0);
#endif
        }

        /// <summary>G / gamepad East.</summary>
        public static bool DropPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; var pad = Gamepad.current;
            return (kb != null && kb.gKey.wasPressedThisFrame) || (pad != null && pad.buttonEast.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.G);
#endif
        }

        /// <summary>F / gamepad North.</summary>
        public static bool FlashlightPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; var pad = Gamepad.current;
            return (kb != null && kb.fKey.wasPressedThisFrame) || (pad != null && pad.buttonNorth.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.F);
#endif
        }

        /// <summary>Returns 0-9 if a number key (top row or numpad) was pressed this frame, otherwise -1.</summary>
        public static int DigitPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb == null) return -1;
            if (kb.digit0Key.wasPressedThisFrame || kb.numpad0Key.wasPressedThisFrame) return 0;
            for (int i = 1; i <= 9; i++)
                if (kb[(Key)((int)Key.Digit1 + i - 1)].wasPressedThisFrame || kb[(Key)((int)Key.Numpad0 + i)].wasPressedThisFrame)
                    return i;
            return -1;
#else
            for (int i = 0; i <= 9; i++)
                if (Input.GetKeyDown(KeyCode.Alpha0 + i) || Input.GetKeyDown(KeyCode.Keypad0 + i)) return i;
            return -1;
#endif
        }

        public static bool EnterPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            return kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
#endif
        }

        public static bool BackspacePressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            return kb != null && (kb.backspaceKey.wasPressedThisFrame || kb.deleteKey.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Backspace) || Input.GetKeyDown(KeyCode.Delete);
#endif
        }

        /// <summary>Esc / right mouse / gamepad East — closes on-screen panels.</summary>
        public static bool CancelPressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; var mouse = Mouse.current; var pad = Gamepad.current;
            return (kb != null && kb.escapeKey.wasPressedThisFrame)
                || (mouse != null && mouse.rightButton.wasPressedThisFrame)
                || (pad != null && pad.buttonEast.wasPressedThisFrame);
#else
            return Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(1);
#endif
        }

        /// <summary>Arrow keys / WASD / d-pad, as a step this frame (-1, 0 or 1 on each axis).</summary>
        public static Vector2Int NavPressed()
        {
            int x = 0, y = 0;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; var pad = Gamepad.current;
            if (kb != null)
            {
                if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) x--;
                if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) x++;
                if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) y++;
                if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) y--;
            }
            if (pad != null)
            {
                if (pad.dpad.left.wasPressedThisFrame) x--;
                if (pad.dpad.right.wasPressedThisFrame) x++;
                if (pad.dpad.up.wasPressedThisFrame) y++;
                if (pad.dpad.down.wasPressedThisFrame) y--;
            }
#else
            if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) x--;
            if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) x++;
            if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) y++;
            if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) y--;
#endif
            return new Vector2Int(x, y);
        }
    }
}
