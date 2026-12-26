using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace PuckPhone;

// Apps added by other mods. A mod can't reference PuckPhone.dll: the game loads plugins in no fixed
// order with Assembly.LoadFile, and a mod that loads before the phone would fail for the whole
// session. So app mods compile in sdk/PhoneApps.cs, and both sides meet at a collection stored on
// the AppDomain. Everything in it is a .NET or Unity type, so no assembly needs the other's types.
//
// The keys and delegate types below are the contract with every sdk/PhoneApps.cs already shipped in
// someone's mod. Add keys freely; never rename one or change its type.
public class ModApps : IDisposable
{
    const string REGISTRY_KEY = "PuckPhone.Apps";
    // Goes up only when an app written for the new version could not work on an older phone.
    public const int API_VERSION = 1;

    readonly PhoneRuntime phone;
    readonly ObservableCollection<Dictionary<string, object>> registry;
    readonly List<ModApp> apps = new List<ModApp>();
    bool changed = true;

    public IReadOnlyList<ModApp> All => apps;
    public int TotalBadge => apps.Sum(app => app.Badge);

    public ModApps(PhoneRuntime phone)
    {
        this.phone = phone;
        registry = AppDomain.CurrentDomain.GetData(REGISTRY_KEY) as ObservableCollection<Dictionary<string, object>>;
        if (registry == null)
        {
            registry = new ObservableCollection<Dictionary<string, object>>();
            AppDomain.CurrentDomain.SetData(REGISTRY_KEY, registry);
        }
        registry.CollectionChanged += OnRegistryChanged;
    }

    // Runs inside the other mod's Register call, so it only takes a note.
    void OnRegistryChanged(object sender, NotifyCollectionChangedEventArgs e)
    {
        changed = true;
    }

    public void Tick()
    {
        if (changed)
        {
            changed = false;
            Sync();
        }
        foreach (ModApp app in apps)
        {
            if (app.Crashed)
            {
                CloseScreens(app);
                app.Crashed = false;
                phone.View.Notify(app.Name, "The app stopped working");
            }
        }
    }

    void Sync()
    {
        foreach (ModApp gone in apps.Where(app => !registry.Contains(app.Entry)).ToList())
        {
            apps.Remove(gone);
            gone.Entry.Remove("host");
            CloseScreens(gone);
            Plugin.Log($"App removed: {gone.Name} ({gone.Id})");
        }
        foreach (Dictionary<string, object> entry in registry)
        {
            if (entry == null || apps.Any(app => app.Entry == entry))
            {
                continue;
            }
            ModApp app = new ModApp(entry);
            entry["host"] = new Dictionary<string, object>
            {
                ["api"] = API_VERSION,
                ["notify"] = (Action<string>)(text => Notify(app, text)),
                ["refresh"] = (Action)(() => phone.Data.Touch()),
            };
            apps.Add(app);
            Plugin.Log($"App added: {app.Name} ({app.Id})");
        }
        apps.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        phone.Data.Touch();
    }

    // The title is always the app's name, so an app can't pose as a text from a contact.
    void Notify(ModApp app, string text)
    {
        phone.Audio.Receive();
        phone.View.Notify(app.Name, text ?? "");
    }

    public void Open(ModApp app)
    {
        if (app.Api > API_VERSION)
        {
            phone.View.Push(new ComingSoonScreen(phone, app.Name, "This app needs a newer version of PuckPhone.", "Update needed"));
            return;
        }
        Dictionary<string, object> screen = null;
        try
        {
            screen = app.Get<Func<Dictionary<string, object>>>("create")?.Invoke();
        }
        catch (Exception e)
        {
            app.Fail("CreateScreen", e);
            return;
        }
        if (screen == null)
        {
            app.Fail("CreateScreen", new InvalidOperationException("The app returned no screen."));
            return;
        }
        phone.View.Push(new ModAppScreen(phone, app, screen));
    }

    void CloseScreens(ModApp app)
    {
        phone.View.RemoveScreens(screen => screen is ModAppScreen mine && mine.App == app);
    }

    // The registry stays, so the apps are back when the phone is enabled again.
    public void Dispose()
    {
        registry.CollectionChanged -= OnRegistryChanged;
        foreach (ModApp app in apps)
        {
            app.Entry.Remove("host");
        }
        apps.Clear();
    }
}

public class ModApp
{
    public readonly Dictionary<string, object> Entry;
    public readonly string Id;
    public readonly string Name;
    public readonly int Api;
    // Set when the app throws; its screens close on the next tick.
    public bool Crashed;
    readonly HashSet<string> logged = new HashSet<string>();

    public ModApp(Dictionary<string, object> entry)
    {
        Entry = entry;
        Id = Get<string>("id") ?? "?";
        string name = Get<string>("name");
        Name = string.IsNullOrWhiteSpace(name) ? "App" : name.Trim();
        Api = entry.TryGetValue("api", out object api) && api is int number ? number : 1;
    }

    public T Get<T>(string key) where T : class
    {
        return Read<T>(Entry, key);
    }

    public static T Read<T>(Dictionary<string, object> source, string key) where T : class
    {
        return source.TryGetValue(key, out object value) ? value as T : null;
    }

    public int Badge
    {
        get
        {
            try
            {
                return Get<Func<int>>("badge")?.Invoke() ?? 0;
            }
            catch (Exception e)
            {
                LogOnce("Badge", e);
                return 0;
            }
        }
    }

    public Color IconTop => IconColor("top", "#7b8494");
    public Color IconBottom => IconColor("bottom", "#454c59");

    Color IconColor(string key, string fallback)
    {
        return ColorUtility.TryParseHtmlString(Get<string>(key) ?? "", out Color color) ? color : Ui.Hex(fallback);
    }

    // A picture fills the tile; otherwise the app's own drawing, or its first letter.
    public void FillIcon(VisualElement tile, float size)
    {
        Texture2D picture = null;
        try
        {
            picture = Get<Func<Texture2D>>("icon")?.Invoke();
        }
        catch (Exception e)
        {
            LogOnce("Icon", e);
        }
        if (picture != null)
        {
            tile.style.backgroundImage = new StyleBackground(picture);
            return;
        }
        Action<Painter2D, float> paint = Get<Action<Painter2D, float>>("paint");
        if (paint != null)
        {
            float glyphSize = size * 0.52f;
            VisualElement glyph = Ui.Box();
            Ui.Size(glyph, glyphSize, glyphSize);
            glyph.generateVisualContent += context =>
            {
                try
                {
                    context.painter2D.fillColor = Color.white;
                    context.painter2D.strokeColor = Color.white;
                    paint(context.painter2D, glyphSize);
                }
                catch (Exception e)
                {
                    LogOnce("PaintIcon", e);
                }
            };
            tile.Add(glyph);
            return;
        }
        tile.Add(Ui.Label(Name.Substring(0, 1).ToUpperInvariant(), size * 0.46f, Color.white, FontStyle.Bold));
    }

    public void Fail(string where, Exception e)
    {
        Crashed = true;
        Plugin.LogError($"App \"{Name}\" ({Id}) failed in {where}: {e}");
    }

    // For code that runs on every home screen rebuild.
    void LogOnce(string where, Exception e)
    {
        if (logged.Add(where))
        {
            Plugin.LogError($"App \"{Name}\" ({Id}) failed in {where}: {e}");
        }
    }
}

// One screen of another mod's app. The mod's half is a dictionary of callbacks; this hands it a
// "host" dictionary with the phone's building blocks. An exception in the mod closes the app, not the phone.
public class ModAppScreen : PhoneScreen
{
    public readonly ModApp App;
    readonly Dictionary<string, object> screen;
    bool dead;
    bool building;

    public ModAppScreen(PhoneRuntime phone, ModApp app, Dictionary<string, object> screen) : base(phone)
    {
        App = app;
        this.screen = screen;
        screen["host"] = new Dictionary<string, object>
        {
            ["api"] = ModApps.API_VERSION,
            ["root"] = Root,
            // Navigation.
            ["push"] = (Action<Dictionary<string, object>>)Push,
            ["pop"] = (Action)PopSelf,
            ["rebuild"] = (Action)RebuildIfAlive,
            // Building blocks, called from Build.
            ["header"] = (Action<string>)(title => Header(title ?? "")),
            ["list"] = (Func<ScrollView>)List,
            ["row"] = (Func<VisualElement, string, string, string, Action, string, VisualElement>)Row,
            ["section"] = (Action<string>)(title => SectionLabel(title ?? "")),
            ["note"] = (Action<string>)(text => Empty(text ?? "")),
            ["item"] = (Action<VisualElement, Action, Action<VisualElement, bool>, string>)Item,
            ["columns"] = (Action<int>)(count => Columns = Mathf.Max(1, count)),
            ["label"] = (Func<string, float, Color, bool, Label>)((text, size, color, bold) => Ui.Label(text ?? "", size, color, bold ? FontStyle.Bold : FontStyle.Normal)),
            // The phone.
            ["type"] = (Action<string, Action<string>>)Type,
            ["sound"] = (Action<string>)Sound,
            ["color"] = (Func<string, Color>)ThemeColor,
            ["size"] = (Func<Vector2>)(() => PhoneShape.Current.ContentSize(Landscape)),
            ["visible"] = (Func<bool>)(() => OnScreen),
        };
    }

    bool OnScreen => !dead && PhoneView.IsOpenNow && Root.panel != null;

    public override bool CapturesKeyboard => !dead && screen.TryGetValue("keyboard", out object value) && value is Func<bool> wants && Guard("CapturesKeyboard", wants);

    public override bool Landscape => !dead && Guard("Landscape", ModApp.Read<Func<bool>>(screen, "landscape"));

    // Texts and presence changes would otherwise rebuild a game in the middle of play.
    public override bool FollowsPhoneData => false;

    protected override void Build()
    {
        Columns = 1;
        building = true;
        Guard("Build", ModApp.Read<Action>(screen, "build"));
        building = false;
    }

    // Stops while the phone is down or a call covers the app, so games pause by themselves.
    public override void Tick()
    {
        if (OnScreen)
        {
            Guard("Tick", ModApp.Read<Action>(screen, "tick"));
        }
    }

    public override void Navigate(Nav direction)
    {
        Func<int, bool> navigate = ModApp.Read<Func<int, bool>>(screen, "navigate");
        if (navigate != null && Guard("OnNavigate", () => navigate((int)direction)))
        {
            return;
        }
        base.Navigate(direction);
    }

    public override void Activate()
    {
        if (!Guard("OnSelect", ModApp.Read<Func<bool>>(screen, "select")))
        {
            base.Activate();
        }
    }

    public override bool OnBack()
    {
        return Guard("OnBack", ModApp.Read<Func<bool>>(screen, "back"));
    }

    public override bool OnEscape()
    {
        return Guard("OnEscape", ModApp.Read<Func<bool>>(screen, "escape"));
    }

    public override void OnClosed()
    {
        Guard("OnClosed", ModApp.Read<Action>(screen, "closed"), evenIfDead: true);
        dead = true;
        screen.Remove("host");
    }

    void Push(Dictionary<string, object> next)
    {
        if (!dead && next != null)
        {
            View.Push(new ModAppScreen(Phone, App, next));
        }
    }

    // Only the screen on top can close itself; a late callback must not close something else.
    void PopSelf()
    {
        if (!dead && View.IsTop(this))
        {
            View.Pop();
        }
    }

    // Ignored from inside Build, where it would recurse until the game crashed.
    void RebuildIfAlive()
    {
        if (!dead && !building)
        {
            Rebuild();
        }
    }

    VisualElement Row(VisualElement lead, string title, string subtitle, string trailing, Action action, string key)
    {
        if (Scroll == null)
        {
            List();
        }
        return ListRow(lead, title ?? "", subtitle, trailing, () => Guard("a row's action", action), key);
    }

    void Item(VisualElement element, Action action, Action<VisualElement, bool> highlight, string key)
    {
        Action<VisualElement, bool> guarded = null;
        if (highlight != null)
        {
            guarded = (target, on) => Guard("an item's highlight", () => highlight(target, on));
        }
        AddItem(element, () => Guard("an item's action", action), guarded, key);
    }

    void Type(string placeholder, Action<string> submit)
    {
        if (OnScreen)
        {
            View.BeginTyping(placeholder ?? "", text => Guard("a typing callback", () => submit?.Invoke(text)));
        }
    }

    void Sound(string name)
    {
        switch (name)
        {
            case "tap":
                Phone.Audio.Tap();
                break;
            case "back":
                Phone.Audio.Back();
                break;
            case "send":
                Phone.Audio.Send();
                break;
            case "receive":
                Phone.Audio.Receive();
                break;
        }
    }

    static Color ThemeColor(string name)
    {
        switch (name)
        {
            case "muted":
                return Ui.Muted;
            case "screen":
                return Ui.ScreenDark;
            case "surface":
                return Ui.Surface;
            case "surfaceRaised":
                return Ui.SurfaceRaised;
            case "divider":
                return Ui.Divider;
            case "accent":
                return Ui.Accent;
            case "onAccent":
                return Ui.OnAccent;
            case "green":
                return Ui.Green;
            case "red":
                return Ui.Red;
            default:
                return Ui.Text;
        }
    }

    void Guard(string where, Action action, bool evenIfDead = false)
    {
        if (action == null || (dead && !evenIfDead))
        {
            return;
        }
        try
        {
            action();
        }
        catch (Exception e)
        {
            dead = true;
            App.Fail(where, e);
        }
    }

    bool Guard(string where, Func<bool> action)
    {
        bool result = false;
        Guard(where, () =>
        {
            result = action != null && action();
        });
        return result;
    }
}
