
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Grabbable))]
public class MagazineSocket : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform socketPoint;
    [SerializeField] private Transform ejectPoint;
    [SerializeField] private Magazine startingMagazine;

    [Header("Settings")]
    [SerializeField] private float insertRadius = 0.12f;
    [SerializeField] private LayerMask magazineLayer;

    [Header("Runtime")]
    [SerializeField] private Magazine currentMagazine;

    private Grabbable weapon;
    private bool previousControllerEject;

    private readonly Collider[] results =
        new Collider[32];

    public Magazine CurrentMagazine => currentMagazine;

    public bool HasMagazine => currentMagazine != null;

    public void ConfigurePoints(Transform insertPoint, Transform ejectTransform)
    {
        socketPoint = insertPoint;
        ejectPoint = ejectTransform;
    }

    private void Awake()
    {
        weapon = GetComponent<Grabbable>();
    }

    private void Start()
    {
        EnsureStartingMagazineInserted();
    }

    /// <summary>Called by the weapon as well as Start so Unity Start ordering cannot
    /// leave a scene placed magazine disconnected when the first shot is attempted.</summary>
    public void EnsureStartingMagazineInserted()
    {
        if (HasMagazine || startingMagazine == null || socketPoint == null)
            return;

        // Recover the runtime reference if the magazine has already been seated
        // (for example after a scene reload/domain reload).
        if (startingMagazine.IsInserted &&
            startingMagazine.transform.parent == socketPoint)
        {
            currentMagazine = startingMagazine;
            return;
        }

        InsertMagazine(startingMagazine);
    }

    private void Update()
    {
        if (!weapon.IsHeld)
            return;

        Keyboard keyboard = Keyboard.current;
        bool ejectPressed = keyboard != null && keyboard.vKey.wasPressedThisFrame;
        ejectPressed |= LeftControllerEjectPressedThisFrame();
        if (ejectPressed)
        {
            EjectMagazine();
        }
    }

    private bool LeftControllerEjectPressedThisFrame()
    {
        UnityEngine.XR.InputDevice device =
            UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.LeftHand);
        bool pressed = device.isValid && device.TryGetFeatureValue(
            UnityEngine.XR.CommonUsages.secondaryButton, out bool value) && value;
        bool justPressed = pressed && !previousControllerEject;
        previousControllerEject = pressed;
        return justPressed;
    }

    private void FixedUpdate()
    {
        if (HasMagazine || !weapon.IsHeld ||
            socketPoint == null)
            return;

        int count = Physics.OverlapSphereNonAlloc(
            socketPoint.position,
            insertRadius,
            results,
            magazineLayer,
            QueryTriggerInteraction.Ignore
        );

        for (int i = 0; i < count; i++)
        {
            Magazine magazine =
                results[i].GetComponentInParent<Magazine>();

            if (magazine == null ||
                magazine.IsInserted ||
                !magazine.GrabInteraction.IsHeld)
                continue;

            float distance = Vector3.Distance(
                magazine.transform.position,
                socketPoint.position
            );

            if (distance <= insertRadius)
            {
                InsertMagazine(magazine);
                break;
            }
        }
    }

    public void InsertMagazine(Magazine magazine)
    {
        if (HasMagazine || magazine == null ||
            socketPoint == null || magazine.IsInserted)
            return;

        WeaponController controller = GetComponent<WeaponController>();
        if (controller != null && controller.Data != null)
            magazine.ConfigureCapacity(controller.Data.magazineCapacity);

        magazine.Insert(socketPoint);
        currentMagazine = magazine;
    }

    public void EjectMagazine()
    {
        if (!HasMagazine || ejectPoint == null)
            return;

        Magazine magazine = currentMagazine;
        currentMagazine = null;

        magazine.Eject(ejectPoint.position);
    }

    public bool TryFeedRound()
    {
        if (!HasMagazine)
            EnsureStartingMagazineInserted();

        return currentMagazine != null && currentMagazine.TryTakeRound();
    }

    public bool ReloadMagazine()
    {
        if (socketPoint == null)
            return false;

        if (!HasMagazine)
            EnsureStartingMagazineInserted();

        if (!HasMagazine)
        {
            Magazine[] available = FindObjectsOfType<Magazine>();
            float nearestDistance = float.PositiveInfinity;
            Magazine nearest = null;
            for (int i = 0; i < available.Length; i++)
            {
                Magazine candidate = available[i];
                if (candidate == null || candidate.IsInserted || candidate.GrabInteraction.IsHeld)
                    continue;

                float distance = (candidate.transform.position - socketPoint.position).sqrMagnitude;
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = candidate;
                }
            }
            if (nearest != null)
                InsertMagazine(nearest);
        }

        if (!HasMagazine)
            return false;

        currentMagazine.Refill();
        return true;
    }

    private void OnDrawGizmosSelected()
    {
        if (socketPoint == null)
            return;

        Gizmos.color = Color.yellow;

        Gizmos.DrawWireSphere(
            socketPoint.position,
            insertRadius
        );
    }
}
