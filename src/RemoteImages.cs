using System;
using System.Collections.Generic;
using UnityEngine;

namespace PuckPhone;

// Photos fetched from the relay by id (stories, pictures in texts): asked for once, decoded, and
// kept up to a cap, least recently shown out first.
public sealed class RemoteImages : IDisposable
{
    readonly Action<string> request;
    readonly int max;
    readonly Dictionary<string, Texture2D> images = new Dictionary<string, Texture2D>();
    // Newest use last.
    readonly List<string> order = new List<string>();
    readonly HashSet<string> requested = new HashSet<string>();
    readonly HashSet<string> gone = new HashSet<string>();

    public RemoteImages(int max, Action<string> request)
    {
        this.max = max;
        this.request = request;
    }

    public void Dispose()
    {
        foreach (Texture2D texture in images.Values)
        {
            UnityEngine.Object.Destroy(texture);
        }
        images.Clear();
        order.Clear();
    }

    // The photo, or null while it loads (asks the relay once).
    public Texture2D Get(string id)
    {
        if (images.TryGetValue(id, out Texture2D texture))
        {
            order.Remove(id);
            order.Add(id);
            return texture;
        }
        if (!gone.Contains(id) && requested.Add(id))
        {
            request(id);
        }
        return null;
    }

    public bool IsGone(string id) => gone.Contains(id);

    // A new connection: anything still missing may be asked for again.
    public void Reconnected()
    {
        gone.Clear();
        requested.RemoveWhere(id => !images.ContainsKey(id));
    }

    public void MarkGone(string id)
    {
        gone.Add(id);
        Drop(id);
    }

    public void Receive(string id, string base64)
    {
        byte[] jpeg;
        try
        {
            jpeg = Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            return;
        }
        // Checked before decoding so a bad upload cannot make us allocate something huge.
        if (id == "" || jpeg.Length > 96 * 1024 || !JpegSizeOk(jpeg))
        {
            gone.Add(id);
            return;
        }
        Texture2D texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
        texture.wrapMode = TextureWrapMode.Clamp;
        if (!texture.LoadImage(jpeg, true))
        {
            UnityEngine.Object.Destroy(texture);
            gone.Add(id);
            return;
        }
        Drop(id);
        images[id] = texture;
        requested.Add(id);
        order.Add(id);
        while (order.Count > max)
        {
            Drop(order[0]);
        }
    }

    void Drop(string id)
    {
        if (images.TryGetValue(id, out Texture2D texture))
        {
            UnityEngine.Object.Destroy(texture);
            images.Remove(id);
            // Asked again if it is shown again.
            requested.Remove(id);
        }
        order.Remove(id);
    }

    // Reads width and height from the SOFn marker; the phone sends up to 360x480, allow up to 1024.
    static bool JpegSizeOk(byte[] data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
        {
            return false;
        }
        int i = 2;
        while (i + 9 < data.Length)
        {
            if (data[i] != 0xFF)
            {
                return false;
            }
            byte marker = data[i + 1];
            int length = (data[i + 2] << 8) | data[i + 3];
            bool sof = marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
            if (sof)
            {
                int height = (data[i + 5] << 8) | data[i + 6];
                int width = (data[i + 7] << 8) | data[i + 8];
                return width > 0 && height > 0 && width <= 1024 && height <= 1024;
            }
            i += 2 + length;
        }
        return false;
    }
}
