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
        byte[] jpg = new byte[frame.Length - 2];
        Buffer.BlockCopy(frame, 2, jpg, 0, jpg.Length);
        if (!Texture.LoadImage(jpg, false))
        {
            return;
        }
        PeerMode = frame[1] == (byte)PhoneCameraMode.Rear ? PhoneCameraMode.Rear : PhoneCameraMode.Selfie;
        HasFrame = true;
        FrameNumber++;
        LastFrameAt = Time.unscaledTime;
        framesThisWindow++;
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
