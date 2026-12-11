using UnityEngine;

/// <summary>
/// 游戏流程管理：统计场景内小怪数量，全部清完判定胜利；玩家死亡判定失败。
/// 单例，供 UI 查询状态。
/// </summary>
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    public int TotalEnemies { get; private set; }
    public int AliveEnemies { get; private set; }
    public bool GameWon { get; private set; }
    public bool GameLost { get; private set; }

    private PlayerHealth playerHealth;

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        // 统计所有小怪并订阅死亡事件
        var enemies = FindObjectsByType<EnemyHealth>(FindObjectsSortMode.None);
        TotalEnemies = enemies.Length;
        AliveEnemies = TotalEnemies;
        foreach (var e in enemies)
            e.OnDeath += HandleEnemyDeath;

        // 订阅玩家死亡
        var player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            playerHealth = player.GetComponent<PlayerHealth>();
            if (playerHealth != null) playerHealth.OnDeath += HandlePlayerDeath;
        }
    }

    void HandleEnemyDeath(EnemyHealth enemy)
    {
        AliveEnemies = Mathf.Max(0, AliveEnemies - 1);
        if (AliveEnemies == 0 && !GameLost)
            GameWon = true;
    }

    void HandlePlayerDeath()
    {
        GameLost = true;
    }
}
