using UnityEngine;
using UnityEngine.InputSystem;

// Run after PlayerCam so movement uses this frame's horizontal facing direction.
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(CharacterController))]
[DisallowMultipleComponent]
public class Player : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField, Min(0f)] private float moveSpeed = 8f;
    [SerializeField] private float gravity = -20f;
    [SerializeField, Min(0f)] private float jumpHeight = 1.5f;

    [Header("Sword thrust movement")]
    // Horizontal launch speed loses this many units per second until normal movement resumes.
    // Vertical launch speed uses the existing gravity instead, so looking up creates an arc.
    [SerializeField, Min(0.01f)] private float thrustDeceleration = 40f;

    private CharacterController controller;
    private float verticalVelocity;
    private Vector3 thrustVelocity;
    private Transform pendingThrustAim;
    private float pendingThrustSpeed;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
    }

    private void OnEnable()
    {
        verticalVelocity = 0f;
        thrustVelocity = Vector3.zero;
        pendingThrustAim = null;
    }

    // SwordController runs before mouse look. Queue the launch so Update can read the
    // camera's direction AFTER PlayerCam applies this frame's mouse movement.
    public void LaunchFromThrust(Transform aim, float speed)
    {
        if (!isActiveAndEnabled || controller == null || !controller.enabled || aim == null)
            return;

        pendingThrustAim = aim;
        pendingThrustSpeed = Mathf.Max(0f, speed);
    }

    private void Update()
    {
        if (!controller.enabled || Time.deltaTime <= 0f)
            return;

        Vector2 input = Vector2.zero;
        bool jumpPressed = false;
        Keyboard keyboard = Keyboard.current;
        // Match mouse look: Escape releases controls and clicking resumes them.
        if (keyboard != null && Application.isFocused &&
            Cursor.lockState == CursorLockMode.Locked && !keyboard.escapeKey.wasPressedThisFrame)
        {
            // Each axis is -1, 0, or 1; pressing opposite keys cancels them out.
            input.x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
            input.y = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
            jumpPressed = keyboard.spaceKey.wasPressedThisFrame;
        }

        // Clamp diagonals so W+D moves at the same speed as W alone.
        input = Vector2.ClampMagnitude(input, 1f);
        // Use the player's facing direction so W moves forward even after turning.
        Vector3 velocity = (transform.right * input.x + transform.forward * input.y) * moveSpeed;

        // A small downward speed keeps the controller in contact with the ground.
        if (controller.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -2f;

        // Convert the desired height into an upward speed. Only jump from the ground.
        if (jumpPressed && controller.isGrounded && gravity < 0f && jumpHeight > 0f)
            verticalVelocity = Mathf.Sqrt(-2f * gravity * jumpHeight);

        if (pendingThrustAim != null)
        {
            // Camera forward includes pitch: looking up/down changes the launch height.
            // Replace the previous launch rather than stacking unlimited thrust speed.
            Vector3 launch = pendingThrustAim.forward * pendingThrustSpeed;
            thrustVelocity = new Vector3(launch.x, 0f, launch.z);
            verticalVelocity = launch.y;
            pendingThrustAim = null;
        }

        verticalVelocity += gravity * Time.deltaTime;
        // Combine the boost with walking, then perform ONE collision-aware controller move.
        velocity += thrustVelocity;
        velocity.y = verticalVelocity;
        // Move expects a distance, so convert speed per second to this frame's distance.
        CollisionFlags collisions = controller.Move(velocity * Time.deltaTime);
        // CollisionFlags can contain several hits; check the ceiling flag and stop rising.
        if ((collisions & CollisionFlags.Above) != 0 && verticalVelocity > 0f)
            verticalVelocity = 0f;
        // Stop downward launch speed on landing and horizontal boost when hitting a wall.
        if ((collisions & CollisionFlags.Below) != 0 && verticalVelocity < 0f)
            verticalVelocity = -2f;
        if ((collisions & CollisionFlags.Sides) != 0)
            thrustVelocity = Vector3.zero;
        // Decay the boost smoothly; turning the camera later does not steer its direction.
        thrustVelocity = Vector3.MoveTowards(thrustVelocity, Vector3.zero,
            thrustDeceleration * Time.deltaTime);
    }
}
