using UnityEngine;

public enum BallisticSurfaceResponse
{
    Stop,
    Penetrate,
    Ricochet
}

[CreateAssetMenu(fileName = "New Ballistic Surface", menuName = "Shooting Range/Ballistic Surface")]
public sealed class BallisticSurfaceData : ScriptableObject
{
    public BallisticSurfaceResponse response = BallisticSurfaceResponse.Stop;

    [Min(0f)] public float damageMultiplier = 1f;
    [Min(0f)] public float penetrationDepth = 0.1f;
    [Range(0f, 1f)] public float penetrationVelocityRetention = 0.7f;
    [Range(0f, 1f)] public float ricochetVelocityRetention = 0.65f;
    [Range(0f, 1f)] public float ricochetDamageRetention = 0.7f;
    [Min(0)] public int maximumRicochets = 1;
}
