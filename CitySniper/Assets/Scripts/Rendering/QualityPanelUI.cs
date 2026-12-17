using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>F1 图形演示面板：集中控制质量档位、URP 特性、局部反射与观察机位。</summary>
public class QualityPanelUI : MonoBehaviour
{
    public GraphicsQualityManager quality;
    public bool visible;

    [Header("固定观察机位（玩家根位置 / 相机世界旋转）")]
    public Vector3 observationPlayerPosition = new Vector3(0f, 1.1f, -18f);
    public Vector3 observationCameraEuler = new Vector3(8f, 0f, 0f);

    public static bool IsOpen { get; private set; }

    private FirstPersonController player;
    private bool observing;
    private Vector3 savedPlayerPosition;
    private Quaternion savedCameraRotation;
    private bool ssaoOn = true;
    private bool bloomOn = true;
    private readonly Queue<float> frameSamples = new Queue<float>();
    private float frameSampleTotal;
    private float sampleDuration;
    private float averageFrameMs;
    private GUIStyle panelStyle;
    private GUISkin _panelSkin;
    private Font chineseFont;
    private Vector2 scrollPosition;

    void Awake()
    {
        if (quality == null) quality = FindAnyObjectByType<GraphicsQualityManager>();
        if (quality != null && quality.mainCamera != null)
            player = quality.mainCamera.GetComponentInParent<FirstPersonController>();
        IsOpen = visible;
    }

    void Start()
    {
        if (quality != null && quality.mainCamera != null)
            player = quality.mainCamera.GetComponentInParent<FirstPersonController>();
        if (observationPlayerPosition == new Vector3(0f, 1.1f, -18f) && player != null)
            observationPlayerPosition = player.transform.position;
        SyncStates();
    }

    void Update()
    {
        SampleFrameTime();
        var kb = Keyboard.current;
        if (kb != null && kb.f1Key.wasPressedThisFrame)
            Toggle();

        if (!visible) return;
        if (kb != null && kb.pKey.wasPressedThisFrame && quality != null && quality.citySurfaces.Length > 0)
            quality.SetCityTextures(!quality.CityTexturesEnabled);

        // 面板打开时释放鼠标，控制器通过 IsOpen 暂停移动和视角输入。
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    void SampleFrameTime()
    {
        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f) return;
        frameSamples.Enqueue(dt);
        frameSampleTotal += dt;
        sampleDuration += dt;
        while (sampleDuration > 2.5f && frameSamples.Count > 1)
        {
            float removed = frameSamples.Dequeue();
            sampleDuration -= removed;
            frameSampleTotal -= removed;
        }
        if (frameSamples.Count > 0)
            averageFrameMs = frameSampleTotal / frameSamples.Count * 1000f;
    }

    void SyncStates()
    {
        if (quality == null) return;
        ssaoOn = quality.GetRendererFeatureState("occlusion", true);
        bloomOn = quality.BloomEnabled;
    }

    void Toggle()
    {
        visible = !visible;
        IsOpen = visible;
        Cursor.lockState = visible ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = visible;
    }

    void ToggleObservation()
    {
        if (player == null || quality == null || quality.mainCamera == null) return;
        if (!observing)
        {
            savedPlayerPosition = player.transform.position;
            savedCameraRotation = quality.mainCamera.transform.rotation;
            player.SetViewPose(observationPlayerPosition, Quaternion.Euler(observationCameraEuler));
        }
        else
        {
            player.SetViewPose(savedPlayerPosition, savedCameraRotation);
        }
        observing = !observing;
    }

    void OnDisable()
    {
        if (observing && player != null) ToggleObservation();
        visible = false;
        IsOpen = false;
    }

    void OnGUI()
    {
        if (!visible || quality == null) return;
        float width = Mathf.Min(500f, Screen.width - 40f);
        SyncStates();
        GUISkin previousSkin = GUI.skin;
        if (panelStyle == null)
        {
            GUISkin panelSkin = Instantiate(GUI.skin);
            chineseFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "Arial Unicode MS" }, 16);
            if (chineseFont != null)
            {
                panelSkin.font = chineseFont;
                panelSkin.label.font = chineseFont;
                panelSkin.button.font = chineseFont;
                panelSkin.toggle.font = chineseFont;
            }
            panelSkin.label.fontSize = 16;
            panelSkin.label.wordWrap = true;
            panelSkin.button.fontSize = 16;
            panelSkin.button.padding = new RectOffset(10, 10, 7, 7);
            panelSkin.toggle.fontSize = 16;
            panelSkin.toggle.padding = new RectOffset(22, 6, 5, 5);
            panelStyle = new GUIStyle(panelSkin.box);
            panelStyle.normal.background = Texture2D.blackTexture;
            panelStyle.normal.textColor = Color.white;
            _panelSkin = panelSkin;
        }
        GUI.skin = _panelSkin != null ? _panelSkin : previousSkin;
        GUILayout.BeginArea(new Rect(20, 20, width, Screen.height - 40), GUI.skin.box);
        scrollPosition = GUILayout.BeginScrollView(scrollPosition, GUILayout.ExpandHeight(true));
        GUILayout.Label("城市狙击 · 实时渲染演示（F1）");
        GUILayout.Label($"平均帧间隔：{averageFrameMs:F2} ms  |  {1000f / Mathf.Max(.01f, averageFrameMs):F1} FPS");
        GUILayout.Label($"输出：{Screen.width} × {Screen.height}；TAA CAS 0.4、mip bias -0.25；统计约 2.5 秒。");
        GUILayout.Label("帧间隔包含等待与同步，不等于 CPU 或 GPU 的执行耗时。");
        GUILayout.Space(6);

        GUILayout.Label("画质档位 · 阴影 / 抗锯齿 / 反射与瞄具成像");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(quality.CurrentTier == 0 ? "✓ 低" : "低") && quality.CurrentTier != 0) quality.ApplyTier(0);
        if (GUILayout.Button(quality.CurrentTier == 1 ? "✓ 中" : "中") && quality.CurrentTier != 1) quality.ApplyTier(1);
        if (GUILayout.Button(quality.CurrentTier == 2 ? "✓ 高" : "高") && quality.CurrentTier != 2) quality.ApplyTier(2);
        GUILayout.EndHorizontal();
        GUILayout.Label($"当前抗锯齿：{quality.CurrentAALabel}");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("FXAA")) quality.SetAA(UnityEngine.Rendering.Universal.AntialiasingMode.FastApproximateAntialiasing);
        if (GUILayout.Button("SMAA")) quality.SetAA(UnityEngine.Rendering.Universal.AntialiasingMode.SubpixelMorphologicalAntiAliasing);
        if (GUILayout.Button("TAA")) quality.SetAA(UnityEngine.Rendering.Universal.AntialiasingMode.TemporalAntiAliasing);
        if (GUILayout.Button("关闭 AA")) quality.SetAA(UnityEngine.Rendering.Universal.AntialiasingMode.None);
        GUILayout.EndHorizontal();
        bool shadows = GUILayout.Toggle(quality.ShadowsEnabled, "方向光阴影");
        if (shadows != quality.ShadowsEnabled) quality.SetShadowsEnabled(shadows);
        GUILayout.Label($"当前主光阴影贴图：{(quality.ShadowsEnabled ? quality.ShadowResolution + " px" : "关闭")} ");
        if (quality.GunTextureResolution > 0)
        {
            GUILayout.Label($"M700 枪械贴图：{quality.GunTextureResolution} × {quality.GunTextureResolution}");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("512")) quality.SetGunTextureTier(0);
            if (GUILayout.Button("1K")) quality.SetGunTextureTier(1);
            if (GUILayout.Button("2K")) quality.SetGunTextureTier(2);
            GUILayout.EndHorizontal();
            GUILayout.Label("同时切换颜色、法线与材质遮罩；其他画质设置不变。");
        }
        else if (!quality.GunTextureTiersAvailable)
            GUILayout.Label("枪械贴图档位：尚未配置 3 档贴图资源（不参与本次切换）");

        GUILayout.Space(6);
        GUILayout.Label("渲染特性");
        if (quality.HasRendererFeature("occlusion"))
        {
            bool next = GUILayout.Toggle(ssaoOn, "屏幕空间环境光遮蔽（SSAO）");
            if (next != ssaoOn && quality.SetRendererFeature("occlusion", next)) ssaoOn = next;
        }
        else GUILayout.Label("SSAO：当前 URP Renderer 未发现对应 Feature");

        bool newBloom = GUILayout.Toggle(bloomOn, "Bloom 泛光后处理");
        if (newBloom != bloomOn)
        {
            quality.SetBloomEnabled(newBloom);
            bloomOn = quality.BloomEnabled;
        }

        bool cityReflections = GUILayout.Toggle(quality.CityReflectionsEnabled, "城市局部反射探针（固定太阳，非 SSR）");
        if (cityReflections != quality.CityReflectionsEnabled) quality.SetCityReflections(cityReflections);
        GUILayout.BeginHorizontal();
        GUILayout.Label("探针分辨率");
        if (GUILayout.Button(quality.ReflectionResolution == 128 ? "✓ 128" : "128") && quality.ReflectionResolution != 128) quality.SetReflectionResolution(128);
        if (GUILayout.Button(quality.ReflectionResolution == 256 ? "✓ 256" : "256") && quality.ReflectionResolution != 256) quality.SetReflectionResolution(256);
        GUILayout.EndHorizontal();
        GUILayout.Label("说明：局部环境反射仅在初始化/改分辨率时捕获；本场景未启用 SSR。");

        GUILayout.Space(6);
        if (quality.citySurfaces != null && quality.citySurfaces.Length > 0)
        {
            bool textured = GUILayout.Toggle(quality.CityTexturesEnabled, "城市 PBR 材质细节（P）");
            if (textured != quality.CityTexturesEnabled) quality.SetCityTextures(textured);
        }

        GUILayout.Space(6);
        GUILayout.Label("答辩观察机位");
        if (GUILayout.Button(observing ? "恢复进入面板前的机位" : "切换到固定城市观察机位")) ToggleObservation();
        if (GUILayout.Button("关闭面板（F1）")) Toggle();
        GUILayout.EndScrollView();
        GUILayout.EndArea();
        GUI.skin = previousSkin;
    }

    void OnDestroy()
    {
        if (_panelSkin != null) Destroy(_panelSkin);
        if (chineseFont != null) Destroy(chineseFont);
    }
}
