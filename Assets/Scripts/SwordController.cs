using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

// Animates the sword by moving its grip pivot; no Animator or animation clips are needed.
// Attach this component to the camera and assign its child SwordPivot in the Inspector.
// Thrust also launches the player through Player's CharacterController; hits are not detected yet.
// Right click thrusts; left click always slashes horizontally from right to left.
// Run before PlayerCam so a click that captures the cursor cannot also start an attack.
[DefaultExecutionOrder(-100)]
// Prevent two copies of this controller from trying to animate the same sword.
[DisallowMultipleComponent]
public class SwordController : MonoBehaviour
{
    [Header("Sword (pivot at the grip, blade along local +Y)")]
    // Moving/rotating this Transform moves all of the sword pieces together.
    [SerializeField] private Transform swordPivot;
    // Positions are relative to the camera: +X is right, +Y is up, and +Z is forward.
    // Euler values are rotations in degrees. These two settings define the resting pose.
    [SerializeField] private Vector3 restPosition = new Vector3(0.34f, -0.24f, 0.65f);
    [SerializeField] private Vector3 restEuler = new Vector3(20f, -15f, -20f);
    // The thrust moves the grip toward the screen center and points the blade forward.
    [SerializeField] private Vector3 thrustPosition = new Vector3(0.12f, -0.12f, 0.85f);
    [SerializeField] private Vector3 thrustEuler = new Vector3(80f, 0f, 0f);

    [Header("Attack timing (seconds)")]
    // SerializeField makes these private settings editable in Unity's Inspector.
    // Min keeps Inspector values positive so each animation phase has a duration.
    [SerializeField, Min(0.01f)] private float thrustDuration = 0.15f;
    // Prepare the blade on the right side before the horizontal slash.
    [SerializeField, Min(0.01f)] private float windupDuration = 0.08f;
    [SerializeField, Min(0.01f)] private float swingDuration = 0.2f;
    // Time to return to rest after a right-click thrust.
    // Preserve the previous shared recovery value when Unity loads older components.
    [FormerlySerializedAs("recoveryDuration")]
    [SerializeField, Min(0.01f)] private float thrustRecoveryDuration = 0.25f;
    // Independent return time after a left-click horizontal slash.
    [SerializeField, Min(0.01f)] private float slashRecoveryDuration = 0.25f;

    [Header("Attack cooldowns (seconds between starts)")]
    // Recovery controls the animation. Cooldown separately limits how often each attack starts.
    // Each attack has its own timer, so slash can be used while thrust is cooling down
    // once the current animation finishes. Thrust has the longer default wait.
    [SerializeField, Min(0f)] private float thrustCooldown = 1.5f;
    [SerializeField, Min(0f)] private float slashCooldown = 0.6f;

    [Header("Thrust propulsion")]
    // The player component lives on the camera's parent in the Player prefab.
    [SerializeField] private Player player;
    // Initial launch speed in world units per second, along the camera's full forward direction.
    [SerializeField, Min(0f)] private float thrustLaunchSpeed = 20f;

    [Header("Horizontal slash")]
    // The swing starts this far to one side and ends this far to the other.
    // For example, 60 degrees produces a total sweep of 120 degrees.
    [SerializeField, Range(10f, 80f)] private float swingAngle = 60f;

    // Thrust: Idle -> Thrust -> ThrustRecover -> Idle.
    // Slash: Idle -> Windup -> Swing -> SlashRecover -> Idle. Mouse movement only aims the camera.
    private enum AttackState { Idle, Thrust, Windup, Swing, ThrustRecover, SlashRecover }
    private AttackState state;
    // Seconds spent in the current phase; reset every time the state changes.
    private float elapsed;
    // Snapshot of the pivot when a phase begins, used as the animation's starting pose.
    private Vector3 startPosition;
    private Quaternion startRotation;
    // Fixed slash endpoints; quaternions represent 3D rotations.
    private Quaternion swingStart;
    private Quaternion swingEnd;
    // Becomes true once both buttons are released so a cursor-capture click cannot attack.
    private bool inputReady;
    // Absolute game-time deadlines. Cancelling an animation does not clear its cooldown.
    private float nextThrustTime;
    private float nextSlashTime;

    private void Awake()
    {
        // Also support player copies where the Inspector reference has not been assigned.
        if (player == null)
            player = GetComponentInParent<Player>();
    }

    private void OnEnable()
    {
        // Start in a predictable pose whenever Play starts or this component is enabled.
        ResetAttack();
    }

    private void Update()
    {
        // Allow an unassigned component to sit safely until a pivot is connected.
        if (swordPivot == null)
            return;

        Mouse mouse = Mouse.current;
        bool escapePressed = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        // Cancel immediately when leaving the game or releasing the cursor.
        // Check Escape directly because this Update runs before PlayerCam unlocks it.
        if (mouse == null || !Application.isFocused || Cursor.lockState != CursorLockMode.Locked || escapePressed)
        {
            ResetAttack();
            return;
        }

        // A click that recaptures the cursor must not also attack. Release both buttons first.
        if (!inputReady)
        {
            inputReady = !mouse.leftButton.isPressed && !mouse.rightButton.isPressed;
            return;
        }

        // Do not start or advance an attack while scaled game time is paused.
        if (Time.deltaTime <= 0f)
            return;

        if (state == AttackState.Idle)
        {
            // React once per click, rather than repeating while the button is held.
            // Clicks during an existing attack are ignored until recovery finishes.
            if (mouse.leftButton.wasPressedThisFrame && Time.time >= nextSlashTime)
            {
                nextSlashTime = Time.time + slashCooldown;
                BeginSlash();
            }
            // An available slash takes priority if both buttons are pressed on the same frame.
            else if (mouse.rightButton.wasPressedThisFrame && Time.time >= nextThrustTime)
            {
                nextThrustTime = Time.time + thrustCooldown;
                BeginState(AttackState.Thrust);
                // Launch once when the thrust starts, not every animation frame.
                // Player reads this camera's updated aim later in the same frame.
                if (player != null)
                    player.LaunchFromThrust(transform, thrustLaunchSpeed);
            }
            return;
        }

        elapsed += Time.deltaTime;
        switch (state)
        {
            case AttackState.Thrust:
                // Extend the sword and rotate the blade toward the camera's forward axis.
                AnimatePose(thrustPosition, Quaternion.Euler(thrustEuler), thrustDuration);
                if (elapsed >= thrustDuration)
                    BeginState(AttackState.ThrustRecover);
                break;
            case AttackState.Windup:
                // Move the grip into the attack position and prepare the blade on the right.
                AnimatePose(thrustPosition, swingStart, windupDuration);
                if (elapsed >= windupDuration)
                    BeginState(AttackState.Swing);
                break;
            case AttackState.Swing:
                // Sweep right to left around the camera's vertical axis, regardless of mouse movement.
                AnimatePose(thrustPosition, swingEnd, swingDuration);
                if (elapsed >= swingDuration)
                    BeginState(AttackState.SlashRecover);
                break;
            case AttackState.ThrustRecover:
            case AttackState.SlashRecover:
                // Both recoveries return to the same pose, using their own Inspector duration.
                float duration = state == AttackState.ThrustRecover
                    ? thrustRecoveryDuration : slashRecoveryDuration;
                AnimatePose(restPosition, Quaternion.Euler(restEuler), duration);
                if (elapsed >= duration)
                    BeginState(AttackState.Idle);
                break;
        }
    }

    private void BeginSlash()
    {
        // Turn the blade's local +Y axis forward so the slash lies in a horizontal plane.
        Quaternion forwardPose = Quaternion.Euler(90f, 0f, 0f);
        // Positive yaw places the blade on the right; negative yaw finishes on the left.
        // These are camera-local rotations, so the slash follows where the player is aiming.
        swingStart = Quaternion.AngleAxis(swingAngle, Vector3.up) * forwardPose;
        swingEnd = Quaternion.AngleAxis(-swingAngle, Vector3.up) * forwardPose;
        BeginState(AttackState.Windup);
    }

    private void BeginState(AttackState next)
    {
        state = next;
        elapsed = 0f;
        // Start from the actual current pose so transitions do not snap between phases.
        startPosition = swordPivot.localPosition;
        startRotation = swordPivot.localRotation;
    }

    private void AnimatePose(Vector3 position, Quaternion rotation, float duration)
    {
        // Convert elapsed seconds to progress from 0 (start) to 1 (finished).
        // Max also protects against zero durations assigned outside the Inspector.
        float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
        // Smoothstep easing starts slowly, speeds up, then slows down at the target.
        t = t * t * (3f - 2f * t);
        // Lerp blends positions; Slerp blends rotations along a smooth rotational arc.
        // Local coordinates keep the sword attached to the camera as the player looks around.
        swordPivot.SetLocalPositionAndRotation(
            Vector3.Lerp(startPosition, position, t),
            Quaternion.Slerp(startRotation, rotation, t));
    }

    private void ResetAttack()
    {
        // Cancel the current attack and require both buttons to be released before attacking.
        state = AttackState.Idle;
        elapsed = 0f;
        inputReady = false;
        if (swordPivot != null)
            // Cancellation resets immediately instead of playing the recovery animation.
            swordPivot.SetLocalPositionAndRotation(restPosition, Quaternion.Euler(restEuler));
    }

    private void OnDisable()
    {
        // Do not leave the sword frozen halfway through an attack when disabled.
        ResetAttack();
    }
}
