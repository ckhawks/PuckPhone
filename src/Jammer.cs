using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace PuckPhone;

// Servers running PuckPhoneJammer (jammer/) turn the phone off. On joining a server we ask
// "PuckPhone/JamCheck"; a jammer answers "PuckPhone/Jammed", a vanilla server says nothing.
// The names and payload must match jammer/src/Jammer.cs.
public class Jammer : IDisposable
{
    const string CHECK = "PuckPhone/JamCheck";
    const string JAMMED = "PuckPhone/Jammed";
    const byte PROTOCOL = 1;
    // A second ask covers a server whose jammer registered a moment after we joined.
    const int ASKS = 2;
    const float ASK_GAP = 5f;

    public bool Active { get; private set; }

    readonly Action onJammed;
    string server = "";
    int asked;
    float nextAsk;
    CustomMessagingManager listening;

    public Jammer(Action onJammed)
    {
        this.onJammed = onJammed;
    }

    public void Tick()
    {
        string key = GameWatcher.ServerKey;
        if (key != server)
        {
            server = key;
            Active = false;
            asked = 0;
            nextAsk = Time.unscaledTime + 1f;
        }
        if (server == "" || Active || asked >= ASKS || Time.unscaledTime < nextAsk)
        {
            return;
        }
        NetworkManager network = NetworkManager.Singleton;
        CustomMessagingManager messaging = network != null && network.IsConnectedClient ? network.CustomMessagingManager : null;
        if (messaging == null)
        {
            return;
        }
        // Netcode makes a new messaging manager per connection.
        if (messaging != listening)
        {
            Unlisten();
            messaging.RegisterNamedMessageHandler(JAMMED, OnJammed);
            listening = messaging;
        }
        using (FastBufferWriter writer = new FastBufferWriter(1, Allocator.Temp))
        {
            writer.WriteValueSafe(PROTOCOL);
            messaging.SendNamedMessage(CHECK, NetworkManager.ServerClientId, writer);
        }
        asked++;
        nextAsk = Time.unscaledTime + ASK_GAP;
    }

    void OnJammed(ulong senderId, FastBufferReader reader)
    {
        if (senderId != NetworkManager.ServerClientId || server == "" || Active)
        {
            return;
        }
        Active = true;
        Plugin.Log("This server has a phone jammer. Phone off until you leave.");
        onJammed();
    }

    void Unlisten()
    {
        try
        {
            listening?.UnregisterNamedMessageHandler(JAMMED);
        }
        catch (Exception)
        {
            // The old connection's manager may already be torn down.
        }
        listening = null;
    }

    public void Dispose()
    {
        Unlisten();
        Active = false;
    }
}
