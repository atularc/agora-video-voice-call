using UnityEngine;

// Keeps the Agora settings in one asset so nothing is hardcoded in the scripts.
// Open Assets/AgoraCallApp/Config/CallConfig.asset in the Inspector and paste your App ID there.
[CreateAssetMenu(fileName = "CallConfig", menuName = "Agora Call/Call Config")]
public class CallConfig : ScriptableObject
{
    [Tooltip("Your App ID from the Agora console (console.agora.io).")]
    public string appId = "";

    [Tooltip("Temporary token from the Agora console. Leave empty if your Agora project uses testing mode (App ID only).")]
    public string token = "";

    [Tooltip("Channel name that is pre-filled in the input box. A token only works for the channel it was made for.")]
    public string defaultChannel = "test";
}
