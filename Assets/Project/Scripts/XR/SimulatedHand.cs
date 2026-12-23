
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class SimulatedHand : MonoBehaviour
{
    [Header("Hand Settings")]
    [SerializeField] private bool isLeftHand;
    [SerializeField] private Transform head;

    [Header("Movement Settings")]
    [SerializeField] private float handSpeed = 1.5f;

    [SerializeField] private Vector3 localOffset =
        new Vector3(0.25f, -0.25f, 0.55f);

    [Header("Grab Settings")]
    [SerializeField] private float grabRadius = 0.2f;
    [SerializeField] private LayerMask grabbableLayer;
    [SerializeField] private InputActionAsset controllerInputActions;

    private Rigidbody handBody;
    private Grabbable heldObject;
    private bool grabRequested;
    private InputAction positionAction;
    private InputAction rotationAction;
    private InputAction gripAction;
    private InputAction triggerAction;
    private bool controllerPoseValid;
    private Vector3 controllerLocalPosition;
    private Quaternion controllerLocalRotation;
    private bool dominantHandOverrideEnabled;
    private bool dominantHandOverride;

    private readonly Collider[] overlapResults =
        new Collider[32];

    public Rigidbody Body => handBody;

    public Vector3 LinearVelocity { get; private set; }
    public Vector3 AngularVelocity { get; private set; }

    public Grabbable HeldObject => heldObject;
    public Transform Head => head;
    public bool IsLeftHand => isLeftHand;
    public bool IsDominantHand => dominantHandOverrideEnabled
        ? dominantHandOverride
        : !isLeftHand;
    public bool TriggerPressed { get; private set; }
    public bool TriggerDownThisFrame { get; private set; }
    public InputActionAsset ControllerInputActions => controllerInputActions;
    public bool HasXRTriggerBinding => triggerAction != null &&
        triggerAction.enabled && triggerAction.controls.Count > 0;

    private void Awake()
    {
        handBody = GetComponent<Rigidbody>();

        handBody.useGravity = false;
        handBody.isKinematic = true;

        if (controllerInputActions != null)
        {
            string handMap = isLeftHand ? "XRI Left/" : "XRI Right/";
            string interactionMap = isLeftHand ? "XRI Left Interaction/" : "XRI Right Interaction/";
            positionAction = controllerInputActions.FindAction(handMap + "Position");
            rotationAction = controllerInputActions.FindAction(handMap + "Rotation");
            gripAction = controllerInputActions.FindAction(interactionMap + "Select");
            triggerAction = controllerInputActions.FindAction(interactionMap + "Activate");
        }
    }

    private void Update()
    {
        controllerPoseValid = positionAction != null && rotationAction != null &&
            positionAction.enabled && rotationAction.enabled &&
            positionAction.controls.Count > 0 && rotationAction.controls.Count > 0;
        if (controllerPoseValid)
        {
            controllerLocalPosition = positionAction.ReadValue<Vector3>();
            controllerLocalRotation = rotationAction.ReadValue<Quaternion>();
        }

        TriggerPressed = triggerAction != null && triggerAction.enabled && triggerAction.IsPressed();
        TriggerDownThisFrame = triggerAction != null && triggerAction.enabled && triggerAction.WasPressedThisFrame();

        if (gripAction != null && gripAction.enabled)
        {
            bool gripPressed = gripAction.IsPressed();
            if (gripPressed && !grabRequested && heldObject == null)
                grabRequested = true;
            else if (!gripPressed && heldObject != null && previousGripPressed)
                grabRequested = true;

            previousGripPressed = gripPressed;
            if (gripPressed || previousGripPressed)
                return;
        }

        Keyboard keyboard = Keyboard.current;

        if (keyboard == null)
            return;

        Vector3 movement = Vector3.zero;

        if (isLeftHand)
        {
            if (keyboard.fKey.isPressed)
                movement.x -= 1;

            if (keyboard.hKey.isPressed)
                movement.x += 1;

            if (keyboard.rKey.isPressed)
                movement.y += 1;

            if (keyboard.yKey.isPressed)
                movement.y -= 1;

            if (keyboard.tKey.isPressed)
                movement.z += 1;

            if (keyboard.gKey.isPressed)
                movement.z -= 1;

            if (keyboard.bKey.wasPressedThisFrame)
                grabRequested = true;
        }
        else
        {
            if (keyboard.jKey.isPressed)
                movement.x -= 1;

            if (keyboard.lKey.isPressed)
                movement.x += 1;

            if (keyboard.uKey.isPressed)
                movement.y += 1;

            if (keyboard.oKey.isPressed)
                movement.y -= 1;

            if (keyboard.iKey.isPressed)
                movement.z += 1;

            if (keyboard.kKey.isPressed)
                movement.z -= 1;

            if (keyboard.gKey.wasPressedThisFrame ||
                keyboard.nKey.wasPressedThisFrame)
                grabRequested = true;
        }

        localOffset += movement.normalized *
                       handSpeed * Time.deltaTime;

        localOffset.x = Mathf.Clamp(
            localOffset.x, -0.8f, 0.8f);

        localOffset.y = Mathf.Clamp(
            localOffset.y, -0.7f, 0.7f);

        localOffset.z = Mathf.Clamp(
            localOffset.z, 0.15f, 1.2f);
    }

    private bool previousGripPressed;

    private void FixedUpdate()
    {
        if (controllerPoseValid && head != null && head.parent != null)
        {
            Transform trackingOrigin = head.parent;
            Vector3 trackedPosition = trackingOrigin.TransformPoint(controllerLocalPosition);
            Quaternion trackedRotation = trackingOrigin.rotation * controllerLocalRotation;
            MoveHand(trackedPosition, trackedRotation);
            if (grabRequested)
            {
                grabRequested = false;
                ToggleGrab();
            }
            return;
        }

        if (head == null)
            return;

        Vector3 targetPosition =
            head.TransformPoint(localOffset);

        Quaternion targetRotation = head.rotation;

        MoveHand(targetPosition, targetRotation);

        if (grabRequested)
        {
            grabRequested = false;
            ToggleGrab();
        }
    }

    private void MoveHand(Vector3 targetPosition, Quaternion targetRotation)
    {
        LinearVelocity = (targetPosition - handBody.position) / Time.fixedDeltaTime;

        Quaternion deltaRotation = targetRotation * Quaternion.Inverse(handBody.rotation);
        deltaRotation.ToAngleAxis(out float angle, out Vector3 axis);
        if (angle > 180f)
            angle -= 360f;

        AngularVelocity = Mathf.Abs(angle) < 0.001f
            ? Vector3.zero
            : axis * angle * Mathf.Deg2Rad / Time.fixedDeltaTime;

        handBody.MovePosition(targetPosition);
        handBody.MoveRotation(targetRotation);
    }

    private void ToggleGrab()
    {
        if (heldObject != null)
        {
            Release();
        }
        else
        {
            TryGrab();
        }
    }

    private void TryGrab()
    {
        int count = Physics.OverlapSphereNonAlloc(
            handBody.position,
            grabRadius,
            overlapResults,
            grabbableLayer,
            QueryTriggerInteraction.Ignore
        );

        Grabbable nearestObject = null;
        float nearestDistance = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            Grabbable candidate =
                overlapResults[i]
                .GetComponentInParent<Grabbable>();

            if (candidate == null ||
                !candidate.isActiveAndEnabled)
                continue;

            Vector3 closestPoint =
                overlapResults[i].ClosestPoint(
                    handBody.position);

            float distance =
                (closestPoint - handBody.position)
                .sqrMagnitude;

            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearestObject = candidate;
            }
        }

        if (nearestObject != null &&
            nearestObject.Grab(this))
        {
            heldObject = nearestObject;
        }
    }

    public void Release()
    {
        if (heldObject == null)
            return;

        Grabbable releasedObject = heldObject;
        heldObject = null;

        releasedObject.Release(this);
    }

    public void NotifyReleased(Grabbable item)
    {
        if (heldObject == item)
            heldObject = null;
    }

    public void SetDominantHand(bool value)
    {
        dominantHandOverride = value;
        dominantHandOverrideEnabled = true;
    }

    private void OnDisable()
    {
        Release();
        grabRequested = false;
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.green;

        Gizmos.DrawWireSphere(
            transform.position,
            grabRadius
        );
    }
}
