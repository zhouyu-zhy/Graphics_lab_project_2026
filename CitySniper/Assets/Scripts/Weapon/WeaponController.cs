using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 狙击枪控制器：左键射击（射线命中）、右键开镜（FOV 拉近 + 镜外景深）、无限弹药。
/// 简单版开镜：相机 FOV 在 normalFOV / aimFOV 间平滑插值。
/// 进阶版（真实瞄准镜 RenderTexture）可后续替换 Aim 逻辑。
/// </summary>
public class WeaponController : MonoBehaviour
{
    [Header("引用")]
    public Camera playerCamera;
    public Transform muzzlePoint;
    public ParticleSystem muzzleFlashPrefab;   // 枪口火光（可选）
    public GameObject impactEffectPrefab;      // 命中火花（可选）
    public ParticleSystem bloodEffectPrefab;   // 血雾（可选）

    [Header("射击")]
    public float damage = 50f;          // 狙击枪高伤
    public float range = 500f;
    public float fireRate = 1.2f;       // 每秒射速（狙击慢）
    public LayerMask hitMask = ~0;

    [Header("开镜")]
    public float normalFOV = 60f;
    public float aimFOV = 18f;
    public float aimSpeed = 12f;

    [Header("景深（开镜时）")]
    public UnityEngine.Rendering.Volume postProcessVolume;
    public float aimDOFFocalLength = 120f;
    public float normalDOFFocalLength = 10f;

    private float nextFireTime;
    private bool isAiming;

    public bool IsAiming => isAiming;

    void Start()
    {
        if (playerCamera == null) playerCamera = Camera.main;
        if (playerCamera != null) playerCamera.fieldOfView = normalFOV;
    }

    void Update()
    {
        HandleAim();
        HandleShoot();
    }

    void HandleAim()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;
        isAiming = mouse.rightButton.isPressed;

        if (playerCamera != null)
        {
            float targetFOV = isAiming ? aimFOV : normalFOV;
            playerCamera.fieldOfView = Mathf.Lerp(playerCamera.fieldOfView, targetFOV, Time.deltaTime * aimSpeed);
        }
        UpdateDOF();
    }

    void HandleShoot()
    {
        var mouse = Mouse.current;
        if (mouse == null) return;
        // 只在鼠标锁定时射击，避免操作 UI 时误触
        if (Cursor.lockState != CursorLockMode.Locked) return;

        if (mouse.leftButton.isPressed && Time.time >= nextFireTime)
        {
            nextFireTime = Time.time + 1f / Mathf.Max(0.01f, fireRate);
            Fire();
        }
    }

    void Fire()
    {
        if (muzzleFlashPrefab != null && muzzlePoint != null)
            Instantiate(muzzleFlashPrefab, muzzlePoint.position, muzzlePoint.rotation);

        if (playerCamera == null) return;
        Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
        if (Physics.Raycast(ray, out RaycastHit hit, range, hitMask, QueryTriggerInteraction.Ignore))
        {
            var enemy = hit.collider.GetComponentInParent<EnemyHealth>();
            if (enemy != null)
            {
                enemy.TakeDamage(damage * (isAiming ? 1.5f : 1f)); // 开镜爆头/蓄伤加成
                if (bloodEffectPrefab != null)
                    Instantiate(bloodEffectPrefab, hit.point, Quaternion.LookRotation(hit.normal));
            }
            else if (impactEffectPrefab != null)
            {
                Instantiate(impactEffectPrefab, hit.point, Quaternion.LookRotation(hit.normal));
            }
        }
    }

    void UpdateDOF()
    {
        if (postProcessVolume == null || postProcessVolume.profile == null) return;
        if (postProcessVolume.profile.TryGet(out UnityEngine.Rendering.Universal.DepthOfField dof))
        {
            float target = isAiming ? aimDOFFocalLength : normalDOFFocalLength;
            dof.focalLength.value = Mathf.Lerp(dof.focalLength.value, target, Time.deltaTime * aimSpeed);
            dof.active = isAiming || dof.focalLength.value > normalDOFFocalLength + 1f;
        }
    }
}
