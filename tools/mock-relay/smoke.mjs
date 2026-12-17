// End-to-end check of the mock relay protocol with two fake players and Test Buddy.
//   PORT=8799 DATA_FILE=<temp file> node server.mjs   (in another shell)
//   PORT=8799 node smoke.mjs
import WebSocket from "ws";

const url = `ws://127.0.0.1:${process.env.PORT || 8787}`;
const wait = ms => new Promise(r => setTimeout(r, ms));

function client(steamId, name) {
  const ws = new WebSocket(url);
  const inbox = [];
  const frames = [];
  ws.on("message", (raw, isBinary) => (isBinary ? frames.push(raw) : inbox.push(JSON.parse(raw.toString()))));
  const ready = new Promise(r => ws.on("open", r));
  return {
    ws,
    inbox,
    frames,
    ready,
    send: m => ws.send(JSON.stringify(m)),
    async next(type, ms = 8000) {
      const start = Date.now();
      while (Date.now() - start < ms) {
        const i = inbox.findIndex(m => m.type === type);
        if (i >= 0) return inbox.splice(i, 1)[0];
        await wait(25);
      }
      throw new Error(`${name}: timed out waiting for ${type}`);
    },
  };
}

function check(cond, label) {
  if (!cond) throw new Error("FAIL: " + label);
  console.log("ok   " + label);
}

const a = client("76561190000000001", "Alice");
const b = client("76561190000000002", "Bob");
await a.ready;
await b.ready;

a.send({ type: "hello", steamId: "76561190000000001", name: "Alice", server: { key: "1.2.3.4:7777", name: "Rink A" } });
b.send({ type: "hello", steamId: "76561190000000002", name: "Bob", server: { key: "", name: "" } });
const wa = await a.next("welcome");
await b.next("welcome");
check(wa.me === null, "new player has no number");
check(wa.areaCodes.some(x => x.tag === "TRL"), "area codes include TRL");
check(wa.contacts.some(c => c.name === "Test Buddy"), "Test Buddy is a default contact");

a.send({ type: "setup", tag: "SRV" });
check((await a.next("error")).code === "bad_tag", "SRV is restricted");

a.send({ type: "setup", tag: "TRL" });
const ma = await a.next("me");
check(/^TRL-\d{5}$/.test(ma.number), "number format " + ma.number);
b.send({ type: "setup", tag: "NA" });
const mb = await b.next("me");

a.send({ type: "setup", tag: "EU" });
const ma2 = await a.next("me");
check(ma2.number.split("-")[1] === ma.number.split("-")[1], "changing area keeps digits " + ma2.number);

a.send({ type: "add_contact", number: "NA-99999" === mb.number ? "NA-99998" : "NA-99999" });
check((await a.next("error")).code === "not_found", "unknown number errors");
a.send({ type: "add_contact", number: mb.number });
const sent = await a.next("request_sent");
check(sent.contact.name === "Bob", "adding someone sends a request");
const req = await b.next("friend_request");
check(req.contact.steamId === "76561190000000001", "they receive the request");
b.send({ type: "respond_request", steamId: "76561190000000001", accept: true });
const ca = await a.next("contact");
check(ca.contact.name === "Bob" && ca.contact.online, "accepting adds Bob to Alice");
check((await b.next("contact")).contact.steamId === "76561190000000001", "and Alice to Bob");

a.send({ type: "send", to: "76561190000000002", body: "u playing rn" });
const echo = await a.next("message");
const got = await b.next("message");
check(echo.message.id === got.message.id, "text delivered and echoed");
check(got.sender && got.sender.number === ma2.number, "recipient gets sender info");

b.send({ type: "presence", server: { key: "5.6.7.8:7777", name: "Rink B" } });
const pa = await a.next("contact");
check(pa.contact.server === "Rink B", "presence update reaches contacts");
check(pa.contact.serverKey === "5.6.7.8:7777", "contacts carry the server address for joining");

a.send({ type: "call", to: "76561190000000002" });
const ring = await a.next("call_ringing");
const inc = await b.next("call_incoming");
check(ring.callId === inc.callId, "call rings");
b.send({ type: "answer", callId: inc.callId });
await a.next("call_active");
await b.next("call_active");
check(true, "call connected");
a.ws.send(Buffer.from([1, 0, 0xff, 0xd8, 0xff]), { binary: true });
const videoAt = Date.now();
while (!b.frames.length && Date.now() - videoAt < 3000) await wait(25);
check(b.frames.length === 1 && b.frames[0][0] === 1, "video frame forwarded to the other side");
a.send({ type: "hangup", callId: ring.callId });
check((await b.next("call_ended")).reason === "Call ended", "hangup reaches callee");
await a.next("call_ended");

a.send({ type: "call", to: "76561190000000002" });
const ring2 = await a.next("call_ringing");
await b.next("call_incoming");
b.send({ type: "decline", callId: ring2.callId });
check((await a.next("call_ended")).reason === "Declined", "decline reaches caller");
await b.next("call_ended");

a.send({ type: "send", to: "bot-test-buddy", body: "call me" });
const botCall = await a.next("call_incoming", 6000);
check(botCall.from === "bot-test-buddy", "Test Buddy calls back on request");
a.send({ type: "decline", callId: botCall.callId });
await a.next("call_ended");

a.send({ type: "call", to: "bot-test-buddy" });
await a.next("call_ringing");
await a.next("call_active", 6000);
check(true, "Test Buddy answers calls");
a.ws.send(Buffer.from([1, 0, 0xab]), { binary: true });
const echoAt = Date.now();
while (!a.frames.length && Date.now() - echoAt < 3000) await wait(25);
check(a.frames.length === 1 && a.frames[0][2] === 0xab, "Test Buddy echoes your video back");
a.send({ type: "hangup" });
await a.next("call_ended");

a.send({ type: "typing", to: "76561190000000002", on: true });
check((await b.next("typing")).on === true, "typing indicator forwarded");

a.send({ type: "lookup_players", steamIds: ["76561190000000002", "76561199999999999"] });
const found = await a.next("players");
check(found.players.length === 1 && found.players[0].number === mb.number, "server lookup returns only players with numbers");

// Bob is on a call with Test Buddy; Alice calling him gets Busy and he hears about it.
b.send({ type: "call", to: "bot-test-buddy" });
await b.next("call_ringing");
await b.next("call_active", 6000);
a.send({ type: "call", to: "76561190000000002" });
check((await a.next("error")).message === "Busy", "calling someone on a call is busy");
check((await b.next("missed_call")).from === "76561190000000001", "busy callee is told about the missed call");
b.send({ type: "hangup" });
await b.next("call_ended");

b.send({ type: "presence", server: { key: "", name: "" }, status: "dnd", name: "Bob" });
await a.next("contact");
a.send({ type: "call", to: "76561190000000002" });
check((await a.next("error")).message === "Do Not Disturb", "calls to someone on Do Not Disturb do not ring");
check((await b.next("missed_call")).from === "76561190000000001", "and show as missed for them");

b.send({ type: "presence", server: { key: "", name: "" }, status: "away", name: "Bobby" });
const away = await a.next("contact");
check(away.contact.status === "away" && away.contact.name === "Bobby", "status and name updates reach contacts");

b.send({ type: "game_score", game: "lane_dash", score: 120 });
await b.next("leaderboard");
a.send({ type: "game_score", game: "lane_dash", score: 80 });
const board = await a.next("leaderboard");
check(board.friends.length === 2 && board.friends[0].score === 120 && board.global[0].score === 120, "leaderboard ranks friends and global");
a.send({ type: "game_score", game: "lane_dash", score: 10 });
const board2 = await a.next("leaderboard");
check(board2.friends.find(r => r.steamId === "76561190000000001").score === 80, "lower score does not replace your best");

// Bob blocks Alice: her texts and calls stop reaching him, and he looks offline to her.
b.send({ type: "block", steamId: "76561190000000001" });
check((await b.next("blocked")).contact.steamId === "76561190000000001", "block confirmed");
check((await a.next("contact_hidden")).contact.online === false, "blocked player sees the blocker offline");
b.inbox.length = 0;
a.inbox.length = 0;
a.send({ type: "send", to: "76561190000000002", body: "hello?" });
check((await a.next("message")).message.body === "hello?", "blocked sender still sees their text as sent");
await wait(300);
check(!b.inbox.some(m => m.type === "message"), "blocked text never reaches the blocker");
a.send({ type: "call", to: "76561190000000002" });
check((await a.next("error")).message === "Not available", "blocked player cannot call");
b.send({ type: "report", steamId: "76561190000000001", reason: "spam" });
check((await b.next("reported")).steamId === "76561190000000001", "report accepted");
b.send({ type: "unblock", steamId: "76561190000000001" });
check((await b.next("unblocked")).steamId === "76561190000000001", "unblock confirmed");

a.send({ type: "presence", server: { key: "9.9.9.9:7777", name: "Same Rink" } });
b.send({ type: "presence", server: { key: "9.9.9.9:7777", name: "Same Rink" } });
await wait(200);
a.send({ type: "phone_state", state: { open: true, ringing: false, typing: true, call: false } });
const seen = await b.next("phone_state");
check(seen.from === "76561190000000001" && seen.state.typing === true, "players on the same server see each other's phone");

a.send({ type: "remove_contact", steamId: "76561190000000002" });
check((await a.next("contact_removed")).steamId === "76561190000000002", "removing a contact confirms to you");
check((await b.next("contact_removed")).steamId === "76561190000000001", "and removes you from theirs");
a.send({ type: "add_contact", number: mb.number });
await a.next("request_sent");
await b.next("friend_request");
b.send({ type: "respond_request", steamId: "76561190000000001", accept: true });
await a.next("contact");
await b.next("contact");

a.send({ type: "chat_send", body: "hello everyone badword" });
const heard = await b.next("chat");
check(heard.message.body.startsWith("hello everyone"), "global chat reaches other players");
b.send({ type: "chat_history" });
check((await b.next("chat_history")).messages.length >= 1, "chat history on open");

b.ws.close();
await wait(200);
const off = a.inbox.filter(m => m.type === "contact" && m.contact.steamId === "76561190000000002").pop();
check(off && !off.contact.online && off.contact.status === "offline", "disconnect shows offline");
check(off && typeof off.contact.lastSeen === "number", "last seen recorded on disconnect");

console.log("all passed");
process.exit(0);
