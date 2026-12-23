using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;

/// <summary>Small UDP broadcast discovery service for rooms on the same LAN.</summary>
public sealed class LanRoomDiscovery : MonoBehaviour
{
    public struct Room
    {
        public string PlayerName;
        public string Address;
        public int Players;
        public int Port;
    }

    private const int DiscoveryPort = 47778;
    private readonly ConcurrentQueue<Room> foundRooms = new ConcurrentQueue<Room>();
    private UdpClient socket;
    private Thread worker;
    private volatile bool running;
    private volatile bool hosting;
    private volatile bool scanning;
    private string hostPlayerName = "Player";
    private int gamePort = 7777;
    private int hostPlayerCount = 1;
    private int scanUntilMilliseconds;
    private int nextQueryMilliseconds;

    public bool IsScanning => scanning;

    private void Awake()
    {
        try
        {
            socket = new UdpClient(DiscoveryPort);
            socket.EnableBroadcast = true;
            socket.Client.ReceiveTimeout = 200;
            running = true;
            worker = new Thread(DiscoveryLoop) { IsBackground = true, Name = "LAN room discovery" };
            worker.Start();
        }
        catch (SocketException exception)
        {
            Debug.LogWarning("LAN room discovery could not open UDP " + DiscoveryPort + ": " + exception.Message, this);
        }
    }

    public void SetHosting(string playerName, int port)
    {
        hostPlayerName = CleanName(playerName);
        gamePort = port;
        hosting = true;
    }

    public void SetHostPlayerCount(int count) => hostPlayerCount = Mathf.Clamp(count, 1, 2);

    public void StopHosting() => hosting = false;

    public void Search()
    {
        while (foundRooms.TryDequeue(out _)) { }
        int now = Environment.TickCount;
        nextQueryMilliseconds = unchecked(now - 1);
        scanUntilMilliseconds = unchecked(now + 2500);
        scanning = true;
    }

    public bool TryGetRoom(out Room room) => foundRooms.TryDequeue(out room);

    private void DiscoveryLoop()
    {
        IPEndPoint sender = new IPEndPoint(IPAddress.Any, 0);
        while (running)
        {
            try
            {
                int now = Environment.TickCount;
                if (scanning && unchecked(now - nextQueryMilliseconds) >= 0)
                {
                    byte[] query = Encoding.UTF8.GetBytes("AVR_QUERY");
                    socket.Send(query, query.Length, new IPEndPoint(IPAddress.Broadcast, DiscoveryPort));
                    nextQueryMilliseconds = now + 350;
                }
                if (scanning && unchecked(now - scanUntilMilliseconds) >= 0)
                    scanning = false;

                if (socket.Available == 0)
                {
                    Thread.Sleep(15);
                    continue;
                }
                byte[] bytes = socket.Receive(ref sender);
                string text = Encoding.UTF8.GetString(bytes);
                if (text == "AVR_QUERY")
                {
                    if (!hosting) continue;
                    byte[] payload = Encoding.UTF8.GetBytes("AVR_ROOM|" + hostPlayerName + "|" + hostPlayerCount + "|" + gamePort);
                    socket.Send(payload, payload.Length, sender);
                }
                else
                {
                    string[] fields = text.Split('|');
                    int responsePort;
                    int playerCount;
                    if (fields.Length == 4 && fields[0] == "AVR_ROOM" &&
                        int.TryParse(fields[3], out responsePort) && responsePort > 0 && responsePort <= ushort.MaxValue)
                    {
                        if (!int.TryParse(fields[2], out playerCount)) playerCount = 1;
                        foundRooms.Enqueue(new Room
                        {
                            PlayerName = CleanName(fields[1]),
                            Address = sender.Address.ToString(),
                            Players = Mathf.Clamp(playerCount, 1, 2),
                            Port = responsePort,
                        });
                    }
                }
            }
            catch (SocketException) { }
            catch (ObjectDisposedException) { break; }
            catch (Exception exception)
            {
                Debug.LogWarning("LAN room discovery packet failed: " + exception.Message, this);
            }
        }
    }

    public static string CleanName(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Player";
        string clean = value.Trim().Replace("|", "");
        return clean.Length > 16 ? clean.Substring(0, 16) : clean;
    }

    private void OnDestroy()
    {
        running = false;
        scanning = false;
        if (socket != null) socket.Close();
        if (worker != null && worker.IsAlive) worker.Join(500);
    }
}
