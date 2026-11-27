using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Editor-only helper. It builds the call scene once and saves it, so every
// button, text and video box is already sitting in the scene before you press Play.
// It also fills in the Player Settings needed for camera + mic on Android, iOS and Windows.
//
// Menu: Tools > Agora Call > Rebuild Scene   (overwrites CallScene.unity)
// Command line: -executeMethod CallSceneSetup.BuildFromCommandLine
public static class CallSceneSetup
{
    private const string RootFolder = "Assets/AgoraCallApp";
    private const string ScenePath = RootFolder + "/Scenes/CallScene.unity";
    private const string ConfigPath = RootFolder + "/Config/CallConfig.asset";
    private const int RemoteTileCount = 4;

    private static Font font;

    [MenuItem("Tools/Agora Call/Rebuild Scene")]
    private static void RebuildFromMenu()
    {
        bool ok = EditorUtility.DisplayDialog("Rebuild call scene",
            "This replaces " + ScenePath + " with a fresh copy. Any changes you made to that scene by hand will be lost.",
            "Rebuild", "Cancel");
        if (ok) BuildEverything();
    }

    [MenuItem("Tools/Agora Call/Apply Player Settings")]
    private static void PlayerSettingsFromMenu()
    {
        ApplyPlayerSettings();
        Debug.Log("[Setup] Player Settings applied.");
    }

    // Used from batchmode.
    public static void BuildFromCommandLine()
    {
        BuildEverything();
    }

    // Command line: -executeMethod CallSceneSetup.BuildAndroid  -> Builds/Android/AgoraCall.apk
    public static void BuildAndroid()
    {
        BuildEverything();
        BuildPlayer(BuildTarget.Android, "Builds/Android/AgoraCall.apk");
    }

    // Command line: -executeMethod CallSceneSetup.BuildWindows  -> Builds/Windows/AgoraCall.exe
    public static void BuildWindows()
    {
        BuildEverything();
        BuildPlayer(BuildTarget.StandaloneWindows64, "Builds/Windows/AgoraCall.exe");
    }

    private static void BuildPlayer(BuildTarget target, string outputPath)
    {
        var options = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = outputPath,
            target = target,
            options = BuildOptions.None
        };

        var report = BuildPipeline.BuildPlayer(options);
        Debug.Log("[Setup] Build " + target + ": " + report.summary.result + " -> " + outputPath);

        // Tell the command line it failed, so a broken build is never missed.
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            EditorApplication.Exit(1);
    }

    private static void BuildEverything()
    {
        CreateFolders();
        CallConfig config = GetOrCreateConfig();
        BuildScene(config);
        ApplyPlayerSettings();
        AssetDatabase.SaveAssets();
        Debug.Log("[Setup] Call scene and settings are ready.");
    }

    // ---------------- Folders & config ----------------

    private static void CreateFolders()
    {
        if (!AssetDatabase.IsValidFolder(RootFolder + "/Scenes"))
            AssetDatabase.CreateFolder(RootFolder, "Scenes");
        if (!AssetDatabase.IsValidFolder(RootFolder + "/Config"))
            AssetDatabase.CreateFolder(RootFolder, "Config");
    }

    private static CallConfig GetOrCreateConfig()
    {
        var config = AssetDatabase.LoadAssetAtPath<CallConfig>(ConfigPath);
        if (config != null) return config; // keep the App ID you already typed

        config = ScriptableObject.CreateInstance<CallConfig>();
        AssetDatabase.CreateAsset(config, ConfigPath);
        return config;
    }

    // ---------------- Scene ----------------

    private static void BuildScene(CallConfig config)
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Camera (only clears the background, the UI draws on top).
        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        var camera = cameraObject.AddComponent<Camera>();
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.07f, 0.08f, 0.10f);

        // Needed so buttons can be clicked.
        var eventSystem = new GameObject("EventSystem");
        eventSystem.AddComponent<EventSystem>();
        eventSystem.AddComponent<StandaloneInputModule>();

        // The logic object.
        var managerObject = new GameObject("CallManager");
        var callManager = managerObject.AddComponent<CallManager>();
        callManager.config = config;

        // Canvas that scales with screen size. Works in landscape (PC) and portrait (phone).
        var canvasObject = new GameObject("Canvas");
        var canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        scaler.matchWidthOrHeight = 0.5f;
        canvasObject.AddComponent<GraphicRaycaster>();

        var ui = canvasObject.AddComponent<CallUI>();
        ui.callManager = callManager;

        // ---- Video area: fills the whole screen, drawn first so the bars sit on top ----
        // CallUI moves the boxes inside it (full screen, split screen, small corner box).
        var videoArea = new GameObject("VideoArea", typeof(RectTransform)).GetComponent<RectTransform>();
        videoArea.SetParent(canvasObject.transform, false);
        Stretch(videoArea);
        ui.videoArea = videoArea;

        // Area for the other people's boxes. CallUI makes it full screen or fits it between the bars.
        var peopleArea = new GameObject("PeopleArea", typeof(RectTransform)).GetComponent<RectTransform>();
        peopleArea.SetParent(videoArea, false);
        Stretch(peopleArea);
        ui.peopleArea = peopleArea;

        ui.remoteTiles = new VideoTile[RemoteTileCount];
        for (int i = 0; i < RemoteTileCount; i++)
        {
            ui.remoteTiles[i] = MakeVideoTile("RemoteTile" + (i + 1), peopleArea, "Waiting...");
        }

        // My own camera. Added last so it is drawn on top of the others.
        ui.localTile = MakeVideoTile("LocalTile", videoArea, "You");

        // Bars are see-through so the video shows behind them, like WhatsApp.
        Color barColor = new Color(0f, 0f, 0f, 0.45f);

        // ---- Top bar: channel name, Join, Leave ----
        var topBar = MakePanel("TopBar", canvasObject.transform, barColor);
        Anchor(topBar, new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -70), new Vector2(0, 0));
        var topLayout = topBar.gameObject.AddComponent<HorizontalLayoutGroup>();
        topLayout.padding = new RectOffset(12, 12, 10, 10);
        topLayout.spacing = 10;
        topLayout.childControlWidth = true;   // let the layout size the children
        topLayout.childControlHeight = true;
        topLayout.childForceExpandHeight = true;
        topLayout.childForceExpandWidth = false;

        ui.channelInput = MakeInputField("ChannelInput", topBar, "Channel name");
        ui.channelInput.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;

        ui.joinButton = MakeButton("JoinButton", topBar, "Join", new Color(0.15f, 0.68f, 0.38f), out _);
        ui.joinButton.gameObject.AddComponent<LayoutElement>().preferredWidth = 130;

        ui.leaveButton = MakeButton("LeaveButton", topBar, "Leave", new Color(0.86f, 0.20f, 0.20f), out _);
        ui.leaveButton.gameObject.AddComponent<LayoutElement>().preferredWidth = 130;

        // ---- Status line under the top bar ----
        ui.statusText = MakeText("StatusText", canvasObject.transform, "Starting...", 20, TextAnchor.MiddleLeft);
        ui.statusText.color = new Color(0.92f, 0.94f, 0.96f);
        ui.statusText.gameObject.AddComponent<Shadow>();
        Anchor(ui.statusText.rectTransform, new Vector2(0, 1), new Vector2(1, 1), new Vector2(16, -115), new Vector2(-16, -75));

        // ---- Bottom bar: Mute, Camera, Switch, Audio-only ----
        var bottomBar = MakePanel("BottomBar", canvasObject.transform, barColor);
        Anchor(bottomBar, new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 0), new Vector2(0, 90));
        var bottomLayout = bottomBar.gameObject.AddComponent<HorizontalLayoutGroup>();
        bottomLayout.padding = new RectOffset(12, 12, 14, 14);
        bottomLayout.spacing = 10;
        bottomLayout.childControlWidth = true;   // 4 equal-width buttons
        bottomLayout.childControlHeight = true;
        bottomLayout.childForceExpandHeight = true;
        bottomLayout.childForceExpandWidth = true;

        Color buttonGrey = new Color(1f, 1f, 1f, 0.18f);
        ui.micButton = MakeButton("MicButton", bottomBar, "Mute", buttonGrey, out ui.micButtonText);
        ui.cameraButton = MakeButton("CameraButton", bottomBar, "Camera Off", buttonGrey, out ui.cameraButtonText);
        ui.switchCameraButton = MakeButton("SwitchCameraButton", bottomBar, "Switch Camera", buttonGrey, out _);
        ui.modeButton = MakeButton("ModeButton", bottomBar, "Audio Only", buttonGrey, out ui.modeButtonText);

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
    }

    // ---------------- Player settings (permissions etc.) ----------------

    private static void ApplyPlayerSettings()
    {
        PlayerSettings.companyName = "Personal";
        PlayerSettings.productName = "Agora Call Sandbox";
        PlayerSettings.runInBackground = true;

        // Windows: open as a normal window so you can run it next to the Editor.
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.resizableWindow = true;

        // Phones: let the app turn with the phone (upright and sideways).
        // The layout works in both, and the video boxes adapt to the video shape.
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
        PlayerSettings.allowedAutorotateToPortrait = true;
        PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
        PlayerSettings.allowedAutorotateToLandscapeLeft = true;
        PlayerSettings.allowedAutorotateToLandscapeRight = true;
        PlayerSettings.useAnimatedAutorotation = true;

        // Android: Agora needs IL2CPP + 64-bit. Camera/mic/internet permissions
        // come from the Agora plugin's AndroidManifest, and CallManager asks at runtime.
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.personal.agoracallsandbox");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.forceInternetPermission = true;

        // iOS: the text shown in the "allow camera / microphone" popups.
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, "com.personal.agoracallsandbox");
        PlayerSettings.iOS.cameraUsageDescription = "The camera is used to send your video in calls.";
        PlayerSettings.iOS.microphoneUsageDescription = "The microphone is used to send your voice in calls.";
    }

    // ---------------- Small UI builders ----------------

    private static RectTransform MakePanel(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        go.GetComponent<Image>().color = color;
        return go.GetComponent<RectTransform>();
    }

    private static Text MakeText(string name, Transform parent, string value, int size, TextAnchor align)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var text = go.GetComponent<Text>();
        text.font = font;
        text.text = value;
        text.fontSize = size;
        text.alignment = align;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        return text;
    }

    private static Button MakeButton(string name, Transform parent, string label, Color color, out Text labelText)
    {
        var rect = MakePanel(name, parent, color);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = rect.GetComponent<Image>();

        labelText = MakeText("Label", rect, label, 22, TextAnchor.MiddleCenter);
        Stretch(labelText.rectTransform);
        return button;
    }

    private static InputField MakeInputField(string name, Transform parent, string placeholder)
    {
        var rect = MakePanel(name, parent, Color.white);
        var input = rect.gameObject.AddComponent<InputField>();

        var hint = MakeText("Placeholder", rect, placeholder, 22, TextAnchor.MiddleLeft);
        hint.color = new Color(0.5f, 0.5f, 0.5f);
        hint.fontStyle = FontStyle.Italic;
        Stretch(hint.rectTransform, 12);

        var text = MakeText("Text", rect, "", 22, TextAnchor.MiddleLeft);
        text.color = Color.black;
        text.supportRichText = false;
        Stretch(text.rectTransform, 12);

        input.textComponent = text;
        input.placeholder = hint;
        input.lineType = InputField.LineType.SingleLine;
        return input;
    }

    // A tile = dark background + video picture + name label.
    private static VideoTile MakeVideoTile(string name, Transform parent, string label)
    {
        var background = MakePanel(name, parent, new Color(0.11f, 0.13f, 0.16f));

        // Cuts off the parts of the video that stick out, so it can fill the box.
        background.gameObject.AddComponent<RectMask2D>();

        var videoObject = new GameObject("Video", typeof(RectTransform), typeof(RawImage));
        videoObject.transform.SetParent(background, false);
        Stretch(videoObject.GetComponent<RectTransform>());

        // Note: VideoTile flips, turns and fits the picture itself while the app runs.

        var tile = videoObject.AddComponent<VideoTile>();
        tile.tileRoot = background.gameObject;

        tile.nameLabel = MakeText("Name", background, label, 18, TextAnchor.LowerLeft);
        tile.nameLabel.rectTransform.anchorMin = Vector2.zero;
        tile.nameLabel.rectTransform.anchorMax = new Vector2(1, 0);
        tile.nameLabel.rectTransform.offsetMin = new Vector2(8, 4);
        tile.nameLabel.rectTransform.offsetMax = new Vector2(-8, 30);
        tile.nameLabel.gameObject.AddComponent<Shadow>();
        return tile;
    }

    private static void Anchor(RectTransform rect, Vector2 min, Vector2 max, Vector2 offsetMin, Vector2 offsetMax)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = offsetMin;
        rect.offsetMax = offsetMax;
    }

    private static void Stretch(RectTransform rect, float padding = 0)
    {
        Anchor(rect, Vector2.zero, Vector2.one, new Vector2(padding, 0), new Vector2(-padding, 0));
    }
}
