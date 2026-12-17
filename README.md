# PuckPhone

A GTA-style phone for Puck. Pull it up mid-game with the Up arrow, text and FaceTime players on other servers. Client-only mod; everything cross-server goes through a relay (puckstats `/phone` later, a local mock for now).

## Controls

| Key | Phone down | Phone up |
| --- | --- | --- |
| Up arrow | Open | Move up |
| Down / Left / Right | | Move |
| Enter | Answer a ringing call | Select |
| Backspace | | Back (closes from home) |
| Esc | | Cancel typing |

Skating and the stick keep working while the phone is up. Typing a message takes the keyboard until you press Enter or Esc.

## Numbers

`TRL-48217`: a 2-4 letter area tag, then 5 digits from your Steam ID. Tags are puckstats community acronyms plus defaults (`PUCK`, `PUCH`, regions). `SRV` is reserved. Changing area keeps your digits.

## Running locally

1. Start the mock relay:
   ```
   cd tools/mock-relay
   npm install
   npm start
   ```
2. `dotnet build -c Release` copies the DLL to `Puck/Plugins/PuckPhone`.
3. Launch Puck. The config is written to `Puck/config/PuckPhone/config.json` on first run (`relayUrl`, `phoneScale`, `leftSide`, `ringVolume`).

The mock relay adds **Test Buddy** (`PUCK-00042`) to every new player. It texts back, answers calls after a few rings, and calls you if you text it "call me".

`node tools/mock-relay/smoke.mjs` checks the relay protocol end to end (see the comment at the top of the file).

## Ringtone

Put a `.wav`, `.ogg` or `.mp3` in `Puck/Plugins/PuckPhone/ringtones/`. Without one, the built-in ring (synthesized in code) plays.

## Layout

- `src/PhoneRuntime.cs` relay messages to state, actions the screens call
- `src/RelayClient.cs` WebSocket on background tasks, queued to the main thread
- `src/ui/` the phone frame, screen stack, input, icons, gradients
- `src/screens/` home, setup, contacts, messages, FaceTime, call, settings
- `src/QuickReplies.cs` contextual canned replies (unit tested in `tests/`)
- `tools/mock-relay/` the local relay

## Not done yet

- Video: the call screen shows the caller's avatar, no camera feed.
- Real relay in puckstats `socket` (Steam ticket auth, Postgres storage, community area tags).
- Other players seeing your phone, ringtone in the rink, dropping your phone.
- Camera, Maps, directory, blocking and reporting.
