using UnityEngine;

public sealed class BallisticDamageReceiver : MonoBehaviour
{
    [SerializeField, Min(0f)] private float health = 100f;

    public float Health => health;

    public void ApplyDamage(float damage)
    {
        health = Mathf.Max(0f, health - Mathf.Max(0f, damage));
    }
}
