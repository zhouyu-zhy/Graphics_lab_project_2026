using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// 在模型圆角镂空内显示独立场景成像；镜外始终保留主相机视角。
// 武器和 HarborDistrict 先更新姿态，再准备本帧镜内相机，避免一帧滞后。
[DefaultExecutionOrder(10000)]
public sealed class ScopeDisplay : MonoBehaviour
{
    public const int ViewModelLayer = 2;
    public const float RimDepth = .32f;
    Camera source;
    float baseFov, progress;
    float zoom = 1;
    Transform model;
    Camera scopeCamera;
    UniversalAdditionalCameraData scopeData;
    GraphicsQualityManager quality;
    RenderTexture scopeTexture;
    Matrix4x4 lensMatrix;
    Rect lensRect;
    bool lensReady;
    int textureTier = -1;
    // 与 Harbor07/Kestrel 的圆角窗口内沿一致（Tools/harbor07.py 的 window/profile）。
    const float LensHalfWidth = .041f, LensHalfHeight = .026f, LensRadius = .012f;
    const float LensPlane = RimDepth + .001f;
    float fired = -100, contact = -100, landed = -100;
    Vector3 traceStart, traceEnd, impact;
    string label;
    Color accent;
    GUIStyle feedback;
    AudioSource audioOut;
    AudioClip pulseSound, hitSound, clickSound;
    public float Blend => Mathf.SmoothStep(0, 1, progress);
    public bool Visible => progress > .45f;
    public float Kick
    {
        get
        {
            float age = Time.time - fired;
            return Mathf.SmoothStep(0, 1, age / .043f) * (1 - Mathf.SmoothStep(0, 1, (age - .043f) / .21f));
        }
    }
    public void Track(Transform visual) => model = visual;
    public void Initialize(Camera main)
    {
        source = main;
        baseFov = main.fieldOfView;
        quality = FindAnyObjectByType<GraphicsQualityManager>();
        // 只创建 Camera，不复制主相机 GameObject，避免额外 AudioListener 和相机栈。
        var lens = new GameObject("Scope / scene camera");
        lens.transform.SetParent(transform, false);
        scopeCamera = lens.AddComponent<Camera>();
        scopeCamera.enabled = false;
        scopeData = lens.AddComponent<UniversalAdditionalCameraData>();
        scopeData.renderType = CameraRenderType.Base;
        scopeData.allowXRRendering = false;
        scopeData.requiresColorOption = CameraOverrideOption.Off;
        scopeData.requiresDepthOption = CameraOverrideOption.Off;
        audioOut = gameObject.AddComponent<AudioSource>();
        audioOut.playOnAwake = false;
        audioOut.spatialBlend = 0;
        pulseSound = Cue(false);
        hitSound = Cue(true);
        var samples = new float[3600];
        var random = new System.Random(90);
        for (int i=0; i<samples.Length; i++)
        {
            float t = i / 44100f;
            samples[i] = (.3f*Mathf.Sin(2400*t) + (float)random.NextDouble()-.5f)*Mathf.Exp(-66*t);
        }
        clickSound = AudioClip.Create("Pack",samples.Length,1,44100,false);
        clickSound.SetData(samples,0);
    }

    public void PackCue(bool seated) => audioOut.PlayOneShot(clickSound,seated ? .76f : .42f);

    // 本地合成两段短音效，不依赖额外音频资源。
    static AudioClip Cue(bool hit)
    {
        const int rate = 44100;
        var samples = new float[hit ? 3969 : 13230];
        var rng = new System.Random(72);
        float low = 0;
        for (int i=0; i<samples.Length; i++)
        {
            float t = i / (float)rate;
            float noise = (float)rng.NextDouble()*2-1;
            low += (noise-low)*.22f;
            samples[i] = hit
                ? .23f * Mathf.Sin(t*6450) * Mathf.Exp(-60*t)
                : .38f * Mathf.Sin(t*(860-1500*t)) * Mathf.Exp(-24*t)
                    + .7f * low * Mathf.Exp(-19*t) + .34f * noise * Mathf.Exp(-140*t);
        }
        var clip = AudioClip.Create(hit ? "Contact" : "Pulse", samples.Length, 1, rate, false);
        clip.SetData(samples,0);
        return clip;
    }

    void ReleaseTexture()
    {
        if (scopeCamera) scopeCamera.targetTexture = null;
        if (!scopeTexture) return;
        scopeTexture.Release();
        Destroy(scopeTexture);
        scopeTexture = null;
    }

    void OnDestroy()
    {
        ReleaseTexture();
        if (scopeCamera) Destroy(scopeCamera.gameObject);
        if (pulseSound) Destroy(pulseSound);
        if (clickSound) Destroy(clickSound);
        if (hitSound) Destroy(hitSound);
    }

    public static float EndDistance(Camera view) =>
        .033f / (.25f * Mathf.Min(1, view.aspect) * Mathf.Tan(.5f * view.fieldOfView * Mathf.Deg2Rad));

    public void Tick(bool open, float magnification, float speed)
    {
        if (!source) return;
        float duration = (open ? .31f : .24f) * 12 / Mathf.Max(1, speed);
        progress = Mathf.MoveTowards(progress, open ? 1 : 0, Time.deltaTime / duration);
        zoom = Mathf.Lerp(1, magnification, Mathf.SmoothStep(0, 1, (progress - .1f) / .9f));
        source.fieldOfView = baseFov;
        if (progress <= 0 && scopeCamera) scopeCamera.enabled = false;
    }

    void LateUpdate()
    {
        lensReady = false;
        if (scopeCamera) scopeCamera.enabled = false;
        if (!source || !source.isActiveAndEnabled || !scopeCamera || !model ||
            !model.gameObject.activeInHierarchy || !Visible) return;

        // 投影模型实际镜窗，使用局部二维坐标绘制圆角纹理，随枪身旋转和后坐同步。
        if (!ScreenPoint(model.TransformPoint(0, .135f, LensPlane), out var center) ||
            !ScreenPoint(model.TransformPoint(LensHalfWidth, .135f, LensPlane), out var right) ||
            !ScreenPoint(model.TransformPoint(0, .135f + LensHalfHeight, LensPlane), out var top)) return;
        Vector2 axisX = right - center, axisY = center - top;
        float width = 2 * axisX.magnitude, height = 2 * axisY.magnitude;
        if (width < 4 || height < 4 || Mathf.Abs(axisX.x * axisY.y - axisX.y * axisY.x) < 1) return;
        lensRect = new Rect(0, 0, width, height);
        lensMatrix = Matrix4x4.identity;
        lensMatrix.SetColumn(0, new Vector4(axisX.x * 2 / width, axisX.y * 2 / width, 0, 0));
        lensMatrix.SetColumn(1, new Vector4(axisY.x * 2 / height, axisY.y * 2 / height, 0, 0));
        lensMatrix.SetColumn(3, new Vector4(center.x-axisX.x-axisY.x, center.y-axisX.y-axisY.y, 0, 1));

        int tier = quality ? quality.CurrentTier : 1;
        int resolution = tier == 0 ? 512 : tier == 1 ? 768 : 1024;
        // 镜框摆动只更新投影，不逐帧重建纹理，避免开镜时频繁分配显存。
        int textureWidth = resolution;
        int textureHeight = Mathf.Max(2, Mathf.RoundToInt(resolution * LensHalfHeight / LensHalfWidth));
        if (!scopeTexture || textureTier != tier)
        {
            ReleaseTexture();
            scopeTexture = new RenderTexture(textureWidth, textureHeight, 24, RenderTextureFormat.ARGB32)
            {
                name = "Scope / scene image", antiAliasing = 1,
                useMipMap = false, autoGenerateMips = false,
                filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            scopeTexture.Create();
            textureTier = tier;
        }
        if (!scopeTexture.IsCreated()) scopeTexture.Create();

        scopeCamera.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
        scopeCamera.targetTexture = scopeTexture;
        scopeCamera.clearFlags = source.clearFlags;
        scopeCamera.backgroundColor = source.backgroundColor;
        scopeCamera.nearClipPlane = source.nearClipPlane;
        scopeCamera.farClipPlane = source.farClipPlane;
        scopeCamera.cullingMask = source.cullingMask & ~(1 << ViewModelLayer);
        scopeCamera.allowHDR = false;
        scopeCamera.allowMSAA = false;
        scopeCamera.useOcclusionCulling = source.useOcclusionCulling;
        scopeCamera.aspect = width / height;
        // 小镜窗的像素焦距必须是主画面的 zoom 倍，不能将全屏变焦画面直接缩进镜窗。
        float tangent = Mathf.Tan(baseFov * .5f * Mathf.Deg2Rad) * height / source.pixelHeight / zoom;
        scopeCamera.fieldOfView = 2 * Mathf.Atan(tangent) * Mathf.Rad2Deg;
        scopeCamera.ResetProjectionMatrix();
        // 镜框移动时仍将主相机 forward 映射到屏幕射击中心，避免红点偏离实际射线。
        Vector3 aim = lensMatrix.inverse.MultiplyPoint3x4(new Vector3(Screen.width*.5f, Screen.height*.5f));
        var projection = scopeCamera.projectionMatrix;
        projection.m02 = 1 - 2 * aim.x / width;
        projection.m12 = 2 * aim.y / height - 1;
        scopeCamera.projectionMatrix = projection;

        var mainData = source.GetUniversalAdditionalCameraData();
        if (mainData && scopeData.scriptableRenderer != mainData.scriptableRenderer)
        {
            // 克隆运行时URP资产下两台相机均通过默认renderer；当主相机显式选了其他renderer时同步索引。
            scopeData.SetRenderer(-1);
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
            {
                for (int i = 0; i < pipeline.rendererDataList.Length; i++)
                {
                    if (pipeline.GetRenderer(i) != mainData.scriptableRenderer) continue;
                    scopeData.SetRenderer(i);
                    break;
                }
            }
        }
        scopeData.renderShadows = tier > 0;
        scopeData.renderPostProcessing = mainData.renderPostProcessing;
        scopeData.volumeLayerMask = mainData.volumeLayerMask;
        scopeData.volumeTrigger = source.transform;
        // 无时域历史，避免移动镜窗中的 TAA 拖影；低档减少额外后处理。
        scopeData.antialiasing = tier == 0 ? AntialiasingMode.None : AntialiasingMode.FastApproximateAntialiasing;
        // URP 按 Camera.depth 排序：本帧姿态准备后，先镜内、再主画面、最后 HUD.Draw。
        scopeCamera.depth = source.depth - 1;
        scopeCamera.enabled = true;
        lensReady = true;
    }

    public void Hide()
    {
        progress = 0;
        lensReady = false;
        if (scopeCamera) scopeCamera.enabled = false;
        if (source) source.fieldOfView = baseFov;
    }

    void OnDisable() => Hide();

    public void Pulse()
    {
        fired = Time.time;
        audioOut.PlayOneShot(pulseSound,.65f);
        traceStart = traceEnd = Vector3.zero;
    }

    public void Trail(Vector3 from, Vector3 to)
    {
        traceStart = from;
        traceEnd = to;
        contact = Time.time;
    }

    public void Impact(Vector3 point, string text, bool critical)
    {
        landed = Time.time;
        impact = point;
        label = text;
        if (text != null) audioOut.PlayOneShot(hitSound,.55f);
        accent = critical ? new Color(1, .64f, .2f) : Color.white;
    }

    static void Dot(Vector2 p, float r, Color tint)
    {
        GUI.DrawTexture(new Rect(p.x-r, p.y-r, r*2, r*2), Texture2D.whiteTexture,
            ScaleMode.StretchToFill, true, 1, tint, 0, r);
    }

    static void Stroke(Vector2 a, Vector2 b, float width, Color color)
    {
        Vector2 d = b-a;
        if (d.sqrMagnitude < .01f) return;
        var matrix = GUI.matrix;
        GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y,d.x) * Mathf.Rad2Deg, a);
        GUI.DrawTexture(new Rect(a.x, a.y-width*.5f, d.magnitude, width), Texture2D.whiteTexture,
            ScaleMode.StretchToFill, true, 0, color, 0, 0);
        GUI.matrix = matrix;
    }

    bool ScreenPoint(Vector3 world, out Vector2 p)
    {
        Vector3 v = source.WorldToScreenPoint(world);
        p = new Vector2(v.x, Screen.height-v.y);
        return v.z > source.nearClipPlane;
    }

    public void Draw()
    {
        if (!source || Event.current.type != EventType.Repaint) return;
        Vector2 center = new Vector2(Screen.width,Screen.height) * .5f;
        if (lensReady && scopeTexture)
        {
            var matrix = GUI.matrix;
            GUI.matrix = matrix * lensMatrix;
            float alpha = Mathf.SmoothStep(0, 1, (progress-.45f)/.25f);
            float radius = Mathf.Min(lensRect.width/(2*LensHalfWidth), lensRect.height/(2*LensHalfHeight)) * LensRadius;
            GUI.DrawTexture(lensRect, scopeTexture, ScaleMode.StretchToFill, true, 0,
                new Color(1, 1, 1, alpha), 0, radius);
            GUI.matrix = matrix;
        }
        if (Visible)
        {
            // 与射击 eye.forward 对齐，不让镜框摆动改变红点所指的射击方向。
            Vector2 dot = center;
            float r = Mathf.Max(1.8f,Screen.height*.0024f);
            float alpha = Mathf.SmoothStep(0,1,(progress-.45f)/.4f);
            Dot(dot,r*2.4f,new Color(1,.02f,0,.18f*alpha));
            Dot(dot,r,new Color(1,.035f,.02f,alpha));
        }
        float fade = 1-(Time.time-contact)/.065f;
        if (fade>0 && ScreenPoint(traceStart,out var a) && ScreenPoint(traceEnd,out var b))
            Stroke(a,b,1.6f,new Color(1,.79f,.4f,.7f*fade));
        float age = Time.time-landed;
        if (age<.14f && ScreenPoint(impact,out var spot))
        {
            for(int i=0;i<7;i++)
            {
                var dir = new Vector2(Mathf.Cos(i*2.7f),Mathf.Sin(i*2.7f));
                var p = spot + dir * (3+age*(80+18*i));
                Stroke(p,p+dir*4,1.6f,new Color(1,.78f,.42f,1-age/.14f));
            }
        }
        if (label == null || age >= .67f) return;
        if (age < .21f)
            for(int i=0;i<4;i++)
            {
                var d = new Vector2(i%2==0 ? 1 : -1, i<2 ? 1 : -1);
                Stroke(center+d*6,center+d*12,2,accent);
            }
        feedback ??= new GUIStyle(GUI.skin.label) {fontSize=15,fontStyle=FontStyle.Bold};
        var rect = new Rect(center.x+22,center.y-32-age*26,285,26);
        float opacity = Mathf.Clamp01((.67f-age)*5);
        feedback.normal.textColor = new Color(0,0,0,opacity);
        GUI.Label(rect,label,feedback);
        rect.position -= Vector2.one;
        feedback.normal.textColor = new Color(accent.r,accent.g,accent.b,opacity);
        GUI.Label(rect,label,feedback);
    }
}
