using UnityEngine;

/// <summary>Two hand aiming and shoulder alignment for a rifle driven by Grabbable.</summary>
public sealed class TwoHandedWeapon : MonoBehaviour
{
    [Header("Grip anchors in weapon local space")]
    [SerializeField] private Vector3 primaryGripLocalPosition = new Vector3(0f, -0.02f, -0.12f);
    [SerializeField] private Vector3 primaryGripLocalEuler;
    [SerializeField] private Vector3 stockButtLocalPosition = new Vector3(0f, -0.08f, -0.32f);
    [SerializeField] private Vector3 localForwardAxis = Vector3.forward;

    [Header("Shoulder fit")]
    [SerializeField] private bool braceAgainstShoulder = true;
    [SerializeField, Range(0f, 1f)] private float shoulderFit = 0.35f;
    [SerializeField] private Vector3 shoulderOffset = new Vector3(0f, -0.18f, -0.1f);
    [SerializeField, Min(0.05f)] private float minimumHandSeparation = 0.08f;

    public Vector3 PrimaryGripLocalPosition => primaryGripLocalPosition;
    public Quaternion PrimaryGripLocalRotation => Quaternion.Euler(primaryGripLocalEuler);

    public void SetPrimaryGripLocalEuler(Vector3 euler)
    {
        primaryGripLocalEuler = euler;
    }

    public bool CalculateTargetPose(SimulatedHand primary, SimulatedHand support,
        out Vector3 position, out Quaternion rotation)
    {
        position = transform.position;
        rotation = transform.rotation;
        if (primary == null || support == null || primary.Body == null || support.Body == null)
            return false;

        Vector3 handDirection = support.Body.position - primary.Body.position;
        if (handDirection.sqrMagnitude < minimumHandSeparation * minimumHandSeparation)
            return false;

        Vector3 up = primary.Body.rotation * Vector3.up;
        Quaternion handRotation = Quaternion.LookRotation(handDirection.normalized, up);
        Vector3 weaponForward = localForwardAxis.sqrMagnitude > 0.001f
            ? localForwardAxis.normalized
            : Vector3.forward;
        Quaternion axisCorrection = Quaternion.FromToRotation(
            handRotation * weaponForward, handDirection.normalized);
        rotation = axisCorrection * handRotation;

        Vector3 gripPosition = primary.Body.position - rotation * primaryGripLocalPosition;
        if (!braceAgainstShoulder || primary.Head == null)
        {
            position = gripPosition;
            return true;
        }

        float shoulderSide = primary.IsLeftHand ? -1f : 1f;
        Vector3 localShoulder = shoulderOffset;
        localShoulder.x *= shoulderSide;
        Vector3 shoulderPosition = primary.Head.TransformPoint(localShoulder);
        Vector3 shoulderFitPosition = shoulderPosition - rotation * stockButtLocalPosition;
        position = Vector3.Lerp(gripPosition, shoulderFitPosition, shoulderFit);
        return true;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.85f, 1f, 1f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawSphere(primaryGripLocalPosition, 0.018f);
        Gizmos.DrawSphere(stockButtLocalPosition, 0.025f);
        Gizmos.DrawLine(primaryGripLocalPosition, primaryGripLocalPosition + localForwardAxis.normalized * 0.3f);
    }
}
