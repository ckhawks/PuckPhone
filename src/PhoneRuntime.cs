using System;
using System.Linq;
using Newtonsoft.Json.Linq;
using Steamworks;
using UnityEngine;

namespace PuckPhone;

// Owns the relay connection, the data, the sounds and the view, and turns relay messages into state.
public class PhoneRuntime : MonoBehaviour
{
    public static PhoneRuntime Instance { get; private set; }

    public PhoneConfig Config { get; private set; }
    public PhoneData Data { get; private set; }
    public PhoneAudio Audio { get; private set; }
    public GameWatcher Game { get; private set; }
    public PhoneEmotes Emotes { get; private set; }
    public RinkPresence Rink { get; private set; }
    public PhoneAvatars Avatars { get; private set; }
    public PhoneDating Dating { get; private set; }
    // Status line and stories (src/social).
    public PhoneSocial Social { get; private set; }
    public PhonePhotos Photos { get; private set; }
    // Off on servers running PuckPhoneJammer.
    public Jammer Jammer { get; private set; }
    // Apps other mods added.
    public ModApps Apps { get; private set; }
    float nextStateCheck;
    string lastStateSent = "";
    string rinkServer = "";
    public PhoneView View { get; private set; }

    RelayClient relay;
    public VideoCapture Video { get; private set; }
    // One receiver per person sending video (several on a group call).
    public readonly System.Collections.Generic.Dictionary<string, VideoReceiver> RemoteVideos = new System.Collections.Generic.Dictionary<string, VideoReceiver>();
    public VideoReceiver RemoteVideo => RemoteVideos.TryGetValue(SoleOther(), out VideoReceiver v) ? v : null;
    public CallAudio CallVoice { get; private set; }
    public RinkAudio RinkSound { get; private set; }
    int lastSentFrameBytes;
    bool helloSent;
    string lastServerKey = "";
    float nextPresenceCheck;
    float callEndedHideAt = -1;
    float authInitAt;
    int authRetries;
    bool authInitDone;
    bool authFailed;
    float outgoingTimeoutAt = -1;
    const float OUTGOING_TIMEOUT = 35f;

    void Awake()
    {
        Instance = this;
        Config = PhoneConfig.Load();
        Config.keys ??= new PhoneKeyBindings();
        PhoneInput.Bindings = Config.keys;
        Data = new PhoneData();
        Audio = new PhoneAudio(this, Config.ringVolume);
        Audio.Silent = Config.doNotDisturb;
        Game = new GameWatcher();
        Emotes = new PhoneEmotes(this, Config.emoteBaseUrl, () => Data.Touch());
        Rink = new RinkPresence(Audio.DefaultRing);
        Avatars = new PhoneAvatars(() => Data.Touch(), AvatarWanted);
        View = new PhoneView(this);
        Dating = new PhoneDating(this, SendOrComplain);
        relay = new RelayClient(Config.relayUrl);
        relay.Start();
        Social = new PhoneSocial(this, message => relay.Send(message));
        Photos = new PhonePhotos(this, message => relay.Send(message));
        Jammer = new Jammer(OnJammed);
        Apps = new ModApps(this);
        authInitAt = Time.unscaledTime + 1f;
        Plugin.Log($"Relay: {Config.relayUrl}");
        LogKeyConflicts();
    }

    // The phone reads its keys directly. Report any game action bound to them.
    public static void LogKeyConflicts()
    {
        string[] keys = PhoneInput.All
            .Select(action => "/" + PhoneInput.PathName(PhoneInput.Get(action)))
            .Distinct()
            .ToArray();
        try
        {
            foreach (UnityEngine.InputSystem.InputAction action in UnityEngine.InputSystem.InputSystem.actions)
            {
                if (action.name.StartsWith("Arrow"))
                {
                    continue;
                }
                foreach (UnityEngine.InputSystem.InputBinding binding in action.bindings)
                {
                    string path = binding.effectivePath ?? "";
                    foreach (string key in keys)
                    {
                        if (path.EndsWith(key, StringComparison.OrdinalIgnoreCase))
                        {
                            Plugin.Log($"Key overlap: game action \"{action.name}\" is bound to {path}");
                        }
                    }
                }
            }
        }
        catch (Exception e)
        {
            Plugin.LogError($"Could not check key bindings: {e.Message}");
        }
    }

    void OnDestroy()
    {
        relay?.Dispose();
        Rink?.Clear();
        Video?.Dispose();
        foreach (VideoReceiver v in RemoteVideos.Values)
        {
            v.Dispose();
        }
        RemoteVideos.Clear();
        CallVoice?.Dispose();
        // Its audio tap sits on the game's listener, outside this GameObject.
        RinkSound?.Dispose();
        Game?.Dispose();
        Emotes?.Dispose();
        Avatars?.Dispose();
        Social?.Dispose();
        Photos?.Dispose();
        Jammer?.Dispose();
        View?.Dispose();
        Apps?.Dispose();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    void Update()
    {
        relay.Pump(Handle, OnBinary, Plugin.Log);
        if (!authInitDone && Time.unscaledTime >= authInitAt)
        {
            authInitDone = true;
            PhoneAuth.Initialize();
            // Steam not ready yet: try again in a second, for up to 10 seconds.
            if (PhoneAuth.NeedsRetry && authRetries++ < 10)
            {
                authInitDone = false;
                authInitAt = Time.unscaledTime + 1f;
            }
        }
        if (authInitDone)
        {
            PhoneAuth.Poll();
        }
        if (relay.IsConnected && !helloSent && !authFailed)
        {
            TrySendHello();
        }
        TrackIdle();
        Jammer.Tick();
        Audio.Silent = Config.doNotDisturb || Jammer.Active;
        if (helloSent && Time.unscaledTime >= nextPresenceCheck)
        {
            nextPresenceCheck = Time.unscaledTime + 1f;
            // The server's name shows up a moment after its address, so it counts as a change too.
            // A refresh every minute heals anything the relay missed; it only rebroadcasts changes.
            string key = GameWatcher.ServerKey + "|" + GameWatcher.ServerName;
            string status = MyStatus();
            string name = MyName();
            if (key != lastServerKey || status != lastStatus || name != lastName || Time.unscaledTime >= nextPresenceRefresh)
            {
                nextPresenceRefresh = Time.unscaledTime + 60f;
                lastServerKey = key;
                lastStatus = status;
                lastName = name;
                Data.MyName = name;
                relay.Send(new JObject { ["type"] = "presence", ["server"] = ServerJson(), ["status"] = status, ["name"] = name });
            }
        }
        if (Data.Call.Phase == CallPhase.Ended && callEndedHideAt > 0 && Time.unscaledTime >= callEndedHideAt)
        {
            DismissEndedCall();
        }
        // The relay times out unanswered calls; this covers a relay that never answers at all.
        if (Data.Call.Phase == CallPhase.Outgoing && outgoingTimeoutAt > 0 && Time.unscaledTime >= outgoingTimeoutAt)
        {
            relay.Send(new JObject { ["type"] = "hangup", ["callId"] = Data.Call.Id ?? "" });
            FinishCall("No answer");
        }
        ExpireTyping();
        Emotes.Tick();
        Avatars.Tick();
        UpdateRink();
        UpdateVideo();
        Apps.Tick();
        View.Tick();
    }

    // Players whose portrait is worth taking: you, then contacts, then anyone else the phone knows.
    System.Collections.Generic.IEnumerable<string> AvatarWanted()
    {
        if (!string.IsNullOrEmpty(Data.MySteamId))
        {
            yield return Data.MySteamId;
        }
        foreach (string id in Data.Contacts.Keys)
        {
            yield return id;
        }
        foreach (string id in Data.People.Keys)
        {
            yield return id;
        }
        foreach (string id in Data.ServerPeople.Keys)
        {
            yield return id;
        }
    }

    // Video runs only while a call is connected.
    void UpdateVideo()
    {
        bool live = Data.Call.Phase == CallPhase.Active;
        if (live && Video == null)
        {
            Video = new VideoCapture(Config);
            Video.TalkLevel = () => CallVoice != null && !CallVoice.Muted ? CallVoice.OutgoingLevel : 0f;

            CallVoice = new CallAudio(Config);
            RinkSound = new RinkAudio(Config.rinkVolume) { Sending = Config.rinkAudio };
            Data.Touch();
        }
        else if (!live && Video != null)
        {
            Video.Dispose();
            Video = null;
            foreach (VideoReceiver v in RemoteVideos.Values)
            {
                v.Dispose();
            }
            RemoteVideos.Clear();
            CallVoice.Dispose();
            CallVoice = null;
            RinkSound.Dispose();
            RinkSound = null;
            Data.Touch();
        }
        if (Video == null)
        {
            return;
        }
        foreach (VideoReceiver v in RemoteVideos.Values)
        {
            v.Tick();
        }
        CallVoice.Tick();
        // Voice is small and time-critical: send everything queued, it never waits behind video.
        while (CallVoice.TryTakeFrame(out byte[] voice))
        {
            relay.SendBinaryReliable(voice);
        }
        RinkSound.Muted = CallVoice.Muted;
        byte[] rink = RinkSound.Tick(CallVoice.IncomingLevel > 0.08f || CallVoice.OutgoingLevel > 0.08f);
        if (rink != null)
        {
            relay.SendBinaryReliable(rink);
        }
        if (Video.TryTakeFrame(out byte[] frame) && relay.SendBinary(frame))
        {
            lastSentFrameBytes = frame.Length;
        }
        Video.LogStats(lastSentFrameBytes);
        CallVoice.LogStats();
    }

    void LateUpdate()
    {
        Video?.LateTick();
    }

    // The one other person on a two-person call (also after a group call shrinks back to two).
    public string SoleOther()
    {
        CallState call = Data.Call;
        string only = null;
        int active = 0;
        foreach (CallMember m in call.Members)
        {
            if (!m.Ringing)
            {
                active++;
                only = m.Contact.SteamId;
            }
        }
        return active == 1 ? only : call.PeerSteamId ?? "";
    }

    // Group-call frames come wrapped with the sender: [0xFE, idLength, id..., frame...].
    void OnBinary(byte[] frame)
    {
        if (frame.Length == 0 || Video == null)
        {
            return;
        }
        string sender = SoleOther();
        if (frame[0] == 0xFE)
        {
            if (frame.Length < 3 || frame.Length < 2 + frame[1] + 1)
            {
                return;
            }
            sender = System.Text.Encoding.UTF8.GetString(frame, 2, frame[1]);
            byte[] inner = new byte[frame.Length - 2 - frame[1]];
            Buffer.BlockCopy(frame, 2 + frame[1], inner, 0, inner.Length);
            frame = inner;
        }
        if (frame[0] == CallAudio.FRAME_KIND_VOICE)
        {
            CallVoice?.OnFrame(sender, frame);
        }
        else if (frame[0] == RinkAudio.FRAME_KIND_RINK)
        {
            RinkSound?.OnFrame(sender, frame);
        }
        else
        {
            if (!RemoteVideos.TryGetValue(sender, out VideoReceiver receiver))
            {
                receiver = new VideoReceiver();
                RemoteVideos[sender] = receiver;
                Data.Touch();
            }
            receiver.OnFrame(frame);
        }
    }

    public void AddToCall(string steamId)
    {
        SendOrComplain(new JObject { ["type"] = "call_add", ["to"] = steamId });
    }

    public void ToggleMute()
    {
        if (CallVoice != null)
        {
            CallVoice.Muted = !CallVoice.Muted;
            Data.Touch();
        }
    }

    // Tells modded players on this server what your phone is doing, and draws theirs.
    void UpdateRink()
    {
        string server = GameWatcher.ServerKey;
        if (server != rinkServer)
        {
            rinkServer = server;
            Rink.Clear();
            lastStateSent = "";
        }
        Rink.Quiet = Audio.Silent || Config.ringVolume <= 0f;
        Rink.Tick();
        if (!helloSent || server == "" || Time.unscaledTime < nextStateCheck)
        {
            return;
        }
        nextStateCheck = Time.unscaledTime + 0.25f;
        CallPhase phase = Data.Call.Phase;
        bool open = PhoneView.IsOpenNow;
        bool typing = PhoneView.IsTypingText;
        bool ringing = phase == CallPhase.Incoming;
        bool call = phase == CallPhase.Active || phase == CallPhase.Outgoing;
        string key = $"{open}{typing}{ringing}{call}";
        if (key == lastStateSent)
        {
            return;
        }
        lastStateSent = key;
        relay.Send(new JObject
        {
            ["type"] = "phone_state",
            ["state"] = new JObject { ["open"] = open, ["typing"] = typing, ["ringing"] = ringing, ["call"] = call },
        });
    }

    public void FlipCamera()
    {
        if (Video != null)
        {
            // Selfie -> Forward -> Stick -> Selfie.
            int index = Array.IndexOf(VideoCapture.Offered, Video.Mode);
            Video.Mode = VideoCapture.Offered[(index + 1) % VideoCapture.Offered.Length];
            Data.Touch();
        }
    }

    readonly System.Collections.Generic.List<string> expiredTyping = new System.Collections.Generic.List<string>();

    void ExpireTyping()
    {
        expiredTyping.Clear();
        foreach (var pair in Data.TypingUntil)
        {
            if (pair.Value <= Time.unscaledTime)
            {
                expiredTyping.Add(pair.Key);
            }
        }
        foreach (string peer in expiredTyping)
        {
            Data.TypingUntil.Remove(peer);
        }
        if (expiredTyping.Count > 0)
        {
            Data.Touch();
        }
    }

    // Asks the relay which players on this server have a PuckPhone number.
    public void LookupServerPeople()
    {
        JArray ids = new JArray();
        foreach (Player player in PlayerRegistry.GetPlayers())
        {
            if (player == null || player.IsBot || player.IsLocalPlayer || string.IsNullOrEmpty(player.SteamId))
            {
                continue;
            }
            ids.Add(player.SteamId);
        }
        if (ids.Count == 0)
        {
            Data.ServerPeople.Clear();
            Data.ServerPeopleLoaded = true;
            Data.Touch();
            return;
        }
        relay.Send(new JObject { ["type"] = "lookup_players", ["steamIds"] = ids });
    }

    // Tells the peer we opened or closed the typing box, for their "..." bubble.
    public void SetTyping(string to, bool on)
    {
        if (!string.IsNullOrEmpty(to))
        {
            relay.Send(new JObject { ["type"] = "typing", ["to"] = to, ["on"] = on });
        }
    }

    const float AWAY_AFTER_SECONDS = 300f;
    float lastInputAt;
    float nextPresenceRefresh;
    string lastStatus = "";
    string lastName = "";

    // Any key (pressed or held, like skating forward), mouse movement or controller input counts
    // as being around.
    void TrackIdle()
    {
        UnityEngine.InputSystem.Keyboard keyboard = UnityEngine.InputSystem.Keyboard.current;
        UnityEngine.InputSystem.Mouse mouse = UnityEngine.InputSystem.Mouse.current;
        UnityEngine.InputSystem.Gamepad gamepad = UnityEngine.InputSystem.Gamepad.current;
        if ((keyboard != null && keyboard.anyKey.isPressed)
            || (mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 0.01f || mouse.leftButton.isPressed || mouse.rightButton.isPressed))
            || (gamepad != null && GamepadActive(gamepad)))
        {
            lastInputAt = Time.unscaledTime;
        }
    }

    static bool GamepadActive(UnityEngine.InputSystem.Gamepad gamepad)
    {
        if (gamepad.leftStick.ReadValue().sqrMagnitude > 0.04f || gamepad.rightStick.ReadValue().sqrMagnitude > 0.04f)
        {
            return true;
        }
        foreach (UnityEngine.InputSystem.InputControl control in gamepad.allControls)
        {
            if (control is UnityEngine.InputSystem.Controls.ButtonControl button && button.isPressed)
            {
                return true;
            }
        }
        return false;
    }

    // Away when idle for 5 minutes. Being in menus is shown as "In menus", not as away.
    string MyStatus()
    {
        if (Config.doNotDisturb)
        {
            return "dnd";
        }
        return Time.unscaledTime - lastInputAt > AWAY_AFTER_SECONDS ? "away" : "available";
    }

    // The Puck identity name people see in game, falling back to the Steam name.
    string MyName()
    {
        string puckName = null;
        try
        {
            puckName = GlobalStateManager.PlayerState.PlayerData?.username;
        }
        catch
        {
            // Not logged in to the Puck backend yet.
        }
        if (!string.IsNullOrEmpty(puckName))
        {
            return puckName;
        }
        if (!string.IsNullOrEmpty(Config.devName))
        {
            return Config.devName;
        }
        return SteamManager.IsInitialized ? SteamFriends.GetPersonaName() : "Player";
    }

    void TrySendHello()
    {
        string steamId = Config.devSteamId;
        string name = Config.devName;
        if (string.IsNullOrEmpty(steamId))
        {
            if (!SteamManager.IsInitialized)
            {
                return;
            }
            steamId = SteamUser.GetSteamID().ToString();
        }
        name = MyName();
        // Wait for the Steam ticket (up to 20 s after startup) unless there will never be one.
        // A dev relay accepts hello without it; the puckstats relay does not.
        if (PhoneAuth.Ticket == null && !PhoneAuth.WillNeverHaveTicket && Time.unscaledTime < authInitAt + 20f && string.IsNullOrEmpty(Config.devSteamId))
        {
            return;
        }
        Data.MySteamId = steamId;
        Data.MyName = string.IsNullOrEmpty(name) ? "Player" : name;
        lastServerKey = GameWatcher.ServerKey + "|" + GameWatcher.ServerName;
        nextPresenceRefresh = Time.unscaledTime + 60f;
        lastStatus = MyStatus();
        lastName = Data.MyName;
        relay.Send(new JObject
        {
            ["type"] = "hello",
            ["ticket"] = PhoneAuth.Ticket ?? "",
            ["steamId"] = steamId,
            ["name"] = Data.MyName,
            ["version"] = Plugin.MOD_VERSION,
            ["build"] = BuildInfo.BUILD,
            ["status"] = lastStatus,
            ["server"] = ServerJson(),
        });
        helloSent = true;
    }

    static JObject ServerJson()
    {
        return new JObject
        {
            ["key"] = GameWatcher.ServerKey,
            ["name"] = GameWatcher.ServerName,
        };
    }

    // ---- Actions the screens call ----

    public void DismissEndedCall()
    {
        if (Data.Call.Phase != CallPhase.Ended)
        {
            return;
        }
        callEndedHideAt = -1;
        Data.Call = new CallState { Phase = CallPhase.None };
        Data.Touch();
    }

    public void ChooseAreaCode(string tag)
    {
        Data.LastError = "";
        SendOrComplain(new JObject { ["type"] = "setup", ["tag"] = tag });
    }

    public void AddContact(string number)
    {
        Data.LastError = "";
        SendOrComplain(new JObject { ["type"] = "add_contact", ["number"] = number });
    }

    // For apps in their own files (chess) that talk to the relay.
    public bool Send(JObject message)
    {
        return SendOrComplain(message);
    }

    bool SendOrComplain(JObject message)
    {
        if (relay.Send(message))
        {
            return true;
        }
        Data.LastError = "No service. Try again in a moment.";
        Data.Touch();
        return false;
    }

    public void SendText(string to, string body)
    {
        body = body?.Trim() ?? "";
        if (body == "")
        {
            return;
        }
        if (body.Length > 300)
        {
            body = body.Substring(0, 300);
        }
        if (SendOrComplain(new JObject { ["type"] = "send", ["to"] = to, ["body"] = body }))
        {
            Audio.Send();
        }
    }

    public void StartCall(string to)
    {
        if (Data.Call.Phase != CallPhase.None && Data.Call.Phase != CallPhase.Ended)
        {
            return;
        }
        Data.LastError = "";
        Data.Call = new CallState { Phase = CallPhase.Outgoing, PeerSteamId = to };
        Data.Touch();
        if (!relay.Send(new JObject { ["type"] = "call", ["to"] = to }))
        {
            FinishCall("No service");
            return;
        }
        outgoingTimeoutAt = Time.unscaledTime + OUTGOING_TIMEOUT;
    }

    public void AnswerCall()
    {
        if (Data.Call.Phase == CallPhase.Incoming)
        {
            Audio.StopRinging();
            relay.Send(new JObject { ["type"] = "answer", ["callId"] = Data.Call.Id });
        }
    }

    public void EndCall()
    {
        CallState call = Data.Call;
        if (call.Phase == CallPhase.Incoming)
        {
            relay.Send(new JObject { ["type"] = "decline", ["callId"] = call.Id });
        }
        else if (call.Phase == CallPhase.Outgoing || call.Phase == CallPhase.Active)
        {
            relay.Send(new JObject { ["type"] = "hangup", ["callId"] = call.Id ?? "" });
        }
        else
        {
            return;
        }
        // Do not wait for the relay to confirm; ending a call should feel instant.
        bool declining = call.Phase == CallPhase.Incoming;
        FinishCall(declining ? "Declined" : "Call ended", declining);
    }

    public void RespondToRequest(string steamId, bool accept)
    {
        if (!Data.IncomingRequests.ContainsKey(steamId))
        {
            return;
        }
        if (SendOrComplain(new JObject { ["type"] = "respond_request", ["steamId"] = steamId, ["accept"] = accept }))
        {
            Data.IncomingRequests.Remove(steamId);
            Data.Touch();
        }
    }

    public void RemoveContact(string steamId)
    {
        SendOrComplain(new JObject { ["type"] = "remove_contact", ["steamId"] = steamId });
    }

    public void Block(string steamId)
    {
        SendOrComplain(new JObject { ["type"] = "block", ["steamId"] = steamId });
    }

    public void Unblock(string steamId)
    {
        SendOrComplain(new JObject { ["type"] = "unblock", ["steamId"] = steamId });
    }

    // Bug reports and feature ideas for the PuckPhone developer. kind is "bug" or "idea".
    public void SendFeedback(string kind, string body)
    {
        body = body?.Trim() ?? "";
        if (body == "")
        {
            return;
        }
        SendOrComplain(new JObject
        {
            ["type"] = "feedback",
            ["kind"] = kind,
            ["body"] = body,
            ["build"] = BuildInfo.BUILD.ToString(),
            ["server"] = Ui.PlainText(GameWatcher.ServerName),
        });
    }

    public void Report(string steamId, string reason)
    {
        SendOrComplain(new JObject { ["type"] = "report", ["steamId"] = steamId, ["reason"] = reason });
    }

    // Add someone you already know (from a thread, a call, the server list) by their number.
    public void RequestContact(Contact person)
    {
        if (person == null || person.Number == "" || Data.Contacts.ContainsKey(person.SteamId))
        {
            return;
        }
        AddContact(person.Number);
    }

    // Connects to the server a contact is on. The game leaves the current server first.
    public void JoinServer(string serverKey, string serverName)
    {
        int colon = serverKey.LastIndexOf(':');
        if (colon <= 0 || !ushort.TryParse(serverKey.Substring(colon + 1), out ushort port))
        {
            return;
        }
        string ip = serverKey.Substring(0, colon);
        Plugin.Log($"Joining {serverName} ({serverKey}) from a contact");
        EventManager.Trigger(new ServerJoinRequested(ip, port, null));
    }

    public void MarkRead(string peer)
    {
        if (Data.Unread.Remove(peer))
        {
            Data.Touch();
        }
    }

    // ---- Relay messages ----

    void Handle(JObject message)
    {
        string type = Json.Str(message, "type");
        switch (type)
        {
            case RelayClient.CONNECTED:
                // helloSent is only reset on disconnect: Update may already have said hello
                // before this queued event was pumped.
                Data.Connected = true;
                Data.Touch();
                break;
            case RelayClient.DISCONNECTED:
                Data.Connected = false;
                Rink.Clear();
                lastStateSent = "";
                helloSent = false;
                if (Data.Call.Phase != CallPhase.None && Data.Call.Phase != CallPhase.Ended)
                {
                    FinishCall("Connection lost");
                }
                Data.Touch();
                break;
            case "welcome":
                OnWelcome(message);
                Social.OnWelcome(message);
                Photos.OnWelcome();
                break;
            case "photo":
            case "photo_gone":
                Photos.Handle(type, message);
                break;
            case "status":
            case "stories":
            case "story_new":
            case "story_posted":
            case "story":
            case "story_gone":
            case "story_deleted":
            case "story_view":
            case "story_viewers":
                Social.Handle(type, message);
                break;
            case "me":
                Data.MyNumber = Json.Str(message, "number");
                Data.Touch();
                break;
            case "area_codes":
                Data.AreaCodes = Json.ParseAreaCodes(message["areaCodes"]);
                Data.Touch();
                break;
            case "contact":
                Contact contact = Json.ParseContact(message["contact"]);
                if (contact.SteamId != "")
                {
                    bool wasPending = Data.OutgoingRequests.Remove(contact.SteamId);
                    Data.IncomingRequests.Remove(contact.SteamId);
                    bool isNew = !Data.Contacts.ContainsKey(contact.SteamId);
                    Data.Contacts[contact.SteamId] = contact;
                    Data.People.Remove(contact.SteamId);
                    Data.Touch();
                    if (wasPending && isNew)
                    {
                        View.Notify("Contact added", contact.Name + " accepted your request");
                    }
                }
                break;
            case "request_sent":
                Contact asked = Json.ParseContact(message["contact"]);
                Data.OutgoingRequests[asked.SteamId] = asked;
                Data.LastError = "";
                Data.Touch();
                View.Notify("Request sent", "Waiting for " + asked.Name + " to accept");
                break;
            case "friend_request":
                Contact asker = Json.ParseContact(message["contact"]);
                Data.IncomingRequests[asker.SteamId] = asker;
                Data.Touch();
                Audio.Receive();
                View.Notify("Contact request", asker.Name + " wants to add you");
                break;
            case "blocked":
                Contact blockedContact = Json.ParseContact(message["contact"]);
                Data.Blocked[blockedContact.SteamId] = blockedContact;
                Data.Contacts.Remove(blockedContact.SteamId);
                Data.IncomingRequests.Remove(blockedContact.SteamId);
                Data.OutgoingRequests.Remove(blockedContact.SteamId);
                Data.Touch();
                View.Notify("Blocked", blockedContact.Name + " can't text or call you");
                break;
            case "unblocked":
                Data.Blocked.Remove(Json.Str(message, "steamId"));
                Data.Touch();
                break;
            case "contact_removed":
                // They are still someone you have talked to; keep them as a stranger.
                string removedId = Json.Str(message, "steamId");
                if (Data.Contacts.TryGetValue(removedId, out Contact removed))
                {
                    Data.Contacts.Remove(removedId);
                    Data.RememberStranger(removed);
                    Data.Touch();
                }
                break;
            case "contact_hidden":
                // Someone blocked us: they now look offline. Update whatever we have of them.
                Contact hidden = Json.ParseContact(message["contact"]);
                if (Data.Contacts.ContainsKey(hidden.SteamId))
                {
                    Data.Contacts[hidden.SteamId] = hidden;
                }
                Data.Touch();
                break;
            case "reported":
                View.Notify("Report sent", "Thanks. puckstats staff will look at it.");
                break;
            case "feedback_sent":
                View.Notify("Feedback sent", "Thanks! It went straight to the PuckPhone developer.");
                break;
            case "request_removed":
                Data.OutgoingRequests.Remove(Json.Str(message, "steamId"));
                Data.Touch();
                break;
            case "message":
                if (message["sender"] is JObject sender)
                {
                    Data.RememberStranger(Json.ParseContact(sender));
                }
                OnMessage(Json.ParseMessage(message["message"]));
                break;
            case "phone_state":
                JToken st = message["state"];
                Rink.Set(Json.Str(message, "from"), new RinkPresence.State
                {
                    Open = st?["open"]?.Type == JTokenType.Boolean && (bool)st["open"],
                    Ringing = st?["ringing"]?.Type == JTokenType.Boolean && (bool)st["ringing"],
                    Typing = st?["typing"]?.Type == JTokenType.Boolean && (bool)st["typing"],
                    Call = st?["call"]?.Type == JTokenType.Boolean && (bool)st["call"],
                });
                break;
            case "chat_removed":
                // Lines staff deleted.
                if (message["ids"] is JArray removedIds)
                {
                    System.Collections.Generic.HashSet<string> gone = new System.Collections.Generic.HashSet<string>();
                    foreach (JToken id in removedIds)
                    {
                        gone.Add(id.ToString());
                    }
                    Data.Chat.RemoveAll(line => line.Id != null && gone.Contains(line.Id));
                    Data.Touch();
                }
                break;
            case "chat_history":
                Data.Chat.Clear();
                foreach (JToken line in message["messages"] as JArray ?? new JArray())
                {
                    Data.Chat.Add(ParseChat(line));
                }
                Data.Touch();
                break;
            case "chat":
                ChatLine chatLine = ParseChat(message["message"]);
                if (!Data.Blocked.ContainsKey(chatLine.From))
                {
                    Data.Chat.Add(chatLine);
                    if (Data.Chat.Count > 100)
                    {
                        Data.Chat.RemoveAt(0);
                    }
                    if (!View.IsChatVisible && chatLine.From != Data.MySteamId)
                    {
                        Data.ChatUnread++;
                    }
                    Data.Touch();
                }
                break;
            case "memes":
                // offset 0 starts over; later pages append older memes.
                if (Data.Memes == null || (message["offset"]?.Value<int>() ?? 0) == 0)
                {
                    Data.Memes = new System.Collections.Generic.List<Meme>();
                }
                Data.MemesMore = message["more"]?.Type == JTokenType.Boolean && (bool)message["more"];
                Data.MemesLoading = false;
                foreach (JToken m in message["memes"] as JArray ?? new JArray())
                {
                    Data.Memes.Add(new Meme
                    {
                        Id = m["id"]?.Value<int>() ?? 0,
                        Url = Json.Str(m, "url"),
                        ShownAt = m["shownAt"]?.Type == JTokenType.Integer ? (long)m["shownAt"] : 0,
                        Likes = m["likes"]?.Value<int>() ?? 0,
                        Dislikes = m["dislikes"]?.Value<int>() ?? 0,
                        Mine = Json.Str(m, "mine"),
                    });
                }
                Data.Touch();
                break;
            case "meme_reacted":
                int reactedId = message["memeId"]?.Value<int>() ?? 0;
                Meme reacted = Data.Memes?.Find(m => m.Id == reactedId);
                if (reacted != null)
                {
                    reacted.Likes = message["likes"]?.Value<int>() ?? reacted.Likes;
                    reacted.Dislikes = message["dislikes"]?.Value<int>() ?? reacted.Dislikes;
                    reacted.Mine = Json.Str(message, "mine");
                    Data.Touch();
                }
                break;
            case "bank":
                Data.Bank = new BankInfo
                {
                    Loaded = true,
                    Balance = message["balance"] != null && message["balance"].Type != JTokenType.Null ? (double?)message["balance"].Value<double>() : null,
                };
                if (message["transactions"] is JArray transactions)
                {
                    foreach (JToken t in transactions)
                    {
                        Data.Bank.Transactions.Add(new BankTransaction
                        {
                            Amount = t["amount"]?.Value<double>() ?? 0,
                            Type = Json.Str(t, "type"),
                            Description = Json.Str(t, "description"),
                            At = t["at"]?.Type == JTokenType.Integer ? (long)t["at"] : 0,
                        });
                    }
                }
                Data.Touch();
                break;
            case "chess_game":
            case "chess_list":
                ChessNet.Handle(this, message);
                break;
            case "leaderboard":
                OnLeaderboard(message);
                break;
            case "missed_call":
                OnMissedCall(message);
                break;
            case "players":
                Data.ServerPeople.Clear();
                if (message["players"] is JArray found)
                {
                    foreach (JToken token in found)
                    {
                        Contact person = Json.ParseContact(token);
                        Data.ServerPeople[person.SteamId] = person;
                    }
                }
                Data.ServerPeopleLoaded = true;
                Data.Touch();
                break;
            case "typing":
                string typer = Json.Str(message, "from");
                if (message["on"]?.Type == JTokenType.Boolean && (bool)message["on"])
                {
                    // Expires on its own in case the "off" never arrives.
                    Data.TypingUntil[typer] = Time.unscaledTime + 8f;
                }
                else
                {
                    Data.TypingUntil.Remove(typer);
                }
                Data.Touch();
                break;
            case "call_ringing":
                if (Data.Call.Phase != CallPhase.Outgoing)
                {
                    // We hung up before the relay confirmed the call; end it there too.
                    relay.Send(new JObject { ["type"] = "hangup", ["callId"] = Json.Str(message, "callId") });
                }
                else if (string.IsNullOrEmpty(Data.Call.Id))
                {
                    Data.Call.Id = Json.Str(message, "callId");
                    Data.Touch();
                }
                break;
            case "call_participants":
                if (Data.Call.Id == Json.Str(message, "callId"))
                {
                    Data.Call.Members.Clear();
                    foreach (JToken p in message["participants"] as JArray ?? new JArray())
                    {
                        Contact who = Json.ParseContact(p);
                        if (who.SteamId == Data.MySteamId)
                        {
                            continue;
                        }
                        if (!Data.Contacts.ContainsKey(who.SteamId))
                        {
                            Data.RememberStranger(who);
                            who = Data.ContactOrStranger(who.SteamId);
                        }
                        Data.Call.Members.Add(new CallMember { Contact = who, Ringing = Json.Str(p, "state") == "ringing" });
                    }
                    // Drop video tiles of people who left.
                    var gone = new System.Collections.Generic.List<string>();
                    foreach (string id in RemoteVideos.Keys)
                    {
                        if (!Data.Call.Members.Exists(m => m.Contact.SteamId == id))
                        {
                            gone.Add(id);
                        }
                    }
                    foreach (string id in gone)
                    {
                        RemoteVideos[id].Dispose();
                        RemoteVideos.Remove(id);
                    }
                    Data.Touch();
                }
                break;
            case "call_incoming":
                OnIncomingCall(message);
                break;
            case "call_active":
                bool waiting = Data.Call.Phase == CallPhase.Outgoing || Data.Call.Phase == CallPhase.Incoming;
                bool sameCall = string.IsNullOrEmpty(Data.Call.Id) || Data.Call.Id == Json.Str(message, "callId");
                if (waiting && sameCall)
                {
                    outgoingTimeoutAt = -1;
                    Data.Call.Id = Json.Str(message, "callId");
                    Data.Call.Phase = CallPhase.Active;
                    Data.Call.StartedAt = Time.realtimeSinceStartup;
                    Audio.StopRinging();
                    Data.Touch();
                }
                break;
            case "call_ended":
                if (Data.Call.Id == Json.Str(message, "callId") && Data.Call.Phase != CallPhase.Ended && Data.Call.Phase != CallPhase.None)
                {
                    FinishCall(Json.Str(message, "reason"));
                }
                break;
            case "error":
                Social.Handle(type, message);
                Data.LastError = Json.Str(message, "message");
                if (Json.Str(message, "code") == "auth_unavailable")
                {
                    // The relay could not reach Steam: say hello again on the next connection.
                    helloSent = false;
                    Data.LastError = "Sign-in is unavailable right now, retrying.";
                }
                if (Json.Str(message, "code") == "auth_failed")
                {
                    // Retrying with the same ticket cannot work; stop until the game restarts.
                    authFailed = true;
                    Data.LastError = PhoneAuth.WillNeverHaveTicket
                        ? "Restart Puck to sign in to PuckPhone."
                        : "Could not sign in to PuckPhone.";
                    Plugin.LogError($"Relay refused sign-in: {Json.Str(message, "message")}");
                }
                if (Json.Str(message, "code") == "banned")
                {
                    // Staff suspended this phone: stop saying hello until the game restarts.
                    authFailed = true;
                    View.Notify("Phone suspended", Data.LastError);
                    Plugin.Log($"Relay: {Data.LastError}");
                }
                if (Json.Str(message, "code") == "chess_failed")
                {
                    ChessNet.OnError(this, message);
                }
                if (Json.Str(message, "code") == "call_add_failed")
                {
                    View.Notify("Couldn't add them", Json.Str(message, "message"));
                }
                if (Json.Str(message, "code") == "call_failed" && Data.Call.Phase == CallPhase.Outgoing)
                {
                    FinishCall(Data.LastError);
                }
                Data.Touch();
                break;
            default:
                // Linemate: dating_* messages.
                Dating.Handle(message);
                break;
        }
    }

    void OnWelcome(JObject message)
    {
        Data.Clear();
        Data.Connected = true;
        JToken me = message["me"];
        Data.MyNumber = me != null && me.Type == JTokenType.Object ? Json.Str(me, "number") : "";
        Data.AreaCodes = Json.ParseAreaCodes(message["areaCodes"]);
        if (message["contacts"] is JArray contacts)
        {
            foreach (JToken token in contacts)
            {
                Contact contact = Json.ParseContact(token);
                Data.Contacts[contact.SteamId] = contact;
            }
        }
        if (message["people"] is JArray people)
        {
            foreach (JToken token in people)
            {
                Data.RememberStranger(Json.ParseContact(token));
            }
        }
        if (message["calls"] is JArray calls)
        {
            Data.Recents.Clear();
            foreach (JToken token in calls)
            {
                string peer = Json.Str(token, "peer");
                if (peer == "")
                {
                    continue;
                }
                Data.Recents.Add(new RecentCall
                {
                    PeerSteamId = peer,
                    Outgoing = token["outgoing"]?.Type == JTokenType.Boolean && (bool)token["outgoing"],
                    Missed = token["missed"]?.Type == JTokenType.Boolean && (bool)token["missed"],
                    Seconds = token["seconds"]?.Type == JTokenType.Integer ? (int)token["seconds"] : 0,
                    At = token["at"]?.Type == JTokenType.Integer ? (long)token["at"] : 0,
                });
            }
        }
        if (message["blocked"] is JArray blockedList)
        {
            foreach (JToken token in blockedList)
            {
                Contact c = Json.ParseContact(token);
                Data.Blocked[c.SteamId] = c;
            }
        }
        if (message["requests"] is JObject requests)
        {
            foreach (JToken token in requests["incoming"] as JArray ?? new JArray())
            {
                Contact c = Json.ParseContact(token);
                Data.IncomingRequests[c.SteamId] = c;
            }
            foreach (JToken token in requests["outgoing"] as JArray ?? new JArray())
            {
                Contact c = Json.ParseContact(token);
                Data.OutgoingRequests[c.SteamId] = c;
            }
        }
        if (message["messages"] is JArray messages)
        {
            foreach (JToken token in messages)
            {
                TextMessage text = Json.ParseMessage(token);
                Data.AddMessage(text.From == Data.MySteamId ? text.To : text.From, text);
            }
        }
        ChessNet.OnWelcome(this, message["chess"]);
        Data.Touch();
    }

    void OnMessage(TextMessage text)
    {
        bool incoming = text.From != Data.MySteamId;
        string peer = incoming ? text.From : text.To;
        if (incoming)
        {
            Data.TypingUntil.Remove(peer);
        }
        Data.AddMessage(peer, text);
        if (!incoming)
        {
            return;
        }
        if (View.IsThreadVisible(peer))
        {
            Audio.Tap();
            return;
        }
        Data.Unread[peer] = (Data.Unread.TryGetValue(peer, out int count) ? count : 0) + 1;
        Data.Touch();
        Audio.Receive();
        View.Notify(Data.ContactOrStranger(peer).Name, text.Preview);
    }

    public void ToggleDoNotDisturb()
    {
        Config.doNotDisturb = !Config.doNotDisturb;
        Config.Save();
        Audio.Silent = Config.doNotDisturb;
        Data.Touch();
    }

    // Hang up, put the phone away and say why.
    void OnJammed()
    {
        Audio.StopRinging();
        EndCall();
        View.Close();
        View.Notify("No service", "This server jams phones", force: true);
    }

    void OnIncomingCall(JObject message)
    {
        string from = Json.Str(message, "from");
        string callId = Json.Str(message, "callId");
        if (Jammer.Active)
        {
            // The caller hears busy; you see a missed call once you leave.
            relay.Send(new JObject { ["type"] = "decline", ["callId"] = callId, ["reason"] = "busy" });
            Data.Recents.Insert(0, new RecentCall { PeerSteamId = from, Missed = true, At = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
            Data.Touch();
            return;
        }
        if (Config.doNotDisturb)
        {
            // The relay normally stops these; this covers a race with turning DND on.
            relay.Send(new JObject { ["type"] = "decline", ["callId"] = callId, ["reason"] = "dnd" });
            Data.Recents.Insert(0, new RecentCall { PeerSteamId = from, Missed = true, At = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
            Data.Touch();
            return;
        }
        if (Data.Call.Phase != CallPhase.None && Data.Call.Phase != CallPhase.Ended)
        {
            relay.Send(new JObject { ["type"] = "decline", ["callId"] = callId, ["reason"] = "busy" });
            return;
        }
        if (message["contact"] is JObject contactJson)
        {
            Contact contact = Json.ParseContact(contactJson);
            if (Data.Contacts.ContainsKey(contact.SteamId))
            {
                Data.Contacts[contact.SteamId] = contact;
            }
            else
            {
                Data.RememberStranger(contact);
            }
        }
        Data.Call = new CallState { Id = callId, PeerSteamId = from, Phase = CallPhase.Incoming, WasIncoming = true };
        if (message["group"] is JArray group)
        {
            foreach (JToken name in group)
            {
                Data.Call.GroupNames.Add(name.ToString());
            }
        }
        Data.Touch();
        Audio.StartRinging();
        View.ShowCall();
    }

    public void SubmitScore(string game, int score)
    {
        relay.Send(new JObject { ["type"] = "game_score", ["game"] = game, ["score"] = score });
    }

    static ChatLine ParseChat(JToken token)
    {
        return new ChatLine
        {
            Id = Json.Str(token, "id"),
            From = Json.Str(token, "from"),
            Name = Json.Str(token, "name"),
            Number = Json.Str(token, "number"),
            Body = Json.Str(token, "body"),
            At = token?["at"]?.Type == JTokenType.Integer ? (long)token["at"] : 0,
        };
    }

    public void RequestChat()
    {
        relay.Send(new JObject { ["type"] = "chat_history" });
    }

    public void SendChat(string body)
    {
        body = body?.Trim() ?? "";
        if (body != "" && SendOrComplain(new JObject { ["type"] = "chat_send", ["body"] = body.Length > 200 ? body.Substring(0, 200) : body }))
        {
            Audio.Send();
        }
    }

    public void RequestMemes(int offset = 0)
    {
        Data.MemesLoading = true;
        relay.Send(new JObject { ["type"] = "memes", ["offset"] = offset });
    }

    public void ReactToMeme(int memeId, string reaction)
    {
        relay.Send(new JObject { ["type"] = "meme_react", ["memeId"] = memeId, ["reaction"] = reaction });
    }

    public void RequestBank()
    {
        relay.Send(new JObject { ["type"] = "bank" });
    }

    public void RequestLeaderboard(string game)
    {
        relay.Send(new JObject { ["type"] = "leaderboard", ["game"] = game });
    }

    void OnLeaderboard(JObject message)
    {
        Leaderboard board = new Leaderboard
        {
            Friends = ParseScores(message["friends"]),
            Global = ParseScores(message["global"]),
        };
        Data.Leaderboards[Json.Str(message, "game")] = board;
        Data.Touch();
    }

    static System.Collections.Generic.List<ScoreEntry> ParseScores(JToken array)
    {
        var list = new System.Collections.Generic.List<ScoreEntry>();
        if (array is JArray items)
        {
            foreach (JToken item in items)
            {
                list.Add(new ScoreEntry
                {
                    SteamId = Json.Str(item, "steamId"),
                    Name = Json.Str(item, "name"),
                    Score = item["score"]?.Type == JTokenType.Integer ? (int)item["score"] : 0,
                });
            }
        }
        return list;
    }

    // Someone called while we were on another call. The relay told them we were busy.
    void OnMissedCall(JObject message)
    {
        string from = Json.Str(message, "from");
        if (message["contact"] is JObject contactJson)
        {
            Data.RememberStranger(Json.ParseContact(contactJson));
        }
        Data.Recents.Insert(0, new RecentCall { PeerSteamId = from, Outgoing = false, Missed = true, Seconds = 0, At = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() });
        Data.Touch();
        Audio.Receive();
        View.Notify("Missed call", Data.ContactOrStranger(from).Name + " called while you were busy");
    }

    void FinishCall(string reason, bool declinedByMe = false)
    {
        outgoingTimeoutAt = -1;
        CallState call = Data.Call;
        Audio.StopRinging();
        Audio.Hangup();
        float seconds = call.Phase == CallPhase.Active ? Time.realtimeSinceStartup - call.StartedAt : 0;
        Data.Recents.Insert(0, new RecentCall
        {
            PeerSteamId = call.PeerSteamId,
            Outgoing = !call.WasIncoming,
            Missed = call.Phase == CallPhase.Incoming && !declinedByMe,
            Seconds = seconds,
            At = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        });
        if (Data.Recents.Count > 30)
        {
            Data.Recents.RemoveAt(Data.Recents.Count - 1);
        }
        call.EndReason = string.IsNullOrEmpty(reason) ? "Call ended" : reason;
        call.EndedAt = Time.realtimeSinceStartup;
        call.Phase = CallPhase.Ended;
        callEndedHideAt = Time.unscaledTime + 2.5f;
        Data.Touch();
    }
}
