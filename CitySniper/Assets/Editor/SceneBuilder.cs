using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System.Collections.Generic;

/// <summary>
/// 一键生成可玩的「城市狙击」演示场景。
/// 使用：Unity 菜单 Tools → CitySniper → Build Scene。
/// 会自动创建：光照、地面(沥青路+草地)、玻璃建筑、玩家(第一人称+狙击枪)、小怪、
/// 游戏管理/HUD/质量面板/后处理后 Volume，并保存为 Assets/Scenes/CitySniper.unity。
/// 注意：本脚本不修改已有场景，会新建场景并覆盖保存同名文件。
/// </summary>
public static class SceneBuilder
{
    const string ScenePath = "Assets/Scenes/CitySniper.unity";

    [MenuItem("Tools/CitySniper/Build Scene")]
    public static void BuildScene()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (System.IO.File.Exists(ScenePath) &&
            !EditorUtility.DisplayDialog("重建演示场景", "将覆盖 CitySniper.unity 和生成的材质、后处理配置。", "重建", "取消"))
            return;

        if (!AssetDatabase.IsValidFolder("Assets/Materials"))
            AssetDatabase.CreateFolder("Assets", "Materials");
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 1. 光照：低角度太阳（清晨/黄昏），暖色
        var sunGo = new GameObject("Sun (Directional Light)");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.92f, 0.78f);
        sun.intensity = 1.4f;
        sun.shadows = LightShadows.Soft;
        sunGo.transform.rotation = Quaternion.Euler(18f, 35f, 0f); // 低角度

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.45f, 0.52f, 0.65f);
        RenderSettings.ambientEquatorColor = new Color(0.35f, 0.33f, 0.3f);
        RenderSettings.ambientGroundColor = new Color(0.18f, 0.16f, 0.14f);
        RenderSettings.fog = true;
        RenderSettings.fogColor = new Color(0.62f, 0.66f, 0.72f);
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.012f;

        // 2. 材质
        var grassMat = MakeLit("M_Grass", new Color(0.32f, 0.42f, 0.22f), 0f, 0.15f);
        var asphaltMat = MakeLit("M_Asphalt", new Color(0.14f, 0.14f, 0.15f), 0f, 0.35f);
        var concreteMat = MakeLit("M_Concrete", new Color(0.55f, 0.55f, 0.53f), 0f, 0.25f);
        var glassMat = MakeGlass("M_Glass", new Color(0.5f, 0.7f, 0.85f), 0.6f, 0.95f);
        var metalMat = MakeLit("M_Metal", new Color(0.6f, 0.6f, 0.63f), 0.9f, 0.8f);
        var gunMat = MakeLit("M_Gun", new Color(0.12f, 0.12f, 0.12f), 0.8f, 0.7f);
        var enemyMat = MakeLit("M_Enemy", new Color(0.7f, 0.15f, 0.12f), 0.1f, 0.3f);

        // 3. 地面：草地大平面 + 沥青路（十字）
        var grass = GameObject.CreatePrimitive(PrimitiveType.Plane);
        grass.name = "Ground_Grass";
        grass.transform.localScale = new Vector3(20f, 1f, 20f); // 200x200 m
        grass.transform.position = Vector3.zero;
        grass.GetComponent<MeshRenderer>().sharedMaterial = grassMat;

        CreateBox("Road_X", new Vector3(0, 0.02f, 0), new Vector3(14, 0.1f, 160), asphaltMat);
        // 两段支路与主路边缘相接，消除十字路口重叠表面的深度闪烁。
        CreateBox("Road_Z_West", new Vector3(-43.5f, 0.02f, 0), new Vector3(73, 0.1f, 14), asphaltMat);
        CreateBox("Road_Z_East", new Vector3(43.5f, 0.02f, 0), new Vector3(73, 0.1f, 14), asphaltMat);

        // 4. 建筑：沿路两侧摆放方块，部分为玻璃幕墙
        BuildBuildings(concreteMat, glassMat, metalMat);

        // 5. 玩家（第一人称 + 狙击枪）
        var player = BuildPlayer(gunMat);

        // 6. 小怪：几个胶囊体
        BuildEnemies(enemyMat, player.transform);

        // 7. 后处理 Volume（Bloom/景深/色调映射/暗角）
        var volumeProfile = BuildPostProcessVolume();

        // 8. 管理器系统
        var quality = BuildManagers(volumeProfile, player);
        CitySurfaceBuilder.Apply(quality, asphaltMat, grassMat, concreteMat, metalMat);

        // 保存场景
        System.IO.Directory.CreateDirectory("Assets/Scenes");
        EditorSceneManager.SaveScene(scene, ScenePath);
        AddSceneToBuildSettings(ScenePath);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[SceneBuilder] 场景已生成: " + ScenePath + "，可直接 Play 试玩。");
        EditorUtility.DisplayDialog("完成", "场景已生成：\n" + ScenePath + "\n\n直接点击 Play 即可试玩。", "OK");
    }

    // ---------------- 玩家 ----------------
    static GameObject BuildPlayer(Material gunMat)
    {
        var player = new GameObject("Player");
        player.tag = "Player";
        player.transform.position = new Vector3(0, 1.1f, -8f);

        var cc = player.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.35f;
        cc.center = new Vector3(0, 0.0f, 0f);

        var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        body.name = "Body";
        body.transform.SetParent(player.transform, false);
        body.transform.localPosition = new Vector3(0, 0f, 0f);
        body.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
        Object.DestroyImmediate(body.GetComponent<Collider>());
        body.GetComponent<MeshRenderer>().sharedMaterial = gunMat;

        // 相机（作为头部俯仰的 pivot）
        var camGo = new GameObject("PlayerCamera");
        camGo.tag = "MainCamera";
        camGo.transform.SetParent(player.transform, false);
        camGo.transform.localPosition = new Vector3(0, 0.65f, 0f);
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 60f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 1000f;
        camGo.AddComponent<AudioListener>();
        var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
        camData.renderPostProcessing = true;
        camData.antialiasing = AntialiasingMode.TemporalAntiAliasing;

        // 狙击枪（占位：拉长的方块，右前方）
        var gun = GameObject.CreatePrimitive(PrimitiveType.Cube);
        gun.name = "SniperRifle";
        gun.transform.SetParent(camGo.transform, false);
        gun.transform.localPosition = new Vector3(0.28f, -0.22f, 0.55f);
        gun.transform.localScale = new Vector3(0.08f, 0.1f, 0.85f);
        Object.DestroyImmediate(gun.GetComponent<Collider>());
        gun.GetComponent<MeshRenderer>().sharedMaterial = gunMat;

        // 枪口点（在枪前端）
        var muzzle = new GameObject("MuzzlePoint");
        muzzle.transform.SetParent(gun.transform, false);
        muzzle.transform.localPosition = new Vector3(0, 0, 0.55f);

        // 组件
        var fpc = player.AddComponent<FirstPersonController>();
        fpc.cameraPivot = camGo.transform;
        player.AddComponent<PlayerHealth>();

        var wc = gun.AddComponent<WeaponController>();
        wc.playerCamera = cam;
        wc.muzzlePoint = muzzle.transform;
        wc.normalFOV = 60f;
        wc.viewMagnification = 1.25f;

        return player;
    }

    // ---------------- 建筑 ----------------
    static void BuildBuildings(Material concrete, Material glass, Material metal)
    {
        var parent = new GameObject("Buildings");
        var rng = new System.Random(2026);
        // 沿 X 路两侧、Z 路两侧摆放
        for (int i = 0; i < 10; i++)
        {
            float z = -60 + i * 13f;
            for (int side = -1; side <= 1; side += 2)
            {
                if (rng.NextDouble() < 0.25) continue;
                float x = side * (10f + (float)rng.NextDouble() * 12f);
                float h = 8f + (float)rng.NextDouble() * 22f;
                bool isGlass = rng.NextDouble() < 0.45;
                var b = CreateBox("Building", new Vector3(x, h / 2f, z),
                    new Vector3(7f, h, 7f), isGlass ? glass : concrete, parent.transform);
                // 顶部加个金属装饰条
                CreateBox("Rim", new Vector3(x, h + 0.2f, z), new Vector3(7.2f, 0.4f, 7.2f), metal, parent.transform);
            }
        }
    }

    // ---------------- 敌人 ----------------
    static void BuildEnemies(Material enemyMat, Transform player)
    {
        var parent = new GameObject("Enemies");
        var positions = new[]
        {
            new Vector3(-4, 1, 12), new Vector3(5, 1, 18), new Vector3(-8, 1, 26),
            new Vector3(9, 1, 30), new Vector3(0, 1, 38), new Vector3(-6, 1, 44)
        };
        foreach (var p in positions)
        {
            var e = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            e.name = "Enemy";
            e.transform.SetParent(parent.transform, false);
            e.transform.position = p;
            e.transform.localScale = new Vector3(0.7f, 0.9f, 0.7f);
            e.GetComponent<MeshRenderer>().sharedMaterial = enemyMat;

            var cc = e.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.35f;
            // 胶囊自身已有 CapsuleCollider，移除以免与 CharacterController 冲突
            Object.DestroyImmediate(e.GetComponent<CapsuleCollider>());

            e.AddComponent<EnemyHealth>();
            var ai = e.AddComponent<EnemyAI>();
            ai.player = player;
        }
    }

    // ---------------- 后处理 ----------------
    static VolumeProfile BuildPostProcessVolume()
    {
        var go = new GameObject("PostProcess Volume");
        var vol = go.AddComponent<Volume>();
        vol.isGlobal = true;

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        System.IO.Directory.CreateDirectory("Assets/Settings");
        AssetDatabase.CreateAsset(profile, "Assets/Settings/CitySniperVolume.asset");
        vol.sharedProfile = profile;

        var bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(1.0f);
        bloom.threshold.Override(1.0f);

        var tonemap = profile.Add<Tonemapping>(true);
        tonemap.mode.Override(TonemappingMode.ACES);

        var dof = profile.Add<DepthOfField>(true);
        dof.mode.Override(DepthOfFieldMode.Bokeh);
        dof.focalLength.Override(10f);
        dof.aperture.Override(5.6f);
        dof.focusDistance.Override(10f);
        dof.active = false;

        var vignette = profile.Add<Vignette>(true);
        vignette.intensity.Override(0.25f);

        var color = profile.Add<ColorAdjustments>(true);
        color.contrast.Override(8f);
        color.saturation.Override(8f);

        foreach (var component in profile.components)
            if (!AssetDatabase.Contains(component))
                AssetDatabase.AddObjectToAsset(component, profile);
        EditorUtility.SetDirty(profile);
        return profile;
    }

    // ---------------- 管理器 ----------------
    static GraphicsQualityManager BuildManagers(VolumeProfile profile, GameObject player)
    {
        var sys = new GameObject("GameSystems");

        var gm = sys.AddComponent<GameManager>();

        var cam = player.GetComponentInChildren<Camera>();
        var gun = player.GetComponentInChildren<WeaponController>();
        var volume = Object.FindFirstObjectByType<Volume>();

        var qm = sys.AddComponent<GraphicsQualityManager>();
        qm.mainCamera = cam;
        qm.postProcessVolume = volume;
        if (gun != null) qm.gunRenderer = gun.GetComponent<Renderer>();

        var panel = sys.AddComponent<QualityPanelUI>();
        panel.quality = qm;

        var hud = sys.AddComponent<HUDController>();
        hud.playerHealth = player.GetComponent<PlayerHealth>();
        hud.game = gm;

        // 让武器脚本拿到后处理 Volume（用于开镜景深）
        if (gun != null) gun.postProcessVolume = volume;
        return qm;
    }

    // ---------------- 工具方法 ----------------
    static GameObject CreateBox(string name, Vector3 pos, Vector3 scale, Material mat, Transform parent = null)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.position = pos;
        go.transform.localScale = scale;
        if (parent != null) go.transform.SetParent(parent, true);
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    static Material MakeLit(string name, Color color, float metallic, float smoothness)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        var m = new Material(shader);
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smoothness);
        System.IO.Directory.CreateDirectory("Assets/Materials");
        AssetDatabase.CreateAsset(m, $"Assets/Materials/{name}.mat");
        return m;
    }

    static Material MakeGlass(string name, Color tint, float metallic, float smoothness)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        var m = new Material(shader);
        m.SetColor("_BaseColor", new Color(tint.r, tint.g, tint.b, 0.28f));
        m.SetFloat("_Metallic", metallic);
        m.SetFloat("_Smoothness", smoothness);
        // 透明配置
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHATEST_ON");
        m.renderQueue = (int)RenderQueue.Transparent;
        m.SetShaderPassEnabled("SRPDefaultUnlit", false);
        System.IO.Directory.CreateDirectory("Assets/Materials");
        AssetDatabase.CreateAsset(m, $"Assets/Materials/{name}.mat");
        return m;
    }

    static void AddSceneToBuildSettings(string scenePath)
    {
        var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        if (!scenes.Exists(s => s.path == scenePath))
        {
            scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
