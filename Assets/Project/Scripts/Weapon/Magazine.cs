
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(Grabbable))]
public class Magazine : MonoBehaviour
{
    [SerializeField] private int capacity = 12;
    [SerializeField] private int currentRounds;
    [SerializeField] private bool startFull = true;

    private Rigidbody rb;
    private Grabbable grabbable;
    private Collider[] colliders;

    public int CurrentRounds => currentRounds;
    public bool IsInserted { get; private set; }
    public Grabbable GrabInteraction => grabbable;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        grabbable = GetComponent<Grabbable>();
        colliders = GetComponentsInChildren<Collider>();

        capacity = Mathf.Max(1, capacity);
        currentRounds = startFull
            ? capacity
            : Mathf.Clamp(currentRounds, 0, capacity);
    }

    public void ConfigureCapacity(int weaponCapacity)
    {
        int newCapacity = Mathf.Max(1, weaponCapacity);
        bool wasFull = currentRounds >= capacity;
        capacity = newCapacity;
        currentRounds = wasFull
            ? capacity
            : Mathf.Clamp(currentRounds, 0, capacity);
    }

    public bool TryTakeRound()
    {
        if (currentRounds <= 0)
            return false;

        currentRounds--;
        return true;
    }

    public void Refill()
    {
        currentRounds = capacity;
    }

    public void Insert(Transform socket)
    {
        if (IsInserted || socket == null)
            return;

        if (grabbable.CurrentHolder != null)
        {
            grabbable.CurrentHolder.Release();
        }

        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        grabbable.enabled = false;

        rb.collisionDetectionMode =
            CollisionDetectionMode.Discrete;

        rb.isKinematic = true;
        rb.useGravity = false;

        foreach (Collider col in colliders)
        {
            col.enabled = false;
        }

        transform.SetParent(socket, true);
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;

        IsInserted = true;
    }

    public void Eject(Vector3 dropPosition)
    {
        if (!IsInserted)
            return;

        transform.SetParent(null, true);
        transform.position = dropPosition;

        rb.isKinematic = false;
        rb.useGravity = true;

        rb.collisionDetectionMode =
            CollisionDetectionMode.ContinuousDynamic;

        rb.velocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;

        foreach (Collider col in colliders)
        {
            col.enabled = true;
        }

        grabbable.enabled = true;
        IsInserted = false;

        rb.WakeUp();
    }
}
