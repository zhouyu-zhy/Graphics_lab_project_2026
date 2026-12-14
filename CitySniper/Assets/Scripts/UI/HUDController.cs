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
    WeaponController controls;
    FirstPersonController movement;
    GUIStyle digits, caption;

    void Start()
    {
        if (Camera.main) controls = Camera.main.GetComponentInChildren<WeaponController>();
        if (Camera.main) movement = Camera.main.GetComponentInParent<FirstPersonController>();
        if (game == null) game = GameManager.Instance;
        if (playerHealth == null)
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) playerHealth = p.GetComponent<PlayerHealth>();
        }
    }

    void OnGUI()
    {
        var display = controls ? controls.Display : null;
        if (display) display.Draw();
        float crosshair = display ? 1f - Mathf.SmoothStep(0, 1, display.Blend * 2f) : 1f;
        if (crosshair > 0)
        {
            float cx = Screen.width / 2f;
            float cy = Screen.height / 2f;
            GUI.color = new Color(1f, 1f, 1f, .8f * crosshair);
            GUI.DrawTexture(new Rect(cx - 10, cy - 1, 20, 2), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(cx - 1, cy - 10, 2, 20), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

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

        if (movement)
        {
            string pose = movement.IsRunning ? "RUN" : movement.Stance == FirstPersonController.Pose.Prone ? "PRONE" :
                movement.Stance == FirstPersonController.Pose.Crouching ? "CROUCH" : "STAND";
            GUI.Label(new Rect(20, Screen.height - 65, 400, 22), pose +
                (movement.Blocked ? "   /   NO HEADROOM" : "") +
                (controls && controls.IsAiming ? "   /   RED DOT  1.25x" : ""));
        }
        GUI.Label(new Rect(20, Screen.height - 40, Mathf.Max(0,Screen.width - 252), 40),
            "WASD move | Shift run | C crouch | Z prone | Space jump | Q/E lean | Wheel swap | R reload | F1 quality");
        if (controls && controls.KnifeEquipped)
        {
            GUI.Box(new Rect(Screen.width-219,Screen.height-86,198,60),"KNIFE\nLMB  /  MELEE\nWHEEL  /  SWITCH");
        }
        else if (controls) DrawAmmo(controls.Ammo);

        // 胜负提示（居中）
        if (game != null)
        {
            if (game.GameWon)
                DrawCenter("MISSION COMPLETE", Color.green);
            else if (game.GameLost)
                DrawCenter("YOU DIED", Color.red);
        }
    }

    void DrawAmmo(WeaponController.AmmoState ammo)
    {
        if (Event.current.type != EventType.Repaint) return;
        digits ??= new GUIStyle(GUI.skin.label) {fontSize=39,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleRight};
        caption ??= new GUIStyle(GUI.skin.label) {fontSize=13,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleLeft};
        float x=Screen.width-219, y=Screen.height-104;
        var old = GUI.color;
        var accent = ammo.Reloading ? new Color(.45f,.91f,.9f) :
            ammo.Loaded<=9 ? new Color(1,.43f,.23f) : new Color(.98f,.76f,.38f);
        void Bar(float dx,float dy,float w,float h, Color color)
        {
            GUI.color=color;
            GUI.DrawTexture(new Rect(x+dx,y+dy,w,h),Texture2D.whiteTexture);
        }
        Bar(0,0,198,83,new Color(.035f,.065f,.084f,.83f));
        Bar(0,0,3,83,accent);
        float fill=ammo.Reloading ? ammo.Progress : ammo.Loaded/(float)WeaponController.AmmoState.Capacity;
        for(int i=0;i<45;i++)
            Bar(11+4*i,69,3,5,i<Mathf.RoundToInt(45*fill) ? accent : new Color(.29f,.34f,.38f));
        GUI.color=Color.white;
        digits.normal.textColor=ammo.Loaded<=9 ? accent : Color.white;
        caption.normal.textColor=accent;
        string state=ammo.Reloading ? "RELOADING" : ammo.Loaded==0 ?
            (ammo.Reserve>0 ? "[R] RELOAD" : "EMPTY") : "AUTO";
        GUI.Label(new Rect(x+12,y+2,166,21),state,caption);
        GUI.Label(new Rect(x+6,y+18,66,50),ammo.Loaded.ToString("00"),digits);
        caption.normal.textColor=new Color(.84f,.88f,.9f);
        GUI.Label(new Rect(x+78,y+31,110,25),$"/   {ammo.Reserve:00}  RESERVE",caption);
        GUI.color=old;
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
