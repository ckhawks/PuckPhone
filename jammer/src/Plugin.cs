using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace PuckPhoneJammer;

// Server mod: a server running this tells every PuckPhone that asks that phones are off here.
// There is nothing to configure. Installed means jammed.
public class Plugin : IPuckPlugin
{
    public static string MOD_NAME = "PuckPhoneJammer";
    public static string MOD_VERSION = "1.0.0";

    static GameObject host;

    public bool OnEnable()
    {
        try
        {
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                Log("Not a dedicated server, doing nothing.");
                return true;
            }
            host = new GameObject("PuckPhoneJammer");
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.AddComponent<Jammer>();
            Log($"Enabled {MOD_VERSION}. Phones are jammed on this server.");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogError($"[{MOD_NAME}] Failed to enable: {e}");
            return false;
        }
    }

    public bool OnDisable()
    {
        if (host != null)
        {
            UnityEngine.Object.DestroyImmediate(host);
            host = null;
        }
        Log("Disabled.");
        return true;
    }

    public static void Log(string message)
    {
        Debug.Log($"[{MOD_NAME}] {message}");
    }
}
