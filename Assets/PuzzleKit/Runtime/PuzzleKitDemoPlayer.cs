// PuzzleKit — PuzzleKitDemoPlayer.cs: PuzzleKit's own WASD test player. Only used when the game's Player prefab
//   isn't in the scene.

using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace PuzzleKit
{
    /// <summary>Minimal first-person controller for the demo scene. WASD + mouse, Esc frees the cursor.</summary>
    [RequireComponent(typeof(CharacterController))]
    public class PuzzleKitDemoPlayer : MonoBehaviour
    {
        public Transform cameraPivot;
        public float moveSpeed = 2.2f, lookSensitivity = 0.12f, gravity = -15f;

        CharacterController cc;
        float pitch, yVel;
        static float frozenUntil;
        /// <summary>Stops the player moving for a moment (grabs, cutscenes).</summary>
        public static void Freeze(float seconds) => frozenUntil = Mathf.Max(frozenUntil, Time.time + seconds);
        public static void Unfreeze() => frozenUntil = 0f;

        void Start()
        {
            cc = GetComponent<CharacterController>();
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        void Update()
        {
            Vector2 move = Vector2.zero, look = Vector2.zero;
            bool esc = false, click = false;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current; var m = Mouse.current;
            if (kb != null)
            {
                move.x = (kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0);
                move.y = (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0);
                esc = kb.escapeKey.wasPressedThisFrame;
            }
            if (m != null) { look = m.delta.ReadValue() * lookSensitivity; click = m.leftButton.wasPressedThisFrame; }
#else
            move = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            look = new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * lookSensitivity * 20f;
            esc = Input.GetKeyDown(KeyCode.Escape); click = Input.GetMouseButtonDown(0);
#endif
            bool panel = PuzzleModal.IsOpen || PuzzleModal.JustClosed;
            if (esc && !panel && !InspectNote.IsOpen) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
            if (click && !panel && Cursor.lockState != CursorLockMode.Locked) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; }

            if (PuzzleModal.AnyOpen || frozenUntil > Time.time) { look = Vector2.zero; move = Vector2.zero; }

            if (Cursor.lockState == CursorLockMode.Locked && !PuzzleModal.AnyOpen)
            {
                transform.Rotate(0, look.x, 0);
                pitch = Mathf.Clamp(pitch - look.y, -80f, 80f);
                if (cameraPivot) cameraPivot.localRotation = Quaternion.Euler(pitch, 0, 0);
            }

            Vector3 dir = transform.right * move.x + transform.forward * move.y;
            if (dir.sqrMagnitude > 1) dir.Normalize();
            yVel = cc.isGrounded ? -1f : yVel + gravity * Time.deltaTime;
            cc.Move((dir * moveSpeed + Vector3.up * yVel) * Time.deltaTime);
        }

        void OnGUI()
        {
            // Tiny crosshair so you know where the look ray points.
            float x = Screen.width / 2f, y = Screen.height / 2f;
            GUI.color = new Color(1, 1, 1, 0.6f);
            GUI.DrawTexture(new Rect(x - 1, y - 1, 2, 2), Texture2D.whiteTexture);
        }
    }
}
