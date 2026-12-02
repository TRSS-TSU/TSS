using UnityEngine;
using UnityEngine.EventSystems;
using StarterAssets;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Camera-only walking rig for the five-room orientation scene.
[RequireComponent(typeof(CharacterController))]
public sealed class TssMainSceneFirstPerson : MonoBehaviour
{
    public TssMenuRoom room;
    public Transform eye;
    public float walkSpeed = 3.5f;
    public float sprintMultiplier = 2f;
    public float lookSensitivity = .12f;
    float pitch, verticalSpeed;
    CharacterController controller;

    void Awake() { controller = GetComponent<CharacterController>(); }

    void Update()
    {
        if (!room || room.IsInspecting || room.IsManipulatingExhibit || TssObjectInteractable.ActiveInteractable)
        {
            WebGLMouseLook.Release();
            return;
        }
        Vector2 move = Vector2.zero, look = Vector2.zero;
        bool looking = false, sprint = false;
#if ENABLE_INPUT_SYSTEM
        var keyboard = Keyboard.current;
        if (keyboard != null)
        {
            move = new Vector2((keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0),
                (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0));
            sprint = keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
        }
        if (Mouse.current != null)
        {
            looking = Mouse.current.rightButton.isPressed;
            look = Mouse.current.delta.ReadValue() * lookSensitivity;
        }
#else
        move = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        sprint = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
        looking = Input.GetMouseButton(1);
        look = new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 2f;
#endif
        if (EventSystem.current && EventSystem.current.IsPointerOverGameObject()) looking = false;
#if UNITY_WEBGL && !UNITY_EDITOR
        looking = WebGLMouseLook.Filter(looking);
#endif
        if (looking)
        {
            transform.Rotate(0, look.x, 0);
            pitch = Mathf.Clamp(pitch - look.y, -75f, 75f);
            eye.localRotation = Quaternion.Euler(pitch, 0, 0);
        }
        verticalSpeed = controller.isGrounded ? -2f : verticalSpeed + Physics.gravity.y * Time.deltaTime;
        Vector3 velocity = transform.TransformDirection(new Vector3(move.x, 0, move.y).normalized)
            * walkSpeed * (sprint ? sprintMultiplier : 1f);
        velocity.y = verticalSpeed;
        controller.Move(velocity * Time.deltaTime);
    }

    void OnDisable()
    {
        WebGLMouseLook.Release();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}
