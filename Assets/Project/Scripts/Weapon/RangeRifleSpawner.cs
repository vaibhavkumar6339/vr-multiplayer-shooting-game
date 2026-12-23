using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// <summary>Keeps the rifle as a scene pickup and configures it without runtime spawning.</summary>
[ExecuteAlways]
public sealed class RangeRifleSpawner : MonoBehaviour
{
    [SerializeField] private GameObject rifleModelPrefab;
    [SerializeField] private WeaponData rifleData;
    [SerializeField] private BallisticsManager ballisticsManager;
    [SerializeField] private GameObject rifleInstance;
    [SerializeField] private Vector3 localPickupPosition = new Vector3(0.38f, 0.9f, 1.05f);

#if UNITY_EDITOR
    [InitializeOnLoadMethod]
    private static void EnsurePickupsForOpenScenes()
    {
        EditorSceneManager.sceneOpened -= HandleSceneOpened;
        EditorSceneManager.sceneOpened += HandleSceneOpened;
        EditorApplication.delayCall += EnsurePickupsInLoadedScenes;
    }

    private static void HandleSceneOpened(UnityEngine.SceneManagement.Scene scene, OpenSceneMode mode)
    {
        EditorApplication.delayCall += EnsurePickupsInLoadedScenes;
    }

    private static void EnsurePickupsInLoadedScenes()
    {
        RangeRifleSpawner[] spawners = Resources.FindObjectsOfTypeAll<RangeRifleSpawner>();
        for (int i = 0; i < spawners.Length; i++)
        {
            if (spawners[i] == null || !spawners[i].gameObject.scene.IsValid() ||
                EditorUtility.IsPersistent(spawners[i]))
                continue;
            spawners[i].EnsurePickupTable();
            spawners[i].EnsureSceneRifle();
        }
    }

    private void OnEnable()
    {
        if (Application.isPlaying || !gameObject.scene.IsValid())
            return;
        EditorApplication.delayCall -= EnsurePickupTable;
        EditorApplication.delayCall += EnsurePickupTable;
        EditorApplication.delayCall -= EnsureSceneRifle;
        EditorApplication.delayCall += EnsureSceneRifle;
    }
#endif

    private void Start()
    {
        if (rifleInstance == null)
            rifleInstance = GameObject.Find("Two Hand Rifle");
        if (rifleInstance != null)
            ConfigureRifle(rifleInstance);
        PlacePickupsOnTable();
    }

    private void PlacePickupsOnTable()
    {
        Vector3 origin = transform.position;
        Quaternion facing = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);

        PlacePickup(GameObject.Find("P-17"),
            origin + facing * new Vector3(-0.42f, 0.9f, 1.05f), facing);
        if (rifleInstance == null)
            rifleInstance = GameObject.Find("Two Hand Rifle");
        PlacePickup(rifleInstance,
            origin + facing * new Vector3(0.38f, 0.9f, 1.05f), facing);
    }

    private static void PlacePickup(GameObject pickup, Vector3 position, Quaternion rotation)
    {
        if (pickup == null)
            return;

        pickup.transform.SetPositionAndRotation(position, rotation);
        Rigidbody body = pickup.GetComponent<Rigidbody>();
        if (body != null)
        {
            // Keep the scene pickups parked at their tabletop pose until grabbed.
            // They still have enabled solid colliders and can be picked up normally.
            body.isKinematic = true;
            body.useGravity = false;
            body.detectCollisions = true;
            body.velocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.WakeUp();
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (Application.isPlaying || !gameObject.scene.IsValid())
            return;

        EditorApplication.delayCall -= EnsurePickupTable;
        EditorApplication.delayCall += EnsurePickupTable;
        if (rifleInstance != null || rifleModelPrefab == null)
            return;

        EditorApplication.delayCall -= EnsureSceneRifle;
        EditorApplication.delayCall += EnsureSceneRifle;
    }

    private void EnsurePickupTable()
    {
        if (this == null || Application.isPlaying || !gameObject.scene.IsValid())
            return;

        GameObject table = GameObject.Find("Weapon Pickup Table");
        if (table == null || table.scene != gameObject.scene)
        {
            table = new GameObject("Weapon Pickup Table");
            Undo.RegisterCreatedObjectUndo(table, "Create weapon pickup table");
            SceneManager.MoveGameObjectToScene(table, gameObject.scene);

            CreateTablePart(table.transform, "Tabletop", new Vector3(0f, 0.82f, 1.05f),
                new Vector3(1.65f, 0.08f, 0.9f));
            const float legHeight = 0.78f;
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                CreateTablePart(table.transform, "Leg", new Vector3(x * 0.72f, legHeight * 0.5f, 1.05f + z * 0.36f),
                    new Vector3(0.08f, legHeight, 0.08f));
        }

        // Put the existing scene pickups beside each other on the tabletop.
        // XR Origin's floor-level transform provides a stable reference in seated/standing play.
        Vector3 tablePosition = transform.position;
        Quaternion tableRotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        table.transform.SetPositionAndRotation(tablePosition, tableRotation);

        GameObject pistol = GameObject.Find("P-17");
        if (pistol != null && pistol.scene == gameObject.scene)
        {
            pistol.transform.SetPositionAndRotation(
                tablePosition + tableRotation * new Vector3(-0.42f, 0.9f, 1.05f),
                tableRotation);
            EditorUtility.SetDirty(pistol);
        }

        GameObject rifle = rifleInstance != null ? rifleInstance : GameObject.Find("Two Hand Rifle");
        if (rifle != null && rifle.scene == gameObject.scene)
        {
            rifle.transform.SetPositionAndRotation(
                tablePosition + tableRotation * new Vector3(0.38f, 0.9f, 1.05f),
                tableRotation);
            EditorUtility.SetDirty(rifle);
        }

        EditorUtility.SetDirty(table);
        EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }

    private static void CreateTablePart(Transform parent, string partName, Vector3 localPosition, Vector3 localScale)
    {
        GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = partName;
        if (part.scene != parent.gameObject.scene)
            SceneManager.MoveGameObjectToScene(part, parent.gameObject.scene);
        part.transform.SetParent(parent, false);
        part.transform.localPosition = localPosition;
        part.transform.localScale = localScale;
        Undo.RegisterCreatedObjectUndo(part, "Create weapon pickup table part");
    }

    private void EnsureSceneRifle()
    {
        if (this == null || Application.isPlaying || rifleInstance != null ||
            rifleModelPrefab == null || !gameObject.scene.IsValid())
            return;

        GameObject existing = GameObject.Find("Two Hand Rifle");
        if (existing != null && existing.scene == gameObject.scene)
        {
            rifleInstance = existing;
        }
        else
        {
            rifleInstance = PrefabUtility.InstantiatePrefab(rifleModelPrefab, gameObject.scene) as GameObject;
            if (rifleInstance == null)
                return;
            rifleInstance.name = "Two Hand Rifle";
            rifleInstance.transform.SetPositionAndRotation(
                transform.TransformPoint(localPickupPosition), transform.rotation);
            Undo.RegisterCreatedObjectUndo(rifleInstance, "Create scene rifle pickup");
        }

        ConfigureRifle(rifleInstance);
        EditorUtility.SetDirty(this);
        EditorUtility.SetDirty(rifleInstance);
        EditorSceneManager.MarkSceneDirty(gameObject.scene);
        EnsurePickupTable();
    }
#endif

    private void ConfigureRifle(GameObject rifle)
    {
        rifle.name = "Two Hand Rifle";
        SetLayerRecursively(rifle.transform, LayerMask.NameToLayer("Grabbable"));

        TwoHandedWeapon twoHanded = rifle.GetComponent<TwoHandedWeapon>();
        if (twoHanded == null) twoHanded = rifle.AddComponent<TwoHandedWeapon>();
        twoHanded.SetPrimaryGripLocalEuler(new Vector3(0f, 180f, 0f));
        Grabbable grabbable = rifle.GetComponent<Grabbable>();
        if (grabbable == null) grabbable = rifle.AddComponent<Grabbable>();
        MagazineSocket magazineSocket = rifle.GetComponent<MagazineSocket>();
        if (magazineSocket == null) magazineSocket = rifle.AddComponent<MagazineSocket>();

        Transform visualRoot = rifle.transform.Find("RifleVisual");
        if (visualRoot == null)
        {
            GameObject visual = new GameObject("RifleVisual");
            visual.transform.SetParent(rifle.transform, false);
            Transform[] children = new Transform[rifle.transform.childCount - 1];
            int count = 0;
            for (int i = 0; i < rifle.transform.childCount; i++)
            {
                Transform child = rifle.transform.GetChild(i);
                if (child != visual.transform) children[count++] = child;
            }
            for (int i = 0; i < count; i++)
                children[i].SetParent(visual.transform, true);
            visualRoot = visual.transform;
        }

        Transform muzzlePoint = FindOrCreateAnchor(rifle.transform, "Muzzle Point",
            new Vector3(0f, 0f, -0.65f));
        muzzlePoint.localRotation = Quaternion.Euler(0f, 180f, 0f);
        Transform socketPoint = FindOrCreateAnchor(rifle.transform, "Magazine Socket Point",
            new Vector3(0f, -0.12f, -0.08f));
        Transform ejectPoint = FindOrCreateAnchor(rifle.transform, "Magazine Eject Point",
            new Vector3(0.2f, -0.12f, -0.08f));
        magazineSocket.ConfigurePoints(socketPoint, ejectPoint);

        WeaponRecoil recoil = rifle.GetComponent<WeaponRecoil>();
        if (recoil == null) recoil = rifle.AddComponent<WeaponRecoil>();
        recoil.ConfigureVisual(visualRoot);

        WeaponController controller = rifle.GetComponent<WeaponController>();
        if (controller == null) controller = rifle.AddComponent<WeaponController>();
        controller.ConfigureWeapon(rifleData, muzzlePoint, recoil, ballisticsManager);

        Rigidbody body = rifle.GetComponent<Rigidbody>();
        if (body == null) body = rifle.AddComponent<Rigidbody>();
        body.mass = rifleData != null ? Mathf.Max(0.1f, rifleData.weaponWeightKg) : 3f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.detectCollisions = true;

        Renderer[] renderers = rifle.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;
        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        Vector3 localCenter = rifle.transform.InverseTransformPoint(bounds.center);
        Bounds localBounds = new Bounds(localCenter, Vector3.zero);
        Vector3 extents = bounds.extents;
        for (int x = -1; x <= 1; x += 2)
        for (int y = -1; y <= 1; y += 2)
        for (int z = -1; z <= 1; z += 2)
        {
            Vector3 corner = bounds.center + Vector3.Scale(extents, new Vector3(x, y, z));
            localBounds.Encapsulate(rifle.transform.InverseTransformPoint(corner));
        }
        BoxCollider collider = rifle.GetComponent<BoxCollider>();
        if (collider == null) collider = rifle.AddComponent<BoxCollider>();
        collider.center = localBounds.center;
        collider.size = Vector3.Max(localBounds.size, new Vector3(0.08f, 0.08f, 0.65f));
        collider.isTrigger = false;
        collider.enabled = true;
        collider.contactOffset = 0.01f;

        Collider[] childColliders = rifle.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < childColliders.Length; i++)
        {
            childColliders[i].enabled = true;
            childColliders[i].isTrigger = false;
        }
    }

    private static void SetLayerRecursively(Transform root, int layer)
    {
        if (layer < 0)
            layer = 0;
        root.gameObject.layer = layer;
        for (int i = 0; i < root.childCount; i++)
            SetLayerRecursively(root.GetChild(i), layer);
    }

    private static Transform FindOrCreateAnchor(Transform parent, string name, Vector3 localPosition)
    {
        Transform anchor = parent.Find(name);
        if (anchor == null)
        {
            GameObject child = new GameObject(name);
            anchor = child.transform;
            anchor.SetParent(parent, false);
        }
        anchor.localPosition = localPosition;
        anchor.localRotation = Quaternion.identity;
        return anchor;
    }
}
