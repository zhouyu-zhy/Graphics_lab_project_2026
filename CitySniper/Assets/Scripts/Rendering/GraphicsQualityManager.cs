using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System.Reflection;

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

    void Awake()
    {
        if (mainCamera == null) mainCamera = Camera.main;
        EnsureRuntimeAsset();
    }

    void Start()
    {
        ApplyTier(CurrentTier);
        HarborDistrict.Install(this);
    }

    void EnsureRuntimeAsset()
    {
        if (runtimeAsset != null) return;
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset cur)
        {
            runtimeAsset = Instantiate(cur);
            GraphicsSettings.defaultRenderPipeline = runtimeAsset;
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
                    runtimeAsset.shadowDistance = 30f;
                    runtimeAsset.shadowCascadeCount = 2;
                    runtimeAsset.mainLightShadowmapResolution = 1024;
                    break;
                case 1:
                    runtimeAsset.shadowDistance = 55f;
                    runtimeAsset.shadowCascadeCount = 3;
                    runtimeAsset.mainLightShadowmapResolution = 2048;
                    break;
                case 2:
                    runtimeAsset.shadowDistance = 80f;
                    runtimeAsset.shadowCascadeCount = 4;
                    runtimeAsset.mainLightShadowmapResolution = 4096;
                    break;
            }
        }
        ApplyAA(CurrentTier);
        ApplyBloom(CurrentTier);
        ApplyTextureTier(CurrentTier);
    }

    void ApplyAA(int tier)
    {
        if (mainCamera == null) return;
        var data = mainCamera.GetUniversalAdditionalCameraData();
        if (data == null) return;
        data.antialiasing = tier switch
        {
            0 => AntialiasingMode.FastApproximateAntialiasing,
            1 => AntialiasingMode.SubpixelMorphologicalAntiAliasing,
            _ => AntialiasingMode.TemporalAntiAliasing
        };
    }

    void ApplyBloom(int tier)
    {
        if (postProcessVolume == null || postProcessVolume.profile == null) return;
        if (postProcessVolume.profile.TryGet(out Bloom bloom))
        {
            bloom.active = tier >= 1;
            bloom.intensity.value = tier == 2 ? .19f : .1f;
        }
    }

    void ApplyTextureTier(int tier)
    {
        if (gunRenderer == null || gunTextures == null || gunTextures.Length == 0) return;
        int idx = 2 - tier; // 高->0 中->1 低->2
        if (idx >= 0 && idx < gunTextures.Length && gunTextures[idx] != null)
            gunRenderer.material.mainTexture = gunTextures[idx];
    }

    /// <summary>开关某个 Renderer Feature（按名称模糊匹配，如 "ssao" / "reflection"）。</summary>
    public void SetRendererFeature(string nameContains, bool active)
    {
        EnsureRuntimeAsset();
        if (runtimeAsset == null) return;
        var field = typeof(UniversalRenderPipelineAsset)
            .GetField("m_RendererDataList", BindingFlags.NonPublic | BindingFlags.Instance);
        if (field == null) return;
        if (field.GetValue(runtimeAsset) is not ScriptableRendererData[] list) return;

        string key = nameContains.ToLower();
        foreach (var rd in list)
        {
            if (rd == null) continue;
            foreach (var f in rd.rendererFeatures)
            {
                if (f != null && f.name.ToLower().Contains(key))
                    f.SetActive(active);
            }
        }
    }
}
