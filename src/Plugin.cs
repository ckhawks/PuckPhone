using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace PuckPhone;

public class Plugin : IPuckPlugin
{
    public static string MOD_NAME = "PuckPhone";
    public static string MOD_VERSION = "0.1.0";

    // Shown on the phone: "PhoneOS 0.1 (build 14)".
    public static string OsVersion => $"PhoneOS {MOD_VERSION.Substring(0, MOD_VERSION.LastIndexOf('.'))} (build {BuildInfo.BUILD})";
    public static string MOD_GUID = "pw.stellaric.toaster.puckphone";

    static readonly Harmony harmony = new Harmony(MOD_GUID);
    static GameObject host;

    public bool OnEnable()
    {
        Log("Enabling...");
        // Outside the try: its cleanup unpatches by GUID, which would strip the running copy too.
        // The game shows the message on this mod's row in the mods menu.
        if (IsAnotherCopyRunning())
        {
            throw new InvalidOperationException("Another copy of PuckPhone is already running (Workshop and Plugins folder?). Turn that one off first.");
        }
        try
        {
            if (IsDedicatedServer())
            {
                Log("Environment: dedicated server. PuckPhone is client-only, doing nothing.");
                return true;
            }

            harmony.PatchAll();
            host = new GameObject("PuckPhone");
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.AddComponent<PhoneRuntime>();
            Log($"Enabled! {OsVersion}");
            return true;
        }
        catch (Exception e)
        {
            LogError($"Failed to enable: {e}");
            harmony.UnpatchSelf();
            if (host != null)
            {
                UnityEngine.Object.Destroy(host);
                host = null;
            }
            return false;
        }
    }

    public bool OnDisable()
    {
        try
        {
            harmony.UnpatchSelf();
            // Immediate, so the phone's own teardown runs before the caches below are cleared.
            if (host != null)
            {
                UnityEngine.Object.DestroyImmediate(host);
                host = null;
            }
            PhoneAuth.Shutdown();
            UIStateSetterPatch.Restore();
            Cleanup.ClearStatics();
            Log("Disabled!");
            return true;
        }
        catch (Exception e)
        {
            LogError($"Failed to disable: {e}");
            return false;
        }
    }

    // A test build in Plugins and the Workshop version are separate mods to the game. Both would sign
    // in to the relay, answer the same keys and fight over other mods' apps. Matched by name, since
    // the other copy's types are not ours; that also finds versions without this check.
    static bool IsAnotherCopyRunning()
    {
        GameObject other = GameObject.Find("PuckPhone");
        return other != null && other.GetComponent(nameof(PhoneRuntime)) != null;
    }

    public static bool IsDedicatedServer()
    {
        return SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;
    }

    // Main thread only. Background threads queue their logs through RelayClient instead.
    public static void Log(string message)
    {
        Debug.Log($"[{MOD_NAME}] {message}");
    }

    public static void LogError(string message)
    {
        Debug.LogError($"[{MOD_NAME}] {message}");
    }
}
