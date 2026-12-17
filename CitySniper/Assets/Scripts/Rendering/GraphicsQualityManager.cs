using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;

/// <summary>
/// 图形质量档位管理（答辩核心）：运行时统一切换阴影 / 抗锯齿 / 后处理 / 贴图 / 渲染特性。
/// - 阴影：克隆 URP 管线资源后修改距离、级联、阴影贴图分辨率
/// - 抗锯齿：切换相机 FXAA / SMAA / TAA
/// - 后处理：通过 Volume 调整 Bloom
/// - 贴图：切换枪械贴图分辨率
/// - 渲染特性：通过反射开关 SSAO / SSR 等 Renderer Feature
/// </summary>
public class GraphicsQualityManager : MonoBehaviour
{
    [Header("引用")]
    public Volume postProcessVolume;
    public Camera mainCamera;

    [Header("贴图档位（通过枪展示）")]
    public Renderer gunRenderer;
    public Texture2D[] gunTextures; // 依次：高 / 中 / 低

    [System.Serializable]
    public class SurfaceGroup
    {
        public MeshRenderer[] targets;
        public Material plain;
        public Material textured;
    }

    [Header("城市材质对比")]
    public SurfaceGroup[] citySurfaces = System.Array.Empty<SurfaceGroup>();
    public bool CityTexturesEnabled { get; private set; } = true;

    public void SetCityTextures(bool enabled)
    {
        foreach (var group in citySurfaces)
        {
            var material = enabled ? group.textured : group.plain;
            if (!material) continue;
            foreach (var target in group.targets)
                if (target) target.sharedMaterial = material;
        }
        CityTexturesEnabled = enabled;
        if (TryGetComponent<HarborDistrict>(out var district)) district.SetDetail(enabled);
    }

    public int CurrentTier { get; private set; } = 2; // 0=低 1=中 2=高

    private UniversalRenderPipelineAsset runtimeAsset;
    private RenderPipelineAsset previousQualityPipeline;
    private RenderPipelineAsset previousDefaultPipeline;
    private bool installedRuntimeAsset;
    private readonly List<ScriptableRendererData> clonedRendererData = new List<ScriptableRendererData>();
    private readonly List<ScriptableRendererFeature> clonedRendererFeatures = new List<ScriptableRendererFeature>();
    private readonly List<ReflectionProbe> cityReflectionProbes = new List<ReflectionProbe>();
    private readonly List<GameObject> reflectionProbeObjects = new List<GameObject>();
    private Coroutine reflectionCaptureRoutine;
    private int reflectionResolution = 256;
    private bool shadowsEnabled = true;
    private int shadowResolution = 4096;
    private AntialiasingMode previousAntialiasing;
    private bool capturedAntialiasing;
    private TemporalAA.Settings previousTaaSettings;
    private bool previousRealtimeReflectionProbes;
    private readonly Dictionary<Texture, int> originalAnisotropy = new Dictionary<Texture, int>();

    void Awake()
    {
        if (mainCamera == null) mainCamera = Camera.main;
        previousQualityPipeline = QualitySettings.renderPipeline;
        previousDefaultPipeline = GraphicsSettings.defaultRenderPipeline;
        previousRealtimeReflectionProbes = QualitySettings.realtimeReflectionProbes;
        QualitySettings.realtimeReflectionProbes = true;
        if (mainCamera != null)
        {
            var cameraData = mainCamera.GetUniversalAdditionalCameraData();
            if (cameraData != null)
            {
                previousAntialiasing = cameraData.antialiasing;
                previousTaaSettings = cameraData.taaSettings;
                capturedAntialiasing = true;
            }
        }
        EnsureRuntimeAsset();
    }

    void Start()
    {
        ApplyTier(CurrentTier);
        HarborDistrict.Install(this);
        WorldBoundary.Install(mainCamera);
        ImproveSurfaceSampling();
        CreateCityReflectionProbe();
    }

    void EnsureRuntimeAsset()
    {
        if (runtimeAsset != null) return;
        if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset cur) return;

        runtimeAsset = Instantiate(cur);
        runtimeAsset.name = cur.name + " (Runtime)";
        CloneRendererData(cur, runtimeAsset);
        GraphicsSettings.defaultRenderPipeline = runtimeAsset;
        QualitySettings.renderPipeline = runtimeAsset;
        installedRuntimeAsset = true;
    }

    void CloneRendererData(UniversalRenderPipelineAsset source, UniversalRenderPipelineAsset destination)
    {
        var field = typeof(UniversalRenderPipelineAsset)
            .GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance);
        if (field == null || field.GetValue(source) is not ScriptableRendererData[] sourceList) return;

        var cloned = new ScriptableRendererData[sourceList.Length];
        for (int i = 0; i < sourceList.Length; i++)
        {
            if (sourceList[i] == null) continue;
            cloned[i] = Instantiate(sourceList[i]);
            cloned[i].name = sourceList[i].name + " (Runtime)";
            clonedRendererData.Add(cloned[i]);
            var featureField = typeof(ScriptableRendererData)
                .GetField("m_RendererFeatures", BindingFlags.NonPublic | BindingFlags.Instance);
            if (featureField == null || featureField.GetValue(cloned[i]) is not List<ScriptableRendererFeature> sourceFeatures)
                continue;
            var features = new List<ScriptableRendererFeature>(sourceFeatures.Count);
            foreach (var sourceFeature in sourceFeatures)
            {
                if (sourceFeature == null) { features.Add(null); continue; }
                var cloneFeature = Instantiate(sourceFeature);
                cloneFeature.name = sourceFeature.name + " (Runtime)";
                features.Add(cloneFeature);
                clonedRendererFeatures.Add(cloneFeature);
            }
            featureField.SetValue(cloned[i], features);
        }
        field.SetValue(destination, cloned);
    }

    void ImproveSurfaceSampling()
    {
        foreach (var group in citySurfaces)
        {
            if (!group.textured) continue;
            foreach (string property in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap" })
            {
                var texture = group.textured.GetTexture(property);
                if (!texture || originalAnisotropy.ContainsKey(texture)) continue;
                originalAnisotropy.Add(texture, texture.anisoLevel);
                texture.anisoLevel = 8;
            }
        }
    }

    void CreateCityReflectionProbe()
    {
        foreach (float z in new[] { -52f, 0f, 52f })
        {
            var probeObject = new GameObject("City Local Reflection Probe " + z);
            reflectionProbeObjects.Add(probeObject);
            probeObject.transform.position = new Vector3(0f, 10f, z);
            var probe = probeObject.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
            probe.resolution = reflectionResolution;
            probe.cullingMask = ~(1 << ScopeDisplay.ViewModelLayer);
            probe.hdr = true;
            probe.clearFlags = ReflectionProbeClearFlags.Skybox;
            probe.nearClipPlane = .3f;
            probe.farClipPlane = 220f;
            probe.intensity = 1f;
            probe.boxProjection = true;
            probe.blendDistance = 8f;
            probe.size = new Vector3(190f, 65f, 80f);
            probe.center = Vector3.zero;
            cityReflectionProbes.Add(probe);
        }
        reflectionCaptureRoutine = StartCoroutine(CaptureCityReflectionAfterSetup());
    }

    IEnumerator CaptureCityReflectionAfterSetup()
    {
        yield return null;
        yield return null;
        foreach (var probe in cityReflectionProbes)
        {
            if (probe && probe.enabled && probe.gameObject.activeInHierarchy)
            {
                int renderId = probe.RenderProbe();
                while (probe && !probe.IsFinishedRendering(renderId)) yield return null;
            }
        }
        reflectionCaptureRoutine = null;
    }

    public bool CityReflectionsEnabled { get; private set; } = true;
    public bool ShadowsEnabled => shadowsEnabled;
    public int ShadowResolution => shadowResolution;
    public void SetShadowsEnabled(bool enabled)
    {
        if (shadowsEnabled == enabled) return;
        shadowsEnabled = enabled;
        EnsureRuntimeAsset();
        if (runtimeAsset == null) return;
        runtimeAsset.shadowDistance = enabled ? (CurrentTier == 0 ? 30f : CurrentTier == 1 ? 55f : 80f) : 0f;
    }
    M700ViewModel m700;
    public bool GunTextureTiersAvailable => (m700 && m700.Ready) ||
        (gunRenderer != null && gunTextures != null && gunTextures.Length >= 3);
    public int GunTextureResolution => m700 ? m700.TextureResolution : 0;
    public void RegisterM700(M700ViewModel visual) => m700 = visual;
    public void SetGunTextureTier(int tier) => ApplyTextureTier(Mathf.Clamp(tier, 0, 2));
    public int ReflectionResolution => reflectionResolution;
    public bool BloomEnabled { get; private set; } = true;
    public bool BloomAvailable => postProcessVolume != null && postProcessVolume.profile != null && postProcessVolume.profile.TryGet(out Bloom _);

    public string CurrentAALabel => mainCamera == null ? "不可用" : mainCamera.GetUniversalAdditionalCameraData().antialiasing switch
    {
        AntialiasingMode.FastApproximateAntialiasing => "FXAA",
        AntialiasingMode.SubpixelMorphologicalAntiAliasing => "SMAA",
        AntialiasingMode.TemporalAntiAliasing => "TAA",
        _ => "关闭"
    };

    public void SetCityReflections(bool enabled)
    {
        CityReflectionsEnabled = enabled;
        foreach (var probe in cityReflectionProbes)
        {
            if (!probe) continue;
            bool wasEnabled = probe.enabled;
            probe.enabled = enabled;
            if (enabled && !wasEnabled) probe.RenderProbe();
        }
    }

    public void SetReflectionResolution(int resolution)
    {
        int next = resolution <= 128 ? 128 : 256;
        if (next == reflectionResolution) return;
        reflectionResolution = next;
        foreach (var probe in cityReflectionProbes)
        {
            if (!probe) continue;
            probe.resolution = reflectionResolution;
            if (probe.enabled && reflectionCaptureRoutine == null) probe.RenderProbe();
        }
    }

    public void ApplyTier(int tier)
    {
        CurrentTier = Mathf.Clamp(tier, 0, 2);
        EnsureRuntimeAsset();
        if (runtimeAsset != null)
        {
            switch (CurrentTier)
            {
                case 0:
                    runtimeAsset.shadowDistance = shadowsEnabled ? 30f : 0f;
                    runtimeAsset.shadowCascadeCount = 2;
                    shadowResolution = 1024;
                    runtimeAsset.mainLightShadowmapResolution = shadowsEnabled ? shadowResolution : 256;
                    SetReflectionResolution(128);
                    break;
                case 1:
                    runtimeAsset.shadowDistance = shadowsEnabled ? 55f : 0f;
                    runtimeAsset.shadowCascadeCount = 3;
                    shadowResolution = 2048;
                    runtimeAsset.mainLightShadowmapResolution = shadowsEnabled ? shadowResolution : 256;
                    SetReflectionResolution(128);
                    break;
                case 2:
                    runtimeAsset.shadowDistance = shadowsEnabled ? 80f : 0f;
                    runtimeAsset.shadowCascadeCount = 4;
                    shadowResolution = 4096;
                    runtimeAsset.mainLightShadowmapResolution = shadowsEnabled ? shadowResolution : 256;
                    SetReflectionResolution(256);
                    break;
            }
        }
        ApplyAA(CurrentTier);
        ApplyBloom(CurrentTier);
        ApplyTextureTier(CurrentTier);
    }

    void ApplyAA(int tier)
    {
        SetAA(tier switch
        {
            0 => AntialiasingMode.FastApproximateAntialiasing,
            1 => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
            _ => AntialiasingMode.TemporalAntiAliasing
        });
    }

    public void SetAA(AntialiasingMode mode)
    {
        if (mainCamera == null) return;
        var data = mainCamera.GetUniversalAdditionalCameraData();
        if (data == null) return;
        data.antialiasing = mode;
        if (mode == AntialiasingMode.TemporalAntiAliasing)
        {
            data.taaSettings.contrastAdaptiveSharpening = .4f;
            data.taaSettings.mipBias = -.25f;
        }
    }

    void ApplyBloom(int tier)
    {
        if (postProcessVolume == null || postProcessVolume.profile == null) return;
        if (postProcessVolume.profile.TryGet(out Bloom bloom))
        {
            BloomEnabled = tier >= 1;
            bloom.active = BloomEnabled;
            bloom.intensity.value = tier == 2 ? .19f : .1f;
        }
    }

    public void SetBloomEnabled(bool enabled)
    {
        BloomEnabled = enabled;
        if (postProcessVolume != null && postProcessVolume.profile != null &&
            postProcessVolume.profile.TryGet(out Bloom bloom))
            bloom.active = enabled;
    }

    void ApplyTextureTier(int tier)
    {
        if (m700 && m700.Ready)
        {
            m700.ApplyTextureTier(tier);
            return;
        }
        if (gunRenderer == null || gunTextures == null || gunTextures.Length == 0) return;
        int idx = 2 - tier; // 高->0 中->1 低->2
        if (idx >= 0 && idx < gunTextures.Length && gunTextures[idx] != null)
            gunRenderer.material.mainTexture = gunTextures[idx];
    }

    public bool HasRendererFeature(string nameContains) => FindRendererFeatures(nameContains, _ => { });

    public bool GetRendererFeatureState(string nameContains, bool fallback)
    {
        bool state = true;
        return FindRendererFeatures(nameContains, feature => state &= feature.isActive) ? state : fallback;
    }

    bool FindRendererFeatures(string nameContains, System.Action<ScriptableRendererFeature> action)
    {
        EnsureRuntimeAsset();
        if (runtimeAsset == null || string.IsNullOrEmpty(nameContains)) return false;
        var field = typeof(UniversalRenderPipelineAsset)
            .GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance);
        if (field == null || field.GetValue(runtimeAsset) is not ScriptableRendererData[] list) return false;
        string key = nameContains.ToLowerInvariant();
        bool found = false;
        foreach (var rd in list)
        {
            if (rd == null) continue;
            foreach (var feature in rd.rendererFeatures)
            {
                if (feature == null || !feature.name.ToLowerInvariant().Contains(key)) continue;
                found = true;
                action(feature);
            }
        }
        return found;
    }

    /// <summary>开关已配置的 Renderer Feature（如 SSAO）。</summary>
    public bool SetRendererFeature(string nameContains, bool active)
    {
        EnsureRuntimeAsset();
        if (runtimeAsset == null || string.IsNullOrEmpty(nameContains)) return false;
        var field = typeof(UniversalRenderPipelineAsset)
            .GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance);
        if (field == null || field.GetValue(runtimeAsset) is not ScriptableRendererData[] list) return false;

        string key = nameContains.ToLowerInvariant();
        bool found = false;
        foreach (var rd in list)
        {
            if (rd == null) continue;
            foreach (var feature in rd.rendererFeatures)
            {
                if (feature == null || !feature.name.ToLowerInvariant().Contains(key)) continue;
                feature.SetActive(active);
                found = true;
            }
        }
        return found;
    }

    void OnDestroy()
    {
        if (reflectionCaptureRoutine != null) StopCoroutine(reflectionCaptureRoutine);
        if (installedRuntimeAsset)
        {
            if (QualitySettings.renderPipeline == runtimeAsset)
                QualitySettings.renderPipeline = previousQualityPipeline;
            if (GraphicsSettings.defaultRenderPipeline == runtimeAsset)
                GraphicsSettings.defaultRenderPipeline = previousDefaultPipeline;
        }
        if (capturedAntialiasing && mainCamera != null && mainCamera.TryGetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>(out var cameraData))
        {
            cameraData.antialiasing = previousAntialiasing;
            cameraData.taaSettings = previousTaaSettings;
        }
        QualitySettings.realtimeReflectionProbes = previousRealtimeReflectionProbes;
        foreach (var item in originalAnisotropy)
            if (item.Key) item.Key.anisoLevel = item.Value;
        foreach (var feature in clonedRendererFeatures)
            if (feature) Destroy(feature);
        foreach (var data in clonedRendererData)
            if (data) Destroy(data);
        foreach (var probeObject in reflectionProbeObjects)
            if (probeObject) Destroy(probeObject);
        if (runtimeAsset) Destroy(runtimeAsset);
    }
}
