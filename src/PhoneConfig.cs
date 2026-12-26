using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UnityEngine;

namespace PuckPhone;

// <game>/config/PuckPhone/config.json. Written with defaults on first run so it is easy to find.
public class PhoneConfig
{
    public string relayUrl = "wss://puckstats.io/phone";

    // Dev only: pretend to be another Steam account against the mock relay.
    public string devSteamId = "";
    public string devName = "";

    // Fraction of screen height the phone takes up.
    public float phoneScale = 0.42f;
    public bool leftSide = false;
    public float ringVolume = 0.6f;
    // Calls don't ring you and texts arrive silently.
    public bool doNotDisturb = false;

    // FaceTime video.
    public float videoFps = 8f;
    // Where TRL emote sets and images come from.
    public string emoteBaseUrl = "https://puckstats.io";
    // How loud the other people in a call are, 0.1 to 2 (1 = normal). Up/Down during a call.
    public float callVolume = 1f;
    // Call voice band, like a phone line. Lower the high cut or raise the low cut for more lo-fi.
    public float callLowCutHz = 250f;
    public float callHighCutHz = 4000f;
    public int videoQuality = 55;
    // Selfie camera distance in front of the face and height offset from the head, in world units.
    public float selfieDistance = 1.2f;
    public float selfieHeight = 0f;
    // Send your rink's sound (game audio, nearby voice chat) quietly under the call.
    public bool rinkAudio = true;
    // How loud the other person's rink sounds, 0..1.
    public float rinkVolume = 0.35f;
    // Settings > Theme and Phone style: color theme and body shape ids (see Theme.All, PhoneShape.All).
    public string theme = "midnight";
    public string phoneShape = "slab";
    // Settings > Controls. Key names from UnityEngine.InputSystem.Key.
    public PhoneKeyBindings keys = new PhoneKeyBindings();

    // The mod folder that holds shared data. The DLL itself lives in a B<build> sub-folder.
    public static string ModRoot
    {
        get
        {
            string dir = Path.GetDirectoryName(typeof(PhoneConfig).Assembly.Location) ?? "";
            string name = Path.GetFileName(dir);
            bool buildFolder = name.Length > 1 && (name[0] == 'B' || name[0] == 'b') && name.Substring(1).All(char.IsDigit);
            return buildFolder ? Path.GetDirectoryName(dir) : dir;
        }
    }

    public static string Directory => Path.Combine(Path.GetDirectoryName(Application.dataPath), "config", "PuckPhone");

    // Lives under config, not the mod folder, so a Workshop update does not wipe it.
    public static string RingtoneDirectory => Path.Combine(Directory, "ringtones");

    public static readonly float[] CallVolumeSteps =
    {
        0.1f,
        0.25f,
        0.5f,
        0.75f,
        1f,
        1.25f,
        1.5f,
        2f,
    };

    public static float ClampCallVolume(float volume)
    {
        return float.IsNaN(volume) ? 1f : Mathf.Clamp(volume, CallVolumeSteps[0], CallVolumeSteps[CallVolumeSteps.Length - 1]);
    }

    // The next step up or down from the current volume.
    public static float StepCallVolume(float volume, int direction)
    {
        volume = ClampCallVolume(volume);
        if (direction > 0)
        {
            foreach (float step in CallVolumeSteps)
            {
                if (step > volume + 0.001f)
                {
                    return step;
                }
            }
            return CallVolumeSteps[CallVolumeSteps.Length - 1];
        }
        for (int i = CallVolumeSteps.Length - 1; i >= 0; i--)
        {
            if (CallVolumeSteps[i] < volume - 0.001f)
            {
                return CallVolumeSteps[i];
            }
        }
        return CallVolumeSteps[0];
    }

    public void Save()
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            File.WriteAllText(Path.Combine(Directory, "config.json"), JsonConvert.SerializeObject(this, Formatting.Indented));
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not save config: {e.Message}");
        }
    }

    public static PhoneConfig Load()
    {
        string path = Path.Combine(Directory, "config.json");
        try
        {
            if (File.Exists(path))
            {
                PhoneConfig loaded = JsonConvert.DeserializeObject<PhoneConfig>(File.ReadAllText(path));
                if (loaded != null)
                {
                    return loaded;
                }
            }
            PhoneConfig fresh = new PhoneConfig();
            System.IO.Directory.CreateDirectory(Directory);
            File.WriteAllText(path, JsonConvert.SerializeObject(fresh, Formatting.Indented));
            return fresh;
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not read {path}, using defaults: {e.Message}");
            return new PhoneConfig();
        }
    }
}
