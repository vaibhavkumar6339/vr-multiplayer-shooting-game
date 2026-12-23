using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// <summary>A fixed world-space settings board operated by controller rays or direct pokes.</summary>
public sealed class WorldSpaceSettingsMenu : MonoBehaviour
{
    private readonly List<Button> buttons = new List<Button>();
    private readonly List<BoxCollider> buttonColliders = new List<BoxCollider>();
    private readonly List<LineRenderer> handRays = new List<LineRenderer>();
    private readonly List<SimulatedHand> hands = new List<SimulatedHand>();
    private readonly bool[,] pokeWasNear = new bool[2, 6];
    private readonly bool[] clickedThisFrame = new bool[6];

    private XRPlayerModeSettings settings;
    private Text highScoreText;
    private Text scoreStatusText;
    [SerializeField] private Transform board;

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (Application.isPlaying || !gameObject.scene.IsValid())
            return;
        EditorApplication.delayCall -= EnsurePersistentBoard;
        EditorApplication.delayCall += EnsurePersistentBoard;
        EditorApplication.delayCall -= EnsurePersistentHandRays;
        EditorApplication.delayCall += EnsurePersistentHandRays;
    }

    private void EnsurePersistentBoard()
    {
        if (this == null || Application.isPlaying || !gameObject.scene.IsValid())
            return;
        if (board == null)
            board = transform.Find("World Settings Board");
        if (board == null)
        {
            CreateBoard();
            Undo.RegisterCreatedObjectUndo(board.gameObject, "Create world settings UI");
        }

        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f)
            forward = Vector3.forward;
        board.position = transform.position + Vector3.up * 1.45f + forward * 1.25f;
        board.rotation = Quaternion.LookRotation(forward, Vector3.up);
        board.localScale = Vector3.one * 0.001f;
        EditorUtility.SetDirty(this);
        EditorUtility.SetDirty(board);
        EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }

    private void EnsurePersistentHandRays()
    {
        if (this == null || Application.isPlaying || !gameObject.scene.IsValid())
            return;
        SimulatedHand[] sceneHands = FindObjectsOfType<SimulatedHand>();
        bool changed = false;
        for (int i = 0; i < sceneHands.Length; i++)
        {
            if (sceneHands[i].gameObject.scene != gameObject.scene ||
                sceneHands[i].GetComponent<LineRenderer>() != null)
                continue;
            Undo.AddComponent<LineRenderer>(sceneHands[i].gameObject);
            changed = true;
        }
        if (changed)
            EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }
#endif

    private void Awake()
    {
        settings = GetComponent<XRPlayerModeSettings>();
        if (settings == null)
            settings = FindObjectOfType<XRPlayerModeSettings>();

        SimulatedHand[] foundHands = FindObjectsOfType<SimulatedHand>();
        for (int i = 0; i < foundHands.Length && i < 2; i++)
            hands.Add(foundHands[i]);
        if (board == null)
            board = transform.Find("World Settings Board");
        if (board == null)
        {
            Debug.LogError("World Settings Board is missing from the scene hierarchy.", this);
            enabled = false;
            return;
        }
        CacheBoardControls();
        CreateHandRays();
        RefreshLabels();
    }

    private void CacheBoardControls()
    {
        buttons.Clear();
        buttonColliders.Clear();
        buttons.AddRange(board.GetComponentsInChildren<Button>(true));
        for (int i = 0; i < buttons.Count; i++)
        {
            Button button = buttons[i];
            button.onClick.RemoveAllListeners();
            int index = i;
            button.onClick.AddListener(() => Activate(index));
            BoxCollider box = button.GetComponent<BoxCollider>();
            if (box != null)
                buttonColliders.Add(box);
        }

        Transform panel = board.Find("Panel");
        if (panel != null)
        {
            scoreStatusText = panel.Find("Score Status")?.GetComponent<Text>();
            highScoreText = panel.Find("High Scores")?.GetComponent<Text>();
        }

        Canvas canvas = board.GetComponent<Canvas>();
        if (canvas != null)
            canvas.worldCamera = Camera.main;
    }

    private void Update()
    {
        for (int i = 0; i < clickedThisFrame.Length; i++)
            clickedThisFrame[i] = false;

        int uiLayer = buttonColliders[0].gameObject.layer;
        for (int handIndex = 0; handIndex < hands.Count; handIndex++)
        {
            SimulatedHand hand = hands[handIndex];
            Ray ray = new Ray(hand.transform.position, hand.transform.forward);
            LineRenderer line = handRays[handIndex];
            bool aimingWithGun = hand.HeldObject != null &&
                hand.HeldObject.GetComponent<WeaponController>() != null;
            line.enabled = !aimingWithGun;
            if (!aimingWithGun)
            {
                bool hasHit = Physics.Raycast(ray, out RaycastHit hit, 4f,
                    1 << uiLayer, QueryTriggerInteraction.Collide);
                line.SetPosition(0, ray.origin);
                line.SetPosition(1, hasHit ? hit.point : ray.GetPoint(3f));

                int hitButton = hasHit ? hit.collider.GetComponentInParent<Button>() != null
                    ? buttons.IndexOf(hit.collider.GetComponentInParent<Button>()) : -1 : -1;
                if (hitButton >= 0 && hand.TriggerDownThisFrame)
                    Click(hitButton);
            }

            for (int buttonIndex = 0; buttonIndex < buttonColliders.Count; buttonIndex++)
            {
                BoxCollider box = buttonColliders[buttonIndex];
                Vector3 expanded = box.bounds.extents + Vector3.one * 0.055f;
                Bounds touchBounds = new Bounds(box.bounds.center, expanded * 2f);
                float frontDepth = Vector3.Dot(hand.transform.position - box.transform.position,
                    box.transform.forward);
                bool nearFront = touchBounds.Contains(hand.transform.position) && frontDepth >= -0.04f;
                if (nearFront && !pokeWasNear[handIndex, buttonIndex])
                    Click(buttonIndex);
                pokeWasNear[handIndex, buttonIndex] = nearFront;
            }
        }
        if (scoreStatusText != null)
            scoreStatusText.text = "Score: " + CurrentScore();
    }

    private void CreateBoard()
    {
        GameObject canvasObject = new GameObject("World Settings Board", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        board = canvasObject.transform;
        board.SetParent(transform, true);
        Vector3 originPosition = transform.position;
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        if (forward.sqrMagnitude < 0.01f)
            forward = Vector3.forward;
        board.position = originPosition + Vector3.up * 1.45f + forward * 1.25f;
        // Canvas text must face the player. The previous negative forward
        // presented the back of the world-space canvas in the simulator.
        board.rotation = Quaternion.LookRotation(forward, Vector3.up);
        board.localScale = Vector3.one * 0.001f;

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        canvas.sortingOrder = 20;
        RectTransform canvasRect = canvasObject.GetComponent<RectTransform>();
        canvasRect.sizeDelta = new Vector2(640f, 640f);
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 10f;

        Image panel = CreateImage("Panel", canvasRect, new Vector2(0f, 0f),
            new Vector2(610f, 620f), new Color(0.035f, 0.055f, 0.075f, 0.96f));
        panel.raycastTarget = false;
        CreateText("Title", panel.rectTransform, "RANGE SETTINGS", 34, new Vector2(0f, 272f),
            new Vector2(560f, 54f), TextAnchor.MiddleCenter, new Color(0.3f, 0.85f, 1f));
        CreateText("Hint", panel.rectTransform, "Point and press trigger, or touch a button", 18,
            new Vector2(0f, 229f), new Vector2(560f, 34f), TextAnchor.MiddleCenter, Color.white);

        string[] labels = { "Hand", "Posture", "Turn", "Comfort vignette", "Save settings", "Record current score" };
        float[] y = { 164f, 92f, 20f, -52f, -124f, -206f };
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            Button button = CreateButton(panel.rectTransform, labels[i], new Vector2(0f, y[i]));
            button.onClick.AddListener(() => Activate(index));
            buttons.Add(button);
            BoxCollider box = button.gameObject.AddComponent<BoxCollider>();
            box.size = new Vector3(520f, 54f, 8f);
            int uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer >= 0)
                button.gameObject.layer = uiLayer;
            buttonColliders.Add(box);
        }

        scoreStatusText = CreateText("Score Status", panel.rectTransform, "Score: 0", 18,
            new Vector2(0f, -252f), new Vector2(560f, 28f), TextAnchor.MiddleCenter,
            new Color(0.75f, 0.85f, 0.9f));
        highScoreText = CreateText("High Scores", panel.rectTransform, "HIGH SCORES  —", 17,
            new Vector2(0f, -286f), new Vector2(560f, 30f), TextAnchor.MiddleCenter,
            new Color(1f, 0.72f, 0.24f));
    }

    private void CreateHandRays()
    {
        Shader shader = Shader.Find("Sprites/Default");
        for (int i = 0; i < hands.Count; i++)
        {
            LineRenderer line = hands[i].GetComponent<LineRenderer>();
            if (line == null)
                line = hands[i].gameObject.AddComponent<LineRenderer>();
            line.name = "World UI Controller Ray";
            line.positionCount = 2;
            line.startWidth = 0.006f;
            line.endWidth = 0.002f;
            if (line.sharedMaterial == null && shader != null)
                line.material = new Material(shader);
            line.startColor = new Color(0.25f, 0.85f, 1f);
            line.endColor = new Color(0.25f, 0.85f, 1f, 0.15f);
            line.useWorldSpace = true;
            line.enabled = false;
            handRays.Add(line);
        }
    }

    private void Activate(int index)
    {
        if (settings == null)
            return;
        switch (index)
        {
            case 0: settings.SetLeftHandedMode(!settings.LeftHandedMode); break;
            case 1: settings.SetSeatedMode(!settings.SeatedMode); break;
            case 2: settings.SetTurnMode((XRTurnMode)(((int)settings.TurnMode + 1) % 3)); break;
            case 3: settings.SetComfortVignette(!settings.ComfortVignette); break;
            case 4:
                RangeSaveStore.Save();
                scoreStatusText.text = "Settings saved";
                break;
            case 5:
                int score = NetworkRangeAuthority.IsOnline && NetworkRangeAuthority.Instance != null
                    ? NetworkRangeAuthority.Instance.SharedScore.Value
                    : FindObjectOfType<TargetPoolManager>()?.Score ?? 0;
                RangeSaveStore.RecordHighScore(score);
                scoreStatusText.text = "Saved score: " + score;
                RefreshHighScores();
                break;
        }
        RefreshLabels();
    }

    private void Click(int index)
    {
        if (clickedThisFrame[index])
            return;
        clickedThisFrame[index] = true;
        buttons[index].onClick.Invoke();
    }

    private void RefreshLabels()
    {
        if (buttons.Count < 6 || settings == null)
            return;
        buttons[0].GetComponentInChildren<Text>().text = "Handedness: " + (settings.LeftHandedMode ? "Left" : "Right");
        buttons[1].GetComponentInChildren<Text>().text = "Mode: " + (settings.SeatedMode ? "Seated" : "Standing");
        buttons[2].GetComponentInChildren<Text>().text = "Turn: " + settings.TurnMode;
        buttons[3].GetComponentInChildren<Text>().text = "Comfort vignette: " + (settings.ComfortVignette ? "On" : "Off");
        buttons[4].GetComponentInChildren<Text>().text = "Save settings";
        buttons[5].GetComponentInChildren<Text>().text = "Record current score";
        if (scoreStatusText != null)
            scoreStatusText.text = "Score: " + CurrentScore();
        RefreshHighScores();
    }

    private int CurrentScore()
    {
        return NetworkRangeAuthority.IsOnline && NetworkRangeAuthority.Instance != null
            ? NetworkRangeAuthority.Instance.SharedScore.Value
            : FindObjectOfType<TargetPoolManager>()?.Score ?? 0;
    }

    private void RefreshHighScores()
    {
        if (highScoreText == null)
            return;
        List<int> scores = RangeSaveStore.Load().highScores;
        highScoreText.text = scores.Count == 0 ? "HIGH SCORES  —" : "HIGH SCORES  " + string.Join("   ", scores);
    }

    private static Image CreateImage(string name, RectTransform parent, Vector2 position,
        Vector2 size, Color color)
    {
        GameObject imageObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        imageObject.transform.SetParent(parent, false);
        RectTransform rect = imageObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        Image image = imageObject.GetComponent<Image>();
        image.color = color;
        return image;
    }

    private static Button CreateButton(RectTransform parent, string label, Vector2 position)
    {
        Image image = CreateImage(label, parent, position, new Vector2(520f, 54f),
            new Color(0.08f, 0.14f, 0.18f, 1f));
        Button button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.normalColor = new Color(0.08f, 0.14f, 0.18f);
        colors.highlightedColor = new Color(0.12f, 0.32f, 0.38f);
        colors.pressedColor = new Color(0.18f, 0.5f, 0.55f);
        button.colors = colors;
        CreateText("Label", image.rectTransform, label, 22, Vector2.zero,
            new Vector2(500f, 50f), TextAnchor.MiddleCenter, Color.white);
        return button;
    }

    private static Text CreateText(string name, RectTransform parent, string value, int fontSize,
        Vector2 position, Vector2 size, TextAnchor alignment, Color color)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
        textObject.transform.SetParent(parent, false);
        RectTransform rect = textObject.GetComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        Text text = textObject.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = value;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
        text.raycastTarget = false;
        return text;
    }
}
