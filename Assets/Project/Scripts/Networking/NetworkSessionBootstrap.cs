using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using System.Text;
using System.Collections.Generic;

[DefaultExecutionOrder(-100)]
public sealed class NetworkSessionBootstrap : MonoBehaviour
{
    [SerializeField] private ushort port = 7777;
    private NetworkManager manager;
    private UnityTransport transport;
    private string status = "Choose Create Room or Find Room";
    private LanRoomDiscovery discovery;
    private string localPlayerName = "Player";
    private readonly Dictionary<ulong, string> playerNames = new Dictionary<ulong, string>();

    private void Awake()
    {
        GameObject managerObject = new GameObject("LAN Network Manager");
        DontDestroyOnLoad(managerObject);
        manager = managerObject.AddComponent<NetworkManager>();
        // A NetworkManager added at runtime has no serialized config assigned yet.
        manager.NetworkConfig = new NetworkConfig();
        transport = managerObject.AddComponent<UnityTransport>();
        manager.NetworkConfig.NetworkTransport = transport;
        manager.NetworkConfig.ConnectionApproval = true;
        manager.ConnectionApprovalCallback = ApproveClient;
        manager.NetworkConfig.EnableSceneManagement = true;
        manager.OnClientConnectedCallback += OnClientConnected;
        manager.OnClientDisconnectCallback += OnClientDisconnected;

        if (GetComponent<NetworkObject>() == null)
            gameObject.AddComponent<NetworkObject>();
        if (GetComponent<NetworkRangeAuthority>() == null)
            gameObject.AddComponent<NetworkRangeAuthority>();
        discovery = GetComponent<LanRoomDiscovery>();
        if (discovery == null) discovery = gameObject.AddComponent<LanRoomDiscovery>();
        if (GetComponent<WorldSpaceRoomMenu>() == null)
            gameObject.AddComponent<WorldSpaceRoomMenu>();
    }

    public string Status => status;
    public bool IsConnected => manager != null && manager.IsListening;
    public int PlayerCount => manager != null && manager.IsListening ? manager.ConnectedClientsIds.Count : 0;
    public LanRoomDiscovery Discovery => discovery;
    public string LocalPlayerName => localPlayerName;

    private void ApproveClient(NetworkManager.ConnectionApprovalRequest request,
        NetworkManager.ConnectionApprovalResponse response)
    {
        bool hasRoom = manager.ConnectedClientsIds.Count < 2;
        response.Approved = hasRoom;
        response.CreatePlayerObject = false;
        response.Pending = false;
        if (!hasRoom)
            response.Reason = "This range is limited to two players.";
        else
        {
            string remoteName = Encoding.UTF8.GetString(request.Payload ?? new byte[0]);
            playerNames[request.ClientNetworkId] = LanRoomDiscovery.CleanName(remoteName);
        }
    }

    public void CreateRoom(string playerName)
    {
        if (manager == null || manager.IsListening)
            return;
        localPlayerName = LanRoomDiscovery.CleanName(playerName);
        manager.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(localPlayerName);
        transport.SetConnectionData("0.0.0.0", port, "0.0.0.0");
        bool started = manager.StartHost();
        status = started ? "Room created by " + localPlayerName : "Host failed";
        if (started && discovery != null)
            discovery.SetHosting(localPlayerName, port);
    }

    public bool FindRoom(LanRoomDiscovery.Room room, string playerName)
    {
        if (manager == null || manager.IsListening)
            return false;
        localPlayerName = LanRoomDiscovery.CleanName(playerName);
        manager.NetworkConfig.ConnectionData = Encoding.UTF8.GetBytes(localPlayerName);
        transport.SetConnectionData(room.Address, (ushort)room.Port);
        bool started = manager.StartClient();
        status = started ? "Joining " + room.PlayerName + " as " + localPlayerName : "Could not connect to that room";
        return started;
    }

    public void DisconnectRoom()
    {
        if (manager != null && manager.IsListening)
            manager.Shutdown();
        if (discovery != null) discovery.StopHosting();
        playerNames.Clear();
        status = "Disconnected";
    }

    private void OnClientConnected(ulong clientId)
    {
        if (manager.IsHost && clientId == manager.LocalClientId)
            playerNames[clientId] = localPlayerName;
        if (playerNames.TryGetValue(clientId, out string name))
            status = name + " connected (" + PlayerCount + "/2)";
    }

    private void OnClientDisconnected(ulong clientId)
    {
        playerNames.Remove(clientId);
        if (manager != null && manager.IsListening)
            status = "Player left (" + PlayerCount + "/2)";
    }

    private void Update()
    {
        if (manager != null && manager.IsHost && manager.IsListening && discovery != null)
            discovery.SetHostPlayerCount(PlayerCount);
        if (manager != null && manager.IsListening && manager.IsClient && !manager.IsHost &&
            manager.IsConnectedClient)
            status = "Connected as " + localPlayerName + " (" + PlayerCount + "/2)";
    }
}
