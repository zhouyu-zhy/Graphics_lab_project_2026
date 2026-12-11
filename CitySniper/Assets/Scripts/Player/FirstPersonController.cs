using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 第一人称控制器：WASD 移动、鼠标视角、Shift 疾跑、空格跳跃。
/// 使用新输入系统（Input System），通过 Keyboard/Mouse 直接读取。
/// 挂在玩家根物体上（带 CharacterController），相机作为子物体随视角俯仰。
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    [Header("移动")]
    public float walkSpeed = 5f;
    public float runSpeed = 8f;
    public float jumpHeight = 1.1f;
    public float gravity = -18f;

    [Header("视角")]
    public float mouseSensitivity = 0.12f;
    public float maxPitch = 85f;
    public Transform cameraPivot; // 相机子物体（负责俯仰）

    private CharacterController controller;
    private Vector3 velocity;
    private float pitch;
    private float yaw;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (cameraPivot == null && Camera.main != null)
            cameraPivot = Camera.main.transform;
        LockCursor(true);
    }

    void OnDisable()
    {
        LockCursor(false);
    }

    public static void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    void Update()
    {
        HandleLook();
        HandleMove();
    }

    void HandleLook()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;

        // Esc 释放鼠标，点击重新锁定（方便操作面板）
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            LockCursor(false);
        if (!CursorLocked())
        {
            if (mouse.leftButton.wasPressedThisFrame) LockCursor(true);
            return;
        }

        Vector2 delta = mouse.delta.ReadValue() * mouseSensitivity;
        yaw += delta.x;
        pitch = Mathf.Clamp(pitch - delta.y, -maxPitch, maxPitch);
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        if (cameraPivot != null)
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
    }

    bool CursorLocked()
    {
        return Cursor.lockState == CursorLockMode.Locked;
    }

    void HandleMove()
    {
        var kb = Keyboard.current;
        Vector2 input = Vector2.zero;
        if (kb != null)
        {
            if (kb.wKey.isPressed) input.y += 1f;
            if (kb.sKey.isPressed) input.y -= 1f;
            if (kb.aKey.isPressed) input.x -= 1f;
            if (kb.dKey.isPressed) input.x += 1f;
        }

        Vector3 move = transform.right * input.x + transform.forward * input.y;
        if (move.sqrMagnitude > 1f) move.Normalize();
        float speed = (kb != null && kb.leftShiftKey.isPressed) ? runSpeed : walkSpeed;

        if (controller.isGrounded)
        {
            if (velocity.y < 0f) velocity.y = -2f;
            if (kb != null && kb.spaceKey.wasPressedThisFrame)
                velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
        }
        velocity.y += gravity * Time.deltaTime;
        controller.Move((move * speed + velocity) * Time.deltaTime);
    }
}
