using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 第一人称控制器：WASD 移动、鼠标视角、Shift 疾跑、空格跳跃。
/// 使用新输入系统（Input System），通过 Keyboard/Mouse 直接读取。
/// 挂在玩家根物体上（带 CharacterController），相机作为子物体随视角俯仰。
/// </summary>
[DefaultExecutionOrder(-50)]
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    [Header("移动")]
    public float walkSpeed = 5f;
    public float runSpeed = 8f;
    [Range(1f, 1.3f)] public float knifeSpeedMultiplier = 1.1f;
    public bool IsRunning { get; private set; }
    public float jumpHeight = 1.1f;
    public float gravity = -18f;
    [Tooltip("空中按方向键时每秒最多改变的水平速度。松开方向键保留惯性。")]
    [Min(0)] public float airAcceleration = 4f;
    [Min(1)] public float groundAcceleration = 34f;
    [Min(1)] public float braking = 42f;
    [Header("姿态（C 蹲下，Z 趴下）")]
    public float crouchSpeed = 2.6f;
    public float crawlSpeed = 1.15f;
    public enum Pose { Standing, Crouching, Prone }
    public Pose Stance { get; private set; }
    public bool Blocked { get; private set; }
    public float Low => Mathf.InverseLerp(standingHeight, crouchHeight, controller.height);
    public float Crawl => Mathf.InverseLerp(crouchHeight, proneHeight, controller.height);
    float standingHeight, crouchHeight, proneHeight, foot, step, eye;
    float blockUntil;
    readonly Collider[] overhead = new Collider[16];
    WeaponController optics;

    [Header("视角")]
    public float mouseSensitivity = 0.12f;
    public float maxPitch = 85f;
    public Transform cameraPivot; // 相机子物体（负责俯仰）

    [Header("探头（按住 Q / E）")]
    [Range(0, .7f)] public float leanDistance = .20f;
    [Range(0, 25)] public float leanRoll = 4f;
    float leanVelocity;
    private Vector3 restPosition;
    private float lean;
    private Camera view;
    private CharacterController controller;
    private Vector3 planarVelocity;
    private float verticalSpeed;
    private float pitch;
    private float yaw;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        standingHeight = controller.height;
        foot = controller.center.y - standingHeight * .5f;
        step = controller.stepOffset;
        proneHeight = Mathf.Max(.76f, controller.radius * 2 + .06f);
        crouchHeight = Mathf.Max(1.23f, proneHeight + .1f);
        optics = GetComponentInChildren<WeaponController>();
        if (cameraPivot == null && Camera.main != null)
            cameraPivot = Camera.main.transform;
        if (cameraPivot)
        {
            restPosition = cameraPivot.localPosition;
            eye = restPosition.y;
            view = cameraPivot.GetComponent<Camera>();
        }
        LockCursor(true);
    }

    void OnDisable()
    {
        lean = 0;
        leanVelocity = 0;
        planarVelocity = Vector3.zero;
        IsRunning = false;
        verticalSpeed = 0;
        if (cameraPivot)
        {
            cameraPivot.localPosition = restPosition;
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0, 0);
        }
        LockCursor(false);
    }

    public static void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    public void SetViewPose(Vector3 worldPosition, Quaternion cameraRotation)
    {
        bool wasEnabled = controller.enabled;
        controller.enabled = false;
        transform.position = worldPosition;
        yaw = cameraRotation.eulerAngles.y;
        pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, cameraRotation.eulerAngles.x), -maxPitch, maxPitch);
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        planarVelocity = Vector3.zero;
        verticalSpeed = 0f;
        lean = leanVelocity = 0f;
        IsRunning = false;
        if (cameraPivot)
        {
            cameraPivot.localPosition = restPosition;
            cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }
        controller.enabled = wasEnabled;
    }

    void Update()
    {
        if (QualityPanelUI.IsOpen)
        {
            IsRunning = false;
            planarVelocity = Vector3.zero;
            return;
        }
        HandleLook();
        // 改变胶囊高度可能清除接地标志，移动前保留上一帧碰撞结果。
        bool grounded = controller.isGrounded;
        HandleStance();
        HandleMove(grounded);
        HandleLean();
    }

    float Height(Pose pose) => pose == Pose.Prone ? proneHeight :
        pose == Pose.Crouching ? crouchHeight : standingHeight;

    bool Fits(float height)
    {
        if (height <= controller.height) return true;
        // 只检测头顶新增的空间，排除自身、触发器和脚下地面。
        float r = controller.radius;
        var top = transform.TransformPoint(controller.center + Vector3.up * (.5f * controller.height - r));
        int count = Physics.OverlapCapsuleNonAlloc(top, top + transform.up * (height - controller.height),
            r, overhead, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (count == overhead.Length) return false;
        for (int i = 0; i < count; i++)
            if (overhead[i] != controller && !overhead[i].transform.IsChildOf(transform)) return false;
        return true;
    }

    void HandleStance()
    {
        var kb = Keyboard.current;
        var next = Stance;
        if (controller.isGrounded && kb != null && CursorLocked())
        {
            if (kb.zKey.wasPressedThisFrame)
                next = Stance == Pose.Prone ? Pose.Standing : Pose.Prone;
            else if (kb.cKey.wasPressedThisFrame || kb.leftCtrlKey.wasPressedThisFrame)
                next = Stance == Pose.Crouching ? Pose.Standing : Pose.Crouching;
            else if (kb.spaceKey.wasPressedThisFrame) next = Pose.Standing;
        }
        if (next != Stance) blockUntil = 0;
        if (!Fits(Height(next)))
        {
            blockUntil = Time.time + .7f;
            next = Height(Stance) <= controller.height ? Stance :
                (controller.height >= crouchHeight ? Pose.Crouching : Pose.Prone);
        }
        Stance = next;
        Blocked = Time.time < blockUntil;
        float target = Height(Stance);
        if (controller.height == target) return;
        float rate = Stance == Pose.Prone || controller.height < crouchHeight ? 2.4f : 3.2f;
        float h = Mathf.MoveTowards(controller.height, target, rate * Time.deltaTime);
        controller.height = h;
        var center = controller.center;
        center.y = foot + h * .5f;
        controller.center = center;
        controller.stepOffset = Mathf.Lerp(step, .09f, Crawl);
        restPosition.y = Mathf.Lerp(Mathf.Lerp(eye, foot + 1.02f, Low), foot + .42f, Crawl);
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
    }

    void HandleLean()
    {
        if (!cameraPivot) return;
        var kb = Keyboard.current;
        float input = 0;
        if (kb != null && CursorLocked())
            input = (kb.eKey.isPressed ? 1 : 0) - (kb.qKey.isPressed ? 1 : 0);
        lean = Mathf.SmoothDamp(lean, input, ref leanVelocity, .115f, 5f);
        Vector3 offset = new Vector3(lean * leanDistance, -.015f * lean * lean, 0)
            * Mathf.Lerp(1, .45f, Crawl);
        // 在移动后检测，从未偏移的相机位置出发，给近裁剪面的四角留出空间。
        if (offset.sqrMagnitude > .000001f)
        {
            float radius = .12f;
            if (view)
            {
                float halfHeight = Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f) * view.nearClipPlane;
                radius = Mathf.Max(radius, new Vector3(halfHeight * view.aspect, halfHeight, view.nearClipPlane).magnitude + .02f);
            }
            Vector3 origin = cameraPivot.parent.TransformPoint(restPosition);
            Vector3 delta = cameraPivot.parent.TransformVector(offset);
            if (Physics.SphereCast(origin, radius, delta.normalized, out var hit, delta.magnitude,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                float fraction = Mathf.Clamp01((hit.distance - .015f) / delta.magnitude);
                offset *= fraction;
                lean *= fraction;
                leanVelocity = 0;
            }
        }
        cameraPivot.localPosition = restPosition + offset;
        float pulse = optics && optics.Display ? optics.Display.Kick : 0;
        cameraPivot.localRotation = Quaternion.Euler(pitch - .72f * pulse, 0, -lean * leanRoll);
    }

    bool CursorLocked()
    {
        return Cursor.lockState == CursorLockMode.Locked;
    }

    void HandleMove(bool grounded)
    {
        var kb = CursorLocked() ? Keyboard.current : null;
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
        bool looking = optics && optics.IsAiming;
        bool upright = Stance == Pose.Standing && Low < .001f;
        bool shift = kb != null && (kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed);
        IsRunning = grounded && upright && shift && input.sqrMagnitude > 0
            && !looking && Mathf.Abs(lean) < .1f;
        float speed = Mathf.Lerp(Mathf.Lerp(IsRunning ? runSpeed : walkSpeed, crouchSpeed, Low), crawlSpeed, Crawl);
        if (optics && optics.KnifeEquipped) speed *= knifeSpeedMultiplier;
        if (looking) speed *= .72f;

        float dt = Time.deltaTime;
        if (dt <= 0) return;
        bool jump = grounded && upright && kb != null && kb.spaceKey.wasPressedThisFrame;
        if (grounded)
        {
            // 同一帧松开方向键或 Shift 并起跳时，保留上一帧的奔跑速度。
            if (!jump)
                planarVelocity = Vector3.MoveTowards(planarVelocity, move * speed,
                    (input.sqrMagnitude > 0 ? groundAcceleration : braking) * dt);
            else if (planarVelocity.sqrMagnitude < .001f)
                planarVelocity = move * speed;
            verticalSpeed = jump ? Mathf.Sqrt(jumpHeight * -2f * gravity) : -2f;
        }
        else if (input.sqrMagnitude > 0f)
        {
            float targetSpeed = Mathf.Max(planarVelocity.magnitude, Mathf.Min(speed, walkSpeed));
            planarVelocity = Vector3.MoveTowards(planarVelocity, move * targetSpeed, airAcceleration * dt);
        }

        float rise = verticalSpeed * dt + .5f * gravity * dt * dt;
        verticalSpeed += gravity * dt;
        var flags = controller.Move(planarVelocity * dt + Vector3.up * rise);
        if ((flags & CollisionFlags.Above) != 0 && verticalSpeed > 0) verticalSpeed = 0;
        if ((flags & CollisionFlags.Sides) != 0)
            planarVelocity = Vector3.ClampMagnitude(Vector3.ProjectOnPlane(controller.velocity, Vector3.up),
                planarVelocity.magnitude);
    }
}
