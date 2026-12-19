using System;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace PuckPhone;

public enum PhoneAction
{
    Open,
    Up,
    Down,
    Left,
    Right,
    Select,
    Back,
}

// Saved in config.json as Input System key names (see UnityEngine.InputSystem.Key).
public class PhoneKeyBindings
{
    public string open = "UpArrow";
    public string up = "UpArrow";
    public string down = "DownArrow";
    public string left = "LeftArrow";
    public string right = "RightArrow";
    public string select = "Enter";
    public string back = "Backspace";
}

// The phone's keys, as the player bound them in Settings > Controls. Typing keeps Enter,
// Backspace and Esc whatever is bound, since those edit the text.
public static class PhoneInput
{
    public static PhoneKeyBindings Bindings = new PhoneKeyBindings();

    public static readonly PhoneAction[] All =
    {
        PhoneAction.Open,
        PhoneAction.Up,
        PhoneAction.Down,
        PhoneAction.Left,
        PhoneAction.Right,
        PhoneAction.Select,
        PhoneAction.Back,
    };

    static readonly PhoneKeyBindings Defaults = new PhoneKeyBindings();

    public static Key Get(PhoneAction action)
    {
        return Parse(Field(Bindings, action), Field(Defaults, action));
    }

    public static Key Default(PhoneAction action)
    {
        return Parse(Field(Defaults, action), "None");
    }

    public static void Set(PhoneAction action, Key key)
    {
        string name = key.ToString();
        switch (action)
        {
            case PhoneAction.Open:
                Bindings.open = name;
                break;
            case PhoneAction.Up:
                Bindings.up = name;
                break;
            case PhoneAction.Down:
                Bindings.down = name;
                break;
            case PhoneAction.Left:
                Bindings.left = name;
                break;
            case PhoneAction.Right:
                Bindings.right = name;
                break;
            case PhoneAction.Select:
                Bindings.select = name;
                break;
            case PhoneAction.Back:
                Bindings.back = name;
                break;
        }
    }

    // Binds the key, and hands the action's old key to whichever phone action had this one, so
    // no two actions share a key. Open may share with Up, since it only works while closed.
    public static void Rebind(PhoneAction action, Key key)
    {
        Key old = Get(action);
        foreach (PhoneAction other in All)
        {
            if (other != action && Get(other) == key && !Sharable(action, other))
            {
                Set(other, old);
            }
        }
        Set(action, key);
    }

    public static void ResetAll()
    {
        foreach (PhoneAction action in All)
        {
            Set(action, Default(action));
        }
    }

    static bool Sharable(PhoneAction a, PhoneAction b)
    {
        return a == PhoneAction.Open || b == PhoneAction.Open;
    }

    public static bool Pressed(Keyboard keyboard, PhoneAction action)
    {
        Key key = Get(action);
        if (key == Key.Enter && keyboard.numpadEnterKey.wasPressedThisFrame)
        {
            return true;
        }
        KeyControl control = Control(keyboard, key);
        return control != null && control.wasPressedThisFrame;
    }

    public static bool Held(Keyboard keyboard, PhoneAction action)
    {
        KeyControl control = Control(keyboard, Get(action));
        return control != null && control.isPressed;
    }

    static KeyControl Control(Keyboard keyboard, Key key)
    {
        if (keyboard == null || key == Key.None)
        {
            return null;
        }
        try
        {
            return keyboard[key];
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public static string ActionName(PhoneAction action)
    {
        switch (action)
        {
            case PhoneAction.Open:
                return "Open phone";
            case PhoneAction.Up:
                return "Up";
            case PhoneAction.Down:
                return "Down";
            case PhoneAction.Left:
                return "Left";
            case PhoneAction.Right:
                return "Right";
            case PhoneAction.Select:
                return "Select";
            default:
                return "Back";
        }
    }

    // "Up arrow", "Backspace", "F", "Numpad 5".
    public static string KeyName(PhoneAction action)
    {
        return KeyName(Get(action));
    }

    public static string KeyName(Key key)
    {
        string raw = key.ToString();
        if (raw.StartsWith("Digit"))
        {
            return raw.Substring(5);
        }
        System.Text.StringBuilder name = new System.Text.StringBuilder();
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            bool wordStart = i > 0 && (char.IsUpper(c) || (char.IsDigit(c) && !char.IsDigit(raw[i - 1])));
            if (wordStart)
            {
                name.Append(' ');
                c = char.ToLowerInvariant(c);
            }
            name.Append(c);
        }
        return name.ToString();
    }

    // The key's control path ending, for matching game bindings such as "<Keyboard>/backspace".
    public static string PathName(Key key)
    {
        KeyControl control = Control(Keyboard.current, key);
        return control != null ? control.name : key.ToString();
    }

    static string Field(PhoneKeyBindings bindings, PhoneAction action)
    {
        switch (action)
        {
            case PhoneAction.Open:
                return bindings.open;
            case PhoneAction.Up:
                return bindings.up;
            case PhoneAction.Down:
                return bindings.down;
            case PhoneAction.Left:
                return bindings.left;
            case PhoneAction.Right:
                return bindings.right;
            case PhoneAction.Select:
                return bindings.select;
            default:
                return bindings.back;
        }
    }

    static Key Parse(string name, string fallback)
    {
        if (!string.IsNullOrEmpty(name) && Enum.TryParse(name, true, out Key key) && key != Key.None)
        {
            return key;
        }
        return Enum.TryParse(fallback, true, out Key backup) ? backup : Key.None;
    }
}
