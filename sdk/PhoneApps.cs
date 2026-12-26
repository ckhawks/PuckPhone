// PuckPhone app SDK, version 1.
//
// Copy this file into your mod to add apps to PuckPhone. You don't reference PuckPhone.dll, your mod
// works whether it loads before or after the phone, and without PuckPhone it does nothing.
// Guide: https://github.com/ckhawks/PuckPhone/tree/main/sdk
// Copyright (c) 2026 ckhawks, MIT license (sdk/LICENSE there): copy, change and ship it with your
// mod, and leave these lines in.
//
// Everything here runs on Unity's main thread. Don't call it from a background thread.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhoneApps
{
    // Call Register from your plugin's OnEnable and Unregister from OnDisable.
    internal static class PhoneApps
    {
        const string REGISTRY_KEY = "PuckPhone.Apps";

        public static void Register(PhoneApp app)
        {
            ObservableCollection<Dictionary<string, object>> registry = Registry();
            for (int i = registry.Count - 1; i >= 0; i--)
            {
                object id;
                if (registry[i].TryGetValue("id", out id) && app.Id.Equals(id))
                {
                    registry.RemoveAt(i);
                }
            }
            registry.Add(app.MakeEntry());
        }

        public static void Unregister(PhoneApp app)
        {
            if (app != null && app.Entry != null)
            {
                Registry().Remove(app.Entry);
                app.Entry = null;
            }
        }

        // Whichever loads first, the phone or an app, creates the shared list.
        static ObservableCollection<Dictionary<string, object>> Registry()
        {
            var registry = AppDomain.CurrentDomain.GetData(REGISTRY_KEY) as ObservableCollection<Dictionary<string, object>>;
            if (registry == null)
            {
                registry = new ObservableCollection<Dictionary<string, object>>();
                AppDomain.CurrentDomain.SetData(REGISTRY_KEY, registry);
            }
            return registry;
        }
    }

    // One icon in the phone's Mod Apps folder.
    internal abstract class PhoneApp
    {
        internal Dictionary<string, object> Entry;

        // Shown under the icon. Keep it to about 10 characters.
        public abstract string Name { get; }

        // The screen to show when the app is opened. Called each time, so return a new one.
        public abstract PhoneScreen CreateScreen();

        // Has to be unique across all mods.
        public virtual string Id
        {
            get { return GetType().Assembly.GetName().Name + "/" + GetType().FullName; }
        }

        // Icon background gradient, as "#rrggbb".
        public virtual string IconTop { get { return "#7b8494"; } }
        public virtual string IconBottom { get { return "#454c59"; } }

        // A square picture that fills the icon. Without one, PaintIcon is used, then the first letter of Name.
        public virtual Texture2D Icon { get { return null; } }

        // Draws the icon's symbol in white, in a square of the given size.
        public virtual Action<Painter2D, float> PaintIcon { get { return null; } }

        // The red number on the icon; 0 hides it. Call RefreshBadge when it changes.
        public virtual int Badge { get { return 0; } }

        // True once the phone has picked the app up, a frame after both are loaded.
        public bool IsPhoneRunning
        {
            get { return Host.Of(Entry) != null; }
        }

        // A banner with your app's name on it. Follows the player's Do Not Disturb.
        public void Notify(string text)
        {
            Action<string> notify = Host.Get<Action<string>>(Entry, "notify");
            if (notify != null)
            {
                notify(text);
            }
        }

        public void RefreshBadge()
        {
            Action refresh = Host.Get<Action>(Entry, "refresh");
            if (refresh != null)
            {
                refresh();
            }
        }

        internal Dictionary<string, object> MakeEntry()
        {
            Entry = new Dictionary<string, object>
            {
                { "api", 1 },
                { "id", Id },
                { "name", Name },
                { "top", IconTop },
                { "bottom", IconBottom },
                { "icon", (Func<Texture2D>)(() => Icon) },
                { "badge", (Func<int>)(() => Badge) },
                { "create", (Func<Dictionary<string, object>>)(() =>
                    {
                        PhoneScreen screen = CreateScreen();
                        return screen == null ? null : screen.Entry;
                    })
                },
            };
            if (PaintIcon != null)
            {
                Entry["paint"] = PaintIcon;
            }
            return Entry;
        }
    }

    internal enum PhoneNav
    {
        Up,
        Down,
        Left,
        Right,
    }

    // One screen of your app. Fill it in Build(). Build() runs when the screen opens, when you come back
    // to it and when you call Rebuild(), always from empty, so keep state in fields and not in elements.
    //
    // The phone has no cursor. Rows and items are picked with the arrow keys and Enter.
    //
    // If your code throws, the phone logs it and closes your app.
    internal abstract class PhoneScreen
    {
        internal readonly Dictionary<string, object> Entry;

        protected PhoneScreen()
        {
            Entry = new Dictionary<string, object>
            {
                { "build", (Action)Build },
                { "tick", (Action)Tick },
                { "closed", (Action)OnClosed },
                { "navigate", (Func<int, bool>)(direction => OnNavigate((PhoneNav)direction)) },
                { "select", (Func<bool>)OnSelect },
                { "back", (Func<bool>)OnBack },
                { "escape", (Func<bool>)OnEscape },
                { "keyboard", (Func<bool>)(() => CapturesKeyboard) },
                { "landscape", (Func<bool>)(() => Landscape) },
            };
        }

        // ---- Override these ----

        protected abstract void Build();

        // Every frame while the screen is showing. Stops while the phone is down or a call covers it.
        protected virtual void Tick() { }

        // Return true when you handled the key, or the phone moves the selection, presses it or goes back.
        protected virtual bool OnNavigate(PhoneNav direction) { return false; }
        protected virtual bool OnSelect() { return false; }
        protected virtual bool OnBack() { return false; }

        // Esc. Return true when you used it, or the game's pause menu opens. Not called while the pause
        // menu or chat is up. Only return true when you did something with it: a screen that always
        // does keeps the player out of the pause menu.
        protected virtual bool OnEscape() { return false; }

        // True to read letter keys and mouse movement yourself (Keyboard.current and Mouse.current in
        // Tick). The player can't skate, look around or chat then.
        protected virtual bool CapturesKeyboard { get { return false; } }

        // True to turn the phone on its side while this screen shows. Size is wide then, and the status
        // bar is hidden. To let the player switch, return a field, change it and call Rebuild.
        protected virtual bool Landscape { get { return false; } }

        // The screen is gone for good. Destroy textures and stop work here.
        protected virtual void OnClosed() { }

        // ---- Moving around ----

        protected void Push(PhoneScreen next)
        {
            Call<Dictionary<string, object>>("push", next.Entry);
        }

        // Closes this screen, if it is the one on top.
        protected void Pop()
        {
            Call("pop");
        }

        protected void Rebuild()
        {
            Call("rebuild");
        }

        // ---- Building blocks, for Build() ----

        // Everything goes in here. Any UI Toolkit element works.
        protected VisualElement Root
        {
            get { return Host.Get<VisualElement>(Entry, "root"); }
        }

        // The big title at the top.
        protected void Header(string title)
        {
            Call("header", title);
        }

        // A scrolling list. Rows, sections and notes after this go in it. Row starts one if you didn't.
        protected ScrollView List()
        {
            return Host.Get<Func<ScrollView>>(Entry, "list")();
        }

        // A line the player can pick. key keeps the selection on it when the list changes order.
        protected VisualElement Row(string title, string subtitle = null, string trailing = null, Action action = null, VisualElement lead = null, string key = null)
        {
            return Host.Get<Func<VisualElement, string, string, string, Action, string, VisualElement>>(Entry, "row")(lead, title, subtitle, trailing, action, key);
        }

        protected void Section(string title)
        {
            Call("section", title);
        }

        // Centered gray text, for an empty list or a hint.
        protected void Note(string text)
        {
            Call("note", text);
        }

        // Makes your own element selectable. You add it to Root yourself. highlight(element, on) shows the
        // selection; without it the background turns the accent color.
        protected void Item(VisualElement element, Action action, Action<VisualElement, bool> highlight = null, string key = null)
        {
            Host.Get<Action<VisualElement, Action, Action<VisualElement, bool>, string>>(Entry, "item")(element, action, highlight, key);
        }

        // Items per row, when your items form a grid.
        protected void Columns(int count)
        {
            Call("columns", count);
        }

        // Text in the phone's font, one line. Rich text is off so other players' names can't inject tags.
        protected Label Text(string text, float size, Color color, bool bold = false)
        {
            return Host.Get<Func<string, float, Color, bool, Label>>(Entry, "label")(text, size, color, bold);
        }

        // ---- The phone ----

        // Opens the typing box (300 characters at most). submit gets the text on Enter; Esc cancels.
        protected void Type(string placeholder, Action<string> submit)
        {
            Action<string, Action<string>> type = Host.Get<Action<string, Action<string>>>(Entry, "type");
            if (type != null)
            {
                type(placeholder, submit);
            }
        }

        // "tap", "back", "send" or "receive".
        protected void Sound(string name)
        {
            Call("sound", name);
        }

        // Width and height you have, in points. Phone shapes differ, so lay out from this.
        protected Vector2 Size
        {
            get
            {
                Func<Vector2> size = Host.Get<Func<Vector2>>(Entry, "size");
                return size == null ? Vector2.zero : size();
            }
        }

        protected bool IsVisible
        {
            get
            {
                Func<bool> visible = Host.Get<Func<bool>>(Entry, "visible");
                return visible != null && visible();
            }
        }

        // The player's theme. Some themes are light, so use these and not fixed black or white.
        protected Color TextColor { get { return ThemeColor("text"); } }
        protected Color MutedColor { get { return ThemeColor("muted"); } }
        protected Color ScreenColor { get { return ThemeColor("screen"); } }
        protected Color SurfaceColor { get { return ThemeColor("surface"); } }
        protected Color RaisedColor { get { return ThemeColor("surfaceRaised"); } }
        protected Color DividerColor { get { return ThemeColor("divider"); } }
        protected Color AccentColor { get { return ThemeColor("accent"); } }
        protected Color OnAccentColor { get { return ThemeColor("onAccent"); } }
        protected Color GreenColor { get { return ThemeColor("green"); } }
        protected Color RedColor { get { return ThemeColor("red"); } }

        Color ThemeColor(string name)
        {
            Func<string, Color> color = Host.Get<Func<string, Color>>(Entry, "color");
            return color == null ? Color.white : color(name);
        }

        void Call(string key)
        {
            Action action = Host.Get<Action>(Entry, key);
            if (action != null)
            {
                action();
            }
        }

        void Call<T>(string key, T value)
        {
            Action<T> action = Host.Get<Action<T>>(Entry, key);
            if (action != null)
            {
                action(value);
            }
        }
    }

    // The phone puts its half of the connection under "host" while it is running.
    internal static class Host
    {
        public static Dictionary<string, object> Of(Dictionary<string, object> entry)
        {
            object host;
            return entry != null && entry.TryGetValue("host", out host) ? host as Dictionary<string, object> : null;
        }

        public static T Get<T>(Dictionary<string, object> entry, string key) where T : class
        {
            Dictionary<string, object> host = Of(entry);
            object value;
            return host != null && host.TryGetValue(key, out value) ? value as T : null;
        }
    }
}
