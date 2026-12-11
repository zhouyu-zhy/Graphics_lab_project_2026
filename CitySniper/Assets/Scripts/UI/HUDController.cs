using UnityEngine;

/// <summary>
/// HUD：准星、血量、剩余敌人、胜负提示、操作说明。
/// 用 IMGUI 绘制（无需 UGUI Canvas 预制体，稳定可靠）。
/// 屏幕文字使用英文，保证打包 exe 时默认字体也能正常显示。
/// </summary>
public class HUDController : MonoBehaviour
{
    public PlayerHealth playerHealth;
    public GameManager game;

    void Start()
    {
        if (game == null) game = GameManager.Instance;
        if (playerHealth == null)
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) playerHealth = p.GetComponent<PlayerHealth>();
        }
    }

    void OnGUI()
    {
        // 准星（屏幕中心小十字）
        float cx = Screen.width / 2f;
        float cy = Screen.height / 2f;
        GUI.color = new Color(1f, 1f, 1f, 0.8f);
        GUI.DrawTexture(new Rect(cx - 10, cy - 1, 20, 2), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(cx - 1, cy - 10, 2, 20), Texture2D.whiteTexture);
        GUI.color = Color.white;

        // 血量条（左上）
        if (playerHealth != null)
        {
            float ratio = Mathf.Clamp01(playerHealth.Current / playerHealth.maxHealth);
            GUI.Label(new Rect(20, 15, 200, 22), $"HP: {playerHealth.Current:0}/{playerHealth.maxHealth:0}");
            GUI.color = new Color(0.2f, 0.2f, 0.2f, 0.8f);
            GUI.DrawTexture(new Rect(20, 38, 200, 14), Texture2D.whiteTexture);
            GUI.color = Color.Lerp(Color.red, Color.green, ratio);
            GUI.DrawTexture(new Rect(20, 38, 200 * ratio, 14), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        // 剩余敌人（右上）
        if (game != null)
            GUI.Label(new Rect(Screen.width - 220, 15, 200, 22),
                $"Enemies left: {game.AliveEnemies} / {game.TotalEnemies}");

        // 操作说明（底部）
        GUI.Label(new Rect(20, Screen.height - 40, 700, 22),
            "WASD move | Shift run | Space jump | Left click fire | Right click aim | Esc release cursor | F1 quality panel");

        // 胜负提示（居中）
        if (game != null)
        {
            if (game.GameWon)
                DrawCenter("MISSION COMPLETE", Color.green);
            else if (game.GameLost)
                DrawCenter("YOU DIED", Color.red);
        }
    }

    void DrawCenter(string text, Color color)
    {
        var style = new GUIStyle(GUI.skin.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 42,
            fontStyle = FontStyle.Bold
        };
        style.normal.textColor = color;
        GUI.Label(new Rect(0, Screen.height / 2f - 60, Screen.width, 60), text, style);
    }
}
