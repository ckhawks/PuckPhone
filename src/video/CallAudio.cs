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

    // Listening volume, 0.25 to 4. Applied in the mix (an AudioSource tops out at 1).
    public volatile float Volume = 1f;
    // Loudness at 100% call volume (what used to be 350%).
    const float BaseGain = 1.6f * 3.5f;
    // Slow automatic gain so a quiet caller comes up to a normal level (audio thread).
    float autoGain = 1f;
    float envelope;

    // Timings for the log, to find what stalls a call if it ever lags again.
    class Stats
    {
        public int Sent;
        public int Received;
        public int Restarts;
        public double MaxStartMs;
        public double MaxReadMs;
        public double MaxDecompressMs;
        public float Since;
    }

    readonly Stats stats = new Stats();
    readonly System.Diagnostics.Stopwatch watch = new System.Diagnostics.Stopwatch();
    // 0..1, smoothed, for the meters on the call screen.
    public float IncomingLevel { get; private set; }
    public float OutgoingLevel { get; private set; }

    readonly ConcurrentQueue<byte[]> outgoing = new ConcurrentQueue<byte[]>();
    // Decoded voice waiting to play, one ring buffer per person talking (group calls mix them).
    // One writer (main thread), one reader (audio thread) each: fixed buffers, not a queue of
    // individual samples, which was heavy enough to lag.
    sealed class Ring
    {
        public float[] Buffer;
        public volatile int Write;
        public volatile int Read;
    }

    readonly System.Collections.Generic.Dictionary<string, Ring> rings = new System.Collections.Generic.Dictionary<string, Ring>();
    // What the audio thread iterates; replaced (never mutated) when someone new starts talking.
    volatile Ring[] ringSnapshot = new Ring[0];

    // Time.unscaledTime each person was last heard, for the "talking" glow on group tiles.
    public readonly System.Collections.Generic.Dictionary<string, float> LastHeard = new System.Collections.Generic.Dictionary<string, float>();
    readonly GameObject audioObject;
    readonly AudioSource source;
    readonly uint sampleRate;
    readonly byte[] decompressBuffer;
    bool startedRecording;
    float nextRecordingCheck;
    PlayerVoiceRecorder recorder;
    Player recorderOwner;
    // Voice filter state (audio thread): high-pass ~120 Hz, low-pass ~6.5 kHz.
    float hpPrevIn;
    float hpPrevOut;
    float lpPrev;
    float lpPrev2;
    float hpPrevIn2;
    float hpPrevOut2;
    readonly float hpAlpha;
    readonly float lpAlpha;
    float incomingPeak;
    float outgoingPeak;
    volatile float callbackLevel;

    public CallAudio(PhoneConfig config) : this(config.callVolume, config.callLowCutHz, config.callHighCutHz)
    {
    }

    public CallAudio(float volume, float lowCutHz = 250f, float highCutHz = 4000f)
    {
        Active = this;
        sampleRate = SteamManager.IsInitialized ? Math.Max(SteamUser.GetVoiceOptimalSampleRate(), 11025u) : 24000u;
        decompressBuffer = new byte[sampleRate * 2];
        float dt = 1f / sampleRate;
        float hpRc = 1f / (2f * Mathf.PI * Mathf.Clamp(lowCutHz, 20f, 2000f));
        float lpRc = 1f / (2f * Mathf.PI * Mathf.Clamp(highCutHz, 1000f, 16000f));
        hpAlpha = hpRc / (hpRc + dt);
        lpAlpha = dt / (lpRc + dt);

        audioObject = new GameObject("PuckPhoneCallAudio");
        UnityEngine.Object.DontDestroyOnLoad(audioObject);
        source = audioObject.AddComponent<AudioSource>();
        source.spatialBlend = 0;
        source.volume = 1f;
        Volume = PhoneConfig.ClampCallVolume(volume);
        // A call is a voice in your ear, not a sound in the rink: no reverb zones, no effects.
        source.bypassReverbZones = true;
        source.bypassEffects = true;
        source.bypassListenerEffects = true;
        source.priority = 0;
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
        if (startedRecording && !GameIsRecording() && SteamManager.IsInitialized)
        {
            SteamUser.StopVoiceRecording();
        }
        if (source != null && source.clip != null)
        {
            UnityEngine.Object.Destroy(source.clip);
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
        stats.Sent++;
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
            // Steam reports "not recording" for a moment after a start. Asking it to start
            // again every frame restarts the mic constantly and lags the game, so check
            // at most once a second.
            if (!startedRecording || Time.unscaledTime >= nextRecordingCheck)
            {
                nextRecordingCheck = Time.unscaledTime + 1f;
                EVoiceResult state = SteamUser.GetAvailableVoice(out uint _);
                if (!startedRecording || state == EVoiceResult.k_EVoiceResultNotRecording)
                {
                    watch.Restart();
                    SteamUser.StartVoiceRecording();
                    stats.MaxStartMs = System.Math.Max(stats.MaxStartMs, watch.Elapsed.TotalMilliseconds);
                    stats.Restarts++;
                    startedRecording = true;
                    nextRecordingCheck = Time.unscaledTime + 2f;
                }
            }
            // Read through the game's wrapper so the patch forwards it like any other read.
            watch.Restart();
            SteamVoice.ReadVoice(out byte[] _);
            stats.MaxReadMs = System.Math.Max(stats.MaxReadMs, watch.Elapsed.TotalMilliseconds);
        }

        float dt = Time.unscaledDeltaTime;
        IncomingLevel = Smooth(IncomingLevel, Mathf.Max(incomingPeak, callbackLevel), dt);
        OutgoingLevel = Smooth(OutgoingLevel, outgoingPeak, dt);
        incomingPeak = 0;
        outgoingPeak = 0;
    }

    public void OnFrame(string sender, byte[] frame)
    {
        if (frame.Length < 2 || !SteamManager.IsInitialized)
        {
            return;
        }
        byte[] compressed = new byte[frame.Length - 1];
        Buffer.BlockCopy(frame, 1, compressed, 0, compressed.Length);
        watch.Restart();
        EVoiceResult result = SteamUser.DecompressVoice(compressed, (uint)compressed.Length, decompressBuffer, (uint)decompressBuffer.Length, out uint written, sampleRate);
        stats.MaxDecompressMs = System.Math.Max(stats.MaxDecompressMs, watch.Elapsed.TotalMilliseconds);
        if (result != EVoiceResult.k_EVoiceResultOK)
        {
            return;
        }
        if (!rings.TryGetValue(sender ?? "", out Ring ring))
        {
            ring = new Ring { Buffer = new float[sampleRate] };
            rings[sender ?? ""] = ring;
            Ring[] next = new Ring[rings.Count];
            rings.Values.CopyTo(next, 0);
            ringSnapshot = next;
        }
        LastHeard[sender ?? ""] = Time.unscaledTime;
        // Cap the backlog to half a second so a burst cannot build up delay.
        int capacity = ring.Buffer.Length;
        int write = ring.Write;
        int buffered = (write - ring.Read + capacity) % capacity;
        int room = capacity / 2 - buffered;
        float peak = 0;
        for (int i = 0; i + 1 < written && room > 0; i += 2, room--)
        {
            short sample = (short)(decompressBuffer[i] | (decompressBuffer[i + 1] << 8));
            float value = sample / 32768f;
            peak = Mathf.Max(peak, Mathf.Abs(value));
            ring.Buffer[write] = value;
            write = (write + 1) % capacity;
        }
        ring.Write = write;
        incomingPeak = Mathf.Max(incomingPeak, peak);
        stats.Received++;
    }

    public void LogStats()
    {
        if (Time.unscaledTime - stats.Since < 10f)
        {
            return;
        }
        if (stats.Since > 0)
        {
            Plugin.Log($"Voice: {stats.Sent} sent, {stats.Received} received, mic starts {stats.Restarts}, slowest start {stats.MaxStartMs:0.0} ms, read {stats.MaxReadMs:0.0} ms, decompress {stats.MaxDecompressMs:0.0} ms, {sampleRate} Hz");
        }
        stats.Sent = 0;
        stats.Received = 0;
        stats.Restarts = 0;
        stats.MaxStartMs = 0;
        stats.MaxReadMs = 0;
        stats.MaxDecompressMs = 0;
        stats.Since = Time.unscaledTime;
    }

    // Audio thread.
    void OnAudioRead(float[] data)
    {
        float peak = 0;
        Ring[] all = ringSnapshot;
        for (int i = 0; i < data.Length; i++)
        {
            // Mix everyone talking.
            float x = 0f;
            for (int r = 0; r < all.Length; r++)
            {
                Ring ring = all[r];
                int read = ring.Read;
                if (read != ring.Write)
                {
                    x += ring.Buffer[read];
                    ring.Read = (read + 1) % ring.Buffer.Length;
                }
            }
            // Phone-line band: two high-pass and two low-pass stages for a steeper, lo-fi cut,
            // then a soft clip for a touch of grit.
            float hp = hpAlpha * (hpPrevOut + x - hpPrevIn);
            hpPrevIn = x;
            hpPrevOut = hp;
            float hp2 = hpAlpha * (hpPrevOut2 + hp - hpPrevIn2);
            hpPrevIn2 = hp;
            hpPrevOut2 = hp2;
            lpPrev += lpAlpha * (hp2 - lpPrev);
            lpPrev2 += lpAlpha * (lpPrev - lpPrev2);
            // Envelope: fast attack, slow release. While someone is actually talking, the gain
            // drifts toward a level that brings them to about 0.15, between 1x and 3x. Silence
            // and line noise (below the floor) leave it alone, so hiss isn't pumped up.
            float level = Mathf.Abs(lpPrev2);
            envelope += (level > envelope ? 0.01f : 0.0002f) * (level - envelope);
            if (envelope > 0.004f)
            {
                float want = Mathf.Clamp(0.15f / envelope, 1f, 3f);
                autoGain += (want - autoGain) * 0.00005f;
            }
            float y = lpPrev2 * BaseGain * autoGain * Volume;
            data[i] = y / (1f + Mathf.Abs(y));
            peak = Mathf.Max(peak, Mathf.Abs(data[i]));
        }
        callbackLevel = peak;
    }

    // Whether the game's own push-to-talk is reading the mic. Component looked up once per player.
    bool GameIsRecording()
    {
        Player local = PlayerRegistry.LocalPlayer;
        if (local == null)
        {
            recorder = null;
            recorderOwner = null;
            return false;
        }
        if (recorderOwner != local)
        {
            recorderOwner = local;
            recorder = local.GetComponent<PlayerVoiceRecorder>();
        }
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
