using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 右键切换主相机全屏变焦。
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
    public float range = 500f;
    const float GameTravelSpeed = 893f;
    public LayerMask hitMask = ~0;

    [Header("开镜")]
    public float normalFOV = 60f;
    [Range(1, 2)] public float viewMagnification = 1.25f;
    public float aimSpeed = 12f;

    [HideInInspector]
    public UnityEngine.Rendering.Volume postProcessVolume;
    public ScopeDisplay Display { get; private set; }

    public AmmoState Ammo { get; } = new AmmoState();
    bool waitForRelease;
    private bool isAiming;

    public bool IsAiming => isAiming;
    public bool KnifeEquipped { get; private set; }
    float nextSwitch, swapAt, switchStart, swingStart = -10f;
    bool stowing;
    bool swingPending;
    public float Swing => Mathf.Clamp01((Time.time - swingStart) / .48f);
    public bool Stowing => stowing;
    public float StowBlend => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(switchStart, swapAt, Time.time));
    public float DrawBlend => Time.time >= nextSwitch ? 1f : Mathf.InverseLerp(swapAt, nextSwitch, Time.time);

    void Start()
    {
        if (playerCamera == null) playerCamera = Camera.main;
        if (playerCamera != null)
        {
            playerCamera.fieldOfView = normalFOV;
            Display = gameObject.AddComponent<ScopeDisplay>();
            Display.Initialize(playerCamera);
        }
    }

    void OnDisable()
    {
        Ammo.Cancel();
        stowing = false;
        nextSwitch = 0;
        swingPending = false;
        isAiming = false;
        if (Display) Display.Hide();
    }

    void Update()
    {
        var mouse = Mouse.current;
        bool active = mouse != null && !QualityPanelUI.IsOpen && Cursor.lockState == CursorLockMode.Locked &&
            Application.isFocused && playerCamera && Display && Time.timeScale > 0;
        if (!active || Keyboard.current?.escapeKey.wasPressedThisFrame == true)
            waitForRelease = true;
        if (mouse != null && !mouse.leftButton.isPressed) waitForRelease = false;
        if (stowing && Time.time >= swapAt)
        {
            KnifeEquipped = !KnifeEquipped;
            stowing = false;
            swingStart = -10f;
        }
        if (active && Time.time >= nextSwitch && Mathf.Abs(mouse.scroll.ReadValue().y) > .01f)
        {
            switchStart = Time.time;
            stowing = true;
            swapAt = switchStart + (KnifeEquipped ? .13f : .16f);
            nextSwitch = swapAt + (KnifeEquipped ? .30f : .24f);
            Ammo.Cancel();
            swingPending = false;
            waitForRelease = mouse.leftButton.isPressed;
            isAiming = false;
        }
        if (KnifeEquipped || Time.time < nextSwitch)
        {
            if (Time.time < nextSwitch && mouse != null && mouse.leftButton.isPressed) waitForRelease = true;
            if (Display) Display.Tick(false, viewMagnification, aimSpeed);
            if (!active) swingPending = false;
            else if (KnifeEquipped && Time.time >= nextSwitch)
            {
                if (!waitForRelease && mouse.leftButton.wasPressedThisFrame && Swing >= 1)
                {
                    swingStart = Time.time;
                    swingPending = true;
                }
                if (swingPending && Swing >= .36f)
                {
                    swingPending = false;
                    Melee();
                }
            }
            return;
        }
        bool held = active && !waitForRelease && (mouse.leftButton.isPressed || mouse.leftButton.wasPressedThisFrame);
        int shots = Ammo.Advance(Time.timeAsDouble, held,
            active && Keyboard.current?.rKey.wasPressedThisFrame == true);
        if (!active || Ammo.Reloading) isAiming = false;
        else if (mouse.rightButton.wasPressedThisFrame) isAiming = !isAiming;
        if (Display) Display.Tick(isAiming, viewMagnification, aimSpeed);
        for (int i = 0; i < shots; i++) Fire();
    }

    public sealed class AmmoState
    {
        public const int Capacity = 45;
        const double Interval = 60.0 / 649.0;
        const double Duration = 2.15;
        public int Loaded { get; private set; } = Capacity;
        public int Reserve { get; private set; } = Capacity * 2;
        public bool Reloading { get; private set; }
        public float Progress { get; private set; }
        double started, next;
        bool heldLastFrame;

        public void Cancel()
        {
            Progress = 0;
            Reloading = heldLastFrame = false;
        }

        public int Advance(double now, bool held, bool reload)
        {
            if ((reload || Loaded == 0) && !Reloading && Loaded < Capacity && Reserve > 0)
            {
                started = now;
                Reloading = true;
            }
            if (Reloading)
            {
                Progress = (float)System.Math.Min(1, (now-started)/Duration);
                if (now >= started + Duration)
                {
                    int count = System.Math.Min(Reserve, Capacity-Loaded);
                    Reserve -= count;
                    Loaded += count;
                    Cancel();
                }
                return 0;
            }
            if (!held || Loaded == 0)
            {
                heldLastFrame = false;
                return 0;
            }
            // 连续按住时累加时间，松开后不补发过期的输入。
            if (!heldLastFrame) next = System.Math.Max(now,next);
            heldLastFrame = true;
            int countThisFrame = 0;
            while (now >= next && Loaded > 0 && countThisFrame < 4)
            {
                next += Interval;
                Loaded--;
                countThisFrame++;
            }
            if (countThisFrame == 4 && now >= next) next = now + Interval;
            if (Loaded == 0 && Reserve > 0)
            {
                started = now;
                Reloading = true;
                heldLastFrame = false;
            }
            return countThisFrame;
        }
    }

    // 与移动胶囊分离，直接使用每个角色当前动画姿态下的显示网格。
    readonly System.Collections.Generic.List<VisualPart> parts = new System.Collections.Generic.List<VisualPart>();
    readonly System.Collections.Generic.Dictionary<Mesh,Vector3[]> geometry =
        new System.Collections.Generic.Dictionary<Mesh,Vector3[]>();

    sealed class VisualPart
    {
        public EnemyHealth owner;
        public Transform joint;
        public Bounds bounds;
        public Vector3[] vertices;
        public bool suit;
    }

    public void RegisterVisual(EnemyHealth actor)
    {
        foreach (var filter in actor.GetComponentsInChildren<MeshFilter>())
        {
            if (filter.transform == actor.transform) continue;
            var mesh = filter.sharedMesh;
            if (!mesh || !mesh.isReadable) continue;
            if (!geometry.TryGetValue(mesh,out var vertices))
                geometry[mesh] = vertices = mesh.vertices;
            // Harbor07 的模型数据每三个顶点构成一个三角形，无共享索引。
            parts.Add(new VisualPart {owner=actor, joint=filter.transform, bounds=mesh.bounds,
                vertices=vertices, suit=mesh.name=="Suit"});
        }
    }

    static bool Intersect(Vector3 origin, Vector3 dir, Vector3 a, Vector3 b, Vector3 c, ref float best)
    {
        var edge = b-a;
        var side = c-a;
        var p = Vector3.Cross(dir,side);
        float det = Vector3.Dot(edge,p);
        if (Mathf.Abs(det)<1e-9f) return false;
        var s = origin-a;
        float u = Vector3.Dot(s,p)/det;
        if (u < -.00001f || u > 1.00001f) return false;
        var q = Vector3.Cross(s,edge);
        float v = Vector3.Dot(dir,q)/det;
        if (v < -.00001f || u+v > 1.00001f) return false;
        float distance = Vector3.Dot(side,q)/det;
        if (distance < 0 || distance >= best) return false;
        best = distance;
        return true;
    }

    bool Trace(Ray ray,float length,out Vector3 point,out Vector3 normal,
        out EnemyHealth actor,out EnemyHealth.Zone zone)
    {
        float best = length;
        actor = null;
        zone = EnemyHealth.Zone.Body;
        normal = -ray.direction;
        bool found = false;
        foreach (var hit in Physics.RaycastAll(ray,length,hitMask,QueryTriggerInteraction.Ignore))
        {
            if (hit.distance >= best || hit.transform.root == transform.root) continue;
            var enemy = hit.collider.GetComponentInParent<EnemyHealth>();
            if (enemy && parts.Exists(part => part.owner == enemy)) continue;
            actor = enemy;
            best = hit.distance;
            normal = hit.normal;
            found = true;
        }
        foreach (var part in parts)
        {
            if (!part.owner || !part.joint || !part.owner.isActiveAndEnabled ||
                (hitMask.value & (1 << part.owner.gameObject.layer)) == 0) continue;
            var matrix = part.joint.worldToLocalMatrix;
            var origin = matrix.MultiplyPoint3x4(ray.origin);
            var dir = matrix.MultiplyVector(ray.direction);
            if (!part.bounds.IntersectRay(new Ray(origin,dir))) continue;
            var verts = part.vertices;
            for (int i=0;i+2<verts.Length;i+=3)
            {
                if (!Intersect(origin,dir,verts[i],verts[i+1],verts[i+2],ref best)) continue;
                actor = part.owner;
                found = true;
                normal = -ray.direction;
                zone = !part.suit ? EnemyHealth.Zone.Limb :
                    origin.y+dir.y*best >= .59f ? EnemyHealth.Zone.Head : EnemyHealth.Zone.Body;
            }
        }
        point = ray.GetPoint(best);
        return found;
    }

    void Melee()
    {
        var eye = playerCamera.transform;
        if (!Trace(new Ray(eye.position,eye.forward),2.2f,out var point,out _,out var actor,out _)) return;
        if (!actor)
        {
            Display.Impact(point,null,false);
            return;
        }
        actor.TakeDamage(50f);
        Display.Impact(point,$"MELEE  -50   HP {actor.Current:0.#}",false);
    }

    void Fire()
    {
        if (!playerCamera || !Display) return;
        var eye = playerCamera.transform;
        Display.Pulse();
        if (muzzleFlashPrefab && muzzlePoint)
            Instantiate(muzzleFlashPrefab,muzzlePoint.position,muzzlePoint.rotation);
        StartCoroutine(Flight(eye.position,eye.forward,eye.TransformPoint(.085f,-.075f,.65f)));
    }

    // 短时游戏轨迹，使用固定长度的分段检测，避免低帧率时跳过薄表面。
    System.Collections.IEnumerator Flight(Vector3 start, Vector3 direction, Vector3 visual)
    {
        float distance = 0;
        Vector3 last = start;
        float elapsed = 0;
        while (distance < range && isActiveAndEnabled)
        {
            elapsed += Time.deltaTime;
            float limit = Mathf.Min(range,elapsed * GameTravelSpeed);
            while (distance < limit)
            {
                distance = Mathf.Min(distance+4,limit);
                Vector3 next = start + direction*distance - Vector3.up*(.000028f*distance*distance);
                var delta = next-last;
                if (Trace(new Ray(last,delta),delta.magnitude,out var end,out var normal,out var actor,out var zone))
                {
                    Display.Trail(visual,end);
                    if (actor)
                    {
                        float amount = EnemyHealth.Points(zone);
                        actor.TakeDamage(amount);
                        Display.Impact(end,$"{zone}  -{amount:0.#}   HP {actor.Current:0.#}",zone==EnemyHealth.Zone.Head);
                    }
                    else
                    {
                        Display.Impact(end,null,false);
                        if (impactEffectPrefab) Instantiate(impactEffectPrefab,end,Quaternion.LookRotation(normal));
                    }
                    yield break;
                }
                last=next;
            }
            if (Time.deltaTime > 0)
            {
                Display.Trail(visual,last);
                visual=last;
            }
            yield return null;
        }
    }
}
