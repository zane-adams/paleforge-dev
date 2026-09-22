using UnityEngine;

// Put on the Player. Walking or running into a closed Door kicks it open in the direction you're facing.
// Moving slower than Kick Speed (crouching, easing forward) doesn't kick: the Door creeps open
// at exactly your pace instead.
[RequireComponent(typeof(CharacterController))]
public class PlayerDoorPusher : MonoBehaviour
{
    [Tooltip("At or above this speed you kick the door open. Below it you creep it open slowly.")]
    public float kickSpeed = 2.2f;
    [Tooltip("Your speed that gives a normal push. Faster = harder swing.")]
    public float normalSpeed = 3f;

    private PlayerMotor motor;
    private CharacterController controller;

    void Awake()
    {
        motor = GetComponent<PlayerMotor>();
        controller = GetComponent<CharacterController>();
    }

    // Unity calls this when CharacterController.Move bumps into a collider.
    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        Door door = hit.collider.GetComponentInParent<Door>();
        if (!door || door.IsOpen) return;

        float speed = motor ? motor.currentSpeed : new Vector3(controller.velocity.x, 0f, controller.velocity.z).magnitude;
        if (speed < kickSpeed) return; // slow: let the Door creep open with you

        float strength = Mathf.Clamp(speed / Mathf.Max(normalSpeed, 0.1f), 0.6f, 1.5f);
        door.Open(transform.forward, strength); // swings away along where you're facing
    }
}