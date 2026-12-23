using UnityEngine;

/// <summary>Damage multiplier attached to a pooled target collider.</summary>
[DisallowMultipleComponent]
public sealed class TargetHitZone : MonoBehaviour
{
    [SerializeField, Min(0f)] private float damageMultiplier = 1f;
    [SerializeField] private bool weakPoint;

    public float DamageMultiplier => damageMultiplier;
    public bool IsWeakPoint => weakPoint;

    public void Configure(float multiplier, bool isWeakPoint)
    {
        damageMultiplier = multiplier;
        weakPoint = isWeakPoint;
    }
}
