using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace PuckPhoneJammer;

// Answers PuckPhone's "PuckPhone/JamCheck" with "PuckPhone/Jammed". The phone asks on joining,
// so a vanilla client never receives a message it has no handler for.
// The names and payload must match src/Jammer.cs in PuckPhone.
public class Jammer : MonoBehaviour
{
    const string CHECK = "PuckPhone/JamCheck";
    const string JAMMED = "PuckPhone/Jammed";
    const byte PROTOCOL = 1;

    // Netcode makes a new messaging manager each time the server starts, so watch for it.
    CustomMessagingManager registered;
    float nextCheck;

    void Update()
    {
        if (Time.unscaledTime < nextCheck)
        {
            return;
        }
        nextCheck = Time.unscaledTime + 1f;
        NetworkManager network = NetworkManager.Singleton;
        CustomMessagingManager messaging = network != null && network.IsServer ? network.CustomMessagingManager : null;
        if (messaging == null || messaging == registered)
        {
            return;
        }
        messaging.RegisterNamedMessageHandler(CHECK, OnCheck);
        registered = messaging;
        Plugin.Log("Listening for phones.");
    }

    void OnDestroy()
    {
        registered?.UnregisterNamedMessageHandler(CHECK);
        registered = null;
    }

    void OnCheck(ulong clientId, FastBufferReader reader)
    {
        if (registered == null)
        {
            return;
        }
        using (FastBufferWriter writer = new FastBufferWriter(1, Allocator.Temp))
        {
            writer.WriteValueSafe(PROTOCOL);
            registered.SendNamedMessage(JAMMED, clientId, writer);
        }
        Plugin.Log($"Jammed the phone of client {clientId}.");
    }
}
