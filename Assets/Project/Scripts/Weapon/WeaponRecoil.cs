
using UnityEngine;

public class WeaponRecoil : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform recoilVisual;

    [Header("Settings")]
    [SerializeField] private float returnSpeed = 15f;

    private float activeReturnSpeed;

    private Vector3 originalPosition;
    private Quaternion originalRotation;

    private Vector3 positionOffset;
    private Vector3 rotationOffset;

    public void ConfigureVisual(Transform visual)
    {
        recoilVisual = visual;
        if (recoilVisual == null)
            return;

        originalPosition = recoilVisual.localPosition;
        originalRotation = recoilVisual.localRotation;
    }

    private void Awake()
    {
        if (recoilVisual == null)
            return;

        originalPosition = recoilVisual.localPosition;
        originalRotation = recoilVisual.localRotation;
    }

    public void ApplyRecoil(float force, float rotation)
    {
        positionOffset.z -= force * 0.02f;
        rotationOffset.x -= rotation;

        positionOffset.z = Mathf.Clamp(
            positionOffset.z, -0.08f, 0f);

        rotationOffset.x = Mathf.Clamp(
            rotationOffset.x, -20f, 0f);
    }

    public void ApplyRecoil(WeaponData data, bool twoHanded)
    {
        if (data == null)
            return;

        float gripMultiplier = twoHanded
            ? data.twoHandedRecoilMultiplier
            : data.oneHandedRecoilMultiplier;
        float weight = Mathf.Max(0.1f, data.weaponWeightKg);
        float effectiveRecoil = gripMultiplier / Mathf.Sqrt(weight);

        ApplyRecoil(data.recoilForce * effectiveRecoil,
            data.recoilRotation * effectiveRecoil);

        activeReturnSpeed = data.recoilReturnSpeed / Mathf.Sqrt(weight);
    }

    private void LateUpdate()
    {
        if (recoilVisual == null)
            return;

        float speed = activeReturnSpeed > 0f ? activeReturnSpeed : returnSpeed;
        float t = 1f - Mathf.Exp(-speed * Time.deltaTime);

        positionOffset = Vector3.Lerp(
            positionOffset, Vector3.zero, t);

        rotationOffset = Vector3.Lerp(
            rotationOffset, Vector3.zero, t);

        recoilVisual.localPosition =
            originalPosition +
            originalRotation * positionOffset;

        recoilVisual.localRotation =
            originalRotation *
            Quaternion.Euler(rotationOffset);
    }

    private void OnDisable()
    {
        positionOffset = Vector3.zero;
        rotationOffset = Vector3.zero;

        if (recoilVisual != null)
        {
            recoilVisual.localPosition = originalPosition;
            recoilVisual.localRotation = originalRotation;
        }
    }
}
