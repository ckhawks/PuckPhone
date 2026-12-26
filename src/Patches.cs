using HarmonyLib;
using UnityEngine.InputSystem;

namespace PuckPhone;

// While typing in the phone, block skating and other game input, the same way the chat box does.
// Rewriting the value on its way into the setter keeps the stored state stable, so the game does
// not see a blocked/unblocked flip (and a UIStateChanged event) every frame.
[HarmonyPatch(typeof(GlobalStateManager), nameof(GlobalStateManager.UIState), MethodType.Setter)]
public static class UIStateSetterPatch
{
    // What the game last asked for, when the patch overrode it. Put back when the mod is disabled
    // mid-typing, or game input would stay blocked until the game next changed its UI state.
    static UIState requested;
    static bool overridden;

    [HarmonyPrefix]
    public static void Prefix(ref UIState value)
    {
        if (!PhoneView.IsTyping || value.IsGameInputBlocked)
        {
            overridden = false;
            return;
        }
        requested = value;
        overridden = true;
        value = new UIState
        {
            IsMouseRequired = value.IsMouseRequired,
            IsGameInputBlocked = true,
            IsClickClaimed = value.IsClickClaimed,
        };
    }

    // Call after unpatching.
    public static void Restore()
    {
        if (!overridden)
        {
            return;
        }
        overridden = false;
        try
        {
            AccessTools.PropertySetter(typeof(GlobalStateManager), nameof(GlobalStateManager.UIState)).Invoke(null, new object[] { requested });
        }
        catch (System.Exception e)
        {
            Plugin.LogError($"Could not restore the game's input state: {e.Message}");
        }
    }
}

// The navigator decides whether chat (and similar actions) may open. Say no while typing in the
// phone, or on a frame where the phone used the key, so Enter on the phone does not also open chat.
[HarmonyPatch(typeof(UINavigator), "IsGameInputBlocked")]
public static class NavigatorInputBlockedPatch
{
    [HarmonyPostfix]
    public static void Postfix(ref bool __result)
    {
        if (!__result && PhoneView.UsedKeyThisFrame())
        {
            __result = true;
        }
    }
}

// Every Steam voice read (the game's push-to-talk, or the phone's own open mic during a call)
// also feeds the live call.
[HarmonyPatch(typeof(SteamVoice), nameof(SteamVoice.ReadVoice))]
public static class SteamVoiceReadPatch
{
    [HarmonyPostfix]
    public static void Postfix(byte[] voiceData, uint __result)
    {
        if (__result > 0)
        {
            CallAudio.Active?.OnVoiceRead(voiceData, __result);
        }
    }
}

// Escape closes the phone's typing box, or goes to an app that wants it, instead of opening the pause menu.
[HarmonyPatch(typeof(UINavigator), "OnPauseActionPerformed")]
public static class PauseActionPatch
{
    [HarmonyPrefix]
    public static bool Prefix(InputAction.CallbackContext context)
    {
        return !PhoneView.ConsumeEscape();
    }
}
