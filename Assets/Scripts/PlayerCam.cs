using UnityEngine;
// Gives access to the mouse and keyboard through Unity's new Input System.
using UnityEngine.InputSystem;

// Attach this component to the camera you want to control with the mouse.
public class PlayerCam : MonoBehaviour
{
    [Header("Optional movement direction reference")]
    // An optional object that points in the player's horizontal facing direction.
    // A movement script can use its forward/right directions for camera-relative movement.
    // SerializeField exposes a private variable in the Inspector; leaving this empty is OK.
    [SerializeField] private Transform orientation;

    [Header("Mouse sensitivity (degrees per pixel)")]
    // Higher values turn the camera farther for the same mouse movement.
    // X controls left/right turning; Y controls looking up/down.
    // Min(0f) prevents negative sensitivity values in the Inspector.
    [SerializeField, Min(0f)] private float sensX = 0.15f;
    [SerializeField, Min(0f)] private float sensY = 0.15f;

    // Store the camera's up/down angle (pitch) and left/right angle (yaw) in degrees.
    private float pitch;
    private float yaw;

    // Unity calls this when the component becomes enabled, including when Play starts.
    private void OnEnable()
    {
        // Start from the camera's current rotation so it doesn't snap to zero.
        Vector3 angles = transform.eulerAngles;
        // Convert Unity's 0-to-360 X angle into a signed angle, such as 350 becoming -10.
        pitch = Mathf.DeltaAngle(0f, angles.x);
        yaw = angles.y;
        // Hide the cursor and lock it to the center so mouse look can continue turning.
        SetCursorLocked(true);
    }

    // Unity calls Update once per frame while this component is enabled.
    private void Update()
    {
        // Escape releases the cursor. Check for a keyboard before trying to read it.
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            SetCursorLocked(false);
            // Stop processing this frame so Escape doesn't also move the camera.
            return;
        }

        Mouse mouse = Mouse.current;
        // Skip mouse look if no mouse exists or the game isn't the focused application.
        if (mouse == null || !Application.isFocused)
            return;

        // While the cursor is free, a left click captures it again.
        if (Cursor.lockState != CursorLockMode.Locked)
        {
            if (mouse.leftButton.wasPressedThisFrame)
                SetCursorLocked(true);

            // Wait until the next frame to rotate, avoiding a jump on the capture click.
            return;
        }

        // Read how far the mouse moved: look.x is horizontal and look.y is vertical.
        // Mouse delta already measures movement this frame; do not multiply by deltaTime.
        Vector2 look = mouse.delta.ReadValue();
        // Add horizontal movement to the stored left/right angle.
        yaw += look.x * sensX;
        // Subtract vertical movement so moving the mouse up makes the camera look up.
        // Clamp keeps the angle between -89 and 89 degrees to prevent flipping over.
        pitch = Mathf.Clamp(pitch - look.y * sensY, -89f, 89f);

        // If assigned, turn the movement reference left/right without tilting it up/down.
        // Skip the camera itself so this reference update doesn't overwrite its pitch.
        // Update the yaw reference first so it can also be the camera's parent.
        if (orientation != null && orientation != transform)
            orientation.rotation = Quaternion.Euler(0f, yaw, 0f);

        // Convert the angles into a rotation and apply it to this camera.
        // The final zero keeps the camera from rolling (tilting sideways).
        transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
    }

    // Release the cursor when this component is disabled or destroyed, such as on Play exit.
    private void OnDisable()
    {
        SetCursorLocked(false);
    }

    // Shared helper: true captures/hides the cursor; false releases/shows it.
    private static void SetCursorLocked(bool locked)
    {
        // The ?: operator chooses the first value when locked is true, otherwise the second.
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
