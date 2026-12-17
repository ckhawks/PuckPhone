using System;
using System.Reflection;
using Steamworks;

namespace PuckPhone;

// The Steam Web API ticket the relay checks to know who you are.
//
// Puck treats every ticket response as a reason to log in again, and a login while already
// logged in starts an endless retry loop (kb: puck-b1572-stray-web-api-ticket-auth-loop).
// So PuckPhone never asks Steam for a ticket mid-session:
//  - with TRL loaded, it borrows TRL's ticket (TRL requests one at startup anyway);
//  - without TRL, it requests one only while the game is not yet connected to its backend;
//  - otherwise it goes without, and the phone asks for a restart.
public static class PhoneAuth
{
    public static string Ticket { get; private set; }
    public static bool WillNeverHaveTicket { get; private set; }
    public static bool NeedsRetry { get; private set; }

    static Callback<GetTicketForWebApiResponse_t> callback;
    static bool requested;
    static HAuthTicket requestedHandle = HAuthTicket.Invalid;
    static PropertyInfo trlTicket;
    static bool trlChecked;

    // Called once, about a second after the plugin enables, so TRL (which loads after
    // PuckPhone alphabetically) is already there to borrow from.
    public static void Initialize()
    {
        if (TrlTicketProperty() != null)
        {
            Plugin.Log("Signing in with TRL's Steam ticket.");
            return;
        }
        if (!SteamManager.IsInitialized)
        {
            // Not ready yet; PhoneRuntime calls Initialize again shortly.
            NeedsRetry = true;
            return;
        }
        NeedsRetry = false;
        if (GlobalStateManager.BackendConnectionPhase != BackendConnectionPhase.Disconnected)
        {
            WillNeverHaveTicket = true;
            Plugin.Log("Enabled mid-session without TRL: PuckPhone signs in after a game restart.");
            return;
        }
        callback = Callback<GetTicketForWebApiResponse_t>.Create(OnTicket);
        requested = true;
        requestedHandle = SteamUser.GetAuthTicketForWebApi("puckstats");
        Plugin.Log("Requested a Steam ticket before the game logs in.");
    }

    public static void Shutdown()
    {
        callback?.Dispose();
        callback = null;
    }

    // Main thread, each frame until a ticket shows up.
    public static void Poll()
    {
        if (Ticket != null)
        {
            return;
        }
        PropertyInfo property = TrlTicketProperty();
        if (property != null)
        {
            Ticket = property.GetValue(null) as string;
        }
    }

    static void OnTicket(GetTicketForWebApiResponse_t response)
    {
        // Every ticket response comes here, including the game's own. Take only ours.
        if (!requested || Ticket != null || response.m_eResult != EResult.k_EResultOK || response.m_hAuthTicket != requestedHandle)
        {
            return;
        }
        Ticket = BitConverter.ToString(response.m_rgubTicket, 0, response.m_cubTicket).Replace("-", string.Empty);
        requested = false;
    }

    static PropertyInfo TrlTicketProperty()
    {
        if (trlChecked)
        {
            return trlTicket;
        }
        trlChecked = true;
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type type = assembly.GetType("ToasterReskinLoader.api.AppearanceAPI", false);
            if (type != null)
            {
                trlTicket = type.GetProperty("CachedTicket", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                break;
            }
        }
        return trlTicket;
    }
}
