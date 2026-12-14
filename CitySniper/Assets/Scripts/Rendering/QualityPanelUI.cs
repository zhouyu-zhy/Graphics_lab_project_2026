using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 隐藏调试面板（F1 开关）：现场演示各渲染档位与后处理/反射/遮蔽的开关对比。
/// 用 IMGUI 绘制，方便快速搭建，答辩时直观展示"图形技术开关前后差异"。
/// </summary>
public class QualityPanelUI : MonoBehaviour
{
    public GraphicsQualityManager quality;
    public bool visible;

    private bool ssaoOn = true;
    private bool ssrOn = true;

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null) return;
        if (kb.f1Key.wasPressedThisFrame)
            Toggle();

        if (visible && kb.pKey.wasPressedThisFrame && quality != null && quality.citySurfaces.Length > 0)
            quality.SetCityTextures(!quality.CityTexturesEnabled);

        // 面板打开时释放鼠标
        if (visible && Cursor.lockState == CursorLockMode.Locked)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    void Toggle()
    {
        visible = !visible;
        Cursor.lockState = visible ? CursorLockMode.None : CursorLockMode.Locked;
        Cursor.visible = visible;
    }

    void OnGUI()
    {
        if (!visible || quality == null) return;

        GUILayout.BeginArea(new Rect(20, 20, 320, 360), GUI.skin.box);
        GUILayout.Label("<b>Graphics Quality Panel (F1)</b>");

        GUILayout.Label($"Tier: {quality.CurrentTier}  (0=Low 1=Mid 2=High)");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Low")) quality.ApplyTier(0);
        if (GUILayout.Button("Mid")) quality.ApplyTier(1);
        if (GUILayout.Button("High")) quality.ApplyTier(2);
        GUILayout.EndHorizontal();

        GUILayout.Space(8);
        GUILayout.Label("Renderer Features");
        if (quality.citySurfaces.Length > 0)
        {
            bool textured = GUILayout.Toggle(quality.CityTexturesEnabled, " City PBR textures (P)");
            if (textured != quality.CityTexturesEnabled)
                quality.SetCityTextures(textured);
        }

        bool newSsao = GUILayout.Toggle(ssaoOn, " SSAO (Ambient Occlusion)");
        if (newSsao != ssaoOn) { ssaoOn = newSsao; quality.SetRendererFeature("occlusion", ssaoOn); }

        bool newSsr = GUILayout.Toggle(ssrOn, " SSR (Screen Space Reflection)");
        if (newSsr != ssrOn) { ssrOn = newSsr; quality.SetRendererFeature("reflection", ssrOn); }

        GUILayout.Space(8);
        GUILayout.Label("Tip: Esc to release cursor, click to re-lock.");
        if (GUILayout.Button("Close")) Toggle();

        GUILayout.EndArea();
    }
}
