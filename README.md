# PuckPhone

A GTA-style phone for Puck. Pull it up mid-game with the Up arrow, text and FaceTime players on other servers. Client-only mod; everything cross-server goes through the puckstats relay (`wss://puckstats.io/phone`, source in the puckstats repo under `socket/src/phone/`).

## Controls

| Key | Phone down | Phone up |
| --- | --- | --- |
| Up arrow | Open | Move up |
| Down / Left / Right | | Move |
| Enter | Answer a ringing call | Select |
| Backspace | | Back (closes from home) |
| Esc | | Cancel typing |

These are the defaults. Settings > Controls rebinds Open, the four directions, Select and Back (stored under `keys` in config.json); typing always uses Enter, Backspace and Esc.

Skating and the stick keep working while the phone is up. Typing a message takes the keyboard until you press Enter or Esc.

## Numbers

`TRL-48217`: a 2-4 letter area tag, then 5 digits from your Steam ID. Tags are puckstats community acronyms plus defaults (`PUCK`, `PUCH`, regions). `SRV` is reserved. Changing area keeps your digits.

## Running locally

The default `relayUrl` is the live relay. For offline work, point it at a local relay: the puckstats relay in memory mode (`PHONE_STORE=memory PHONE_TRUST_STEAMID=true`, see `docs/phone.md` there), or the frozen mock below.

1. Start the mock relay:
   ```
   cd tools/mock-relay
   npm install
   npm start
   ```
2. `dotnet build -c Release` copies the DLL to `Puck/Plugins/PuckPhone/B1692` (`-p:SkipInstall=true` skips the copy). The game's DLLs are not in this repo: first create `libs/` and copy every DLL from your b1692 `Puck_Data/Managed` into it. For b1572, build with `-p:PuckBuild=1572 -p:LibsDir=<b1572 Managed DLLs>`.
3. Launch Puck. The config is written to `Puck/config/PuckPhone/config.json` on first run (`relayUrl`, `phoneScale`, `leftSide`, `ringVolume`).

The mock relay adds **Test Buddy** (`PUCK-00042`) to every new player. It texts back, answers calls after a few rings, and calls you if you text it "call me".

`node tools/mock-relay/smoke.mjs` checks the relay protocol end to end (see the comment at the top of the file).

## Ringtone

Put a `.wav`, `.ogg` or `.mp3` in `Puck/config/PuckPhone/ringtones/` (created on first run). Without one, the built-in ring (synthesized in code) plays.

## Layout

- `src/PhoneRuntime.cs` relay messages to state, actions the screens call
- `src/RelayClient.cs` WebSocket on background tasks, queued to the main thread
- `src/ui/` the phone frame, screen stack, input, icons, gradients
- `src/screens/` home, setup, contacts, messages, FaceTime, call, settings
- `src/QuickReplies.cs` contextual canned replies (unit tested in `tests/`)
- `tools/mock-relay/` the local relay

## Apps from other mods

Other client mods can add apps to the phone by copying in one file. See `sdk/README.md` for the guide and `sdk/example/` for a working mod. The phone's half is `src/ModApps.cs`.

## Phone jammer (server mod)

`jammer/` is PuckPhoneJammer, a separate server-only mod. A server running it turns PuckPhone off for everyone on it: the phone won't open, calls hang up, incoming calls get busy, and texts arrive silently. Leaving the server turns the phone back on. Nothing to configure.

How it works: on joining, PuckPhone sends the Netcode named message `PuckPhone/JamCheck` to the server; the jammer answers `PuckPhone/Jammed`. A server without it never answers. The client half is `src/Jammer.cs`.

Build with `dotnet build jammer/PuckPhoneJammer.csproj -c Release` and put `PuckPhoneJammer.dll` in the server's `Plugins/PuckPhoneJammer/B<build>/`. It does nothing on a client. It is honor-system: a modified PuckPhone can ignore it.

## Workshop

`workshop/description.txt` is the Steam Workshop description (BBCode).

## License

You can read the code, build it for yourself and send changes, but please don't re-upload PuckPhone or modified versions of it to the Workshop or anywhere else. See `LICENSE`. The `sdk/` folder is MIT licensed so app makers can ship it in their mods. The Inter font in `assets/fonts/` is under the SIL Open Font License, see `assets/fonts/OFL.txt`.
