using System;
using System.Collections.Concurrent;
using Steamworks;
using UnityEngine;

namespace PuckPhone;

// Call voice in both directions, using Steam's voice codec (the same capture Puck's voice chat uses).
//
// Sending: while a call is live the mic stays open for the call. When the game is not recording
// (talk key up), this reads Steam voice itself. When the game is recording, the game reads it and
// SteamVoiceReadPatch hands a copy here, so holding the talk key still reaches the call.
// Receiving: Steam-compressed packets are decompressed and played through a streaming clip.
public class CallAudio : IDisposable
{
    public const byte FRAME_KIND_VOICE = 2;

    public static CallAudio Active { get; private set; }

    public bool Muted;
    // 0..1, smoothed, for the meters on the call screen.
    public float IncomingLevel { get; private set; }
    public float OutgoingLevel { get; private set; }

    readonly ConcurrentQueue<byte[]> outgoing = new ConcurrentQueue<byte[]>();
    readonly ConcurrentQueue<float> playback = new ConcurrentQueue<float>();
    readonly GameObject audioObject;
    readonly AudioSource source;
    readonly uint sampleRate;
    readonly byte[] decompressBuffer;
    bool startedRecording;
    float incomingPeak;
    float outgoingPeak;
    volatile float callbackLevel;

    public CallAudio(float volume)
    {
        Active = this;
        sampleRate = SteamManager.IsInitialized ? Math.Max(SteamUser.GetVoiceOptimalSampleRate(), 11025u) : 24000u;
        decompressBuffer = new byte[sampleRate * 2];

        audioObject = new GameObject("PuckPhoneCallAudio");
        UnityEngine.Object.DontDestroyOnLoad(audioObject);
        source = audioObject.AddComponent<AudioSource>();
        source.spatialBlend = 0;
        source.volume = volume;
        source.loop = true;
        source.clip = AudioClip.Create("PuckPhoneCallVoice", (int)sampleRate, 1, (int)sampleRate, true, OnAudioRead);
        source.Play();
    }

    public void Dispose()
    {
        if (Active == this)
        {
            Active = null;
        }
        if (startedRecording && !GameIsRecording())
        {
            SteamUser.StopVoiceRecording();
        }
        if (audioObject != null)
        {
            UnityEngine.Object.Destroy(audioObject);
        }
    }

    // Called by the patch on SteamVoice.ReadVoice, from the game or from Tick below.
    public void OnVoiceRead(byte[] compressed, uint length)
    {
        if (Muted || compressed == null || length == 0)
        {
            return;
        }
        byte[] frame = new byte[length + 1];
        frame[0] = FRAME_KIND_VOICE;
        Buffer.BlockCopy(compressed, 0, frame, 1, (int)length);
        outgoing.Enqueue(frame);
        outgoingPeak = Mathf.Max(outgoingPeak, LevelOf(compressed, length));
    }

    public bool TryTakeFrame(out byte[] frame)
    {
        return outgoing.TryDequeue(out frame);
    }

    // Main thread, every frame of the call.
    public void Tick()
    {
        if (!SteamManager.IsInitialized)
        {
            return;
        }
        if (!GameIsRecording())
        {
            EVoiceResult result = SteamUser.GetAvailableVoice(out uint _);
            if (result == EVoiceResult.k_EVoiceResultNotRecording)
            {
                SteamUser.StartVoiceRecording();
                startedRecording = true;
            }
            // Read through the game's wrapper so the patch forwards it like any other read.
            SteamVoice.ReadVoice(out byte[] _);
        }

        float dt = Time.unscaledDeltaTime;
        IncomingLevel = Smooth(IncomingLevel, Mathf.Max(incomingPeak, callbackLevel), dt);
        OutgoingLevel = Smooth(OutgoingLevel, outgoingPeak, dt);
        incomingPeak = 0;
        outgoingPeak = 0;
    }

    public void OnFrame(byte[] frame)
    {
        if (frame.Length < 2 || !SteamManager.IsInitialized)
        {
            return;
        }
        byte[] compressed = new byte[frame.Length - 1];
        Buffer.BlockCopy(frame, 1, compressed, 0, compressed.Length);
        EVoiceResult result = SteamUser.DecompressVoice(compressed, (uint)compressed.Length, decompressBuffer, (uint)decompressBuffer.Length, out uint written, sampleRate);
        if (result != EVoiceResult.k_EVoiceResultOK)
        {
            return;
        }
        // Cap the backlog to half a second so a burst cannot build up lag.
        int max = (int)sampleRate / 2;
        float peak = 0;
        for (int i = 0; i + 1 < written; i += 2)
        {
            short sample = (short)(decompressBuffer[i] | (decompressBuffer[i + 1] << 8));
            float value = sample / 32768f;
            peak = Mathf.Max(peak, Mathf.Abs(value));
            if (playback.Count < max)
            {
                playback.Enqueue(value);
            }
        }
        incomingPeak = Mathf.Max(incomingPeak, peak);
    }

    // Audio thread.
    void OnAudioRead(float[] data)
    {
        float peak = 0;
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = playback.TryDequeue(out float value) ? value : 0f;
            peak = Mathf.Max(peak, Mathf.Abs(data[i]));
        }
        callbackLevel = peak;
    }

    static bool GameIsRecording()
    {
        Player local = PlayerRegistry.LocalPlayer;
        if (local == null)
        {
            return false;
        }
        PlayerVoiceRecorder recorder = local.GetComponent<PlayerVoiceRecorder>();
        return recorder != null && recorder.IsRecording;
    }

    // Compressed voice has no direct level; any packet means the person is talking.
    static float LevelOf(byte[] compressed, uint length)
    {
        return Mathf.Clamp01(0.35f + length / 600f);
    }

    static float Smooth(float current, float target, float dt)
    {
        // Fast attack, slower release, like a VU meter.
        float speed = target > current ? 30f : 6f;
        return Mathf.Lerp(current, Mathf.Clamp01(target * 1.6f), 1f - Mathf.Exp(-speed * dt));
    }
}
