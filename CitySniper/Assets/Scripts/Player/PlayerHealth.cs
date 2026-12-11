using UnityEngine;
using System;

/// <summary>
/// 玩家血量：被小怪攻击时掉血，归零触发 OnDeath。
/// </summary>
public class PlayerHealth : MonoBehaviour
{
    public float maxHealth = 100f;
    public float Current { get; private set; }
    public event Action OnDeath;
    public event Action<float> OnHealthChanged;

    void Awake()
    {
        Current = maxHealth;
    }

    public void TakeDamage(float amount)
    {
        if (Current <= 0f) return;
        Current = Mathf.Max(0f, Current - amount);
        OnHealthChanged?.Invoke(Current);
        if (Current <= 0f) OnDeath?.Invoke();
    }

    public void Heal(float amount)
    {
        Current = Mathf.Min(maxHealth, Current + amount);
        OnHealthChanged?.Invoke(Current);
    }
}
