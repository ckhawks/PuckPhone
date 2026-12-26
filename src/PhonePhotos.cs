using System;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace PuckPhone;

// Pictures in text messages: sending them, and fetching the ones in a thread.
public sealed class PhonePhotos : IDisposable
{
    readonly PhoneRuntime phone;
    // More than a thread shows at once (40 messages), so drawing one never reloads its own pictures.
    readonly RemoteImages images;

    public PhonePhotos(PhoneRuntime phone, Func<JObject, bool> send)
    {
        this.phone = phone;
        images = new RemoteImages(48, id => send(new JObject { ["type"] = "photo_get", ["id"] = id }));
    }

    public void Dispose()
    {
        images.Dispose();
    }

    public Texture2D Image(string id) => images.Get(id);

    public bool IsGone(string id) => images.IsGone(id);

    // The relay answers with the message itself, or an error that shows in the thread.
    public bool Send(string to, byte[] jpeg)
    {
        phone.Data.LastError = "";
        if (!phone.Send(new JObject { ["type"] = "photo_send", ["to"] = to, ["jpeg"] = Convert.ToBase64String(jpeg) }))
        {
            return false;
        }
        phone.Audio.Send();
        return true;
    }

    public void OnWelcome()
    {
        images.Reconnected();
    }

    public void Handle(string type, JObject message)
    {
        string id = Json.Str(message, "id");
        if (type == "photo")
        {
            images.Receive(id, Json.Str(message, "jpeg"));
        }
        else
        {
            images.MarkGone(id);
        }
        phone.Data.Touch();
    }
}
