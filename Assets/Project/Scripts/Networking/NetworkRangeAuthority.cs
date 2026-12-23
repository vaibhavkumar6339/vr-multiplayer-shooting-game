using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
public sealed class NetworkRangeAuthority : NetworkBehaviour
{
    public static NetworkRangeAuthority Instance { get; private set; }
    public static bool IsOnline => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;

    public NetworkList<TargetNetState> TargetStates = new NetworkList<TargetNetState>();
    public NetworkVariable<int> SharedScore = new NetworkVariable<int>(0,
        NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private NetworkVariable<Vector3> hostPose = new NetworkVariable<Vector3>(Vector3.zero);
    private NetworkVariable<Vector3> clientPose = new NetworkVariable<Vector3>(Vector3.zero);
    private NetworkVariable<bool> clientPresent = new NetworkVariable<bool>(false);
    private GameObject hostAvatar;
    private GameObject clientAvatar;
    private float poseSendTimer;

    private void Awake()
    {
        Instance = this;
        hostAvatar = CreateAvatar("Network Host Avatar");
        clientAvatar = CreateAvatar("Network Client Avatar");
    }

    public override void OnNetworkSpawn()
    {
        Instance = this;
        if (IsServer)
        {
            TargetPoolManager manager = FindObjectOfType<TargetPoolManager>();
            TargetStates.Clear();
            if (manager != null)
                for (int i = 0; i < manager.GetTargetCount(); i++)
                    TargetStates.Add(manager.GetNetworkState(i));

            NetworkManager.OnClientConnectedCallback += OnClientConnected;
            NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
            foreach (ulong id in NetworkManager.ConnectedClientsIds)
                if (id != NetworkManager.ServerClientId)
                    clientPresent.Value = true;
        }
        SetAvatarsActive(true);
    }

    public override void OnNetworkDespawn()
    {
        if (NetworkManager != null && IsServer)
        {
            NetworkManager.OnClientConnectedCallback -= OnClientConnected;
            NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
        }
        if (Instance == this) Instance = null;
        SetAvatarsActive(false);
    }

    private void Update()
    {
        if (!IsSpawned || Camera.main == null)
            return;

        Vector3 pose = Camera.main.transform.position;
        if (IsServer)
            hostPose.Value = pose;
        else
        {
            poseSendTimer -= Time.unscaledDeltaTime;
            if (poseSendTimer <= 0f)
            {
                poseSendTimer = 0.05f;
                SubmitPoseServerRpc(pose);
            }
        }

        hostAvatar.transform.position = hostPose.Value;
        clientAvatar.transform.position = clientPose.Value;
        clientAvatar.SetActive(clientPresent.Value);
    }

    public bool TryGetTarget(int index, out TargetNetState state)
    {
        if (IsSpawned && index >= 0 && index < TargetStates.Count)
        {
            state = TargetStates[index];
            return true;
        }
        state = default;
        return false;
    }

    public void ServerSetTarget(int index, float health, bool alive, float respawnAt, bool killed)
    {
        if (!IsServer || index < 0 || index >= TargetStates.Count)
            return;
        TargetNetState state = new TargetNetState
        {
            Health = health,
            Alive = alive,
            RespawnAt = respawnAt,
        };
        TargetStates[index] = state;
        if (killed)
            SharedScore.Value++;
    }

    public void RequestShot(Vector3 origin, Vector3 direction, WeaponData data)
    {
        if (data == null || direction.sqrMagnitude < 0.0001f || !IsSpawned)
            return;
        double shotTime = NetworkManager.ServerTime.Time;
        if (IsServer)
            ExecuteAuthoritativeShot(origin, direction, data.muzzleVelocity, data.damage,
                data.maxRange, data.bulletGravityScale, data.windInfluence, shotTime);
        else
            RequestShotServerRpc(origin, direction.normalized, data.muzzleVelocity, data.damage,
                data.maxRange, data.bulletGravityScale, data.windInfluence, shotTime);
    }

    [ServerRpc(RequireOwnership = false)]
    private void RequestShotServerRpc(Vector3 origin, Vector3 direction, float speed,
        float damage, float range, float gravity, float wind, double shotTime,
        ServerRpcParams rpcParams = default)
    {
        if (direction.sqrMagnitude < 0.9f || direction.sqrMagnitude > 1.1f ||
            float.IsNaN(origin.x) || float.IsNaN(origin.y) || float.IsNaN(origin.z))
            return;
        if (Vector3.Distance(origin, clientPose.Value) > 2.5f)
            return;
        ExecuteAuthoritativeShot(origin, direction, Mathf.Clamp(speed, 100f, 1200f),
            Mathf.Clamp(damage, 1f, 100f), Mathf.Clamp(range, 5f, 300f),
            Mathf.Clamp(gravity, 0f, 3f), Mathf.Clamp(wind, 0f, 3f), shotTime);
    }

    private void ExecuteAuthoritativeShot(Vector3 origin, Vector3 direction, float speed,
        float damage, float range, float gravity, float wind, double shotTime)
    {
        TargetPoolManager targets = FindObjectOfType<TargetPoolManager>();
        BallisticsManager ballistics = FindObjectOfType<BallisticsManager>();
        if (targets == null || ballistics == null)
            return;

        double now = NetworkManager.ServerTime.Time;
        double age = System.Math.Max(0d, System.Math.Min(0.08d, now - shotTime));
        targets.SetSimulationTime(now - age);
        Physics.SyncTransforms();
        ballistics.SpawnProfile(origin, direction, speed, damage, range, gravity, wind, (float)age);
        targets.SetSimulationTime(now);
        Physics.SyncTransforms();
    }

    [ServerRpc(RequireOwnership = false)]
    private void SubmitPoseServerRpc(Vector3 position, ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId == NetworkManager.ServerClientId)
            return;
        clientPose.Value = position;
    }

    private void OnClientConnected(ulong clientId)
    {
        if (clientId != NetworkManager.ServerClientId)
            clientPresent.Value = true;
    }

    private void OnClientDisconnected(ulong clientId)
    {
        if (clientId != NetworkManager.ServerClientId)
        {
            clientPresent.Value = false;
            clientPose.Value = Vector3.zero;
        }
    }

    private GameObject CreateAvatar(string avatarName)
    {
        GameObject avatar = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        avatar.name = avatarName;
        avatar.transform.SetParent(transform, true);
        avatar.transform.localScale = new Vector3(0.22f, 0.7f, 0.22f);
        Collider collider = avatar.GetComponent<Collider>();
        if (collider != null) collider.enabled = false;
        avatar.GetComponent<Renderer>().material.color = avatarName.Contains("Host")
            ? new Color(0.15f, 0.65f, 1f)
            : new Color(1f, 0.4f, 0.15f);
        avatar.SetActive(false);
        return avatar;
    }

    private void SetAvatarsActive(bool active)
    {
        if (hostAvatar != null) hostAvatar.SetActive(active);
        if (clientAvatar != null) clientAvatar.SetActive(active && clientPresent.Value);
    }
}
