using System.Reflection;
using Agora.Rtc;
using UnityEngine;
using UnityEngine.UI;

// One video box on screen. It sits on a RawImage that is already in the scene.
// It is based on Agora's VideoSurface, which copies the video into the RawImage.
// We only show / hide / move tiles, we never create or destroy them while the app runs.
//
// What this script adds on top of Agora's VideoSurface:
//  - turns the picture the right way (phones send a sideways picture + a rotation number)
//  - fills the tile like WhatsApp when the shapes match, otherwise shows the whole video
//  - can mirror the picture (CallUI uses this for your own front camera on phones)
[RequireComponent(typeof(RawImage))]
public class VideoTile : VideoSurface
{
    [Tooltip("The whole tile (background + video + name). Gets turned on/off and moved.")]
    public GameObject tileRoot;

    [Tooltip("Small text that shows who this tile belongs to.")]
    public Text nameLabel;

    [Tooltip("Show the picture like a mirror (swap left and right).")]
    public bool mirror = false;

    // Which user is in this tile right now. Only valid while IsUsed is true.
    public uint UserId { get; private set; }
    public bool IsUsed { get; private set; }

    // Every video frame from Agora carries a rotation (0, 90, 180, 270), but
    // Agora's Unity renderer ignores it. The frame lives in a protected field of
    // Agora's TextureManager, so we read it with reflection (read-only).
    private static readonly FieldInfo FrameField =
        typeof(TextureManager).GetField("_cachedVideoFrame", BindingFlags.NonPublic | BindingFlags.Instance);

    private RectTransform videoRect;
    private RawImage rawImage;

    private int videoWidth;
    private int videoHeight;
    private int rotation;

    private void Awake()
    {
        videoRect = GetComponent<RectTransform>();
        rawImage = GetComponent<RawImage>();
    }

    // Put a user into this tile. uid 0 means "my own camera".
    public void ShowUser(uint uid, string channelName, string label)
    {
        UserId = uid;
        IsUsed = true;

        var source = uid == 0 ? VIDEO_SOURCE_TYPE.VIDEO_SOURCE_CAMERA_PRIMARY : VIDEO_SOURCE_TYPE.VIDEO_SOURCE_REMOTE;
        SetForUser(uid, channelName, source);
        SetEnable(true);

        if (nameLabel != null) nameLabel.text = label;
        SetVideoVisible(true);
        tileRoot.SetActive(true);
    }

    // Empty this tile and hide it so it can be used again later.
    public void Clear()
    {
        SetEnable(false);

        // Let go of the old video texture right away, so the next user
        // who gets this tile does not see the previous person's picture.
        DestroyTextureManager();
        if (_renderer != null) ApplyTexture(null);

        IsUsed = false;
        UserId = 0;
        videoWidth = 0;
        videoHeight = 0;
        rotation = 0;
        tileRoot.SetActive(false);
    }

    // Hide just the picture (for audio-only or camera off). The tile and name stay.
    public void SetVideoVisible(bool visible)
    {
        rawImage.enabled = visible;
    }

    private void LateUpdate()
    {
        if (!IsUsed) return;

        ReadFrameInfo();
        PlacePicture();
    }

    // Get the size and rotation of the newest video frame.
    private void ReadFrameInfo()
    {
        if (_textureManager == null) return;

        int width = _textureManager.Width;
        int height = _textureManager.Height;
        int newRotation = rotation;

        if (FrameField != null)
        {
            var frame = (IrisCVideoFrame)FrameField.GetValue(_textureManager);
            newRotation = ((frame.rotation % 360) + 360) % 360;
        }

        if (width != videoWidth || height != videoHeight || newRotation != rotation)
        {
            videoWidth = width;
            videoHeight = height;
            rotation = newRotation;
            Debug.Log("[Tile] " + name + " user " + UserId + ": " + width + "x" + height + ", rotation " + rotation);
        }
    }

    // Turn the picture and size it inside the tile (the tile cuts off what sticks out).
    private void PlacePicture()
    {
        var tile = videoRect.parent as RectTransform;
        if (tile == null || videoWidth <= 2 || videoHeight <= 2) return;

        // When turned by 90 or 270, a wide picture shows up tall on screen.
        bool sideways = rotation == 90 || rotation == 270;
        float shownWidth = sideways ? videoHeight : videoWidth;
        float shownHeight = sideways ? videoWidth : videoHeight;

        // Like WhatsApp: if the video and the tile have the same shape (both tall or
        // both wide), fill the tile and cut off the edges. If not (for example a wide
        // video on an upright phone), show the whole video with dark bars instead.
        bool videoIsWide = shownWidth >= shownHeight;
        bool tileIsWide = tile.rect.width >= tile.rect.height;
        float fillScale = Mathf.Max(tile.rect.width / shownWidth, tile.rect.height / shownHeight);
        float fitScale = Mathf.Min(tile.rect.width / shownWidth, tile.rect.height / shownHeight);
        float scale = videoIsWide == tileIsWide ? fillScale : fitScale;

        videoRect.anchorMin = new Vector2(0.5f, 0.5f);
        videoRect.anchorMax = new Vector2(0.5f, 0.5f);
        videoRect.pivot = new Vector2(0.5f, 0.5f);
        videoRect.anchoredPosition = Vector2.zero;
        videoRect.sizeDelta = new Vector2(videoWidth * scale, videoHeight * scale);

        // Agora's rotation is clockwise. In Unity a positive Z angle turns
        // counter-clockwise, so we use the negative value.
        videoRect.localEulerAngles = new Vector3(0, 0, -rotation);

        // The texture arrives upside down (Unity textures start at the bottom row),
        // so we always flip it vertically. "mirror" also swaps left and right.
        rawImage.uvRect = mirror ? new Rect(1, 1, -1, -1) : new Rect(0, 1, 1, -1);
    }
}
