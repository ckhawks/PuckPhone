using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UIElements;

namespace PuckPhone;

// A one-octave-and-a-bit piano. A S D F G H J K L ; are the white keys, W E T Y U O P the black
// keys, Left/Right shift the octave. While open it takes the keyboard (no skating or chat) and
// turns the phone on its side, so the keys are wide.
public class PianoScreen : PhoneScreen
{
    // Keyboard key -> semitone above the octave's C.
    static readonly (Key key, int semitone)[] Map =
    {
        (Key.A, 0),
        (Key.W, 1),
        (Key.S, 2),
        (Key.E, 3),
        (Key.D, 4),
        (Key.F, 5),
        (Key.T, 6),
        (Key.G, 7),
        (Key.Y, 8),
        (Key.H, 9),
        (Key.U, 10),
        (Key.J, 11),
        (Key.K, 12),
        (Key.O, 13),
        (Key.L, 14),
        (Key.P, 15),
        (Key.Semicolon, 16),
    };

    static readonly int[] WhiteSemitones = { 0, 2, 4, 5, 7, 9, 11, 12, 14, 16 };
    static readonly string[] WhiteLabels = { "A", "S", "D", "F", "G", "H", "J", "K", "L", ";" };
    static readonly (int semitone, int afterWhite, string label)[] Blacks =
    {
        (1, 0, "W"),
        (3, 1, "E"),
        (6, 3, "T"),
        (8, 4, "Y"),
        (10, 5, "U"),
        (13, 7, "O"),
        (15, 8, "P"),
    };

    public override bool CapturesKeyboard => true;
    public override bool Landscape => true;

    int octave = 4;
    readonly Dictionary<int, VisualElement> keyViews = new Dictionary<int, VisualElement>();
    readonly Dictionary<int, float> litUntil = new Dictionary<int, float>();
    Label octaveLabel;

    public PianoScreen(PhoneRuntime phone) : base(phone)
    {
    }

    protected override void Build()
    {
        // Title, octave keys and octave share one line, so the piano gets the height.
        VisualElement top = Ui.Row();
        top.style.justifyContent = Justify.SpaceBetween;
        Ui.Padding(top, 8, 16);
        top.Add(Ui.Label("Piano", 20, Ui.Text, FontStyle.Bold));
        top.Add(Ui.Label(PhoneInput.KeyName(PhoneAction.Left) + " / " + PhoneInput.KeyName(PhoneAction.Right) + "  octave", 11, Ui.Muted));
        octaveLabel = Ui.Label("", 12, Ui.Text, FontStyle.Bold);
        top.Add(octaveLabel);
        Root.Add(top);
        UpdateOctaveLabel();

        VisualElement keys = Ui.Box();
        keys.style.flexGrow = 1;
        keys.style.marginLeft = 12;
        keys.style.marginRight = 12;
        keys.style.marginBottom = 14;
        Root.Add(keys);
        keyViews.Clear();

        float whiteWidth = 100f / WhiteSemitones.Length;
        for (int i = 0; i < WhiteSemitones.Length; i++)
        {
            VisualElement key = Ui.Abs(Ui.Box(), top: 0, bottom: 0);
            key.style.left = Length.Percent(i * whiteWidth);
            key.style.width = Length.Percent(whiteWidth);
            key.style.backgroundColor = Color.white;
            Ui.Border(key, 1, new Color(0, 0, 0, 0.25f));
            Ui.Radius(key, 0, 0, 6, 6);
            key.style.justifyContent = Justify.FlexEnd;
            key.style.alignItems = Align.Center;
            // Solid: the game blends in linear color, where see-through black on white nearly vanishes.
            Label label = Ui.Label(WhiteLabels[i], 13, new Color(0.3f, 0.31f, 0.35f));
            label.style.marginBottom = 6;
            key.Add(label);
            keys.Add(key);
            keyViews[WhiteSemitones[i]] = key;
        }
        foreach ((int semitone, int afterWhite, string text) in Blacks)
        {
            VisualElement key = Ui.Abs(Ui.Box(), top: 0);
            key.style.height = Length.Percent(60);
            key.style.left = Length.Percent((afterWhite + 1) * whiteWidth - whiteWidth * 0.3f);
            key.style.width = Length.Percent(whiteWidth * 0.6f);
            key.style.backgroundColor = new Color(0.08f, 0.08f, 0.1f, 1f);
            Ui.Radius(key, 0, 0, 4, 4);
            key.style.justifyContent = Justify.FlexEnd;
            key.style.alignItems = Align.Center;
            Label label = Ui.Label(text, 12, new Color(1, 1, 1, 0.55f));
            label.style.marginBottom = 4;
            key.Add(label);
            keys.Add(key);
            keyViews[semitone] = key;
        }
    }

    void UpdateOctaveLabel()
    {
        if (octaveLabel != null)
        {
            octaveLabel.text = "Octave " + octave;
        }
    }

    public override void Navigate(Nav direction)
    {
        if (direction == Nav.Left && octave > 2)
        {
            octave--;
        }
        else if (direction == Nav.Right && octave < 6)
        {
            octave++;
        }
        UpdateOctaveLabel();
    }

    public override void Activate()
    {
    }

    public override void Tick()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }
        foreach ((Key key, int semitone) in Map)
        {
            KeyControl control = keyboard[key];
            if (control != null && control.wasPressedThisFrame)
            {
                Phone.Audio.PlayNote(12 * (octave + 1) + semitone);
                litUntil[semitone] = Time.unscaledTime + 0.18f;
            }
        }
        foreach (KeyValuePair<int, VisualElement> pair in keyViews)
        {
            bool lit = litUntil.TryGetValue(pair.Key, out float until) && until > Time.unscaledTime;
            bool black = System.Array.IndexOf(WhiteSemitones, pair.Key) < 0;
            Color color = lit ? Ui.Blue : black ? new Color(0.08f, 0.08f, 0.1f, 1f) : Color.white;
            if (pair.Value.resolvedStyle.backgroundColor != color)
            {
                pair.Value.style.backgroundColor = color;
            }
        }
    }
}
