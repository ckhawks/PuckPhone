# Making apps for PuckPhone

Any client mod can add apps to the phone. They show up in a **Mod Apps** folder on the home screen, which only exists while at least one app is registered.

You copy one file, [`PhoneApps.cs`](PhoneApps.cs), into your mod. You don't reference `PuckPhone.dll`, load order doesn't matter, and without PuckPhone installed your mod still loads and the apps do nothing.

## Quick start

```csharp
using PuckPhoneApps;

public class Plugin : IPuckPlugin
{
    PhoneApp app;

    public bool OnEnable()
    {
        app = new HelloApp();
        PhoneApps.Register(app);
        return true;
    }

    public bool OnDisable()
    {
        PhoneApps.Unregister(app);
        return true;
    }
}

class HelloApp : PhoneApp
{
    public override string Name => "Hello";
    public override string IconTop => "#ff7a59";
    public override string IconBottom => "#e0368a";
    public override PhoneScreen CreateScreen() => new HelloScreen();
}

class HelloScreen : PhoneScreen
{
    int count;

    protected override void Build()
    {
        Header("Hello");
        Row("Press me", "Pressed " + count + " times", action: () =>
        {
            count++;
            Rebuild();
        });
    }
}
```

[`example/`](example) is a complete mod with two apps: Notes (list, typing, second screen, badge) and Reflex (a small game with its own drawing).

## Things to know

- **No cursor.** Arrow keys move, Enter selects, Backspace goes back (players can rebind these). Use `Row` or `Item` for anything selectable, or override `OnNavigate`, `OnSelect` and `OnBack`.
- **`Build()` starts from empty every time.** Keep state in fields and call `Rebuild()` when it changes. For something that moves every frame, change the elements in `Tick()` instead of rebuilding.
- **`Tick()` stops** while the phone is down or a call covers your app.
- **`CreateScreen()` runs on each open**, so state in the screen is lost when the player leaves. Keep what should last on your `PhoneApp`, and save it to your own file if it should survive a restart.
- **Phones differ in size and color.** Lay out from `Size`, and use `TextColor`, `AccentColor` and the others, since some themes are light.
- **`CapturesKeyboard`** gives you letter keys, but the player can't skate, look around or chat while your screen is showing.
- **Games can use the mouse.** With `CapturesKeyboard` on, read `Mouse.current.delta` and the buttons in `Tick()`. There is still no cursor to click things with.
- **Landscape.** Override `Landscape` and return true to turn the phone on its side while that screen shows. `Size` is wide then, and the status bar is hidden. It turns back by itself for calls and when the player leaves.
- **Esc opens the pause menu** unless you override `OnEscape` and return true. Return true only when you used it, so the player can still reach the pause menu.
- **If your code throws**, the phone logs it and closes your app. Look for `[PuckPhone] App "<name>"` in the game log.
- **Main thread only.** After a web request on a background thread, get back to the main thread before touching the screen.

## What apps can't do

The API has no access to the player's contacts, texts, calls or relay connection, and apps can't send data to other players through the phone. If your app needs multiplayer, bring your own server or a server mod.

## License

Everything in this folder is MIT licensed: copy it, change it and ship it in your mod. The rest of the PuckPhone repo is not, see the main `LICENSE`.

## Compatibility

`PhoneApps.cs` keeps working with later PuckPhone versions; a newer copy is only needed for new features. The two sides share a list stored under `PuckPhone.Apps` on the AppDomain; the contract is described in `src/ModApps.cs`.
