using System;
using System.Collections.Generic;
using UnityEngine;

namespace PuckPhone;

// The quiet background of a call: whatever your game is playing (puck hits, crowd, anyone on
// voice chat near you) goes to the people you are calling, and theirs comes back to you, mixed
// in under the call voice.
//
// Sending: a tap on the AudioListener copies the game's final mix, downmixed to mono at 12 kHz
// and packed as 8-bit mu-law, about 12 KB/s. The call voice and other people's rink audio play
// with bypassListenerEffects, so they never reach the tap and cannot echo back.
// Receiving: one ring buffer per sender, mixed at rinkVolume and ducked while someone talks.
public class RinkAudio : IDisposable
{
    public const byte FRAME_KIND_RINK = 3;
    const int RATE = 12000;
    const int SAMPLES_PER_FRAME = RATE / 10;
    const int PREBUFFER = RATE * 3 / 20;

    sealed class Ring
    {
        public float[] Buffer = new float[RATE];
        public volatile int Write;
        public volatile int Read;
        public bool Primed;
    }

    sealed class Tap : MonoBehaviour
    {
        public RinkAudio Owner;

        void OnAudioFilterRead(float[] data, int channels)
        {
            Owner?.Capture(data, channels);
        }
    }

    static readonly float[] Decode = BuildDecodeTable();

    public bool Sending = true;
    public bool Muted;

    // Capture: written on the audio thread, read on the main thread.
    readonly float[] captured = new float[RATE];
    volatile int capturedWrite;
    int capturedRead;
    readonly int outputRate;
    float decimatePhase;
    float decimateSum;
    int decimateCount;
    AudioListener listener;
    Tap tap;
    float nextListenerCheck;

    readonly Dictionary<string, Ring> rings = new Dictionary<string, Ring>();
    volatile Ring[] ringSnapshot = new Ring[0];
    readonly GameObject audioObject;
    readonly AudioSource source;
    volatile float duck = 1f;
    float hpPrevIn;
    float hpPrevOut;

    public RinkAudio(float volume)
    {
        outputRate = Mathf.Max(8000, AudioSettings.outputSampleRate);
        audioObject = new GameObject("PuckPhoneRinkAudio");
        UnityEngine.Object.DontDestroyOnLoad(audioObject);
        source = audioObject.AddComponent<AudioSource>();
        source.spatialBlend = 0;
        source.volume = Mathf.Clamp01(volume);
        source.bypassReverbZones = true;
        source.bypassEffects = true;
        source.bypassListenerEffects = true;
        source.priority = 1;
        source.loop = true;
        source.clip = AudioClip.Create("PuckPhoneRinkAudio", RATE, 1, RATE, true, OnAudioRead);
        source.Play();
    }

    public void Dispose()
    {
        if (tap != null)
        {
            tap.Owner = null;
            UnityEngine.Object.Destroy(tap);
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

    // Main thread, every frame of the call. Returns a frame to send, or null.
    // talking: someone on the call is speaking right now, so their rink audio steps back.
    public byte[] Tick(bool talking)
    {
        duck = Mathf.MoveTowards(duck, talking ? 0.35f : 1f, Time.unscaledDeltaTime * (talking ? 8f : 1.5f));
        if (Time.unscaledTime >= nextListenerCheck)
        {
            nextListenerCheck = Time.unscaledTime + 2f;
            AttachToListener();
        }

        int write = capturedWrite;
        int available = (write - capturedRead + captured.Length) % captured.Length;
        if (available < SAMPLES_PER_FRAME)
        {
            return null;
        }
        // Behind by more than a frame or two (a hitch): drop the old audio, keep it live.
        while (available > SAMPLES_PER_FRAME * 2)
        {
            capturedRead = (capturedRead + SAMPLES_PER_FRAME) % captured.Length;
            available -= SAMPLES_PER_FRAME;
        }
        if (!Sending || Muted)
        {
            capturedRead = (capturedRead + SAMPLES_PER_FRAME) % captured.Length;
            return null;
        }
        byte[] frame = new byte[SAMPLES_PER_FRAME + 1];
        frame[0] = FRAME_KIND_RINK;
        for (int i = 0; i < SAMPLES_PER_FRAME; i++)
        {
            float value = Mathf.Clamp(captured[capturedRead], -1f, 1f);
            capturedRead = (capturedRead + 1) % captured.Length;
            frame[i + 1] = Encode((short)(value * 32767f));
        }
        return frame;
    }

    public void OnFrame(string sender, byte[] frame)
    {
        if (frame.Length < 2 || frame.Length > RATE / 2)
        {
            return;
        }
        if (!rings.TryGetValue(sender ?? "", out Ring ring))
        {
            ring = new Ring();
            rings[sender ?? ""] = ring;
            Ring[] next = new Ring[rings.Count];
            rings.Values.CopyTo(next, 0);
            ringSnapshot = next;
        }
        int capacity = ring.Buffer.Length;
        int write = ring.Write;
        int buffered = (write - ring.Read + capacity) % capacity;
        int room = capacity / 2 - buffered;
        for (int i = 1; i < frame.Length && room > 0; i++, room--)
        {
            ring.Buffer[write] = Decode[frame[i]];
            write = (write + 1) % capacity;
        }
        ring.Write = write;
    }

    void AttachToListener()
    {
        if (listener != null && tap != null && listener.isActiveAndEnabled)
        {
            return;
        }
        AudioListener found = UnityEngine.Object.FindAnyObjectByType<AudioListener>();
        if (found == listener && tap != null)
        {
            return;
        }
        if (tap != null)
        {
            tap.Owner = null;
            UnityEngine.Object.Destroy(tap);
            tap = null;
        }
        listener = found;
        if (listener != null)
        {
            tap = listener.gameObject.AddComponent<Tap>();
            tap.Owner = this;
        }
    }

    // Audio thread: the listener's mix, averaged down to RATE.
    void Capture(float[] data, int channels)
    {
        if (channels <= 0)
        {
            return;
        }
        int write = capturedWrite;
        float step = (float)RATE / outputRate;
        for (int i = 0; i + channels <= data.Length; i += channels)
        {
            float mono = 0f;
            for (int c = 0; c < channels; c++)
            {
                mono += data[i + c];
            }
            decimateSum += mono / channels;
            decimateCount++;
            decimatePhase += step;
            if (decimatePhase >= 1f)
            {
                decimatePhase -= 1f;
                captured[write] = decimateSum / decimateCount;
                write = (write + 1) % captured.Length;
                decimateSum = 0f;
                decimateCount = 0;
            }
        }
        capturedWrite = write;
    }

    // Audio thread.
    void OnAudioRead(float[] data)
    {
        Ring[] all = ringSnapshot;
        float gain = duck;
        for (int i = 0; i < data.Length; i++)
        {
            float x = 0f;
            for (int r = 0; r < all.Length; r++)
            {
                Ring ring = all[r];
                int read = ring.Read;
                int write = ring.Write;
                int buffered = (write - read + ring.Buffer.Length) % ring.Buffer.Length;
                // Wait for a little backlog so network jitter does not chop it up.
                if (!ring.Primed)
                {
                    if (buffered < PREBUFFER)
                    {
                        continue;
                    }
                    ring.Primed = true;
                }
                if (buffered == 0)
                {
                    ring.Primed = false;
                    continue;
                }
                x += ring.Buffer[read];
                ring.Read = (read + 1) % ring.Buffer.Length;
            }
            // Through a phone mic: no rumble.
            float hp = 0.94f * (hpPrevOut + x - hpPrevIn);
            hpPrevIn = x;
            hpPrevOut = hp;
            float y = hp * gain;
            data[i] = y / (1f + Mathf.Abs(y));
        }
    }

    // G.711 mu-law.
    static byte Encode(short pcm)
    {
        const int BIAS = 0x84;
        const int CLIP = 32635;
        int sign = (pcm >> 8) & 0x80;
        int sample = sign != 0 ? -pcm : pcm;
        if (sample > CLIP)
        {
            sample = CLIP;
        }
        sample += BIAS;
        int exponent = 7;
        for (int mask = 0x4000; (sample & mask) == 0 && exponent > 0; exponent--, mask >>= 1)
        {
        }
        int mantissa = (sample >> (exponent + 3)) & 0x0F;
        return (byte)~(sign | (exponent << 4) | mantissa);
    }

    static float[] BuildDecodeTable()
    {
        float[] table = new float[256];
        for (int i = 0; i < 256; i++)
        {
            int u = ~i & 0xFF;
            int sign = u & 0x80;
            int exponent = (u >> 4) & 0x07;
            int mantissa = u & 0x0F;
            int sample = (((mantissa << 3) + 0x84) << exponent) - 0x84;
            table[i] = (sign != 0 ? -sample : sample) / 32768f;
        }
        return table;
    }
}
