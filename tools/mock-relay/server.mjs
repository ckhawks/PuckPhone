// Local stand-in for the puckstats /phone relay. Same message protocol, in-memory state saved to
// data.json, no auth (it trusts the steamId in hello). Includes a bot contact, Test Buddy, so one
// person can test texting and calls alone.
//
//   npm install
//   npm start            (listens on ws://127.0.0.1:8787, or PORT)

import { WebSocketServer } from "ws";
import fs from "node:fs";
import path from "node:path";
import crypto from "node:crypto";
import { fileURLToPath } from "node:url";

const PORT = Number(process.env.PORT || 8787);
const DATA_FILE = process.env.DATA_FILE || path.join(path.dirname(fileURLToPath(import.meta.url)), "data.json");
const RING_TIMEOUT_MS = 30000;

const AREA_CODES = [
  { tag: "TRL", name: "1Toaster's Rink", kind: "community" },
  { tag: "MOCK", name: "Mock Community", kind: "community" },
  { tag: "PUCK", name: "Puck", kind: "default" },
  { tag: "PUCH", name: "Puck Hub", kind: "default" },
  { tag: "NA", name: "North America", kind: "region" },
  { tag: "EU", name: "Europe", kind: "region" },
  { tag: "SA", name: "South America", kind: "region" },
  { tag: "OCE", name: "Oceania", kind: "region" },
  { tag: "ASIA", name: "Asia", kind: "region" },
];
// Never assignable to players.
const RESERVED_TAGS = new Set(["SRV"]);

const BOT_ID = "bot-test-buddy";

// ---- State ----

let db = {
  users: {},      // steamId -> { steamId, name, number, contacts: [steamId] }
  messages: [],   // { id, from, to, body, at }
};
try {
  db = JSON.parse(fs.readFileSync(DATA_FILE, "utf8"));
} catch {
  // First run.
}
db.users[BOT_ID] = { steamId: BOT_ID, name: "Test Buddy", number: "PUCK-00042", contacts: [], ...db.users[BOT_ID] };

let saveTimer = null;
function save() {
  clearTimeout(saveTimer);
  saveTimer = setTimeout(() => fs.writeFileSync(DATA_FILE, JSON.stringify(db, null, 2)), 300);
}

const sockets = new Map();   // steamId -> Set<ws>
const presence = new Map();  // steamId -> { key, name }
const calls = new Map();     // callId -> { id, from, to, state, timer }

// ---- Helpers ----

function send(ws, message) {
  if (ws.readyState === ws.OPEN) {
    ws.send(JSON.stringify(message));
  }
}

function sendTo(steamId, message) {
  if (steamId === BOT_ID) {
    botReceive(message);
    return;
  }
  for (const ws of sockets.get(steamId) || []) {
    send(ws, message);
  }
}

function isOnline(steamId) {
  return steamId === BOT_ID || (sockets.get(steamId)?.size ?? 0) > 0;
}

function contactJson(steamId) {
  const user = db.users[steamId];
  const where = presence.get(steamId);
  return {
    steamId,
    name: user?.name ?? "Unknown",
    number: user?.number ?? "",
    online: isOnline(steamId),
    status: !isOnline(steamId) ? "offline" : steamId === BOT_ID ? "available" : where?.status || "available",
    server: steamId === BOT_ID ? "Bot Rink" : where?.name ?? "",
    serverKey: steamId === BOT_ID ? "" : where?.key ?? "",
    lastSeen: user?.lastSeen ?? null,
  };
}

function digitsFor(steamId) {
  const hash = crypto.createHash("sha256").update(steamId).digest();
  return hash.readUInt32BE(0) % 100000;
}

function numberTaken(number, exceptSteamId) {
  return Object.values(db.users).some(u => u.number === number && u.steamId !== exceptSteamId);
}

// Keep the user's digits when they can, bump to the next free ones when someone has them.
function assignNumber(user, tag) {
  const current = user.number ? Number(user.number.split("-")[1]) : digitsFor(user.steamId);
  for (let i = 0; i < 100000; i++) {
    const digits = String((current + i) % 100000).padStart(5, "0");
    const number = `${tag}-${digits}`;
    if (!numberTaken(number, user.steamId)) {
      return number;
    }
  }
  return null;
}

function watchersOf(steamId) {
  return Object.values(db.users).filter(u => u.contacts.includes(steamId)).map(u => u.steamId);
}

function broadcastContact(steamId) {
  const json = contactJson(steamId);
  for (const watcher of watchersOf(steamId)) {
    sendTo(watcher, { type: "contact", contact: hasBlocked(steamId, watcher) ? hiddenJson(steamId) : json });
  }
}

// A player who has blocked you looks offline to you.
function hiddenJson(steamId) {
  return { ...contactJson(steamId), online: false, status: "offline", server: "", serverKey: "", lastSeen: null };
}

function hasBlocked(blocker, other) {
  return (db.blocks ?? []).some(b => b.blocker === blocker && b.blocked === other);
}

function deliverMessage(from, to, body) {
  const message = { id: crypto.randomUUID(), from, to, body, at: Date.now() };
  db.messages.push(message);
  if (db.messages.length > 5000) {
    db.messages.splice(0, db.messages.length - 5000);
  }
  save();
  sendTo(from, { type: "message", message });
  sendTo(to, { type: "message", message, sender: contactJson(from) });
}

// ---- Calls ----

function activeCallOf(steamId) {
  for (const call of calls.values()) {
    if (call.from === steamId || call.to === steamId) {
      return call;
    }
  }
  return null;
}

function endCall(call, reasonForCaller, reasonForCallee) {
  clearTimeout(call.timer);
  calls.delete(call.id);
  sendTo(call.from, { type: "call_ended", callId: call.id, reason: reasonForCaller });
  sendTo(call.to, { type: "call_ended", callId: call.id, reason: reasonForCallee });
}

function startCall(from, to, ws) {
  if (!isOnline(to) || hasBlocked(to, from) || hasBlocked(from, to)) {
    send(ws, { type: "error", code: "call_failed", message: "Not available" });
    return;
  }
  if (activeCallOf(from)) {
    send(ws, { type: "error", code: "call_failed", message: "Busy" });
    return;
  }
  if (presence.get(to)?.status === "dnd") {
    // Do Not Disturb: no ring; it shows in their recents as missed.
    send(ws, { type: "error", code: "call_failed", message: "Do Not Disturb" });
    sendTo(to, { type: "missed_call", from, contact: contactJson(from), at: Date.now() });
    return;
  }
  if (activeCallOf(to)) {
    // They are on another call: tell the caller, and let the callee know they missed one.
    send(ws, { type: "error", code: "call_failed", message: "Busy" });
    sendTo(to, { type: "missed_call", from, contact: contactJson(from), at: Date.now() });
    return;
  }
  const call = { id: crypto.randomUUID(), from, to, state: "ringing" };
  call.timer = setTimeout(() => endCall(call, "No answer", "Missed call"), RING_TIMEOUT_MS);
  calls.set(call.id, call);
  sendTo(from, { type: "call_ringing", callId: call.id, to });
  sendTo(to, { type: "call_incoming", callId: call.id, from, contact: contactJson(from) });
}

// ---- Test Buddy ----

const BOT_LINES = [
  "lol",
  "u playing rn",
  "whats the score",
  "im in a game, cant talk",
  "who is this",
  "gg ez",
  "my team is selling so hard",
  "ok",
];

function botReceive(message) {
  if (message.type === "message" && message.message.to === BOT_ID) {
    const from = message.message.from;
    const body = message.message.body.toLowerCase();
    if (body.includes("call me")) {
      setTimeout(() => startCall(BOT_ID, from, { readyState: 0 }), 1500);
      setTimeout(() => deliverMessage(BOT_ID, from, "calling u"), 800);
      return;
    }
    const line = BOT_LINES[Math.floor(Math.random() * BOT_LINES.length)];
    // Show the "..." bubble for a bit before replying.
    setTimeout(() => sendTo(from, { type: "typing", from: BOT_ID, on: true }), 500);
    setTimeout(() => deliverMessage(BOT_ID, from, line), 2000 + Math.random() * 1500);
  }
  if (message.type === "call_incoming") {
    // Pick up after a few rings.
    setTimeout(() => {
      const call = calls.get(message.callId);
      if (call && call.state === "ringing") {
        call.state = "active";
        clearTimeout(call.timer);
        sendTo(call.from, { type: "call_active", callId: call.id });
      }
    }, 3500);
  }
}

// ---- Socket handling ----

const wss = new WebSocketServer({ port: PORT });
console.log(`PuckPhone mock relay on ws://127.0.0.1:${PORT}`);

wss.on("connection", ws => {
  let me = null;

  ws.on("message", (raw, isBinary) => {
    if (isBinary) {
      if (me) {
        forwardVideo(me, raw);
      }
      return;
    }
    let message;
    try {
      message = JSON.parse(raw.toString());
    } catch {
      return;
    }
    if (message.type === "hello") {
      onHello(message);
      return;
    }
    if (!me) {
      send(ws, { type: "error", code: "not_ready", message: "Say hello first" });
      return;
    }
    const user = db.users[me];
    switch (message.type) {
      case "presence":
        presence.set(me, { key: message.server?.key ?? "", name: message.server?.name ?? "", status: ["away", "dnd"].includes(message.status) ? message.status : "available" });
        if (typeof message.name === "string" && message.name.trim()) {
          user.name = message.name.trim().slice(0, 32);
          save();
        }
        broadcastContact(me);
        syncRink(me);
        break;

      case "setup": {
        const tag = String(message.tag || "").toUpperCase();
        if (RESERVED_TAGS.has(tag) || !AREA_CODES.some(a => a.tag === tag)) {
          send(ws, { type: "error", code: "bad_tag", message: "That area is not available." });
          return;
        }
        const number = assignNumber(user, tag);
        if (!number) {
          send(ws, { type: "error", code: "full", message: "That area is full." });
          return;
        }
        user.number = number;
        save();
        console.log(`${user.name} is now ${number}`);
        send(ws, { type: "me", number });
        broadcastContact(me);
        greetOnce(me);
        break;
      }

      case "add_contact": {
        const number = String(message.number || "").toUpperCase();
        const target = Object.values(db.users).find(u => u.number === number);
        if (!target) {
          send(ws, { type: "error", code: "not_found", message: "No one has that number." });
          return;
        }
        if (target.steamId === me) {
          send(ws, { type: "error", code: "self", message: "That is your own number." });
          return;
        }
        requestContact(me, target.steamId);
        break;
      }

      case "remove_contact": {
        const them = String(message.steamId || "");
        if (!db.users[them] || them === me || them === BOT_ID) break;
        user.contacts = user.contacts.filter(c => c !== them);
        db.users[them].contacts = db.users[them].contacts.filter(c => c !== me);
        save();
        sendTo(me, { type: "contact_removed", steamId: them });
        sendTo(them, { type: "contact_removed", steamId: me });
        break;
      }

      case "block": {
        const them = String(message.steamId || "");
        if (!db.users[them] || them === me || them === BOT_ID) break;
        db.blocks ??= [];
        if (!hasBlocked(me, them)) db.blocks.push({ blocker: me, blocked: them, at: Date.now() });
        user.contacts = user.contacts.filter(c => c !== them);
        db.requests = (db.requests ?? []).filter(r => !((r.from === me && r.to === them) || (r.from === them && r.to === me)));
        save();
        const call = activeCallOf(me);
        if (call && (call.from === them || call.to === them)) endCall(call, "Call ended", "Call ended");
        send(ws, { type: "blocked", contact: contactJson(them) });
        sendTo(them, { type: "contact_hidden", contact: hiddenJson(me) });
        break;
      }

      case "unblock": {
        const them = String(message.steamId || "");
        db.blocks = (db.blocks ?? []).filter(b => !(b.blocker === me && b.blocked === them));
        save();
        send(ws, { type: "unblocked", steamId: them });
        broadcastContact(me);
        break;
      }

      case "report": {
        const them = String(message.steamId || "");
        const reason = String(message.reason || "");
        if (!["harassment", "spam", "inappropriate_media", "scam", "other"].includes(reason) || !db.users[them]) break;
        const between = db.messages.filter(m => (m.from === me && m.to === them) || (m.from === them && m.to === me)).slice(-20);
        db.reports ??= [];
        db.reports.push({ reporter: me, reported: them, reason, messages: between, at: Date.now() });
        save();
        console.log(`REPORT: ${user.name} reported ${db.users[them].name} for ${reason} (${between.length} messages)`);
        send(ws, { type: "reported", steamId: them });
        break;
      }
      case "feedback": {
        const kind = message.kind === "bug" || message.kind === "idea" ? message.kind : null;
        const body = String(message.body || "").trim().slice(0, 1000);
        if (!kind || !body) break;
        db.feedback ??= [];
        db.feedback.push({ from: me, kind, body, build: String(message.build || ""), server: String(message.server || ""), at: Date.now() });
        save();
        console.log(`FEEDBACK (${kind}) from ${user.name}: ${body}`);
        send(ws, { type: "feedback_sent", id: String(db.feedback.length) });
        break;
      }

      case "respond_request": {
        const from = String(message.steamId || "");
        const request = (db.requests ?? []).find(r => r.from === from && r.to === me);
        if (!request) break;
        db.requests = db.requests.filter(r => r !== request);
        if (message.accept) {
          befriend(me, from);
        } else {
          // Quietly drop it from their pending list; no "declined" notice.
          sendTo(from, { type: "request_removed", steamId: me });
          save();
        }
        break;
      }

      case "send": {
        const to = String(message.to || "");
        const body = String(message.body || "").slice(0, 300).trim();
        if (!db.users[to] || !body) {
          return;
        }
        if (hasBlocked(to, me)) {
          // Looks sent to them; never stored or delivered.
          send(ws, { type: "message", message: { id: "x" + crypto.randomUUID(), from: me, to, body, at: Date.now() } });
          return;
        }
        deliverMessage(me, to, body);
        break;
      }

      case "lookup_players": {
        const ids = Array.isArray(message.steamIds) ? message.steamIds.slice(0, 64).map(String) : [];
        const players = ids
          .filter(id => db.users[id]?.number && id !== me && !hasBlocked(id, me))
          .map(contactJson);
        send(ws, { type: "players", players });
        break;
      }

      case "game_score": {
        const game = String(message.game || "");
        const score = Number(message.score);
        if (!GAMES.has(game) || !Number.isInteger(score) || score < 0) break;
        db.scores ??= {};
        const key = `${game}:${me}`;
        db.scores[key] = Math.max(db.scores[key] ?? 0, Math.min(score, 1_000_000));
        save();
        sendLeaderboard(ws, me, game);
        break;
      }

      case "phone_state": {
        const state = { open: !!message.state?.open, ringing: !!message.state?.ringing, typing: !!message.state?.typing, call: !!message.state?.call };
        phoneStates.set(me, state);
        for (const other of sameServer(me)) {
          if (!hasBlocked(other, me)) sendTo(other, { type: "phone_state", from: me, state });
        }
        break;
      }

      case "chat_history":
        send(ws, { type: "chat_history", messages: (db.chat ?? []).filter(m => !hasBlocked(me, m.from) && !hasBlocked(m.from, me)).slice(-50) });
        break;

      case "chat_send": {
        const body = String(message.body || "").replace(/[\u0000-\u001f]/g, " ").trim().slice(0, 200);
        if (!body || !user.number) break;
        const line = { id: crypto.randomUUID(), from: me, name: user.name, number: user.number, body, at: Date.now() };
        db.chat ??= [];
        db.chat.push(line);
        if (db.chat.length > 100) db.chat.splice(0, db.chat.length - 100);
        for (const id of sockets.keys()) {
          if (!hasBlocked(id, me) && !hasBlocked(me, id)) sendTo(id, { type: "chat", message: line });
        }
        break;
      }

      case "memes":
        // Memes live in the puckstats database; the local relay has none.
        send(ws, { type: "memes", offset: 0, memes: [], more: false });
        break;

      case "bank": {
        // Fake but stable numbers; the puckstats relay reads the real economy tables.
        const now = Date.now();
        send(ws, {
          type: "bank",
          balance: 1000 + (digitsFor(me) % 4000),
          transactions: [
            { amount: 25, type: "playtime", description: "Playtime reward", at: now - 3600_000 },
            { amount: 100, type: "award", description: "Match award: Most goals", at: now - 2 * 3600_000 },
            { amount: -250, type: "case_open", description: "Opened a case", at: now - 86400_000 },
          ],
        });
        break;
      }

      case "leaderboard":
        if (GAMES.has(String(message.game || ""))) sendLeaderboard(ws, me, String(message.game));
        break;

      case "typing": {
        const to = String(message.to || "");
        if (db.users[to] && !hasBlocked(to, me)) {
          sendTo(to, { type: "typing", from: me, on: !!message.on });
        }
        break;
      }

      case "call":
        startCall(me, String(message.to || ""), ws);
        break;

      case "answer": {
        const call = calls.get(message.callId);
        if (call && call.to === me && call.state === "ringing") {
          call.state = "active";
          clearTimeout(call.timer);
          sendTo(call.from, { type: "call_active", callId: call.id });
          sendTo(call.to, { type: "call_active", callId: call.id });
        }
        break;
      }

      case "decline": {
        const call = calls.get(message.callId);
        if (call && call.to === me) {
          endCall(call, message.reason === "busy" ? "Busy" : message.reason === "dnd" ? "Do Not Disturb" : "Declined", "Declined");
        }
        break;
      }

      case "hangup": {
        const call = calls.get(message.callId) || activeCallOf(me);
        if (call && (call.from === me || call.to === me)) {
          const wasRinging = call.state === "ringing";
          endCall(call, "Call ended", wasRinging ? "Missed call" : "Call ended");
        }
        break;
      }
    }
  });

  ws.on("close", () => {
    if (!me) {
      return;
    }
    sockets.get(me)?.delete(ws);
    if (!isOnline(me)) {
      for (const other of sameServer(me)) {
        sendTo(other, { type: "phone_state", from: me, state: { open: false, ringing: false, typing: false, call: false } });
      }
      phoneStates.delete(me);
      presence.delete(me);
      if (db.users[me]) {
        db.users[me].lastSeen = Date.now();
        save();
      }
      const call = activeCallOf(me);
      if (call) {
        endCall(call, "Connection lost", "Connection lost");
      }
      broadcastContact(me);
    }
  });

  function onHello(message) {
    const steamId = String(message.steamId || "");
    if (!steamId || steamId === BOT_ID) {
      send(ws, { type: "error", code: "bad_hello", message: "No steamId" });
      return;
    }
    me = steamId;
    let user = db.users[steamId];
    if (!user) {
      user = { steamId, name: "", number: "", contacts: [BOT_ID] };
      db.users[steamId] = user;
    }
    user.name = String(message.name || user.name || "Player").slice(0, 32);
    save();
    if (!sockets.has(steamId)) {
      sockets.set(steamId, new Set());
    }
    sockets.get(steamId).add(ws);
    presence.set(steamId, { key: message.server?.key ?? "", name: message.server?.name ?? "", status: ["away", "dnd"].includes(message.status) ? message.status : "available" });
    console.log(`hello from ${user.name} (${steamId}) ${user.number || "(no number)"}`);

    send(ws, {
      type: "welcome",
      me: user.number ? { number: user.number } : null,
      areaCodes: AREA_CODES,
      contacts: user.contacts.map(id => (hasBlocked(id, steamId) ? hiddenJson(id) : contactJson(id))),
      blocked: (db.blocks ?? []).filter(b => b.blocker === steamId).map(b => contactJson(b.blocked)),
      messages: db.messages.filter(m => m.from === steamId || m.to === steamId).slice(-300),
      people: peopleFor(steamId),
      requests: {
        incoming: (db.requests ?? []).filter(r => r.to === steamId).map(r => contactJson(r.from)),
        outgoing: (db.requests ?? []).filter(r => r.from === steamId).map(r => contactJson(r.to)),
      },
    });
    broadcastContact(steamId);

    if (user.number) {
      greetOnce(steamId);
    }
  }
});

// ---- Contacts and requests ----

// Adding someone sends them a request; they become each other's contacts when they accept.
// If they already have you (or already asked you), it is mutual right away.
function requestContact(me, target) {
  if (hasBlocked(me, target)) {
    sendTo(me, { type: "error", code: "blocked", message: "Unblock them first." });
    return;
  }
  if (hasBlocked(target, me)) {
    sendTo(me, { type: "request_sent", contact: hiddenJson(target) });
    return;
  }
  const mine = db.users[me];
  const theirs = db.users[target];
  db.requests ??= [];
  const theyAskedMe = db.requests.some(r => r.from === target && r.to === me);
  if (target === BOT_ID || theirs?.contacts.includes(me) || theyAskedMe) {
    db.requests = db.requests.filter(r => !(r.from === target && r.to === me));
    befriend(me, target);
    return;
  }
  if (mine.contacts.includes(target)) {
    sendTo(me, { type: "contact", contact: contactJson(target) });
    return;
  }
  if (!db.requests.some(r => r.from === me && r.to === target)) {
    db.requests.push({ from: me, to: target, at: Date.now() });
    save();
  }
  sendTo(me, { type: "request_sent", contact: contactJson(target) });
  sendTo(target, { type: "friend_request", contact: contactJson(me) });
}

function befriend(a, b) {
  for (const [x, y] of [[a, b], [b, a]]) {
    const u = db.users[x];
    if (u && !u.contacts.includes(y)) u.contacts.push(y);
  }
  save();
  sendTo(a, { type: "contact", contact: contactJson(b) });
  sendTo(b, { type: "contact", contact: contactJson(a) });
}

// ---- What modded players on the same server see ----

const phoneStates = new Map();

function sameServer(steamId) {
  const key = presence.get(steamId)?.key;
  if (!key) return [];
  return [...presence.entries()].filter(([id, p]) => id !== steamId && p.key === key).map(([id]) => id);
}

function syncRink(me) {
  const mine = phoneStates.get(me);
  for (const other of sameServer(me)) {
    const theirs = phoneStates.get(other);
    if (theirs && !hasBlocked(me, other)) sendTo(me, { type: "phone_state", from: other, state: theirs });
    if (mine && !hasBlocked(other, me)) sendTo(other, { type: "phone_state", from: me, state: mine });
  }
}

// ---- Games ----

const GAMES = new Set(["lane_dash"]);

// Your contacts and you, plus the global top 10.
function sendLeaderboard(ws, me, game) {
  const scores = db.scores ?? {};
  const row = (steamId, score) => ({ steamId, name: db.users[steamId]?.name || "Someone", score });
  const all = Object.entries(scores)
    .filter(([key]) => key.startsWith(game + ":"))
    .map(([key, score]) => row(key.slice(game.length + 1), score))
    .sort((a, b) => b.score - a.score);
  const friendIds = new Set([me, ...(db.users[me]?.contacts ?? [])]);
  send(ws, { type: "leaderboard", game, friends: all.filter(r => friendIds.has(r.steamId)), global: all.slice(0, 10) });
}

// ---- Video ----

// Frames go only to the other person on a connected call. A receiver that is behind gets
// frames dropped rather than queued, so video stays live instead of lagging.
const MAX_BUFFERED = 256 * 1024;

function forwardVideo(from, frame) {
  const call = activeCallOf(from);
  if (!call || call.state !== "active") {
    return;
  }
  const to = call.from === from ? call.to : call.from;
  if (to === BOT_ID) {
    // Test Buddy shows you your own camera, slightly delayed, so one person can test video.
    setTimeout(() => {
      for (const ws of sockets.get(from) || []) {
        if (ws.readyState === ws.OPEN && ws.bufferedAmount < MAX_BUFFERED) {
          ws.send(frame, { binary: true });
        }
      }
    }, 250);
    return;
  }
  for (const ws of sockets.get(to) || []) {
    if (ws.readyState === ws.OPEN && ws.bufferedAmount < MAX_BUFFERED) {
      ws.send(frame, { binary: true });
    }
  }
}

// Test Buddy says hi once, so there is something in Messages right away.
function greetOnce(steamId) {
  if (!db.messages.some(m => m.from === BOT_ID && m.to === steamId)) {
    setTimeout(() => deliverMessage(BOT_ID, steamId, "yo its test buddy. text me \"call me\" to test calls"), 4000);
  }
}

// Everyone this user has a thread with but who is not in their contacts, so names resolve.
function peopleFor(steamId) {
  const user = db.users[steamId];
  const ids = new Set();
  for (const m of db.messages) {
    if (m.from === steamId) ids.add(m.to);
    if (m.to === steamId) ids.add(m.from);
  }
  return [...ids].filter(id => !user.contacts.includes(id)).map(contactJson);
}
