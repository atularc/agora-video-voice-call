# Agora Video & Voice Call (Unity)

A simple 1-to-1 and small-group **video and voice call app** for Unity, built on the
**Agora Video SDK for Unity 4.x**. It works like a WhatsApp video call:

- The other person fills the screen, you are a small box in the corner.
- With 2 to 4 people the screen is split between them.
- Your own front camera looks like a mirror, while others see you the right way round.
- Turns with the phone (upright or sideways), HD 720p video.
- Buttons: Join / Leave, Mute, Camera On/Off, Switch Camera (front/back), Audio Only / Video Call.
- A status line shows the connection state and errors.

Tested with **Unity 6000.3.17f1** and **Agora Video SDK for Unity 4.6.2** on
**Windows** and **Android**. iOS is set up (permissions, bundle id) but has not been tested on a device yet.

---

## What you need

| | |
| --- | --- |
| Unity | **6000.3** (Unity 6.3 LTS) or newer, with the **Android** and/or **iOS** build modules if you want phone builds |
| Agora account | Free, at [console.agora.io](https://console.agora.io). Gives you an **App ID** |
| Agora Video SDK for Unity | Free download from Agora (not included in this repo, see step 2) |
| For iOS | A Mac with Xcode |

---

## Step 1: Get the project

```
git clone https://github.com/atularc/agora-video-voice-call.git
```

Open the folder with **Unity Hub > Add > Add project from disk**.
Unity will show **script errors** the first time. That is expected: the Agora SDK is not imported yet.
If Unity asks about Safe Mode, choose **Ignore** (or enter Safe Mode and do step 2 from there).

## Step 2: Import the Agora Video SDK

The SDK is about 1 GB, so it is not stored in this repo. Everyone downloads it from Agora:

1. Open the Agora SDK download page: [docs.agora.io/en/sdks](https://docs.agora.io/en/sdks?platform=unity), platform **Unity**.
2. Download **Video SDK for Unity** (version 4.x, this project was made with 4.6.2). You get a `.zip`.
3. Unzip it. Inside is `Agora-RTC-Plugin.unitypackage`.
4. In Unity: **Assets > Import Package > Custom Package...**, pick that file, click **Import**.
   It creates `Assets/Agora-RTC-Plugin`.
5. The script errors go away once the import has finished compiling.

## Step 3: Get your App ID

1. Sign up (free) at [console.agora.io](https://console.agora.io).
2. Go to **Projects** and create a project (or use the **Default Project**).
3. Copy the **App ID** with the copy icon next to it.

## Step 4: Get a token

Newer Agora projects are **Secured** (they have an App Certificate), so joining needs a **token**.
For testing, a free **temporary token** is the easiest:

1. In the Agora console, open your project (the pencil / edit icon).
2. In the **Security** section click **Generate Temp Token**.
3. Type a **channel name**, for example `Sandbox`, and generate.
4. Copy the token (a long text, usually starting with `007`).

Important about temp tokens:

- A temp token **only works for the exact channel name** you typed (names are case-sensitive).
- It **expires after 24 hours**. Then make a new one and paste it in again.
- Everyone joining the same call uses the same channel name and the same token.

If your project has **no** App Certificate ("Testing mode: App ID"), you don't need a token: leave it empty.
For a real app you would generate tokens on your own server instead of pasting them in.

## Step 5: Put the App ID and token into the project

1. In Unity, click `Assets/AgoraCallApp/Config/CallConfig.asset`.
2. In the Inspector fill in:
   - **App Id**: your App ID
   - **Token**: your temp token (or empty, see step 4)
   - **Default Channel**: the exact channel name the token was made for
3. Press **Ctrl+S** (Cmd+S on Mac).

> **Keep your App ID and token private.** Don't commit them to git.
> In this repo `CallConfig.asset` is a blank template. After you fill it in, run this once
> so git ignores your local changes to it:
>
> ```
> git update-index --skip-worktree Assets/AgoraCallApp/Config/CallConfig.asset
> ```
>
> Also never upload your builds (`.apk`, `.exe`): the App ID and token are inside them.
> The `.gitignore` already leaves out the `Build/` and `Builds/` folders and `.apk` files.

## Step 6: Open the scene and press Play

Open `Assets/AgoraCallApp/Scenes/CallScene.unity`, press **Play**, then **Join**.
Your camera fills the screen until someone else joins.

If the scene ever gets broken, use **Tools > Agora Call > Rebuild Scene**. It builds a fresh
scene (your `CallConfig.asset` is kept).

---

## Building for each platform

Open **File > Build Profiles**, pick the platform, click **Switch Platform**, then **Build**
(or **Build And Run** with a phone plugged in).
Player Settings are already set. **Tools > Agora Call > Apply Player Settings** puts them back if needed.

### Windows
- Builds a normal `.exe` that opens in a 1280x720 window.
- Quick test: start it with `AgoraCall.exe -autojoin` and it joins the default channel by itself.
- If a PC has both a real webcam and a virtual one (like OBS Virtual Camera), the real one is used.

### Android
- Needs the **Android Build Support** module (with OpenJDK and Android SDK & NDK) in Unity Hub.
- On the phone: turn on **Developer options > USB debugging**, plug it in, allow the popup.
- Already set: IL2CPP, ARM64, package name `com.personal.agoracallsandbox` (change it to your own).
- Camera and microphone permissions come from the Agora plugin, and the app asks for them on start.

### iOS
- Build from Unity on a Mac. It creates an Xcode project.
- In Xcode choose your team under **Signing & Capabilities** (a free Apple ID works for your own phone), then run.
- The camera / microphone permission texts are already set in Player Settings.

### From the command line
Close the project in Unity first, then:

```
Unity -batchmode -quit -projectPath <project folder> -buildTarget Android -executeMethod CallSceneSetup.BuildAndroid
Unity -batchmode -quit -projectPath <project folder> -buildTarget Win64 -executeMethod CallSceneSetup.BuildWindows
```

Results: `Builds/Android/AgoraCall.apk` and `Builds/Windows/AgoraCall.exe`.

---

## Testing a call between two devices

1. Both devices use a build with the **same App ID and token**.
2. Both join the **same channel name** (the one the token was made for).
3. Each side sees the other full screen, with itself in the corner.

Easy combos: Editor (Play) + Android phone, two phones, or two PCs.
On one PC, two copies of the app can't both use the same real webcam.

When someone presses **Leave** or closes the app, they disappear at once.
If an app crashes or loses internet, Agora takes about 20 seconds to notice.

---

## How the project is organised

```
Assets/AgoraCallApp/
  Config/CallConfig.asset       App ID, token, default channel (blank in this repo)
  Scenes/CallScene.unity        the only scene; all UI is already in it
  Scripts/
    CallConfig.cs               the settings asset
    CallManager.cs              starts Agora, join/leave, mic, camera, clean shutdown on quit
    CallUI.cs                   buttons, status text, and where each video box goes
    VideoTile.cs                one video box: turns, fits and mirrors the picture
    Editor/CallSceneSetup.cs    builds the scene, Player Settings, and the builds
  link.xml                      keeps the Agora code whole in phone builds
```

Nothing is created while the app runs. The scene already has 4 boxes for other people and one
for you, and they are only shown, hidden and moved. Video is 720p at 30 fps; change it in
`CallManager.cs` (`VideoDimensions` and `frameRate`).

---

## Common problems

| Status says | Fix |
| --- | --- |
| No App ID | Fill in `CallConfig.asset` (step 5) |
| Token rejected / error 110 | The token is for a different channel name, is wrong, or expired. Check the channel name or make a new token |
| Token expired | Make a new temp token and paste it in |
| Error 101 / invalid App ID | Copy the App ID again |
| Script errors after cloning | The Agora SDK is not imported yet (step 2) |
| No camera on Android | Allow camera and microphone in the phone's app settings |
| Your own video looks like a mirror | On purpose, same as WhatsApp. Others see you the right way round |

---

## Free usage

Agora gives a free number of minutes every month, which is plenty for testing.
HD video counts at a higher rate than SD once the free minutes are used.
Check [Agora's pricing page](https://www.agora.io/en/pricing/) for current numbers.
