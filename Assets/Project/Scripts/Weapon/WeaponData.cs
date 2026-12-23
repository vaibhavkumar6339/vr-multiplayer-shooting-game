
using UnityEngine;

public enum FireMode
{
    SemiAutomatic,
    Burst,
    Automatic
}

[CreateAssetMenu(
    fileName = "NewWeapon",
    menuName = "Shooting Range/Weapon Data")]
public class WeaponData : ScriptableObject
{
    [Header("Weapon Information")]
    public string weaponName;

    [Header("Firing Settings")]
    public FireMode fireMode;

    [Min(1f)]
    public float roundsPerMinute = 300f;

    [Min(1)]
    public int burstCount = 3;

    [Header("Ammunition")]
    [Min(1)]
    public int magazineCapacity = 12;

    [Header("Ballistics")]
    [Min(0f)]
    public float damage = 25f;

    [Min(1f)]
    public float muzzleVelocity = 300f;

    [Min(1f)]
    public float maxRange = 100f;

    [Min(0f)]
    public float bulletGravityScale = 1f;

    [Min(0f)]
    public float windInfluence = 1f;

    [Header("Recoil")]
    [Min(0f)]
    public float recoilForce = 0.5f;

    [Min(0f)]
    public float recoilRotation = 3f;

    [Min(0.1f)]
    public float weaponWeightKg = 1f;

    [Min(0f)]
    public float oneHandedRecoilMultiplier = 1f;

    [Min(0f)]
    public float twoHandedRecoilMultiplier = 0.6f;

    [Min(0.1f)]
    public float recoilReturnSpeed = 15f;

    [Header("Reliability")]
    [Range(0f, 1f)]
    public float jamChance = 0.01f;

    public float FireInterval =>
        60f / Mathf.Max(1f, roundsPerMinute);
}
