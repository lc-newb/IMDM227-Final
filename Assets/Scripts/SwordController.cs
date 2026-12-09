using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using TMPro;


// Animates the sword by moving its grip pivot; no Animator or animation clips are needed.
// Attach this component to the camera and assign its child SwordPivot in the Inspector.
// Thrust also launches the player through Player's CharacterController.
// Right click thrusts; left click always slashes horizontally from right to left.
// Run before PlayerCam so a click that captures the cursor cannot also start an attack.
[DefaultExecutionOrder(-100)]
// Prevent two copies of this controller from trying to animate the same sword.
[DisallowMultipleComponent]
public class SwordController : MonoBehaviour
{
    [Header("Sword (pivot at the grip, blade along local +Y)")]
    [SerializeField] private Transform swordPivot;
    // Positions are relative to the camera: +X is right, +Y is up, and +Z is forward.
    [SerializeField] private Vector3 restPosition = new Vector3(0.34f, -0.24f, 0.65f);
    [SerializeField] private Vector3 restEuler = new Vector3(20f, -15f, -20f);
    // The thrust moves the grip toward the screen center and points the blade forward.
    [SerializeField] private Vector3 thrustPosition = new Vector3(0.12f, -0.12f, 0.85f);
    [SerializeField] private Vector3 thrustEuler = new Vector3(80f, 0f, 0f);


    [Header("Attack timing (seconds)")]
    [SerializeField, Min(0.01f)] private float thrustDuration = 0.15f;
    [SerializeField, Min(0.01f)] private float windupDuration = 0.08f;
    [SerializeField, Min(0.01f)] private float swingDuration = 0.2f;
    [FormerlySerializedAs("recoveryDuration")]
    [SerializeField, Min(0.01f)] private float thrustRecoveryDuration = 0.25f;
    [SerializeField, Min(0.01f)] private float slashRecoveryDuration = 0.25f;


    [Header("Attack cooldowns (seconds between starts)")]
    [SerializeField, Min(0f)] private float thrustCooldown = 1.5f;
    [SerializeField, Min(0f)] private float slashCooldown = 0.6f;


    [Header("Thrust propulsion")]
    [SerializeField] private Player player;
    [SerializeField, Min(0f)] private float thrustLaunchSpeed = 20f;


    [Header("Horizontal slash")]
    [SerializeField, Range(10f, 80f)] private float swingAngle = 60f;


    [Header("Damage")]
    [SerializeField] private string enemyTag = "AI";
    [SerializeField, Min(0f)] private float thrustDamage = 25f;
    [SerializeField, Min(0f)] private float slashDamage = 15f;
    // Blade reach measured from the grip pivot along local +Y; match your sword mesh.
    [SerializeField, Min(0.1f)] private float bladeLength = 1f;
    [SerializeField, Min(0.01f)] private float bladeRadius = 0.15f;
    [SerializeField] private LayerMask hitMask = ~0;

    [Header("Win condition")]
// Leave at 0 to auto-count every object tagged enemyTag when the scene starts.
    [SerializeField, Min(0)] private int totalEnemies = 0;
    [SerializeField] private TextMeshProUGUI countText;
    [SerializeField] private GameOutcomeUI outcomeUI;

    private int enemiesSlain;

    // Thrust: Idle -> Thrust -> ThrustRecover -> Idle.
    // Slash: Idle -> Windup -> Swing -> SlashRecover -> Idle.
    private enum AttackState { Idle, Thrust, Windup, Swing, ThrustRecover, SlashRecover }
    private AttackState state;
    private float elapsed;
    private Vector3 startPosition;
    private Quaternion startRotation;
    private Quaternion swingStart;
    private Quaternion swingEnd;
    private bool inputReady;
    private float nextThrustTime;
    private float nextSlashTime;

    // Enemies already hit this attack, so one swing can't damage the same enemy every frame.
    private readonly HashSet<EnemyHealth> hitThisAttack = new HashSet<EnemyHealth>();
    // Reused buffer so the overlap check doesn't allocate each frame.
    private readonly Collider[] hitBuffer = new Collider[16];

    private void Awake()
    {
        if (player == null)
            player = GetComponentInParent<Player>();
    }

    private void Start()
    {
        // Auto-count so the total always matches what's actually in the scene.
        if (totalEnemies <= 0)
            totalEnemies = GameObject.FindGameObjectsWithTag(enemyTag).Length;

        enemiesSlain = 0;
    }

    private void OnEnable()
    {
        ResetAttack();
    }

    private void Update()
    {
        if (swordPivot == null)
            return;

        Mouse mouse = Mouse.current;
        bool escapePressed = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        // Cancel immediately when leaving the game or releasing the cursor.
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

        if (Time.deltaTime <= 0f)
            return;

        if (state == AttackState.Idle)
        {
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
                if (player != null)
                    player.LaunchFromThrust(transform, thrustLaunchSpeed);
            }
            return;
        }

        elapsed += Time.deltaTime;
        switch (state)
        {
            case AttackState.Thrust:
                AnimatePose(thrustPosition, Quaternion.Euler(thrustEuler), thrustDuration);
                DealDamage(thrustDamage); // damage only while the thrust is active
                if (elapsed >= thrustDuration)
                    BeginState(AttackState.ThrustRecover);
                break;
            case AttackState.Windup:
                // No damage during windup; the blade is only being raised.
                AnimatePose(thrustPosition, swingStart, windupDuration);
                if (elapsed >= windupDuration)
                    BeginState(AttackState.Swing);
                break;
            case AttackState.Swing:
                AnimatePose(thrustPosition, swingEnd, swingDuration);
                DealDamage(slashDamage); // damage only while the slash is sweeping
                if (elapsed >= swingDuration)
                    BeginState(AttackState.SlashRecover);
                break;
            case AttackState.ThrustRecover:
            case AttackState.SlashRecover:
                // Recoveries return to rest and deal no damage.
                float duration = state == AttackState.ThrustRecover
                    ? thrustRecoveryDuration : slashRecoveryDuration;
                AnimatePose(restPosition, Quaternion.Euler(restEuler), duration);
                if (elapsed >= duration)
                    BeginState(AttackState.Idle);
                break;
        }
    }

    private void DealDamage(float damage)
    {
        // Treat the blade as a capsule running from the grip to the tip.
        Vector3 grip = swordPivot.position;
        Vector3 tip = grip + swordPivot.up * bladeLength;

        int count = Physics.OverlapCapsuleNonAlloc(
            grip, tip, bladeRadius, hitBuffer, hitMask, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < count; i++)
        {
            // Colliders are often on child objects, so search upward for the health script.
            EnemyHealth health = hitBuffer[i].GetComponentInParent<EnemyHealth>();
            // Add returns false if this enemy was already hit during the current attack.
            if (health == null || !health.CompareTag(enemyTag) || !hitThisAttack.Add(health))
                continue;

            health.TakeDamage(damage);
            Debug.Log(health.name + " hit for " + damage + ". Health left: " + health.CurrentHealth);

            if (health.IsDead)
            {
                health.gameObject.SetActive(false);
                enemiesSlain++;
                UpdateCountText();
            }
        }
    }

    private void BeginSlash()
    {
        // Turn the blade's local +Y axis forward so the slash lies in a horizontal plane.
        Quaternion forwardPose = Quaternion.Euler(90f, 0f, 0f);
        // Positive yaw places the blade on the right; negative yaw finishes on the left.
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

        // A new attack (thrust or slash windup) gets a fresh set of possible hits.
        if (next == AttackState.Thrust || next == AttackState.Windup)
            hitThisAttack.Clear();
    }

    private void AnimatePose(Vector3 position, Quaternion rotation, float duration)
    {
        float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
        // Smoothstep easing starts slowly, speeds up, then slows down at the target.
        t = t * t * (3f - 2f * t);
        swordPivot.SetLocalPositionAndRotation(
            Vector3.Lerp(startPosition, position, t),
            Quaternion.Slerp(startRotation, rotation, t));
    }

    private void ResetAttack()
    {
        state = AttackState.Idle;
        elapsed = 0f;
        inputReady = false;
        hitThisAttack.Clear();
        if (swordPivot != null)
            swordPivot.SetLocalPositionAndRotation(restPosition, Quaternion.Euler(restEuler));
    }

    private void OnDisable()
    {
        ResetAttack();
    }

    private void UpdateCountText()
    {
        if (countText != null)
            countText.text = "Slain: " + enemiesSlain + " / " + totalEnemies;

        if (totalEnemies > 0 && enemiesSlain >= totalEnemies && outcomeUI != null)
            outcomeUI.ShowWin();
    }
}