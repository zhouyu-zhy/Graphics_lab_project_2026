using UnityEngine;
using System;

/// <summary>
/// 小怪血量：被子弹命中掉血，死亡时通知 GameManager 并销毁自身。
/// 死亡时触发事件，供游戏流程统计剩余敌人。
/// </summary>
public class EnemyHealth : MonoBehaviour
{
    public float maxHealth = 100f;
    public event Action<EnemyHealth> OnDeath;

    private float current;
    private bool dead;

    void Awake()
    {
        current = maxHealth;
    }

    public void TakeDamage(float amount)
    {
        if (dead) return;
        current -= amount;
        if (current <= 0f) Die();
    }

    void Die()
    {
        dead = true;
        OnDeath?.Invoke(this);
        // 简单死亡表现：下沉消失（避免直接消失太突兀）
        Destroy(gameObject);
    }
}
