using System;
using Agora.Rtc;
using UnityEngine;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

// Talks to the Agora engine: start it, join / leave a channel, mic, camera, and shut it down.
// It does not touch the UI. It just raises simple events that CallUI listens to.
public class CallManager : MonoBehaviour
{
    [Tooltip("The asset with your App ID and token.")]
    public CallConfig config;

    // Events for the UI.
    public event Action<string> StatusChanged;              // text for the status line
    public event Action<string> JoinedChannel;              // we are in, gives the channel name
    public event Action LeftChannel;                         // we are out
    public event Action<uint> RemoteUserJoined;              // someone came in
    public event Action<uint> RemoteUserLeft;                // someone went away
    public event Action<uint, bool> RemoteVideoChanged;      // someone turned their camera on/off

    public bool IsReady => engine != null;
    public bool InChannel { get; private set; }
    public string ChannelName { get; private set; } = "";

    // The newest status text, so the UI can show it even if it started listening late.
    public string LastStatus { get; private set; } = "Starting...";

    // Phones start with the front (selfie) camera. Switch Camera flips this.
    public bool UsingFrontCamera { get; private set; } = true;


    private IRtcEngine engine;

    private void Start()
    {
        AskForPermissions();
        StartEngine();
    }

    // ---------------- Engine start / stop ----------------

    private void StartEngine()
    {
        if (config == null)
        {
            SetStatus("No config. Select the CallManager object and drag CallConfig into its Config field.");
            return;
        }
        if (string.IsNullOrWhiteSpace(config.appId))
        {
            SetStatus("No App ID. Open Assets/AgoraCallApp/Config/CallConfig and paste your App ID.");
            return;
        }

        engine = RtcEngine.CreateAgoraRtcEngine();

        var context = new RtcEngineContext();
        context.appId = config.appId.Trim();
        context.channelProfile = CHANNEL_PROFILE_TYPE.CHANNEL_PROFILE_COMMUNICATION;
        context.audioScenario = AUDIO_SCENARIO_TYPE.AUDIO_SCENARIO_DEFAULT;

        int result = engine.Initialize(context);
        if (result != 0)
        {
            SetStatus("Could not start Agora engine. Error code: " + result);
            engine.Dispose();
            engine = null;
            return;
        }

        // Agora calls us back through this handler (on the Unity main thread).
        engine.InitEventHandler(new CallEvents(this));
        engine.EnableAudio();

        // Video quality: HD 720p at 30 frames per second.
        // "Adaptive" means the video follows how the phone is held:
        // upright phone = tall video, sideways phone = wide video.
        // (Agora counts HD minutes at a higher rate than SD once the free minutes run out.)
        var videoConfig = new VideoEncoderConfiguration();
        videoConfig.dimensions = new VideoDimensions(1280, 720);
        videoConfig.frameRate = 30;
        videoConfig.orientationMode = ORIENTATION_MODE.ORIENTATION_MODE_ADAPTIVE;
        engine.SetVideoEncoderConfiguration(videoConfig);

        PickRealWebcam();
        SetStatus("Ready. Type a channel name and press Join.");
    }

    // On a PC, Agora may pick a virtual camera (like OBS Virtual Camera) first.
    // If there is also a real webcam, use that one instead.
    private void PickRealWebcam()
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        var cameras = engine.GetVideoDeviceManager().EnumerateVideoDevices();
        if (cameras == null) return;

        foreach (var camera in cameras)
        {
            Debug.Log("[Call] Found camera: " + camera.deviceName);
        }

        foreach (var camera in cameras)
        {
            string cameraName = camera.deviceName.ToLower();
            bool isVirtual = cameraName.Contains("virtual") || cameraName.Contains("obs");
            if (!isVirtual)
            {
                engine.GetVideoDeviceManager().SetDevice(camera.deviceId);
                Debug.Log("[Call] Using camera: " + camera.deviceName);
                return;
            }
        }
#endif
    }

    // Turn everything off. Called when the app closes or this object is destroyed.
    private void StopEngine()
    {
        if (engine == null) return;

        engine.InitEventHandler(null);
        engine.LeaveChannel();
        engine.Dispose();
        engine = null;
        InChannel = false;
    }

    private void OnApplicationQuit()
    {
        StopEngine();
    }

    private void OnDestroy()
    {
        StopEngine();
    }

    // ---------------- Calls from the UI ----------------

    public void Join(string channelName, bool withVideo, bool micMuted, bool cameraOn)
    {
        if (engine == null)
        {
            SetStatus("Engine is not running. Check your App ID.");
            return;
        }
        if (string.IsNullOrWhiteSpace(channelName))
        {
            SetStatus("Please type a channel name first.");
            return;
        }

        ChannelName = channelName.Trim();

        // Video call or audio-only call.
        if (withVideo)
        {
            engine.EnableVideo();
            engine.EnableLocalVideo(cameraOn);
            engine.StartPreview();
        }
        else
        {
            engine.DisableVideo();
        }

        engine.MuteLocalAudioStream(micMuted);

        var options = new ChannelMediaOptions();
        options.channelProfile.SetValue(CHANNEL_PROFILE_TYPE.CHANNEL_PROFILE_COMMUNICATION);
        options.clientRoleType.SetValue(CLIENT_ROLE_TYPE.CLIENT_ROLE_BROADCASTER);
        options.publishMicrophoneTrack.SetValue(true);
        options.publishCameraTrack.SetValue(true);
        options.autoSubscribeAudio.SetValue(true);
        options.autoSubscribeVideo.SetValue(true);

        // uid 0 = let Agora pick a user id for us.
        string token = config.token == null ? "" : config.token.Trim();
        int result = engine.JoinChannel(token, ChannelName, 0, options);

        if (result != 0)
        {
            ChannelName = "";
            SetStatus("Join failed. Error code: " + result);
        }
        else
            SetStatus("Joining \"" + ChannelName + "\"...");
    }

    public void Leave()
    {
        if (engine == null) return;

        engine.LeaveChannel();
        engine.StopPreview();
        InChannel = false;
        ChannelName = "";
        SetStatus("Left the channel.");
        LeftChannel?.Invoke();
    }

    public void SetMicMuted(bool muted)
    {
        if (engine == null) return;
        engine.MuteLocalAudioStream(muted);
    }

    public void SetCameraOn(bool on)
    {
        if (engine == null) return;
        // Turns the camera itself on/off, so others stop getting our picture too.
        engine.EnableLocalVideo(on);
    }

    public void SwitchCamera()
    {
        if (engine == null) return;

        int result = engine.SwitchCamera();
        if (result != 0)
            SetStatus("Switch camera only works on phones (error " + result + ").");
        else
            UsingFrontCamera = !UsingFrontCamera;
    }

    // Change between video call and audio-only, also during a call.
    public void SetVideoMode(bool withVideo, bool cameraOn)
    {
        if (engine == null) return;

        if (withVideo)
        {
            engine.EnableVideo();
            engine.EnableLocalVideo(cameraOn);
            engine.StartPreview();
        }
        else
        {
            engine.StopPreview();
            engine.DisableVideo();
        }
    }

    // ---------------- Helpers ----------------

    private void SetStatus(string text)
    {
        Debug.Log("[Call] " + text);
        LastStatus = text;
        StatusChanged?.Invoke(text);
    }

    // Android asks the user at runtime. iOS asks by itself the first time
    // the camera / mic is used (the text for that popup is set in Player Settings).
    private void AskForPermissions()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (!Permission.HasUserAuthorizedPermission(Permission.Camera) ||
            !Permission.HasUserAuthorizedPermission(Permission.Microphone))
        {
            Permission.RequestUserPermissions(new[] { Permission.Camera, Permission.Microphone });
        }
#endif
    }

    // ---------------- Agora callbacks ----------------

    // Agora sends events here. We just pass them on to the CallManager.
    private class CallEvents : IRtcEngineEventHandler
    {
        private readonly CallManager manager;

        public CallEvents(CallManager manager)
        {
            this.manager = manager;
        }

        public override void OnJoinChannelSuccess(RtcConnection connection, int elapsed)
        {
            manager.InChannel = true;
            manager.SetStatus("In channel \"" + connection.channelId + "\" as user " + connection.localUid);
            manager.JoinedChannel?.Invoke(connection.channelId);
        }

        public override void OnUserJoined(RtcConnection connection, uint remoteUid, int elapsed)
        {
            manager.RemoteUserJoined?.Invoke(remoteUid);
        }

        public override void OnUserOffline(RtcConnection connection, uint remoteUid, USER_OFFLINE_REASON_TYPE reason)
        {
            manager.RemoteUserLeft?.Invoke(remoteUid);
        }

        public override void OnRemoteVideoStateChanged(RtcConnection connection, uint remoteUid, REMOTE_VIDEO_STATE state, REMOTE_VIDEO_STATE_REASON reason, int elapsed)
        {
            if (state == REMOTE_VIDEO_STATE.REMOTE_VIDEO_STATE_STOPPED)
                manager.RemoteVideoChanged?.Invoke(remoteUid, false);
            else if (state == REMOTE_VIDEO_STATE.REMOTE_VIDEO_STATE_DECODING)
                manager.RemoteVideoChanged?.Invoke(remoteUid, true);
        }

        public override void OnConnectionStateChanged(RtcConnection connection, CONNECTION_STATE_TYPE state, CONNECTION_CHANGED_REASON_TYPE reason)
        {
            // Turn "CONNECTION_STATE_CONNECTED" into "CONNECTED" so it is easier to read.
            string niceState = state.ToString().Replace("CONNECTION_STATE_", "");
            string niceReason = reason.ToString().Replace("CONNECTION_CHANGED_", "");

            // Give a clear hint for the most common setup mistakes.
            if (reason == CONNECTION_CHANGED_REASON_TYPE.CONNECTION_CHANGED_INVALID_TOKEN)
            {
                manager.SetStatus("Token rejected. A temp token only works for the channel name it was made for. Check the channel name, or make a new token.");
                return;
            }
            if (reason == CONNECTION_CHANGED_REASON_TYPE.CONNECTION_CHANGED_TOKEN_EXPIRED)
            {
                manager.SetStatus("Token expired. Make a new temp token in the Agora console and paste it into CallConfig.");
                return;
            }

            manager.SetStatus("Connection: " + niceState + " (" + niceReason + ")");
        }

        public override void OnError(int err, string msg)
        {
            // Some errors come without a message, so just show the code then.
            string text = string.IsNullOrEmpty(msg) ? "Error " + err : "Error " + err + ": " + msg;
            manager.SetStatus(text);
        }
    }
}
