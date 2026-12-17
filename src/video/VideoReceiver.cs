using System;
using UnityEngine;

namespace PuckPhone;

// The other person's video. Frames arrive as JPEG bytes and are decoded into one reused texture.
public class VideoReceiver : IDisposable
{
    public Texture2D Texture { get; private set; }
    public bool HasFrame { get; private set; }
    public int FrameNumber { get; private set; }
    public PhoneCameraMode PeerMode { get; private set; }
    public float LastFrameAt { get; private set; } = -1;

    // Received frames per second over the last couple of seconds, for the signal bars.
    public float Fps { get; private set; }
    int framesThisWindow;
    float windowStart;

    public VideoReceiver()
    {
        Texture = new Texture2D(2, 2, TextureFormat.RGB24, false);
        Texture.name = "PuckPhoneRemoteVideo";
        Texture.wrapMode = TextureWrapMode.Clamp;
        Texture.filterMode = FilterMode.Bilinear;
        windowStart = Time.unscaledTime;
    }

    public void Dispose()
    {
        if (Texture != null)
        {
            UnityEngine.Object.Destroy(Texture);
        }
    }

    // Main thread.
    public void OnFrame(byte[] frame)
    {
        if (frame.Length < 3 || frame[0] != VideoCapture.FRAME_KIND_VIDEO)
        {
            return;
        }
        if (frame.Length > 64 * 1024 || !SaneJpegSize(frame, 2))
        {
            return;
        }
        byte[] jpg = new byte[frame.Length - 2];
        Buffer.BlockCopy(frame, 2, jpg, 0, jpg.Length);
        if (!Texture.LoadImage(jpg, false))
        {
            return;
        }
        PeerMode = frame[1] <= (byte)PhoneCameraMode.Stick ? (PhoneCameraMode)frame[1] : PhoneCameraMode.Selfie;
        HasFrame = true;
        FrameNumber++;
        LastFrameAt = Time.unscaledTime;
        framesThisWindow++;
    }

    // Reads the frame size from the JPEG header (SOFn marker) so a peer cannot make us decode
    // something huge. Our own frames are 240x320.
    static bool SaneJpegSize(byte[] data, int start)
    {
        int i = start + 2;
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
                return width > 0 && height > 0 && width <= 640 && height <= 640;
            }
            i += 2 + length;
        }
        return false;
    }

    public void Tick()
    {
        float elapsed = Time.unscaledTime - windowStart;
        if (elapsed >= 2f)
        {
            Fps = framesThisWindow / elapsed;
            framesThisWindow = 0;
            windowStart = Time.unscaledTime;
        }
    }

    // No frame for a while, or a low frame rate.
    public bool PoorConnection => HasFrame && (Time.unscaledTime - LastFrameAt > 1.5f || Fps < 3f);
}
