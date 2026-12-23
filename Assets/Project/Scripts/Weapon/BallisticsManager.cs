using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

/// <summary>Fixed-capacity swept projectile pool with Burst integration and batched physics queries.</summary>
public sealed class BallisticsManager : MonoBehaviour
{
    [SerializeField, Min(500)] private int capacity = 512;
    [SerializeField] private LayerMask collisionMask = ~0;
    [SerializeField] private Vector3 windAcceleration = new Vector3(0.4f, 0f, -0.15f);
    [SerializeField, Min(0.001f)] private float visualScale = 0.018f;
    [SerializeField] private GameObject bulletVisualPrefab;

    private NativeArray<ProjectileState> states;
    private NativeArray<RaycastCommand> commands;
    private NativeArray<RaycastHit> hits;
    private GameObject[] visuals;
    private int nextSearchIndex;

    public int Capacity => capacity;

    private void Awake()
    {
        capacity = Mathf.Max(500, capacity);
        states = new NativeArray<ProjectileState>(capacity, Allocator.Persistent,
            NativeArrayOptions.ClearMemory);
        commands = new NativeArray<RaycastCommand>(capacity, Allocator.Persistent,
            NativeArrayOptions.UninitializedMemory);
        hits = new NativeArray<RaycastHit>(capacity, Allocator.Persistent,
            NativeArrayOptions.ClearMemory);
        visuals = new GameObject[capacity];

        for (int i = 0; i < capacity; i++)
        {
            GameObject visual = bulletVisualPrefab != null
                ? Instantiate(bulletVisualPrefab, transform)
                : GameObject.CreatePrimitive(PrimitiveType.Sphere);
            visual.name = "Pooled Bullet";
            visual.transform.SetParent(transform, false);
            visual.transform.localScale = Vector3.one * visualScale;
            Collider visualCollider = visual.GetComponent<Collider>();
            if (visualCollider != null)
                Destroy(visualCollider);
            visual.SetActive(false);
            visuals[i] = visual;
        }
    }

    public bool Spawn(Vector3 origin, Vector3 direction, WeaponData weaponData)
    {
        if (weaponData == null || direction.sqrMagnitude < 0.0001f)
            return false;

        return SpawnProfile(origin, direction, weaponData.muzzleVelocity,
            weaponData.damage, weaponData.maxRange, weaponData.bulletGravityScale,
            weaponData.windInfluence, 0f);
    }

    public bool SpawnProfile(Vector3 origin, Vector3 direction, float muzzleVelocity,
        float damage, float range, float gravityScale, float windScale, float fastForwardSeconds)
    {
        if (direction.sqrMagnitude < 0.0001f)
            return false;

        int slot = FindFreeSlot();
        if (slot < 0)
            return false;

        ProjectileState state = default;
        state.Position = origin;
        state.Velocity = direction.normalized * Mathf.Max(1f, muzzleVelocity);
        state.Damage = Mathf.Max(0f, damage);
        state.RemainingRange = Mathf.Max(1f, range);
        state.GravityScale = Mathf.Max(0f, gravityScale);
        state.WindScale = Mathf.Max(0f, windScale);
        state.Active = 1;
        states[slot] = state;
        visuals[slot].transform.position = origin;
        visuals[slot].SetActive(true);
        if (fastForwardSeconds > 0f)
            FastForward(slot, Mathf.Min(0.08f, fastForwardSeconds));
        nextSearchIndex = (slot + 1) % capacity;
        return true;
    }

    private void FastForward(int index, float seconds)
    {
        int steps = Mathf.Clamp(Mathf.CeilToInt(seconds / 0.01f), 1, 8);
        float step = seconds / steps;
        for (int i = 0; i < steps; i++)
        {
            ProjectileState state = states[index];
            if (state.Active == 0) return;
            state.Velocity += (Physics.gravity * state.GravityScale +
                windAcceleration * state.WindScale) * step;
            Vector3 displacement = state.Velocity * step;
            float distance = displacement.magnitude;
            if (distance > 0.00001f && Physics.Raycast(state.Position,
                displacement / distance, out RaycastHit hit, distance, collisionMask,
                QueryTriggerInteraction.Ignore))
            {
                state.RemainingRange -= hit.distance;
                state.Position = hit.point;
                if (!ResolveHit(ref state, hit))
                {
                    Deactivate(index, ref state);
                    return;
                }
            }
            else
            {
                state.Position += displacement;
                state.RemainingRange -= distance;
                if (state.RemainingRange <= 0f)
                {
                    Deactivate(index, ref state);
                    return;
                }
            }
            states[index] = state;
        }
        visuals[index].transform.position = states[index].Position;
    }

    private int FindFreeSlot()
    {
        for (int offset = 0; offset < capacity; offset++)
        {
            int index = (nextSearchIndex + offset) % capacity;
            if (states[index].Active == 0)
                return index;
        }
        return -1;
    }

    private void Update()
    {
        float deltaTime = Time.deltaTime;
        if (deltaTime <= 0f)
            return;

        BallisticStepJob stepJob = new BallisticStepJob
        {
            States = states,
            DeltaTime = deltaTime,
            Gravity = Physics.gravity,
            Wind = windAcceleration,
        };
        JobHandle stepHandle = stepJob.Schedule(capacity, 32);
        stepHandle.Complete();

        for (int i = 0; i < capacity; i++)
        {
            ProjectileState state = states[i];
            if (state.Active == 0 || state.StepDistance <= 0.00001f)
            {
                commands[i] = new RaycastCommand(Vector3.zero,
                    Vector3.forward, 0f, collisionMask.value, 1);
                continue;
            }

            Vector3 displacement = state.StepEnd - state.Position;
            commands[i] = new RaycastCommand(state.Position,
                displacement / state.StepDistance, state.StepDistance,
                collisionMask.value, 1);
        }

        JobHandle raycastHandle = RaycastCommand.ScheduleBatch(
            commands, hits, 32, 1, default);
        raycastHandle.Complete();

        for (int i = 0; i < capacity; i++)
        {
            ProjectileState state = states[i];
            if (state.Active == 0)
                continue;

            RaycastHit hit = hits[i];
            if (hit.collider != null)
            {
                state.RemainingRange -= hit.distance;
                state.Position = hit.point;
                if (!ResolveHit(ref state, hit))
                {
                    Deactivate(i, ref state);
                    continue;
                }
            }
            else
            {
                state.Position = state.StepEnd;
                state.RemainingRange -= state.StepDistance;
                if (state.StepDistance <= 0.00001f || state.RemainingRange <= 0f)
                {
                    Deactivate(i, ref state);
                    continue;
                }
            }

            states[i] = state;
            visuals[i].transform.position = state.Position;
            visuals[i].transform.forward = state.Velocity.normalized;
        }
    }

    private bool ResolveHit(ref ProjectileState state, RaycastHit hit)
    {
        BallisticSurface surface = hit.collider.GetComponentInParent<BallisticSurface>();
        BallisticSurfaceData data = surface != null ? surface.Data : null;
        float damageScale = data != null ? data.damageMultiplier : 1f;

        BallisticDamageReceiver receiver = hit.collider.GetComponentInParent<BallisticDamageReceiver>();
        if (receiver != null)
            receiver.ApplyDamage(state.Damage * damageScale);

        TargetHitZone targetZone = hit.collider.GetComponentInParent<TargetHitZone>();
        if (targetZone != null)
        {
            TargetSlot slot = targetZone.GetComponentInParent<TargetSlot>();
            TargetPoolManager targetManager = slot != null ? slot.Manager : null;
            if (targetManager != null)
                targetManager.ApplyHit(targetZone, state.Damage * damageScale);
        }

        if (data == null || data.response == BallisticSurfaceResponse.Stop)
            return false;

        if (data.response == BallisticSurfaceResponse.Penetrate)
        {
            float depth = Mathf.Max(0f, data.penetrationDepth);
            state.RemainingRange -= depth;
            if (state.RemainingRange <= 0f)
                return false;

            Vector3 direction = state.Velocity.normalized;
            state.Position = hit.point + direction * (depth + 0.005f);
            state.Velocity *= Mathf.Clamp01(data.penetrationVelocityRetention);
            state.Damage *= Mathf.Clamp01(data.penetrationVelocityRetention);
            return true;
        }

        if (state.Ricochets >= data.maximumRicochets)
            return false;

        Vector3 reflected = Vector3.Reflect(state.Velocity, hit.normal);
        state.Position = hit.point + reflected.normalized * 0.005f;
        state.Velocity = reflected * Mathf.Clamp01(data.ricochetVelocityRetention);
        state.Damage *= Mathf.Clamp01(data.ricochetDamageRetention);
        state.Ricochets++;
        return state.Velocity.sqrMagnitude > 0.01f && state.RemainingRange > 0f;
    }

    private void Deactivate(int index, ref ProjectileState state)
    {
        state.Active = 0;
        states[index] = state;
        visuals[index].SetActive(false);
    }

    private void OnDestroy()
    {
        if (states.IsCreated) states.Dispose();
        if (commands.IsCreated) commands.Dispose();
        if (hits.IsCreated) hits.Dispose();
    }

    private struct ProjectileState
    {
        public Vector3 Position;
        public Vector3 Velocity;
        public Vector3 StepEnd;
        public float StepDistance;
        public float Damage;
        public float RemainingRange;
        public float GravityScale;
        public float WindScale;
        public byte Active;
        public byte Ricochets;
    }

    [BurstCompile]
    private struct BallisticStepJob : IJobParallelFor
    {
        public NativeArray<ProjectileState> States;
        public float DeltaTime;
        public Vector3 Gravity;
        public Vector3 Wind;

        public void Execute(int index)
        {
            ProjectileState state = States[index];
            if (state.Active == 0)
                return;

            Vector3 acceleration = Gravity * state.GravityScale + Wind * state.WindScale;
            state.Velocity += acceleration * DeltaTime;
            Vector3 displacement = state.Velocity * DeltaTime;
            float distance = displacement.magnitude;
            state.StepDistance = distance;
            state.StepEnd = state.Position + displacement;
            States[index] = state;
        }
    }
}
