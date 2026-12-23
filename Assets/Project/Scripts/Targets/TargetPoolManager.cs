using UnityEngine;
using Unity.Netcode;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>Owns target creation, movement, damage reactions, and respawns for the whole range.</summary>
public sealed class TargetPoolManager : MonoBehaviour
{
    [SerializeField, Range(10, 15)] private int targetCount = 15;
    [SerializeField, Min(1)] private int columns = 5;
    [SerializeField, Min(0.1f)] private float horizontalSpacing = 1.25f;
    [SerializeField, Min(0.1f)] private float verticalSpacing = 0.9f;
    [SerializeField, Min(1f)] private float distance = 16f;
    [SerializeField, Min(0.1f)] private float movementSpeed = 1.25f;
    [SerializeField, Min(0f)] private float movementRange = 0.65f;
    [SerializeField, Min(1f)] private float targetHealth = 100f;
    [SerializeField, Min(0f)] private float respawnDelay = 2f;
    [SerializeField] private Transform targetsRoot;

    private TargetState[] states;
    private GameObject[] roots;
    private Transform[] bodies;
    private Material[] materials;
    private float clock;
    private int score;

    public int TargetCount => targetCount;
    public int Score => score;

    private void Awake()
    {
        targetCount = Mathf.Clamp(targetCount, 10, 15);
        columns = Mathf.Max(1, columns);
        states = new TargetState[targetCount];
        roots = new GameObject[targetCount];
        bodies = new Transform[targetCount];
        materials = CreateMaterials();
        ResolveTargetsRoot();

        for (int i = 0; i < targetCount; i++)
        {
            InitializeSceneTarget(i);
            if (roots[i] != null)
            {
                TargetState state = states[i];
                state.BasePosition = CalculateBasePosition(i);
                roots[i].transform.localPosition = state.BasePosition;
                states[i] = state;
            }
        }
    }

#if UNITY_EDITOR
    private bool buildingSceneTargets;

    private void OnValidate()
    {
        if (Application.isPlaying || buildingSceneTargets || !gameObject.scene.IsValid())
            return;

        targetCount = Mathf.Clamp(targetCount, 10, 15);
        columns = Mathf.Max(1, columns);
        EditorApplication.delayCall -= RebuildSceneTargets;
        EditorApplication.delayCall += RebuildSceneTargets;
    }

    private void RebuildSceneTargets()
    {
        if (this == null || Application.isPlaying || !gameObject.scene.IsValid())
            return;
        buildingSceneTargets = true;
        EnsureTargetsRoot();
        states = new TargetState[targetCount];
        roots = new GameObject[targetCount];
        bodies = new Transform[targetCount];
        materials = CreateMaterials();
        for (int i = 0; i < targetCount; i++)
            CreateTarget(i);
        EditorUtility.SetDirty(this);
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
        buildingSceneTargets = false;
    }
#endif

    private void InitializeSceneTarget(int index)
    {
        GameObject root = FindSceneTarget(index);
        if (root == null)
            return;

        TargetType type = (TargetType)(index % 4);
        roots[index] = root;
        TargetSlot slot = root.GetComponent<TargetSlot>();
        if (slot == null) slot = root.AddComponent<TargetSlot>();
        slot.Index = index;
        slot.Manager = this;
        Transform body = root.transform.Find("Target Plate");
        Transform weak = root.transform.Find("Weak Point");
        if (body == null || weak == null)
        {
            Debug.LogError($"Target {index} is missing its plate or weak point.", root);
            return;
        }

        bodies[index] = body;
        body.localScale = new Vector3(0.38f, 0.05f, 0.48f);
        body.GetComponent<Renderer>().sharedMaterial = materials[(int)type];
        weak.localScale = new Vector3(0.14f, 0.025f, 0.14f);
        weak.GetComponent<Renderer>().sharedMaterial = materials[4];
        Transform backing = root.transform.Find("Dark Target Backing");
        if (backing != null)
        {
            backing.localScale = new Vector3(0.46f, 0.58f, 0.1f);
            backing.GetComponent<Renderer>().sharedMaterial = materials[5];
        }
        Transform armour = root.transform.Find("Armour Plate");
        if (armour != null)
            armour.GetComponent<Renderer>().sharedMaterial = materials[5];

        states[index] = new TargetState
        {
            Type = type,
            BasePosition = root.transform.localPosition,
            Phase = index * 0.37f,
            Health = targetHealth,
            Alive = true,
        };
    }

    private GameObject FindSceneTarget(int index)
    {
        ResolveTargetsRoot();
        if (targetsRoot == null)
            return null;
        TargetSlot[] slots = targetsRoot.GetComponentsInChildren<TargetSlot>(true);
        for (int i = 0; i < slots.Length; i++)
            if (slots[i].Index == index)
                return slots[i].gameObject;
        // Repair target roots made before TargetSlot had its own Unity script asset.
        Transform legacyRoot = targetsRoot.Find("Pooled Target " + index);
        return legacyRoot != null ? legacyRoot.gameObject : null;
    }

    private void ResolveTargetsRoot()
    {
        if (targetsRoot != null)
            return;
        GameObject found = GameObject.Find("Range Targets");
        if (found != null && found.scene == gameObject.scene)
            targetsRoot = found.transform;
    }

#if UNITY_EDITOR
    private void EnsureTargetsRoot()
    {
        ResolveTargetsRoot();
        if (targetsRoot == null)
        {
            GameObject rootObject = new GameObject("Range Targets");
            UnityEditor.SceneManagement.EditorSceneManager.MoveGameObjectToScene(rootObject, gameObject.scene);
            targetsRoot = rootObject.transform;
            targetsRoot.SetPositionAndRotation(transform.position, transform.rotation);
            Undo.RegisterCreatedObjectUndo(rootObject, "Create range target root");
        }
        else if (targetsRoot.parent == transform)
        {
            // Keep the same world pose while moving the pool out of the player rig.
            targetsRoot.SetParent(null, true);
        }
        TargetSlot[] legacySlots = transform.GetComponentsInChildren<TargetSlot>(true);
        for (int i = 0; i < legacySlots.Length; i++)
        {
            if (legacySlots[i].transform != targetsRoot &&
                !legacySlots[i].transform.IsChildOf(targetsRoot))
                legacySlots[i].transform.SetParent(targetsRoot, false);
        }
        EditorUtility.SetDirty(this);
        EditorUtility.SetDirty(targetsRoot);
    }
#endif

    private void Update()
    {
        clock = NetworkRangeAuthority.IsOnline
            ? (float)NetworkManager.Singleton.ServerTime.Time
            : clock + Time.deltaTime;
        for (int i = 0; i < targetCount; i++)
        {
            if (roots[i] == null || bodies[i] == null)
                continue;

            TargetState state = states[i];
            if (NetworkRangeAuthority.IsOnline && !NetworkManager.Singleton.IsServer &&
                NetworkRangeAuthority.Instance != null &&
                NetworkRangeAuthority.Instance.TryGetTarget(i, out TargetNetState networkState))
            {
                if (Mathf.Abs(state.Health - networkState.Health) > 0.001f)
                    state.ReactionTime = 0.16f;
                state.Health = networkState.Health;
                state.Alive = networkState.Alive;
                state.RespawnAt = (float)networkState.RespawnAt;
                if (state.Alive && !roots[i].activeSelf)
                    roots[i].SetActive(true);
                else if (!state.Alive && state.ReactionTime <= 0f && roots[i].activeSelf)
                    roots[i].SetActive(false);
            }
            if (!state.Alive)
            {
                if (state.ReactionTime > 0f)
                {
                    float deathPulse = 1f + Mathf.Sin(state.ReactionTime * 42f) * 0.12f;
                    bodies[i].localScale = new Vector3(0.38f, 0.05f, 0.48f) * deathPulse;
                    state.ReactionTime = Mathf.Max(0f, state.ReactionTime - Time.deltaTime);
                    if (state.ReactionTime <= 0f)
                        roots[i].SetActive(false);
                }
                if (clock >= state.RespawnAt &&
                    (!NetworkRangeAuthority.IsOnline || NetworkManager.Singleton.IsServer))
                    Respawn(i, ref state);
                states[i] = state;
                continue;
            }

            roots[i].transform.localPosition = PositionAt(state, clock);
            float pulse = state.ReactionTime > 0f
                ? 1f + Mathf.Sin(state.ReactionTime * 42f) * 0.12f
                : 1f;
            bodies[i].localScale = new Vector3(0.38f, 0.05f, 0.48f) * pulse;
            state.ReactionTime = Mathf.Max(0f, state.ReactionTime - Time.deltaTime);
            states[i] = state;
        }
    }

    public void ApplyHit(TargetHitZone zone, float damage)
    {
        if (zone == null)
            return;

        TargetSlot slot = zone.GetComponentInParent<TargetSlot>();
        int index = slot != null ? slot.Index : -1;
        if (index < 0 || index >= targetCount)
            return;

        if (NetworkRangeAuthority.IsOnline && !NetworkManager.Singleton.IsServer)
            return;

        TargetState state = states[index];
        if (!state.Alive)
            return;

        float multiplier = zone.DamageMultiplier;
        if (state.Type == TargetType.Armoured && !zone.IsWeakPoint)
            multiplier *= 0.15f;

        state.Health -= Mathf.Max(0f, damage) * multiplier;
        state.ReactionTime = 0.16f;
        if (state.Health <= 0f)
        {
            state.Alive = false;
            state.RespawnAt = clock + respawnDelay;
            state.ReactionTime = 0.16f;
            score++;
        }
        states[index] = state;
        if (NetworkRangeAuthority.IsOnline && NetworkRangeAuthority.Instance != null)
            NetworkRangeAuthority.Instance.ServerSetTarget(index, state.Health,
                state.Alive, state.RespawnAt, state.Health <= 0f);
    }

    public void ApplyAuthoritativeHit(int index, float damage, float multiplier, bool weakPoint)
    {
        if (index < 0 || index >= targetCount || !NetworkManager.Singleton.IsServer)
            return;
        TargetState state = states[index];
        if (!state.Alive)
            return;
        if (state.Type == TargetType.Armoured && !weakPoint)
            multiplier *= 0.15f;
        state.Health -= Mathf.Max(0f, damage) * multiplier;
        state.ReactionTime = 0.16f;
        if (state.Health <= 0f)
        {
            state.Alive = false;
            state.RespawnAt = clock + respawnDelay;
            score++;
        }
        states[index] = state;
        NetworkRangeAuthority.Instance.ServerSetTarget(index, state.Health,
            state.Alive, state.RespawnAt, state.Health <= 0f);
    }

    public void SetSimulationTime(double serverTime)
    {
        clock = (float)serverTime;
        for (int i = 0; i < targetCount; i++)
            if (states[i].Alive && roots[i] != null)
                roots[i].transform.localPosition = PositionAt(states[i], clock);
    }

    public int GetTargetCount() => targetCount;

    public TargetNetState GetNetworkState(int index)
    {
        TargetState state = states[index];
        return new TargetNetState
        {
            Health = state.Health,
            Alive = state.Alive,
            RespawnAt = state.RespawnAt,
        };
    }

    private Vector3 PositionAt(TargetState state, float time)
    {
        float t = time * movementSpeed + state.Phase;
        Vector3 local = state.BasePosition;
        switch (state.Type)
        {
            case TargetType.Strafe: local.x += Mathf.Sin(t) * movementRange; break;
            case TargetType.PopUp: local.y += (0.5f + 0.5f * Mathf.Sin(t * 1.7f)) * movementRange; break;
            case TargetType.ZigZag:
                local.x += (Mathf.PingPong(t * 1.5f, 2f) - 1f) * movementRange;
                local.y += Mathf.Sin(t * 2.2f) * movementRange * 0.35f;
                break;
            case TargetType.Armoured: local.x += Mathf.Sin(t * 0.35f) * movementRange * 0.2f; break;
        }
        return local;
    }

#if UNITY_EDITOR
    private void CreateTarget(int index)
    {
        EnsureTargetsRoot();
        Vector3 basePosition = CalculateBasePosition(index);
        TargetType type = (TargetType)(index % 4);

        GameObject root = FindSceneTarget(index);
        if (root == null)
        {
            root = new GameObject("Pooled Target " + index);
            root.transform.SetParent(targetsRoot, false);
            TargetSlot slot = root.AddComponent<TargetSlot>();
            slot.Index = index;
        }
        TargetSlot targetSlot = root.GetComponent<TargetSlot>();
        if (targetSlot == null) targetSlot = root.AddComponent<TargetSlot>();
        targetSlot.Index = index;
        targetSlot.Manager = this;
        if (root.transform.parent != targetsRoot)
        {
            root.transform.SetParent(targetsRoot, false);
        }
        root.transform.localPosition = basePosition;
        root.transform.localRotation = Quaternion.identity;
        roots[index] = root;

        Transform backingTransform = root.transform.Find("Dark Target Backing");
        if (backingTransform == null)
        {
            GameObject backing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            backing.name = "Dark Target Backing";
            backing.transform.SetParent(root.transform, false);
            backing.transform.localPosition = new Vector3(0f, 0f, 0.075f);
            backing.transform.localScale = new Vector3(0.46f, 0.58f, 0.1f);
            backingTransform = backing.transform;
            RemoveVisualCollider(backing);
        }
        backingTransform.localScale = new Vector3(0.46f, 0.58f, 0.1f);
        backingTransform.GetComponent<Renderer>().sharedMaterial = materials[5];

        Transform bodyTransform = root.transform.Find("Target Plate");
        if (bodyTransform == null)
        {
            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            body.name = "Target Plate";
            body.transform.SetParent(root.transform, false);
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            body.transform.localPosition = Vector3.zero;
            body.transform.localScale = new Vector3(0.38f, 0.05f, 0.48f);
            bodyTransform = body.transform;
        }
        bodyTransform.localScale = new Vector3(0.38f, 0.05f, 0.48f);
        bodyTransform.GetComponent<Renderer>().sharedMaterial = materials[(int)type];
        TargetHitZone bodyZone = bodyTransform.GetComponent<TargetHitZone>();
        if (bodyZone == null) bodyZone = bodyTransform.gameObject.AddComponent<TargetHitZone>();
        bodyZone.Configure(1f, false);
        bodies[index] = bodyTransform;

        Transform weakTransform = root.transform.Find("Weak Point");
        if (weakTransform == null)
        {
            GameObject weak = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            weak.name = "Weak Point";
            weak.transform.SetParent(root.transform, false);
            weak.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            weak.transform.localScale = new Vector3(0.14f, 0.025f, 0.14f);
            weakTransform = weak.transform;
        }
        weakTransform.localScale = new Vector3(0.14f, 0.025f, 0.14f);
        weakTransform.localPosition = new Vector3(0f, 0f, type == TargetType.Armoured ? -0.085f : -0.042f);
        weakTransform.GetComponent<Renderer>().sharedMaterial = materials[4];
        TargetHitZone weakZone = weakTransform.GetComponent<TargetHitZone>();
        if (weakZone == null) weakZone = weakTransform.gameObject.AddComponent<TargetHitZone>();
        weakZone.Configure(type == TargetType.Armoured ? 4f : 2f, true);

        if (type == TargetType.Armoured)
        {
            Transform plateTransform = root.transform.Find("Armour Plate");
            if (plateTransform == null)
            {
                GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cube);
                plate.name = "Armour Plate";
                plate.transform.SetParent(root.transform, false);
                plateTransform = plate.transform;
            }
            plateTransform.localPosition = new Vector3(0f, 0f, -0.045f);
            plateTransform.localScale = new Vector3(0.24f, 0.36f, 0.035f);
            plateTransform.GetComponent<Renderer>().sharedMaterial = materials[5];
            TargetHitZone plateZone = plateTransform.GetComponent<TargetHitZone>();
            if (plateZone == null) plateZone = plateTransform.gameObject.AddComponent<TargetHitZone>();
            plateZone.Configure(1f, false);
        }

        states[index] = new TargetState
        {
            Type = type,
            BasePosition = basePosition,
            Phase = index * 0.37f,
            Health = targetHealth,
            Alive = true,
        };
    }
#endif

    private Vector3 CalculateBasePosition(int index)
    {
        int row = index / columns;
        int column = index % columns;
        int rows = Mathf.CeilToInt(targetCount / (float)columns);
        return new Vector3(
            (column - (columns - 1) * 0.5f) * horizontalSpacing,
            0.75f + (rows - 1 - row) * verticalSpacing,
            distance + (row % 2) * 0.35f);
    }

    private void Respawn(int index, ref TargetState state)
    {
        if (roots[index] == null)
            return;
        state.Health = targetHealth;
        state.Alive = true;
        state.ReactionTime = 0f;
        roots[index].SetActive(true);
        if (NetworkRangeAuthority.IsOnline && NetworkManager.Singleton.IsServer &&
            NetworkRangeAuthority.Instance != null)
            NetworkRangeAuthority.Instance.ServerSetTarget(index, state.Health,
                true, 0f, false);
    }

    private static Material[] CreateMaterials()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            shader = Shader.Find("Standard");

        Color[] colors =
        {
            new Color(0.12f, 0.42f, 0.49f),
            new Color(0.58f, 0.30f, 0.13f),
            new Color(0.22f, 0.43f, 0.29f),
            new Color(0.36f, 0.40f, 0.45f),
            new Color(1f, 0.62f, 0.12f),
            new Color(0.075f, 0.09f, 0.12f),
        };
        Material[] result = new Material[colors.Length];
        for (int i = 0; i < result.Length; i++)
        {
            Material material;
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                const string folder = "Assets/Project/Materials/Targets";
                if (!AssetDatabase.IsValidFolder("Assets/Project/Materials"))
                    AssetDatabase.CreateFolder("Assets/Project", "Materials");
                if (!AssetDatabase.IsValidFolder(folder))
                    AssetDatabase.CreateFolder("Assets/Project/Materials", "Targets");
                string path = $"{folder}/TargetMaterial{i}.mat";
                material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                {
                    material = new Material(shader) { name = "Pooled Target Material " + i };
                    AssetDatabase.CreateAsset(material, path);
                }
            }
            else
#endif
            {
                material = new Material(shader) { name = "Pooled Target Material " + i };
            }
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", colors[i]);
            else if (material.HasProperty("_Color")) material.SetColor("_Color", colors[i]);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", i == 5 ? 0.55f : 0.28f);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.58f);
            material.enableInstancing = true;
#if UNITY_EDITOR
            if (!Application.isPlaying)
                EditorUtility.SetDirty(material);
#endif
            result[i] = material;
        }
        return result;
    }

    private static void RemoveVisualCollider(GameObject visual)
    {
        Collider visualCollider = visual.GetComponent<Collider>();
        if (visualCollider == null)
            return;
        visualCollider.enabled = false;
    }

    private enum TargetType : byte { Strafe, PopUp, ZigZag, Armoured }

    private struct TargetState
    {
        public TargetType Type;
        public Vector3 BasePosition;
        public float Phase;
        public float Health;
        public float ReactionTime;
        public float RespawnAt;
        public bool Alive;
    }
}

