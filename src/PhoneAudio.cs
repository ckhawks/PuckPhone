using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Networking;

namespace PuckPhone;

// Ringtone and UI sounds. The default sounds are synthesized here, so the mod ships no audio.
// A file dropped in the ringtones folder replaces the ringtone.
public class PhoneAudio
{
    const int RATE = 44100;

    readonly AudioSource ringSource;
    readonly AudioSource uiSource;
    readonly AudioClip tap;
    readonly AudioClip back;
    readonly AudioClip send;
    readonly AudioClip receive;
    readonly AudioClip hangup;
    readonly AudioClip shutter;
    AudioClip ringtone;

    // The built-in ring, used for other players' phones in the rink (custom files stay local).
    public AudioClip DefaultRing { get; private set; }

    public void SetVolume(float volume)
    {
        ringSource.volume = volume;
        uiSource.volume = volume * 0.5f;
    }

    public PhoneAudio(MonoBehaviour host, float volume)
    {
        ringSource = host.gameObject.AddComponent<AudioSource>();
        ringSource.loop = true;
        ringSource.spatialBlend = 0;
        ringSource.volume = volume;
        uiSource = host.gameObject.AddComponent<AudioSource>();
        uiSource.spatialBlend = 0;
        uiSource.volume = volume * 0.5f;

        tap = Tone("tap", new[] { 1760f }, 0.035f, 0.02f, 60f);
        back = Tone("back", new[] { 1320f }, 0.035f, 0.02f, 60f);
        send = Sweep("send", 600f, 1600f, 0.16f);
        receive = Tone("receive", new[] { 1046.5f, 1568f }, 0.11f, 0.0f, 14f);
        hangup = Tone("hangup", new[] { 660f, 440f }, 0.14f, 0.02f, 10f);
        shutter = Shutter();
        ringtone = DefaultRingtone();
        DefaultRing = ringtone;

        host.StartCoroutine(LoadCustomRingtone());
    }

    // Do Not Disturb: no ringing and no new-message sound. Taps and UI sounds still play.
    public bool Silent;

    public void Tap() => uiSource.PlayOneShot(tap);
    public void Back() => uiSource.PlayOneShot(back);
    public void Send() => uiSource.PlayOneShot(send);
    public void Receive()
    {
        if (!Silent)
        {
            uiSource.PlayOneShot(receive);
        }
    }
    public void Hangup() => uiSource.PlayOneShot(hangup);
    public void ShutterClick() => uiSource.PlayOneShot(shutter, 1.6f);

    readonly System.Collections.Generic.Dictionary<int, AudioClip> notes = new System.Collections.Generic.Dictionary<int, AudioClip>();

    // A piano-ish note: a few decaying harmonics. midi 60 = middle C. Clips are cached.
    public void PlayNote(int midi)
    {
        if (!notes.TryGetValue(midi, out AudioClip clip))
        {
            float freq = 440f * Mathf.Pow(2f, (midi - 69) / 12f);
            float length = 1.6f;
            float[] data = new float[(int)(RATE * length)];
            for (int i = 0; i < data.Length; i++)
            {
                float t = (float)i / RATE;
                float attack = Mathf.Min(1f, t / 0.005f);
                float body = Mathf.Sin(2 * Mathf.PI * freq * t) * Mathf.Exp(-t * 2.2f)
                    + 0.45f * Mathf.Sin(4 * Mathf.PI * freq * t) * Mathf.Exp(-t * 3.5f)
                    + 0.2f * Mathf.Sin(6 * Mathf.PI * freq * t) * Mathf.Exp(-t * 5f)
                    + 0.08f * Mathf.Sin(8 * Mathf.PI * freq * t) * Mathf.Exp(-t * 7f);
                data[i] = body * attack * 0.22f;
            }
            clip = Clip("note" + midi, data);
            notes[midi] = clip;
        }
        uiSource.PlayOneShot(clip, 2f);
    }

    public void StartRinging()
    {
        if (Silent || (ringSource.isPlaying && ringSource.loop))
        {
            return;
        }
        ringSource.loop = true;
        ringSource.clip = ringtone;
        ringSource.Play();
    }

    // Plays the ringtone once, for the Settings screen.
    public void StartRingingPreview()
    {
        ringSource.loop = false;
        ringSource.clip = ringtone;
        ringSource.Play();
    }

    public void StopRinging()
    {
        ringSource.Stop();
    }

    IEnumerator LoadCustomRingtone()
    {
        string folder = PhoneConfig.RingtoneDirectory;
        try
        {
            Directory.CreateDirectory(folder);
            string readme = Path.Combine(folder, "README.txt");
            if (!File.Exists(readme))
            {
                File.WriteAllText(readme, "Drop your own ringtone here as a .wav, .ogg or .mp3 file.\r\nPuckPhone uses the first file it finds (alphabetical). With no file, it plays its built-in ring.\r\n");
            }
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not create the ringtone folder: {e.Message}");
        }
        if (!Directory.Exists(folder))
        {
            yield break;
        }
        string file = Directory.GetFiles(folder)
            .Where(f => TypeFor(f) != AudioType.UNKNOWN)
            .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        if (file == null)
        {
            yield break;
        }
        using UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip("file:///" + file.Replace('\\', '/'), TypeFor(file));
        yield return request.SendWebRequest();
        if (request.result != UnityWebRequest.Result.Success)
        {
            Plugin.LogError($"Could not load ringtone {file}: {request.error}");
            yield break;
        }
        AudioClip clip = DownloadHandlerAudioClip.GetContent(request);
        if (clip != null)
        {
            ringtone = clip;
            Plugin.Log($"Using ringtone {Path.GetFileName(file)}");
        }
    }

    static AudioType TypeFor(string file)
    {
        switch (Path.GetExtension(file).ToLowerInvariant())
        {
            case ".wav":
                return AudioType.WAV;
            case ".ogg":
                return AudioType.OGGVORBIS;
            case ".mp3":
                return AudioType.MPEG;
            default:
                return AudioType.UNKNOWN;
        }
    }

    // Original melody: a bright rising pattern played twice, then a rest.
    static AudioClip DefaultRingtone()
    {
        float[] notes =
        {
            659.25f,
            783.99f,
            1046.5f,
            987.77f,
            783.99f,
            1046.5f,
        };
        const float noteLength = 0.13f;
        const float total = 2.4f;
        float[] data = new float[(int)(RATE * total)];
        for (int repeat = 0; repeat < 2; repeat++)
        {
            float offset = repeat * (notes.Length * noteLength + 0.08f);
            for (int n = 0; n < notes.Length; n++)
            {
                AddNote(data, notes[n], offset + n * noteLength, noteLength * 1.6f, 9f, 0.32f);
            }
        }
        return Clip("ringtone", data);
    }

    static AudioClip Tone(string name, float[] freqs, float noteLength, float gap, float decay)
    {
        float[] data = new float[(int)(RATE * (freqs.Length * (noteLength + gap) + 0.05f))];
        for (int i = 0; i < freqs.Length; i++)
        {
            AddNote(data, freqs[i], i * (noteLength + gap), noteLength, decay, 0.35f);
        }
        return Clip(name, data);
    }

    static AudioClip Sweep(string name, float from, float to, float length)
    {
        float[] data = new float[(int)(RATE * length)];
        double phase = 0;
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / data.Length;
            float freq = Mathf.Lerp(from, to, t * t);
            phase += 2 * Math.PI * freq / RATE;
            float envelope = Mathf.Sin(Mathf.PI * t);
            data[i] = (float)Math.Sin(phase) * envelope * 0.22f;
        }
        return Clip(name, data);
    }

    // Camera shutter: two short clicks of filtered noise (blades closing, then opening) over a
    // low thump from the body.
    static AudioClip Shutter()
    {
        float[] data = new float[(int)(RATE * 0.16f)];
        System.Random random = new System.Random(7);
        float low = 0;
        for (int i = 0; i < data.Length; i++)
        {
            float t = (float)i / RATE;
            float noise = (float)(random.NextDouble() * 2 - 1);
            // One-pole low-pass keeps the clicks from sounding like hiss.
            low += (noise - low) * 0.35f;
            float first = Mathf.Exp(-t * 140f);
            float second = t >= 0.06f ? Mathf.Exp(-(t - 0.06f) * 110f) * 0.8f : 0f;
            float thump = Mathf.Sin(2 * Mathf.PI * 170f * t) * Mathf.Exp(-t * 45f) * 0.35f;
            data[i] = (low * (first + second) * 0.9f + thump) * 0.5f;
        }
        return Clip("shutter", data);
    }

    // A soft mallet-like note: sine plus a quiet octave, fast attack, exponential decay.
    static void AddNote(float[] data, float freq, float start, float length, float decay, float gain)
    {
        int first = (int)(start * RATE);
        int count = (int)(length * RATE);
        for (int i = 0; i < count && first + i < data.Length; i++)
        {
            float t = (float)i / RATE;
            float attack = Mathf.Min(1f, t / 0.004f);
            float envelope = attack * Mathf.Exp(-t * decay);
            float wave = Mathf.Sin(2 * Mathf.PI * freq * t) + 0.25f * Mathf.Sin(4 * Mathf.PI * freq * t);
            data[first + i] += wave * envelope * gain;
        }
    }

    static AudioClip Clip(string name, float[] data)
    {
        AudioClip clip = AudioClip.Create("PuckPhone." + name, data.Length, 1, RATE, false);
        clip.SetData(data, 0);
        return clip;
    }
}
