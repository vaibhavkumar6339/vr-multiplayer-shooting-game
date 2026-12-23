
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class Grabbable : MonoBehaviour
{
    [Header("Follow Settings")]
    [SerializeField] private float positionStrength = 25f;
    [SerializeField] private float rotationStrength = 20f;
    [SerializeField] private float maxFollowSpeed = 15f;
    [SerializeField] private float maxAngularSpeed = 25f;

    [Header("Throw Settings")]
    [SerializeField] private float throwMultiplier = 1f;

    [Header("Two Hand Support")]
    [SerializeField] private bool allowTwoHandedSupport;
    [SerializeField] private bool requireDominantPrimaryHand = true;
    [SerializeField] private TwoHandedWeapon twoHandedWeapon;
    [SerializeField] private bool snapGripToHandOnGrab = true;
    [SerializeField] private bool snapRotationToHand = true;
    [SerializeField] private bool useCenterOfMassAsGrip = true;
    [SerializeField] private Vector3 gripLocalPosition;
    [SerializeField] private Vector3 gripLocalEuler;

    private Rigidbody objectBody;
    private SimulatedHand currentHolder;
    private SimulatedHand supportHolder;

    private Vector3 positionOffset;
    private Quaternion rotationOffset;

    public bool IsHeld => currentHolder != null || supportHolder != null;

    public SimulatedHand CurrentHolder => currentHolder;
    public SimulatedHand SupportHolder => supportHolder;

    private void Awake()
    {
        objectBody = GetComponent<Rigidbody>();
        objectBody.maxAngularVelocity = maxAngularSpeed;
        if (twoHandedWeapon == null)
            twoHandedWeapon = GetComponent<TwoHandedWeapon>();
        if (twoHandedWeapon != null)
            allowTwoHandedSupport = true;
    }

    public bool Grab(SimulatedHand hand)
    {
        if (hand == null || hand.Body == null)
            return false;

        if (hand.HeldObject != null &&
            hand.HeldObject != this)
            return false;

        if (currentHolder == null && allowTwoHandedSupport &&
            requireDominantPrimaryHand && !hand.IsDominantHand)
            return false;

        if (currentHolder == hand)
            return true;

        if (currentHolder != null && hand != currentHolder &&
            allowTwoHandedSupport && twoHandedWeapon != null &&
            supportHolder == null)
        {
            supportHolder = hand;
            objectBody.WakeUp();
            return true;
        }

        // Transfer from previous hand.
        if (currentHolder != null)
        {
            currentHolder.NotifyReleased(this);
        }
        currentHolder = hand;
        supportHolder = null;
        objectBody.isKinematic = false;
        objectBody.detectCollisions = true;
        objectBody.useGravity = false;
        objectBody.velocity = Vector3.zero;
        objectBody.angularVelocity = Vector3.zero;

        GetPrimaryGripPose(out Vector3 gripPosition, out Quaternion gripRotation);
        Quaternion snappedRotation = snapRotationToHand
            ? hand.Body.rotation * Quaternion.Inverse(gripRotation)
            : objectBody.rotation;
        if (snapRotationToHand)
            objectBody.rotation = snappedRotation;
        if (snapGripToHandOnGrab)
        {
            Vector3 scaledGripPosition = Vector3.Scale(gripPosition, transform.localScale);
            objectBody.position = hand.Body.position - snappedRotation * scaledGripPosition;
        }

        positionOffset =
            Quaternion.Inverse(hand.Body.rotation) *
            (objectBody.position - hand.Body.position);

        rotationOffset =
            Quaternion.Inverse(hand.Body.rotation) *
            objectBody.rotation;

        objectBody.WakeUp();

        return true;
    }

    private void GetPrimaryGripPose(out Vector3 gripPosition, out Quaternion gripRotation)
    {
        if (twoHandedWeapon == null)
            twoHandedWeapon = GetComponent<TwoHandedWeapon>();

        if (twoHandedWeapon != null)
        {
            gripPosition = twoHandedWeapon.PrimaryGripLocalPosition;
            gripRotation = twoHandedWeapon.PrimaryGripLocalRotation;
        }
        else
        {
            gripPosition = useCenterOfMassAsGrip ? objectBody.centerOfMass : gripLocalPosition;
            gripRotation = Quaternion.Euler(gripLocalEuler);
        }
    }

    private void FixedUpdate()
    {
        if (currentHolder == null)
            return;

        Rigidbody handBody = currentHolder.Body;
        Vector3 targetPosition;
        Quaternion targetRotation;

        if (supportHolder != null && twoHandedWeapon != null &&
            twoHandedWeapon.CalculateTargetPose(currentHolder, supportHolder,
                out targetPosition, out targetRotation))
        {
            // The second hand sets barrel direction; the stock fit blends toward the shoulder.
        }
        else
        {
            GetPrimaryGripPose(out Vector3 gripPosition, out Quaternion gripRotation);
            targetRotation = snapRotationToHand
                ? handBody.rotation * Quaternion.Inverse(gripRotation)
                : handBody.rotation * rotationOffset;

            if (snapGripToHandOnGrab)
            {
                Vector3 scaledGripPosition = Vector3.Scale(gripPosition, transform.lossyScale);
                targetPosition = handBody.position - targetRotation * scaledGripPosition;
            }
            else
            {
                targetPosition = handBody.position + handBody.rotation * positionOffset;
            }
        }

        Vector3 positionError =
            targetPosition - objectBody.position;

        Vector3 targetVelocity =
            positionError * positionStrength;

        objectBody.velocity = Vector3.ClampMagnitude(
            targetVelocity,
            maxFollowSpeed
        );

        Quaternion rotationError =
            targetRotation *
            Quaternion.Inverse(objectBody.rotation);

        rotationError.ToAngleAxis(
            out float angle,
            out Vector3 axis
        );

        if (angle > 180f)
            angle -= 360f;

        Vector3 angularVelocity =
            Mathf.Abs(angle) < 0.001f
            ? Vector3.zero
            : axis * angle * Mathf.Deg2Rad *
              rotationStrength;

        objectBody.angularVelocity =
            Vector3.ClampMagnitude(
                angularVelocity,
                maxAngularSpeed
            );
    }

    public void Release(SimulatedHand hand)
    {
        if (supportHolder == hand)
        {
            supportHolder = null;
            hand.NotifyReleased(this);
            return;
        }

        if (currentHolder != hand)
            return;

        if (supportHolder != null)
        {
            SimulatedHand oldHolder = currentHolder;
            currentHolder = supportHolder;
            supportHolder = null;
            oldHolder.NotifyReleased(this);
            CaptureFollowOffset(currentHolder);
            objectBody.WakeUp();
            return;
        }

        Vector3 offset =
            objectBody.worldCenterOfMass -
            hand.Body.position;

        Vector3 releaseVelocity =
            hand.LinearVelocity +
            Vector3.Cross(
                hand.AngularVelocity,
                offset
            );

        // Held items use a dynamic body so solid contacts work while aiming.
        // Return to normal drop physics on release, even if the item was parked
        // kinematically on a pickup table before it was grabbed.
        objectBody.isKinematic = false;
        objectBody.detectCollisions = true;
        objectBody.useGravity = true;

        objectBody.velocity =
            releaseVelocity * throwMultiplier;

        objectBody.angularVelocity =
            hand.AngularVelocity;

        currentHolder = null;

        hand.NotifyReleased(this);
    }

    private void OnDisable()
    {
        if (supportHolder != null)
        {
            supportHolder.NotifyReleased(this);
            supportHolder = null;
        }

        if (currentHolder != null)
            Release(currentHolder);
    }

    private void CaptureFollowOffset(SimulatedHand hand)
    {
        positionOffset = Quaternion.Inverse(hand.Body.rotation) *
            (objectBody.position - hand.Body.position);
        rotationOffset = Quaternion.Inverse(hand.Body.rotation) * objectBody.rotation;
    }
}
