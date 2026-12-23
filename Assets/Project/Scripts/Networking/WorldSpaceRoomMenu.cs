using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>World-space room browser and player-name keypad for the local LAN.</summary>
public sealed class WorldSpaceRoomMenu : MonoBehaviour
{
    private const int ButtonCount = 35;
    private readonly List<Button> buttons = new List<Button>(ButtonCount);
    private readonly List<BoxCollider> colliders = new List<BoxCollider>(ButtonCount);
    private readonly List<SimulatedHand> hands = new List<SimulatedHand>(2);
    private readonly List<LineRenderer> rays = new List<LineRenderer>(2);
    private readonly List<LanRoomDiscovery.Room> rooms = new List<LanRoomDiscovery.Room>(3);
    private readonly bool[,] wasNear = new bool[2, ButtonCount];
    private readonly bool[] clicked = new bool[ButtonCount];

    private NetworkSessionBootstrap session;
    private Text nameText;
    private Text roomStatusText;
    private Text connectionStatusText;
    private Button[] roomButtons;
    private float nextRoomPoll;

    private void Awake()
    {
        session = GetComponent<NetworkSessionBootstrap>();
        SimulatedHand[] allHands = FindObjectsOfType<SimulatedHand>();
        for (int i = 0; i < allHands.Length && i < 2; i++) hands.Add(allHands[i]);
        CreatePanel();
        CreateRays();
        RefreshStatus();
    }

    private void Update()
    {
        for (int i = 0; i < clicked.Length; i++) clicked[i] = false;
        for (int h = 0; h < hands.Count; h++)
        {
            SimulatedHand hand = hands[h];
            Ray ray = new Ray(hand.transform.position, hand.transform.forward);
            bool hit = Physics.Raycast(ray, out RaycastHit hitInfo, 4f,
                1 << colliders[0].gameObject.layer, QueryTriggerInteraction.Collide);
            rays[h].SetPosition(0, ray.origin);
            rays[h].SetPosition(1, hit ? hitInfo.point : ray.GetPoint(3f));
            rays[h].enabled = true;
            if (hit && hand.TriggerDownThisFrame)
            {
                Button button = hitInfo.collider.GetComponentInParent<Button>();
                if (button != null) Press(buttons.IndexOf(button));
            }

            for (int i = 0; i < colliders.Count; i++)
            {
                BoxCollider box = colliders[i];
                Vector3 extents = box.bounds.extents + Vector3.one * 0.055f;
                bool near = new Bounds(box.bounds.center, extents * 2f).Contains(hand.transform.position) &&
                    Vector3.Dot(hand.transform.position - box.transform.position, box.transform.forward) >= -0.04f;
                if (near && !wasNear[h, i]) Press(i);
                wasNear[h, i] = near;
            }
        }

        if (Time.unscaledTime >= nextRoomPoll)
        {
            nextRoomPoll = Time.unscaledTime + 0.25f;
            ReadDiscoveredRooms();
        }
        RefreshStatus();
    }

    private void CreatePanel()
    {
        GameObject canvasObject = new GameObject("LAN Room Board", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Transform board = canvasObject.transform;
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        board.position = transform.position + Vector3.up * 1.42f + forward * 1.9f + transform.right * 0.75f;
        board.rotation = Quaternion.LookRotation(-forward, Vector3.up);
        board.localScale = Vector3.one * 0.001f;
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        RectTransform rect = canvasObject.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(800f, 720f);
        canvasObject.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 10f;

        Image panel = AddImage("Room Panel", rect, Vector2.zero, new Vector2(780f, 700f),
            new Color(0.035f, 0.055f, 0.075f, 0.97f));
        panel.raycastTarget = false;
        AddText("Title", panel.rectTransform, "LAN ROOM", 32, new Vector2(0f, 307f), new Vector2(700f, 48f), new Color(0.3f, 0.85f, 1f));
        AddText("Instructions", panel.rectTransform, "Enter your player name, then create or find a room", 17,
            new Vector2(0f, 270f), new Vector2(720f, 30f), Color.white);
        nameText = AddText("Player Name", panel.rectTransform, "Player", 22, new Vector2(0f, 228f),
            new Vector2(680f, 40f), new Color(1f, 0.78f, 0.32f));

        string[] keys = { "A", "B", "C", "D", "E", "F", "G", "H", "I", "J",
            "K", "L", "M", "N", "O", "P", "Q", "R", "S",
            "T", "U", "V", "W", "X", "Y", "Z" };
        for (int i = 0; i < keys.Length; i++)
        {
            string key = keys[i];
            int row = i < 10 ? 0 : i < 19 ? 1 : 2;
            int col = row == 0 ? i : row == 1 ? i - 10 : i - 19;
            int count = row == 0 ? 10 : row == 1 ? 9 : 7;
            float step = row == 0 ? 65f : row == 1 ? 70f : 78f;
            float x = (col - (count - 1) * 0.5f) * step;
            float y = 166f - row * 54f;
            Button button = AddButton(panel.rectTransform, key, new Vector2(x, y), new Vector2(56f, 42f));
            button.onClick.AddListener(() => AppendName(key));
        }

        AddAction(panel.rectTransform, "SPACE", new Vector2(-205f, 3f), new Vector2(180f, 42f), () => AppendName(" "));
        AddAction(panel.rectTransform, "BACKSPACE", new Vector2(0f, 3f), new Vector2(180f, 42f), Backspace);
        AddAction(panel.rectTransform, "CLEAR", new Vector2(205f, 3f), new Vector2(180f, 42f), () => nameText.text = string.Empty);
        AddAction(panel.rectTransform, "CREATE ROOM", new Vector2(-180f, -52f), new Vector2(320f, 46f), CreateRoom);
        AddAction(panel.rectTransform, "FIND ROOMS", new Vector2(180f, -52f), new Vector2(320f, 46f), FindRooms);

        roomStatusText = AddText("Room Status", panel.rectTransform, "No rooms found yet", 16,
            new Vector2(0f, -104f), new Vector2(700f, 28f), new Color(0.72f, 0.83f, 0.9f));
        roomButtons = new Button[3];
        for (int i = 0; i < roomButtons.Length; i++)
        {
            int roomIndex = i;
            roomButtons[i] = AddButton(panel.rectTransform, "Waiting for room search...",
                new Vector2(0f, -145f - i * 51f), new Vector2(680f, 42f));
            roomButtons[i].onClick.AddListener(() => JoinRoom(roomIndex));
            roomButtons[i].interactable = false;
        }
        AddAction(panel.rectTransform, "DISCONNECT", new Vector2(0f, -302f), new Vector2(300f, 44f), Disconnect);
        connectionStatusText = AddText("Connection Status", panel.rectTransform, "Choose Create Room or Find Rooms",
            15, new Vector2(0f, -340f), new Vector2(720f, 26f), Color.white);
    }

    private void CreateRays()
    {
        Shader shader = Shader.Find("Sprites/Default");
        for (int i = 0; i < hands.Count; i++)
        {
            LineRenderer line = hands[i].gameObject.AddComponent<LineRenderer>();
            line.name = "LAN Room Controller Ray";
            line.positionCount = 2;
            line.startWidth = 0.006f;
            line.endWidth = 0.002f;
            line.material = new Material(shader);
            line.startColor = line.endColor = new Color(0.25f, 0.85f, 1f);
            line.useWorldSpace = true;
            line.enabled = false;
            rays.Add(line);
        }
    }

    private void AppendName(string value)
    {
        string current = nameText.text == "Player" ? string.Empty : nameText.text;
        if (current.Length < 16) nameText.text = current + value;
    }

    private void Backspace()
    {
        if (nameText.text.Length > 0) nameText.text = nameText.text.Substring(0, nameText.text.Length - 1);
    }

    private string GetPlayerName() => LanRoomDiscovery.CleanName(nameText.text);

    private void CreateRoom()
    {
        if (session == null) return;
        session.CreateRoom(GetPlayerName());
        roomStatusText.text = "Room created by " + GetPlayerName();
    }

    private void FindRooms()
    {
        if (session != null && session.IsConnected)
        {
            roomStatusText.text = "Disconnect before searching for another room";
            return;
        }
        rooms.Clear();
        for (int i = 0; i < roomButtons.Length; i++)
        {
            roomButtons[i].interactable = false;
            roomButtons[i].GetComponentInChildren<Text>().text = "Searching local network...";
        }
        roomStatusText.text = "Searching for rooms on this Wi-Fi network...";
        if (session != null && session.Discovery != null) session.Discovery.Search();
    }

    private void ReadDiscoveredRooms()
    {
        if (session == null || session.Discovery == null) return;
        while (session.Discovery.TryGetRoom(out LanRoomDiscovery.Room room))
        {
            bool duplicate = false;
            for (int i = 0; i < rooms.Count; i++)
                if (rooms[i].Address == room.Address && rooms[i].Port == room.Port) duplicate = true;
            if (!duplicate && rooms.Count < roomButtons.Length) rooms.Add(room);
        }
        for (int i = 0; i < roomButtons.Length; i++)
        {
            bool available = i < rooms.Count;
            bool canJoin = available && rooms[i].Players < 2;
            roomButtons[i].interactable = canJoin;
            roomButtons[i].GetComponentInChildren<Text>().text = available
                ? rooms[i].PlayerName + "'s room  |  " + rooms[i].Players + "/2 players" +
                    (canJoin ? "  |  JOIN" : "  |  FULL")
                : session.Discovery.IsScanning ? "Searching local network..." : "No other room found";
        }
        if (rooms.Count > 0) roomStatusText.text = "Select a room to join";
        else if (!session.Discovery.IsScanning && roomStatusText.text.StartsWith("Searching"))
            roomStatusText.text = "No rooms found. Ask the host to create a room on the same network.";
    }

    private void JoinRoom(int index)
    {
        if (session == null || index < 0 || index >= rooms.Count) return;
        session.FindRoom(rooms[index], GetPlayerName());
    }

    private void Disconnect()
    {
        if (session != null) session.DisconnectRoom();
        roomStatusText.text = "Disconnected";
    }

    private void RefreshStatus()
    {
        if (session == null || connectionStatusText == null) return;
        connectionStatusText.text = session.IsConnected
            ? session.Status + " | " + session.PlayerCount + "/2 players"
            : session.Status;
    }

    private void Press(int index)
    {
        if (index < 0 || index >= buttons.Count || clicked[index] || !buttons[index].interactable) return;
        clicked[index] = true;
        buttons[index].onClick.Invoke();
    }

    private void AddAction(RectTransform parent, string label, Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction action)
    {
        Button button = AddButton(parent, label, pos, size);
        button.onClick.AddListener(action);
    }

    private Button AddButton(RectTransform parent, string label, Vector2 pos, Vector2 size)
    {
        Image image = AddImage(label, parent, pos, size, new Color(0.08f, 0.14f, 0.18f));
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        ColorBlock cb = button.colors;
        cb.normalColor = new Color(0.08f, 0.14f, 0.18f);
        cb.highlightedColor = new Color(0.12f, 0.32f, 0.38f);
        cb.pressedColor = new Color(0.18f, 0.5f, 0.55f);
        button.colors = cb;
        AddText("Label", image.rectTransform, label, 17, Vector2.zero,
            size - new Vector2(8f, 4f), Color.white);
        BoxCollider collider = button.gameObject.AddComponent<BoxCollider>();
        collider.size = new Vector3(size.x, size.y, 8f);
        int ui = LayerMask.NameToLayer("UI");
        if (ui >= 0) button.gameObject.layer = ui;
        buttons.Add(button);
        colliders.Add(collider);
        return button;
    }

    private static Image AddImage(string name, RectTransform parent, Vector2 pos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Image image = go.GetComponent<Image>();
        image.color = color;
        return image;
    }

    private static Text AddText(string name, RectTransform parent, string value, int fontSize,
        Vector2 pos, Vector2 size, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Text text = go.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = value;
        text.fontSize = fontSize;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = color;
        text.raycastTarget = false;
        return text;
    }
}
