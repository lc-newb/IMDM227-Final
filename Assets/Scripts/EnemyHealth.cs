using UnityEngine;

public class EnemyHealth : MonoBehaviour
{
    [SerializeField, Min(1f)] private float maxHealth = 100f;
    private float health;

    public bool IsDead => health <= 0f;
    public float CurrentHealth => health;

    private void Awake()
    {
        health = maxHealth;
    }

    public void TakeDamage(float amount)
    {
        // Clamp at 0 so the value never goes negative.
        health = Mathf.Max(0f, health - amount);
    }
}