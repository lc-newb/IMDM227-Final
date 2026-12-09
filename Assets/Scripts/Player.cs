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

    [Header("Thrust launch")] // NEW
    // How fast the horizontal launch fades, in units/sec per second. Higher = shorter glide.
    [SerializeField, Min(0f)] private float launchDrag = 15f; // NEW

    private CharacterController controller;
    private float verticalVelocity;
    private Vector3 launchVelocity; //   persistent horizontal launch, decays over time

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
    }

    private void OnEnable()
    {
        verticalVelocity = 0f;
        launchVelocity = Vector3.zero; // NEW
    }

    //   called by SwordController when a thrust starts
    public void LaunchFromThrust(Transform aim, float speed)
    {
        Vector3 launch = aim.forward * speed; // full aim direction, including up/down

        // Horizontal part persists in launchVelocity and fades via drag.
        launchVelocity = new Vector3(launch.x, 0f, launch.z);
        // Vertical part overwrites verticalVelocity so gravity acts on it naturally.
        // This also overrides the grounded -2f stick, so an upward thrust lifts off.
        verticalVelocity = launch.y;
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

        //   add the launch on top of walking, then fade it out
        velocity += launchVelocity;
        launchVelocity = Vector3.MoveTowards(launchVelocity, Vector3.zero, launchDrag * Time.deltaTime);

        // A small downward speed keeps the controller in contact with the ground.
        if (controller.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -2f;

        // Convert the desired height into an upward speed. Only jump from the ground.
        if (jumpPressed && controller.isGrounded && gravity < 0f && jumpHeight > 0f)
            verticalVelocity = Mathf.Sqrt(-2f * gravity * jumpHeight);

        verticalVelocity += gravity * Time.deltaTime;
        velocity.y = verticalVelocity;
        // Move expects a distance, so convert speed per second to this frame's distance.
        CollisionFlags collisions = controller.Move(velocity * Time.deltaTime);
        // CollisionFlags can contain several hits; check the ceiling flag and stop rising.
        if ((collisions & CollisionFlags.Above) != 0 && verticalVelocity > 0f)
            verticalVelocity = 0f;

        //   hitting a wall cancels the stored launch so it doesn't keep pushing into it
        if ((collisions & CollisionFlags.Sides) != 0)
            launchVelocity = Vector3.zero;
    }
}