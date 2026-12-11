using UnityEngine;

/// <summary>
/// 简单小怪 AI：朝玩家移动，进入攻击范围后按间隔造成伤害。
/// 不依赖 NavMesh（免烘焙，稳定可靠）；面向玩家并做基础避障。
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class EnemyAI : MonoBehaviour
{
    [Header("目标")]
    public Transform player;

    [Header("移动")]
    public float moveSpeed = 2.6f;
    public float rotationSpeed = 6f;
    public float stopDistance = 1.6f;

    [Header("攻击")]
    public float attackRange = 2.0f;
    public float attackDamage = 8f;
    public float attackInterval = 1.5f;

    private CharacterController controller;
    private PlayerHealth playerHealth;
    private float nextAttackTime;
    private Vector3 velocity;

    void Start()
    {
        controller = GetComponent<CharacterController>();
        if (player == null)
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }
        if (player != null)
            playerHealth = player.GetComponent<PlayerHealth>();
    }

    void Update()
    {
        if (player == null) return;

        Vector3 toPlayer = player.position - transform.position;
        toPlayer.y = 0f;
        float dist = toPlayer.magnitude;

        if (dist > stopDistance && toPlayer.sqrMagnitude > 0.0001f)
        {
            Vector3 dir = toPlayer.normalized;
            Vector3 move = dir * moveSpeed;
            if (controller != null && controller.isGrounded) velocity.y = -2f;
            velocity.y += -18f * Time.deltaTime;
            if (controller != null)
                controller.Move((move + velocity) * Time.deltaTime);
            else
                transform.position += move * Time.deltaTime;

            Quaternion look = Quaternion.LookRotation(dir);
            transform.rotation = Quaternion.Slerp(transform.rotation, look, Time.deltaTime * rotationSpeed);
        }

        if (dist <= attackRange && Time.time >= nextAttackTime && playerHealth != null)
        {
            nextAttackTime = Time.time + attackInterval;
            playerHealth.TakeDamage(attackDamage);
        }
    }
}
