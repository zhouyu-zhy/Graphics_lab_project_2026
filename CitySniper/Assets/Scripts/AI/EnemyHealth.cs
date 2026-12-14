using UnityEngine;
using System;

/// <summary>
/// 小怪血量：被子弹命中掉血，死亡时通知 GameManager 并销毁自身。
/// 死亡时触发事件，供游戏流程统计剩余敌人。
/// </summary>
public class EnemyHealth : MonoBehaviour
{
    public const float MaxHealth = 100f;
    public enum Zone { Body, Head, Limb }
    public static float Points(Zone zone) => zone == Zone.Head ? 67.5f : zone == Zone.Limb ? 12.5f : 30f;
    public float Current => current;
    public event Action<EnemyHealth> OnDeath;

    private float current;
    private bool dead;

    void Awake()
    {
        current = MaxHealth;
    }

    public void TakeDamage(float amount)
    {
        if (dead) return;
        current = Mathf.Max(0, current - amount);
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
