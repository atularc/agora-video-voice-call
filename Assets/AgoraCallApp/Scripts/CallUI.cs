using UnityEngine;
using UnityEngine.UI;

// Connects the buttons and texts in the scene to the CallManager,
// and arranges the video boxes like a WhatsApp video call:
//  - nobody else in the call: your own video fills the screen
//  - one other person: they fill the screen, you are a small box in the corner
//  - 2 to 4 others: the screen is split between them, you stay in the corner
// All UI already exists in the scene. This script only changes text,
// turns things on/off and moves the existing video boxes.
public class CallUI : MonoBehaviour
{
    [Header("Logic")]
    public CallManager callManager;

    [Header("Top bar")]
    public InputField channelInput;
    public Button joinButton;
    public Button leaveButton;
    public Text statusText;

    [Header("Bottom bar")]
    public Button micButton;
    public Text micButtonText;
    public Button cameraButton;
    public Text cameraButtonText;
    public Button switchCameraButton;
    public Button modeButton;
    public Text modeButtonText;

    [Header("Video")]
    public RectTransform videoArea;  // full screen area behind the bars
    public RectTransform peopleArea; // holds the other people's boxes, inside videoArea
    public VideoTile localTile;      // my own camera
    public VideoTile[] remoteTiles;  // fixed set of boxes for other people

    [Header("Small self-view box")]
    [Tooltip("Gap between the small self-view box and the screen edge.")]
    public float cornerMargin = 16f;
    [Tooltip("How far down the small box starts, so it sits below the top bar.")]
    public float cornerTop = 130f;
    [Tooltip("Space kept free at the top and bottom on split screen, so names are not hidden by the bars.")]
    public float splitTopSpace = 120f;
    public float splitBottomSpace = 90f;

    // What the user has chosen with the buttons.
    private bool micMuted = false;
    private bool cameraOn = true;
    private bool videoMode = true;   // false = audio-only

    private void Start()
    {
        if (callManager.config != null)
            channelInput.text = callManager.config.defaultChannel;

        joinButton.onClick.AddListener(OnJoinClicked);
        leaveButton.onClick.AddListener(OnLeaveClicked);
        micButton.onClick.AddListener(OnMicClicked);
        cameraButton.onClick.AddListener(OnCameraClicked);
        switchCameraButton.onClick.AddListener(OnSwitchCameraClicked);
        modeButton.onClick.AddListener(OnModeClicked);

        callManager.StatusChanged += ShowStatus;
        callManager.JoinedChannel += OnJoined;
        callManager.LeftChannel += OnLeft;
        callManager.RemoteUserJoined += AddRemoteUser;
        callManager.RemoteUserLeft += RemoveRemoteUser;
        callManager.RemoteVideoChanged += OnRemoteVideoChanged;

        // CallManager may have set a status before we started listening.
        ShowStatus(callManager.LastStatus);

        // Start with empty video boxes.
        localTile.Clear();
        foreach (var tile in remoteTiles) tile.Clear();

        RefreshButtons();

        // Handy for testing on PC: start the app with  AgoraCall.exe -autojoin
        // and it joins the default channel by itself after a second.
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-autojoin") >= 0)
            Invoke(nameof(OnJoinClicked), 1f);
    }

    private void OnDestroy()
    {
        if (callManager == null) return;

        callManager.StatusChanged -= ShowStatus;
        callManager.JoinedChannel -= OnJoined;
        callManager.LeftChannel -= OnLeft;
        callManager.RemoteUserJoined -= AddRemoteUser;
        callManager.RemoteUserLeft -= RemoveRemoteUser;
        callManager.RemoteVideoChanged -= OnRemoteVideoChanged;
    }

    private void Update()
    {
        // Only 5 boxes, so it is fine to place them every frame.
        // This also keeps them right when the phone turns.
        ArrangeTiles();

        // Your own front camera should look like a mirror (same as WhatsApp).
        // On phones Agora gives us the camera un-mirrored, so we mirror it ourselves.
        // On PC Agora already mirrors the webcam preview, so we leave it alone.
#if UNITY_ANDROID || UNITY_IOS
        localTile.mirror = callManager.UsingFrontCamera;
#else
        localTile.mirror = false;
#endif
    }

    // ---------------- Button clicks ----------------

    private void OnJoinClicked()
    {
        callManager.Join(channelInput.text, videoMode, micMuted, cameraOn);
        RefreshLocalTile();
    }

    private void OnLeaveClicked()
    {
        callManager.Leave();
    }

    private void OnMicClicked()
    {
        micMuted = !micMuted;
        callManager.SetMicMuted(micMuted);
        RefreshButtons();
    }

    private void OnCameraClicked()
    {
        cameraOn = !cameraOn;
        callManager.SetCameraOn(cameraOn);
        RefreshLocalTile();
        RefreshButtons();
    }

    private void OnSwitchCameraClicked()
    {
        callManager.SwitchCamera();
    }

    private void OnModeClicked()
    {
        videoMode = !videoMode;
        callManager.SetVideoMode(videoMode, cameraOn);

        // In audio-only mode we show the boxes with names but no picture.
        foreach (var tile in remoteTiles)
            if (tile.IsUsed) tile.SetVideoVisible(videoMode);

        RefreshLocalTile();
        RefreshButtons();
    }

    // ---------------- Events from CallManager ----------------

    private void ShowStatus(string text)
    {
        statusText.text = text;
    }

    private void OnJoined(string channelName)
    {
        RefreshLocalTile();
        RefreshButtons();
    }

    private void OnLeft()
    {
        localTile.Clear();
        foreach (var tile in remoteTiles) tile.Clear();
        RefreshButtons();
    }

    private void AddRemoteUser(uint uid)
    {
        if (FindTile(uid) != null) return; // already showing this person

        VideoTile freeTile = null;
        foreach (var tile in remoteTiles)
        {
            if (!tile.IsUsed) { freeTile = tile; break; }
        }

        if (freeTile == null)
        {
            ShowStatus("User " + uid + " joined, but all " + remoteTiles.Length + " video boxes are full.");
            return;
        }

        freeTile.ShowUser(uid, callManager.ChannelName, "User " + uid);
        freeTile.SetVideoVisible(videoMode);
    }

    private void RemoveRemoteUser(uint uid)
    {
        var tile = FindTile(uid);
        if (tile != null) tile.Clear();
    }

    private void OnRemoteVideoChanged(uint uid, bool hasVideo)
    {
        var tile = FindTile(uid);
        if (tile != null) tile.SetVideoVisible(hasVideo && videoMode);
    }

    // ---------------- Layout ----------------

    private void ArrangeTiles()
    {
        // Count the people in the call (not me).
        int others = 0;
        foreach (var tile in remoteTiles)
            if (tile.IsUsed) others++;

        bool portrait = videoArea.rect.height >= videoArea.rect.width;

        // One person: they fill the whole screen behind the bars (like WhatsApp).
        // Split screen: keep the boxes between the bars so every name stays visible.
        peopleArea.anchorMin = Vector2.zero;
        peopleArea.anchorMax = Vector2.one;
        peopleArea.offsetMin = new Vector2(0, others > 1 ? splitBottomSpace : 0);
        peopleArea.offsetMax = new Vector2(0, others > 1 ? -splitTopSpace : 0);

        // How to split the screen between the others.
        int columns = 1;
        int rows = 1;
        if (others == 2)
        {
            columns = portrait ? 1 : 2;   // phone upright: one above the other
            rows = portrait ? 2 : 1;      // sideways / PC: side by side
        }
        else if (others > 2)
        {
            columns = 2;
            rows = 2;
        }

        int index = 0;
        foreach (var tile in remoteTiles)
        {
            if (!tile.IsUsed) continue;
            PlaceInGrid(TileRect(tile), index % columns, index / columns, columns, rows);

            // Like WhatsApp: no name on a full-screen video, names only on split screen.
            tile.nameLabel.gameObject.SetActive(others > 1);
            index++;
        }

        // My own video: full screen while alone, otherwise a small box in the top-right corner.
        var mine = TileRect(localTile);
        localTile.nameLabel.gameObject.SetActive(false);
        if (others == 0)
        {
            PlaceInGrid(mine, 0, 0, 1, 1);
        }
        else
        {
            // Upright phone: a tall box. Sideways / PC: a wide box.
            float width, height;
            if (portrait)
            {
                width = videoArea.rect.width * 0.28f;
                height = width * 4f / 3f;
            }
            else
            {
                height = videoArea.rect.height * 0.30f;
                width = height * 4f / 3f;
            }

            mine.anchorMin = new Vector2(1, 1);
            mine.anchorMax = new Vector2(1, 1);
            mine.pivot = new Vector2(1, 1);
            mine.sizeDelta = new Vector2(width, height);
            mine.anchoredPosition = new Vector2(-cornerMargin, -cornerTop);
        }

        // Keep my small box drawn on top of the others.
        mine.SetAsLastSibling();
    }

    // Put a box into one cell of a grid that covers the whole video area.
    private static void PlaceInGrid(RectTransform rect, int column, int row, int columns, int rows)
    {
        rect.anchorMin = new Vector2((float)column / columns, 1f - (float)(row + 1) / rows);
        rect.anchorMax = new Vector2((float)(column + 1) / columns, 1f - (float)row / rows);
        rect.pivot = new Vector2(0.5f, 0.5f);

        // A thin gap between boxes when the screen is split.
        float gap = (columns > 1 || rows > 1) ? 2f : 0f;
        rect.offsetMin = new Vector2(gap, gap);
        rect.offsetMax = new Vector2(-gap, -gap);
    }

    private static RectTransform TileRect(VideoTile tile)
    {
        return tile.tileRoot.GetComponent<RectTransform>();
    }

    // ---------------- Small helpers ----------------

    private VideoTile FindTile(uint uid)
    {
        foreach (var tile in remoteTiles)
        {
            if (tile.IsUsed && tile.UserId == uid) return tile;
        }
        return null;
    }

    // My own video: only visible when I am in a call, in video mode.
    private void RefreshLocalTile()
    {
        // ChannelName is set as soon as we press Join and cleared on Leave.
        bool joinedOrJoining = !string.IsNullOrEmpty(callManager.ChannelName);
        bool show = callManager.IsReady && joinedOrJoining && videoMode;

        if (!show)
        {
            localTile.Clear();
            return;
        }

        if (!localTile.IsUsed)
            localTile.ShowUser(0, "", "You");

        localTile.SetVideoVisible(cameraOn);
    }

    private void RefreshButtons()
    {
        bool inCall = callManager.InChannel;

        joinButton.interactable = !inCall;
        leaveButton.interactable = inCall;
        channelInput.interactable = !inCall;

        micButtonText.text = micMuted ? "Unmute" : "Mute";
        cameraButtonText.text = cameraOn ? "Camera Off" : "Camera On";
        modeButtonText.text = videoMode ? "Audio Only" : "Video Call";

        // Camera buttons only make sense in a video call.
        cameraButton.interactable = videoMode;
        switchCameraButton.interactable = videoMode && cameraOn;
    }
}
