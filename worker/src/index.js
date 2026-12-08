// 아나(Ahna) 서버 — Cloudflare Workers 무료판
//
// Docker 서버판(server/Server/Program.cs)과 같은 주소·같은 통신 규칙을 씁니다. 앱은 어느 쪽 서버인지 모릅니다.
//   - 기기 연결(초대 주소 → 기기 토큰), 서버 중계(/_bridge/*), 큰 파일 나눠 올리기(/_ahna/chunk)
//   - 근처 기기로 맡기기(/_ahna/drop, 최대 10분 보관), 1회용 게스트 링크(/s/…)
//   - 관리자 페이지(/admin), 공지·알림·사용량 한도·초기화·차단
//   - 내려받기 화면(/download, /d)과 초대 화면(/i/{코드})
//
// 모든 연결은 Durable Object 하나(Hub)가 맡습니다. 몇 명이 쓰는 정도는 무료 한도 안에 들어갑니다.
// 설정: 비밀값 AHNA_KEY · AHNA_INVITE · AHNA_ADMIN_PASSWORD(선택), 변수 AHNA_TZ(하루 사용량 기준 시간대).

import { ADMIN_HTML } from "./admin-page.js";

const VERSION = "2.4";
// 앱 파일과 업데이트가 있는 GitHub 저장소 (scripts/set_repo.py가 포크한 저장소로 바꿉니다)
const UPDATE_REPO = "hanidayo/ahna-public";
const RELEASES_PAGE = `https://github.com/${UPDATE_REPO}/releases/latest`;
const releaseFile = (name) => `https://github.com/${UPDATE_REPO}/releases/latest/download/${name}`;

const MAX_FILE = 4 * 1024 * 1024 * 1024;
const SMALL_BODY = 16384;
const FRAME = 65536;                 // 앱은 64 KiB보다 큰 바이너리 메시지를 받지 않습니다.
const WINDOW = 8 * 1024 * 1024;      // 받는 기기가 {"got"}으로 확인하기 전에 앞서 보낼 수 있는 양
const DROP_ID = "0".repeat(32);
const DROP_LIMIT = 2 * 1024 * 1024 * 1024;
const PART = 1024 * 1024;            // 맡긴 파일은 1 MiB 조각으로 Durable Object 저장소에 둡니다.
const RESET_TEXT = "관리자가 이 기기의 서버 연결을 초기화했습니다. 초대 주소를 다시 넣으면 다시 연결됩니다.";
const BLOCKED_TEXT = "서버 관리자가 이 기기를 차단했습니다. 서버를 통한 전송을 쓸 수 없습니다.";

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (url.pathname === "/_ahna/health" && request.method === "GET") return json({ status: "ok", version: VERSION });
    const hub = env.HUB.get(env.HUB.idFromName("ahna"));
    return hub.fetch(request);
  },
};

// ───────────── 작은 도구 ─────────────
const enc = new TextEncoder();
function json(value, status = 200, headers = {}) {
  return new Response(JSON.stringify(value), { status, headers: { "Content-Type": "application/json; charset=utf-8", ...headers } });
}
function empty(status) { return new Response(null, { status }); }
function hex(buf) { return [...new Uint8Array(buf)].map((b) => b.toString(16).padStart(2, "0")).join(""); }
async function sha256(text) { return new Uint8Array(await crypto.subtle.digest("SHA-256", typeof text === "string" ? enc.encode(text) : text)); }
async function hmacHex(key, message) {
  const k = await crypto.subtle.importKey("raw", enc.encode(key), { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
  return hex(await crypto.subtle.sign("HMAC", k, enc.encode(message)));
}
async function same(a, b) {
  const [x, y] = await Promise.all([sha256(a), sha256(b)]);
  return crypto.subtle.timingSafeEqual ? crypto.subtle.timingSafeEqual(x, y) : x.every((v, i) => v === y[i]);
}
function randomHex(n) { return hex(crypto.getRandomValues(new Uint8Array(n))); }
function randomToken() { return btoa(String.fromCharCode(...crypto.getRandomValues(new Uint8Array(32)))).replace(/=+$/, "").replace(/\+/g, "-").replace(/\//g, "_"); }
function cleanText(value, max) { const t = [...String(value ?? "")].filter((ch) => ch.charCodeAt(0) >= 32 && ch.charCodeAt(0) !== 127).join("").trim(); return t.length > max ? t.slice(0, max) : t; }
function htmlEncode(s) { return String(s).replace(/&/g, "&amp;").replace(/</g, "&lt;").replace(/>/g, "&gt;").replace(/"/g, "&quot;").replace(/'/g, "&#39;"); }
function count(s, ch) { let n = 0; for (const c of s) if (c === ch) n++; return n; }
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
function withTimeout(promise, ms, message = "시간 초과") {
  let t; return Promise.race([promise, new Promise((_, rej) => { t = setTimeout(() => rej(new Error(message)), ms); })]).finally(() => clearTimeout(t));
}
function cookie(request, name) {
  for (const part of (request.headers.get("Cookie") || "").split(";")) { const i = part.indexOf("="); if (i > 0 && part.slice(0, i).trim() === name) return part.slice(i + 1).trim(); }
  return null;
}
const isGuid = (s) => /^[0-9a-fA-F]{32}$/.test(s);
const isLowerGuid = (s) => /^[0-9a-f]{32}$/.test(s);

// ───────────── 경로 규칙 (server/Common/Wire.cs 와 같음) ─────────────
function guestComputer(path) {
  const p = path.split("?")[0];
  if (p.length < 58 || !p.startsWith("/s/") || p[35] !== "/") return null;
  const cid = p.slice(3, 35);
  if (!isLowerGuid(cid)) return null;
  const rest = p.slice(36), slash = rest.indexOf("/"), token = slash < 0 ? rest : rest.slice(0, slash);
  return token.length >= 22 && token.length <= 64 && /^[A-Za-z0-9_-]+$/.test(token) ? cid : null;
}
function guestAllowed(method, p) {
  if (guestComputer(p) === null) return false;
  const rest = p.slice(36), slash = rest.indexOf("/"), tail = slash < 0 ? "" : rest.slice(slash);
  if (method === "GET") return tail === "" || tail === "/info" || tail === "/status" || (tail.startsWith("/file/") && tail.length > 6 && tail.length <= 9 && /^[0-9]+$/.test(tail.slice(6)) && (tail.length === 7 || tail[6] !== "0"));
  return method === "POST" && (tail === "/decline" || tail === "/request" || tail === "/upload");
}
function allowed(method, path) {
  const p = path.split("?")[0];
  if (path.length > 4096 || !path.startsWith("/") || path.startsWith("//") || path.includes("#") || path.includes("\\")) return false;
  return (method === "GET" && (["/", "/index.html", "/app.js", "/style.css", "/api/state"].includes(p) || (p.startsWith("/api/download/") && isGuid(p.slice(14)))))
    || (method === "POST" && (["/api/pair", "/api/logout", "/api/upload"].includes(p) || (p.startsWith("/api/received/") && isGuid(p.slice(14)))))
    || guestAllowed(method, p);
}
function largeBody(path) { const p = path.split("?")[0]; return p === "/api/upload" || (guestComputer(p) !== null && p.endsWith("/upload") && count(p, "/") === 4); }
function guestPage(method, path) { return method === "GET" && guestComputer(path) !== null && count(path.split("?")[0], "/") === 3; }

// ───────────── WebSocket 한 개를 순서대로 읽기 ─────────────
class Sock {
  constructor(ws) {
    this.ws = ws; this.queue = []; this.waiters = []; this.closed = false;
    this.acked = 0; this.gotSeen = false; this.sentTotal = 0; this.ackWaiters = []; this.onGot = null; this.onBinary = null; this.onClose = null;
    ws.addEventListener("message", (e) => this._message(e.data));
    ws.addEventListener("close", () => this._closed());
    ws.addEventListener("error", () => this._closed());
  }
  _message(data) {
    if (typeof data === "string") {
      if (data.length > 32768) return this.abort();
      let value; try { value = JSON.parse(data); } catch { return this.abort(); }
      if (value && typeof value === "object" && !Array.isArray(value) && typeof value.got === "number" && Object.keys(value).length === 1) {
        this.acked = value.got; this.gotSeen = true; try { this.onGot?.(value.got); } catch {}
        this._wakeAck(); return;
      }
      this._push({ text: value });
    } else {
      const bytes = new Uint8Array(data);
      if (this.onBinary) return this.onBinary(bytes);
      this._push({ bin: bytes });
    }
  }
  _push(m) { const w = this.waiters.shift(); if (w) { clearTimeout(w.t); w.res(m); } else if (this.queue.length < 4096) this.queue.push(m); else this.abort(); }
  _wakeAck() { const list = this.ackWaiters; this.ackWaiters = []; for (const w of list) { clearTimeout(w.t); w(); } }
  _closed() {
    if (this.closed) return; this.closed = true;
    for (const w of this.waiters) { clearTimeout(w.t); w.rej(new Error("연결 종료")); }
    this.waiters = []; this._wakeAck();
    try { this.onClose?.(); } catch {}
  }
  next(ms) {
    if (this.queue.length) return Promise.resolve(this.queue.shift());
    if (this.closed) return Promise.reject(new Error("연결 종료"));
    return new Promise((res, rej) => {
      const w = { res, rej };
      w.t = setTimeout(() => { const i = this.waiters.indexOf(w); if (i >= 0) this.waiters.splice(i, 1); rej(new Error("응답 대기 시간 초과")); }, ms);
      this.waiters.push(w);
    });
  }
  async json(ms) { const m = await this.next(ms); if (!m.text || typeof m.text !== "object") throw new Error("잘못된 중계 메시지"); return m.text; }
  /** 바이너리를 받는 함수 연결. 이미 줄에 들어온 바이너리부터 넘깁니다. */
  binary(fn) {
    while (this.queue.length && this.queue[0].bin) fn(this.queue.shift().bin);
    if (this.queue.length) throw new Error("잘못된 중계 메시지");
    this.onBinary = fn;
  }
  waitAck(ms) {
    if (this.closed) return Promise.reject(new Error("연결 종료"));
    return new Promise((res, rej) => { const w = () => res(); w.t = setTimeout(() => { const i = this.ackWaiters.indexOf(w); if (i >= 0) this.ackWaiters.splice(i, 1); rej(new Error("받는 기기가 응답하지 않습니다")); }, ms); this.ackWaiters.push(w); });
  }
  send(value) { if (this.closed) throw new Error("연결 종료"); this.ws.send(typeof value === "string" || value instanceof Uint8Array || value instanceof ArrayBuffer ? value : JSON.stringify(value)); }
  close(code = 1000, reason = "") { try { this.ws.close(code, reason); } catch {} this._closed(); }
  abort() { this.close(1011, ""); }
}

/** 받는 기기 쪽 WebSocket으로 본문을 64 KiB씩 보냅니다. 받는 기기의 {"got"}보다 WINDOW 이상 앞서지 않습니다. */
async function sendBody(sock, body, length) {
  const pump = async (chunk) => {
    for (let o = 0; o < chunk.length; o += FRAME) {
      const part = chunk.subarray(o, Math.min(o + FRAME, chunk.length));
      while (!sock.noAck && sock.sentTotal - sock.acked > WINDOW) {
        try { await sock.waitAck(sock.gotSeen ? 120000 : 15000); }
        catch (e) { if (sock.closed || sock.gotSeen) throw e; sock.noAck = true; }   // 확인을 보내지 않는 예전 앱
      }
      sock.send(part); sock.sentTotal += part.length;
    }
  };
  if (length === 0) return;
  if (body instanceof Uint8Array) { if (body.length !== length) throw new Error("본문 길이가 맞지 않습니다"); return pump(body); }
  if (!body) throw new Error("본문이 없습니다");
  const reader = body.getReader(); let left = length;
  while (left > 0) {
    const { done, value } = await reader.read();
    if (done) throw new Error("본문이 끝까지 오지 않았습니다");
    if (value.length > left) throw new Error("본문이 너무 깁니다");
    await pump(value); left -= value.length;
  }
  try { const extra = await reader.read(); if (!extra.done && extra.value?.length) throw new Error("본문이 너무 깁니다"); } catch (e) { if (String(e.message).includes("너무")) throw e; }
}

// ───────────── 관리자 저장소 (server/Server/Admin.cs 와 같은 내용) ─────────────
class Registry {
  constructor(hub) {
    this.hub = hub; this.dirty = false;
    let data = null;
    try { const row = hub.sql.exec("SELECT v FROM kv WHERE k='admin'").toArray()[0]; data = row ? JSON.parse(row.v) : null; } catch {}
    this.data = Object.assign({ Epoch: 0, LimitGB: 0, Enforce: false, Devices: {}, Notices: [] }, data || {});
  }
  get today() { return this.hub.day(new Date()); }
  get limitBytes() { return this.data.LimitGB <= 0 ? 0 : Math.floor(this.data.LimitGB * 1024 * 1024 * 1024); }
  get enforce() { return this.data.Enforce && this.data.LimitGB > 0; }
  generation(id) { return [this.data.Devices[id]?.Gen ?? 0, this.data.Epoch]; }
  blocked(id) { return !!this.data.Devices[id]?.Blocked; }
  known(id) { return Object.prototype.hasOwnProperty.call(this.data.Devices, id); }
  get(id) {
    let d = this.data.Devices[id];
    if (!d) {
      const all = Object.entries(this.data.Devices);
      if (all.length >= 2000) for (const [k] of all.filter(([, v]) => v.Hidden && !v.Gen && !v.Blocked).sort((a, b) => a[1].Last.localeCompare(b[1].Last)).slice(0, 100)) delete this.data.Devices[k];
      const now = new Date().toISOString();
      d = { Name: "", Platform: "", First: now, Last: now, Ip: "", Gen: 0, Blocked: false, Hidden: false, WarnedDay: null, Days: {} };
      this.data.Devices[id] = d; this.dirty = true;
    }
    return d;
  }
  touch(id, ip, name, platform) {
    if (Object.keys(this.data.Devices).length >= 2000 && !this.known(id)) return;
    const d = this.get(id), now = new Date();
    if (now - new Date(d.Last) > 60000) { d.Last = now.toISOString(); this.dirty = true; }
    if (ip && ip !== d.Ip) { d.Ip = ip.slice(0, 64); this.dirty = true; }
    if (name && name !== d.Name) { d.Name = name; this.dirty = true; }
    if (platform && platform !== d.Platform) { d.Platform = platform; this.dirty = true; }
    if (d.Hidden) { d.Hidden = false; this.dirty = true; }
    this.later();
  }
  used(id) { return this.data.Devices[id]?.Days?.[this.today] ?? 0; }
  add(id, bytes) {
    if (bytes <= 0) return false;
    const d = this.get(id), today = this.today;
    d.Days[today] = (d.Days[today] ?? 0) + bytes; this.dirty = true;
    const keys = Object.keys(d.Days).sort(); if (keys.length > 40) for (const k of keys.slice(0, keys.length - 35)) delete d.Days[k];
    this.later();
    const limit = this.limitBytes;
    if (limit > 0 && d.Days[today] >= limit && d.WarnedDay !== today) { d.WarnedDay = today; return true; }
    return false;
  }
  settings(limitGB, enforce) { this.data.LimitGB = Math.min(100000, Math.max(0, Math.round(limitGB * 10) / 10)); this.data.Enforce = enforce; this.save(); }
  setBlocked(id, blocked) { const d = this.data.Devices[id]; if (!d) return false; d.Blocked = blocked; this.save(); return true; }
  reset(id) { const d = this.data.Devices[id]; if (!d) return false; d.Gen = (d.Gen ?? 0) + 1; this.save(); return true; }
  hide(id) { const d = this.data.Devices[id]; if (!d) return false; d.Hidden = true; this.save(); return true; }
  prune() { const before = this.data.Notices.length; this.data.Notices = this.data.Notices.filter((n) => Date.now() - new Date(n.Created) <= 30 * 86400000); if (this.data.Notices.length !== before) this.dirty = true; }
  announce(text) {
    const id = randomHex(6); this.prune();
    this.data.Notices.unshift({ Id: id, Text: text, Created: new Date().toISOString(), Reads: {} });
    this.data.Notices = this.data.Notices.slice(0, 30); this.save(); return id;
  }
  removeNotice(id) { const before = this.data.Notices.length; this.data.Notices = this.data.Notices.filter((n) => n.Id !== id); const removed = this.data.Notices.length !== before; if (removed) this.save(); return removed; }
  notices() { this.prune(); return this.data.Notices.map((n) => ({ id: n.Id, text: n.Text, created: Math.floor(new Date(n.Created).getTime() / 1000) })); }
  readNotice(id, device) { const n = this.data.Notices.find((x) => x.Id === id); if (!n || n.Reads[device] || Object.keys(n.Reads).length >= 2000) return; n.Reads[device] = new Date().toISOString(); this.dirty = true; this.later(); }
  resetAll() { this.data.Epoch++; this.save(); }
  snapshot(online) {
    const today = this.today, dayKeys = (n) => Array.from({ length: n }, (_, i) => this.hub.day(new Date(Date.now() - i * 86400000)));
    const sum = (d, n) => { const keys = new Set(dayKeys(n)); return Object.entries(d.Days || {}).filter(([k]) => keys.has(k)).reduce((a, [, v]) => a + v, 0); };
    this.prune();
    const all = Object.values(this.data.Devices);
    return {
      total: { today: all.reduce((a, d) => a + sum(d, 1), 0), week: all.reduce((a, d) => a + sum(d, 7), 0), month: all.reduce((a, d) => a + sum(d, 30), 0) },
      days: dayKeys(7).reverse().map((key) => ({ day: key, bytes: all.reduce((a, d) => a + (d.Days?.[key] ?? 0), 0) })),
      notices: this.data.Notices.map((n) => ({ id: n.Id, text: n.Text, created: n.Created, reads: Object.keys(n.Reads).length })),
      limitGB: this.data.LimitGB, enforce: this.data.Enforce, epoch: this.data.Epoch,
      devices: Object.entries(this.data.Devices).filter(([, d]) => !d.Hidden).map(([id, d]) => ({
        id, name: d.Name, platform: d.Platform, online: online(id), first: d.First, last: d.Last, ip: d.Ip, blocked: d.Blocked, resets: d.Gen ?? 0,
        today: sum(d, 1), week: sum(d, 7), month: sum(d, 30),
      })).sort((a, b) => (b.online - a.online) || b.last.localeCompare(a.last)),
      _today: today,
    };
  }
  later() { if (this.timer) return; this.timer = setTimeout(() => { this.timer = null; if (this.dirty) this.save(); }, 20000); }
  save() { this.dirty = false; this.hub.sql.exec("INSERT INTO kv(k,v) VALUES('admin',?) ON CONFLICT(k) DO UPDATE SET v=excluded.v", JSON.stringify(this.data)); }
}

// ───────────── 모든 연결을 맡는 Durable Object ─────────────
export class Hub {
  constructor(ctx, env) {
    this.ctx = ctx; this.env = env; this.sql = ctx.storage.sql;
    this.sql.exec("CREATE TABLE IF NOT EXISTS kv(k TEXT PRIMARY KEY, v TEXT)");
    this.sql.exec("CREATE TABLE IF NOT EXISTS parts(token TEXT, idx INTEGER, seq INTEGER, data BLOB, PRIMARY KEY(token, idx, seq))");
    this.sql.exec("DELETE FROM parts");   // 맡긴 파일은 서버가 다시 시작하면 사라집니다(Docker판과 같음).
    this.key = (env.AHNA_KEY || "").trim();
    this.invite = (env.AHNA_INVITE || "").trim();
    this.adminPassword = (env.AHNA_ADMIN_PASSWORD || "").trim();
    this.tz = (env.AHNA_TZ || "Asia/Seoul").trim();
    try { new Intl.DateTimeFormat("en-CA", { timeZone: this.tz }); } catch { this.tz = "UTC"; }
    this.problem = /REPLACE|CHANGE-ME/.test(this.key + this.invite + this.adminPassword) ? "비밀값 AHNA_KEY · AHNA_INVITE · AHNA_ADMIN_PASSWORD를 자리 표시가 아닌 실제 값으로 바꿔 주세요."
      : this.key.length < 64 || !/^[0-9a-fA-F]+$/.test(this.key) ? "AHNA_KEY 비밀값(64자리 이상 16진수)이 없습니다."
      : this.invite.length > 0 && (this.invite.length < 6 || !/^[A-Za-z0-9_-]+$/.test(this.invite)) ? "AHNA_INVITE는 6자 이상, 영문·숫자·-·_ 만 쓸 수 있습니다."
      : this.adminPassword.length > 0 && this.adminPassword.length < 8 ? "AHNA_ADMIN_PASSWORD는 8자 이상이어야 합니다." : null;
    this.registry = new Registry(this);
    this.controls = new Map();     // 기기 ID → { id, sock, pinHash, notices, board }
    this.pending = new Map();      // 요청 ID → { resolve, reject, bridge }
    this.chunks = new Map();       // 나눠 올리기 ID → { bridge, sock, path, guestHost, total, sent, touched, busy, key }
    this.drops = new Map();        // 맡기기 토큰 → 맡기기
    this.progress = new Map();     // X-Ahna-Upload → { done, touched }
    this.active = 0;
    this.joinAttempts = new Map(); this.pairAttempts = new Map(); this.pairTotal = 0; this.pairWindow = Date.now(); this.adminFails = new Map();
    this.sweeper = setInterval(() => this.sweep(), 30000);
    // 앱 업데이트: GitHub Releases를 1시간마다 확인합니다(Durable Object 알람). 무료판은 파일을 따로 받아 두지 않고
    // GitHub 주소를 그대로 알려 주며, 새 버전을 배포하면 연결된 기기에 "update" 알림을 보냅니다.
    this.updateSource = (env.AHNA_UPDATE_SOURCE || `https://github.com/${UPDATE_REPO}/releases`).replace(/\/+$/, "");
    let saved = null; try { const row = this.sql.exec("SELECT v FROM kv WHERE k='updates'").toArray()[0]; saved = row ? JSON.parse(row.v) : null; } catch {}
    this.updates = Object.assign({ auto: !["0", "false", "off", "no"].includes(String(env.AHNA_UPDATE_AUTO ?? "").toLowerCase()), published: null, latest: null, checked: null, error: null, manifest: null, pending: null }, saved || {});
    if (env.AHNA_UPDATE_CHECK !== "off") ctx.blockConcurrencyWhile(async () => { if (!(await ctx.storage.getAlarm())) await ctx.storage.setAlarm(Date.now() + 20000); });
  }
  async alarm() {
    try { await this.checkUpdates(); } finally { await this.ctx.storage.setAlarm(Date.now() + 3600000); }
  }
  saveUpdates() { this.sql.exec("INSERT INTO kv(k,v) VALUES('updates',?) ON CONFLICT(k) DO UPDATE SET v=excluded.v", JSON.stringify(this.updates)); }
  updateSnapshot() { const u = this.updates; return { auto: u.auto, published: u.published, mirrored: u.pending?.version ?? u.published, latest: u.latest, checked: u.checked, error: u.error, files: false }; }
  async checkUpdates() {
    const u = this.updates;
    try {
      const r = await fetch(this.updateSource + "/latest/download/latest.json", { headers: { "User-Agent": "Ahna-Server" }, redirect: "follow" });
      if (!r.ok) throw new Error(`업데이트 정보를 받지 못했습니다 (${r.status})`);
      const m = await r.json();
      if (!/^[0-9]+\.[0-9]+(\.[0-9]+)?$/.test(m?.version ?? "") || typeof m.platforms !== "object") throw new Error("업데이트 정보 형식이 올바르지 않습니다.");
      u.latest = m.version; u.checked = new Date().toISOString(); u.error = null;
      if (newerVersion(m.version, u.published)) u.pending = { version: m.version, manifest: m };
      this.saveUpdates();
      if (u.auto && u.pending) this.publishUpdate();
    } catch (e) { u.checked = new Date().toISOString(); u.error = String(e.message || e).slice(0, 200); this.saveUpdates(); }
  }
  publishUpdate() {
    const u = this.updates;
    if (!u.pending) return false;
    u.published = u.pending.version; u.manifest = u.pending.manifest; u.pending = null; this.saveUpdates();
    for (const id of this.controls.keys()) if (id !== "legacy") this.notice(id, `아나 새 버전 v${u.published}이 나왔습니다. 앱의 옵션에서 업데이트하세요.`, "update");
    return true;
  }
  day(date) { return new Intl.DateTimeFormat("en-CA", { timeZone: this.tz, year: "numeric", month: "2-digit", day: "2-digit" }).format(date); }
  sweep() {
    const now = Date.now();
    for (const [k, p] of this.progress) if (now - p.touched > 600000) this.progress.delete(k);
    for (const [k, u] of this.chunks) if (now - u.touched > 180000 && !u.busy) this.endChunk(k, u);
    for (const d of this.drops.values()) if (now - d.created > 600000) this.endDrop(d, "expired");
  }
  ip(request) { return request.headers.get("CF-Connecting-IP") || request.headers.get("X-Forwarded-For")?.split(",").pop()?.trim() || "local"; }
  secure(request) { return new URL(request.url).protocol === "https:"; }

  async deviceToken(computer) {
    const [gen, epoch] = this.registry.generation(computer);
    return hmacHex(this.key, "ahna:" + computer + (gen === 0 && epoch === 0 ? "" : `:${epoch}:${gen}`));
  }
  blockedDevice(id) { return this.registry.blocked(id); }
  async tokenComputer(request) {
    if (!this.invite) return null;
    const auth = request.headers.get("Authorization") || "";
    if (!auth.startsWith("Bearer ahna.")) return null;
    const parts = auth.slice(7).split(".");
    if (parts.length !== 3 || !isLowerGuid(parts[1]) || this.blockedDevice(parts[1])) return null;
    if (!(await same(parts[2], await this.deviceToken(parts[1])))) return null;
    this.registry.touch(parts[1], this.ip(request));
    return parts[1];
  }
  staleComputer(request) {
    const auth = request.headers.get("Authorization") || "";
    if (!this.invite || !auth.startsWith("Bearer ahna.")) return null;
    const parts = auth.slice(7).split(".");
    return parts.length === 3 && isLowerGuid(parts[1]) && this.registry.known(parts[1]) ? parts[1] : null;
  }
  async authorized(request) { return same(request.headers.get("Authorization") || "", "Bearer " + this.key); }

  async fetch(request) {
    const url = new URL(request.url), path = url.pathname, method = request.method, origin = url.origin;
    const extra = { "Cache-Control": "no-store", "Referrer-Policy": "no-referrer", "X-Content-Type-Options": "nosniff" };
    if (this.problem) return new Response("아나 서버 설정이 필요합니다: " + this.problem, { status: 500, headers: { "Content-Type": "text/plain; charset=utf-8", ...extra } });
    const requestOrigin = request.headers.get("Origin") || "";
    const navigateOk = request.headers.get("Sec-Fetch-Mode") === "navigate" && (guestPage(method, path + url.search) || (method === "GET" && (path.startsWith("/i/") || path.startsWith("/_ahna/update/") || ["/_ahna/download", "/download", "/d"].includes(path))));
    if ((requestOrigin && requestOrigin !== origin) || (request.headers.get("Sec-Fetch-Site") === "cross-site" && !navigateOk)) return empty(403);
    let response;
    try { response = await this.route(request, url, origin); }
    catch (e) { response = new Response("아나 연결이 끊겼습니다. 상대 기기의 아나와 인터넷 연결을 확인하세요.", { status: 502, headers: { "Content-Type": "text/plain; charset=utf-8" } }); }
    if (response.status === 101 || response.webSocket) return response;
    const out = new Response(response.body, response);
    for (const [k, v] of Object.entries(extra)) if (!(k === "Cache-Control" && out.headers.has(k))) out.headers.set(k, v);
    return out;
  }

  async route(request, url, origin) {
    const path = url.pathname, method = request.method;
    if (method === "GET" && path.startsWith("/_ahna/progress/")) { const p = this.progress.get(path.slice(16)); return json({ done: p ? p.done : 0 }); }
    if (method === "GET" && path === "/_ahna/version") return json({ name: "ahna-relay", version: VERSION, invite: this.invite.length > 0, edition: "cloudflare" });
    if (method === "GET" && path === "/_ahna/update/latest.json") return this.updates.manifest ? json(this.updates.manifest) : empty(404);
    if (method === "GET" && path === "/d") return new Response(null, { status: 302, headers: { Location: "/download" } });
    if (method === "GET" && (path === "/download" || path === "/_ahna/download")) return this.downloadPage();
    if (method === "GET" && path.startsWith("/i/")) return this.invitePage(origin, path.slice(3));
    if (method === "POST" && path === "/_ahna/join") return this.join(request);
    if (method === "GET" && path === "/_bridge/control") return this.control(request);
    if (method === "GET" && path.startsWith("/_bridge/data/")) return this.dataSocket(request, path.slice(14));
    if (method === "POST" && path === "/_ahna/drop") return this.dropCreate(request, origin);
    let m;
    if (method === "PUT" && (m = path.match(/^\/_ahna\/drop\/([A-Za-z0-9_-]+)\/(\d+)$/))) return this.dropPut(request, m[1], Number(m[2]));
    if (method === "GET" && (m = path.match(/^\/_ahna\/drop\/([A-Za-z0-9_-]+)$/))) { const d = await this.ownDrop(request, m[1]); return d ? json({ state: d.state, completed: d.completed.filter(Boolean).length, count: d.files.length }) : empty(404); }
    if (method === "POST" && (m = path.match(/^\/_ahna\/drop\/([A-Za-z0-9_-]+)\/cancel$/))) { const d = await this.ownDrop(request, m[1]); if (d) this.endDrop(d, "declined"); return empty(200); }
    if (method === "PUT" && (m = path.match(/^\/_ahna\/chunk\/([0-9a-f]+)$/))) return this.chunk(request, m[1]);
    if (method === "GET" && path === "/_ahna/notices") { if (!(await this.tokenComputer(request))) return empty(401); return json({ notices: this.registry.notices() }); }
    if (method === "POST" && (m = path.match(/^\/_ahna\/notices\/([^/]+)\/read$/))) { const member = await this.tokenComputer(request); if (!member) return empty(401); this.registry.readNotice(m[1], member); return empty(200); }
    if (path === "/admin" || path.startsWith("/_ahna/admin")) { const r = await this.admin(request, path, method); if (r) return r; }
    return this.relay(request, url, origin);
  }

  // ───── 화면 ─────
  page(title, body) {
    return new Response(`<!doctype html><html lang="ko"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="robots" content="noindex"><title>${title}</title>
<style>:root{--bg:#eef1f5;--s:#fff;--t:#1b1b1b;--m:#5c5c5c;--a:#005fb8;--b:#e3e6ea}@media(prefers-color-scheme:dark){:root{--bg:#1c1c1c;--s:#272727;--t:#f0f0f0;--m:#c5c5c5;--a:#4cc2ff;--b:#3a3a3a}}
body{margin:0;background:var(--bg);color:var(--t);font-family:system-ui,'Malgun Gothic',sans-serif}main{max-width:460px;margin:0 auto;padding:40px 16px}
.logo{width:64px;height:64px;border-radius:16px;background:#005fb8;display:grid;place-items:center}h1{font-size:30px;margin:16px 0 4px}p{color:var(--m);margin:0 0 24px}.mean{color:var(--t);font-size:15px;margin:0 0 10px;line-height:1.5}
.row{display:flex;flex-direction:column;gap:2px;padding:14px 16px;margin-bottom:10px;border-radius:12px;background:var(--s);border:1px solid var(--b);color:var(--t);text-decoration:none}.row b{color:var(--a)}.row small{color:var(--m)}
.how{margin-top:26px;padding:16px;border-radius:12px;background:var(--s);border:1px solid var(--b)}.how h2{font-size:16px;margin:0 0 8px}.how ol{margin:0;padding-left:20px;line-height:1.6;font-size:14px}.foot{margin-top:28px;font-size:12px;text-align:center}
.invite{display:block;width:100%;box-sizing:border-box;padding:14px;border-radius:12px;border:1px solid var(--b);background:var(--s);color:var(--t);font:600 15px ui-monospace,Menlo,Consolas,monospace;word-break:break-all;user-select:all}</style></head>
<body><main><div class="logo"><svg width="36" height="36" viewBox="0 0 24 24" fill="none" stroke="#fff" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M22 2 11 13"/><path d="M22 2 15 22l-4-9-9-4 20-7z"/></svg></div>
${body}<p class="foot">아나(Ahna) 공개판 · 셀프 호스팅</p></main></body></html>`, { headers: { "Content-Type": "text/html; charset=utf-8", "Content-Security-Policy": "default-src 'none'; style-src 'unsafe-inline'; img-src data:" } });
  }
  downloads() {
    const own = this.updates.manifest, file = (name) => { const p = Object.values(own?.platforms || {}).find((a) => String(a.url).endsWith("/" + name)); return p?.url || (name === "Ahna-Setup.exe" && own?.downloads?.windows) || releaseFile(name); };
    const row = (title, url, note) => `<a class="row" href="${htmlEncode(url)}"><b>${title}</b><small>${note}</small></a>`;
    return row("Windows", file("Ahna-Setup.exe"), "내려받아 실행하면 설치됩니다. ‘Windows의 PC 보호’ 창이 뜨면 [추가 정보] → [실행]을 누르세요.")
      + row("Mac", file("Ahna-Mac.zip"), "압축을 풀고 아나를 응용 프로그램 폴더로 옮기세요. 처음 열 때 경고가 뜨면 시스템 설정 › 개인정보 보호 및 보안 맨 아래의 [그래도 열기]를 누르세요.")
      + row("Android", file("Ahna-Android.apk"), "APK를 내려받아 설치하세요.")
      + row("리눅스 (SteamOS 등)", file("Ahna-Linux-x64.tar.gz"), "압축을 풀고 폴더 안에서 sh install.sh 를 실행하세요.")
      + row("iPhone · iPad", file("Ahna-iOS.ipa"), "서명 전 IPA 파일 · Feather 등으로 설치")
      + row("모든 버전 · 변경 내용", RELEASES_PAGE, "GitHub Releases");
  }
  downloadPage() {
    return this.page("아나 내려받기", `<h1>아나</h1><p class="mean">경상도 말로 “옛다, 받아라”<br>— 툭 건네듯 주고받는 앱입니다</p>${this.downloads()}
<section class="how"><h2>처음 쓸 때</h2><ol><li>위에서 내 기기에 맞는 앱을 내려받아 설치하세요.</li><li>처음 열면 초대 주소를 묻습니다. 서버 관리자에게 받은 <b>https://서버/i/초대코드</b> 주소를 붙여 넣으면 바로 시작합니다.</li><li>등록하지 않은 사람과는 근처 기기(Bluetooth)나 QR로 주고받습니다.</li></ol></section>`);
  }
  invitePage(origin, code) {
    const clean = [...decodeURIComponent(code)].filter((ch) => /[A-Za-z0-9_-]/.test(ch)).slice(0, 64).join("");
    return this.page("아나 초대", `<h1>아나에 초대받았어요</h1><p class="mean">앱을 설치한 뒤, 처음 화면에 아래 <b>초대 주소</b>를 그대로 붙여 넣으세요.</p>
<p><span class="invite">${htmlEncode(origin + "/i/" + clean)}</span></p>${this.downloads()}`);
  }

  // ───── 기기 연결 ─────
  limited(map, key, max, windowMs) {
    const now = Date.now(); let a = map.get(key);
    if (!a || now - a.since > windowMs) a = { count: 0, since: now };
    if (a.count >= max) return true;
    a.count++; map.set(key, a); if (map.size > 4096) map.clear();
    return false;
  }
  async join(request) {
    if (!this.invite) return empty(404);
    if (this.limited(this.joinAttempts, this.ip(request), 10, 600000)) return empty(429);
    const length = Number(request.headers.get("Content-Length") ?? -1);
    if (!(length >= 0 && length <= 4096)) return empty(411);
    let body; try { body = JSON.parse(await request.text()); } catch { return empty(400); }
    const code = String(body?.invite ?? "").trim().toUpperCase();
    const computer = String(body?.computer ?? "").toLowerCase();
    if (!isLowerGuid(computer)) return empty(400);
    if (!(await same(code, this.invite.toUpperCase()))) return json({ error: "초대 코드가 맞지 않습니다." }, 403);
    if (this.blockedDevice(computer)) return json({ error: "이 기기는 서버 관리자가 차단했습니다." }, 403);
    this.registry.touch(computer, this.ip(request), cleanText(body?.name, 40), cleanText(body?.platform, 20));
    return json({ token: `ahna.${computer}.${await this.deviceToken(computer)}` });
  }
  accept() { const pair = new WebSocketPair(); const [client, server] = Object.values(pair); server.accept(); return { client, sock: new Sock(server) }; }
  async control(request) {
    const member = await this.tokenComputer(request);
    const features = (request.headers.get("X-Ahna-Features") || "").split(",").map((s) => s.trim());
    const notices = features.includes("notice");
    const isWs = (request.headers.get("Upgrade") || "").toLowerCase() === "websocket";
    if (!member && !(await this.authorized(request)) && notices && isWs) {
      const stale = this.staleComputer(request);
      if (stale) {
        const { client, sock } = this.accept(); const blocked = this.blockedDevice(stale);
        try { sock.send({ type: "notice", action: blocked ? "blocked" : "rejoin", text: blocked ? BLOCKED_TEXT : RESET_TEXT }); } catch {}
        setTimeout(() => sock.close(1008, ""), 500);
        return new Response(null, { status: 101, webSocket: client });
      }
    }
    if (!(member || (await this.authorized(request))) || !isWs) return empty(401);
    let computer = request.headers.get("X-Ahna-Computer") || "";
    if (member && computer !== member) return empty(403);
    if (!computer) computer = "legacy";
    if (computer !== "legacy" && !isGuid(computer)) return empty(400);
    if (computer !== "legacy" && this.blockedDevice(computer)) return empty(403);
    if (this.controls.has(computer)) return empty(409);
    let name = ""; try { name = cleanText(decodeURIComponent(request.headers.get("X-Ahna-Name") || ""), 40); } catch {}
    if (computer !== "legacy") this.registry.touch(computer, this.ip(request), name, cleanText(request.headers.get("X-Ahna-Platform"), 20));
    const { client, sock } = this.accept();
    const bridge = { id: computer, sock, pinHash: request.headers.get("X-Ahna-Pin-Hash") || "", notices, board: features.includes("notices") };
    this.controls.set(computer, bridge);
    let idle;
    const end = () => {
      clearTimeout(idle);
      if (this.controls.get(computer) === bridge) this.controls.delete(computer);
      for (const [id, job] of this.pending) if (job.bridge === bridge) { this.pending.delete(id); job.reject(new Error("상대 기기 연결 끊김")); }
    };
    const arm = () => { clearTimeout(idle); idle = setTimeout(() => sock.close(1001, ""), 45000); };
    sock.onClose = end; arm();
    (async () => {
      try { while (!sock.closed) { const m = await sock.next(3600000); if (!m.text || m.text.type !== "ping") break; arm(); } } catch {}
      sock.close(); end();
    })();
    return new Response(null, { status: 101, webSocket: client });
  }
  async dataSocket(request, id) {
    const member = await this.tokenComputer(request);
    const job = this.pending.get(id);
    const isWs = (request.headers.get("Upgrade") || "").toLowerCase() === "websocket";
    if (!(member || (await this.authorized(request))) || !isWs || !job || (member && job.bridge.id !== member)) return empty(401);
    this.pending.delete(id);
    const { client, sock } = this.accept();
    job.resolve(sock);
    return new Response(null, { status: 101, webSocket: client });
  }

  // ───── 알림 · 사용량 ─────
  notice(computer, text, action) {
    const r = this.controls.get(computer);
    if (!r || !r.notices || (action === "notices" && !r.board)) return false;
    try { r.sock.send({ type: "notice", action, text }); return true; } catch { return false; }
  }
  kick(computer) { const r = this.controls.get(computer); if (!r) return; this.controls.delete(computer); setTimeout(() => r.sock.close(1008, ""), 300); }
  overLimit(computer) { return this.registry.enforce && this.registry.used(computer) >= this.registry.limitBytes; }
  limitText(own) { return (own ? "이 기기" : "받는 기기") + `가 오늘 서버 사용량 한도(${this.registry.data.LimitGB} GB)를 다 썼습니다. 내일 다시 시도하거나 서버 관리자에게 문의하세요.`; }
  countBytes(computer, bytes) {
    if (computer === "legacy" || !this.registry.add(computer, bytes)) return;
    const gb = this.registry.data.LimitGB;
    this.notice(computer, this.registry.enforce ? `오늘 서버 사용량이 한도(${gb} GB)를 넘었습니다. 오늘은 서버를 통한 파일 전송이 막힙니다(0시에 풀립니다).` : `오늘 서버 사용량이 관리자가 정한 기준(${gb} GB)을 넘었습니다. 큰 파일은 가까이 있을 때 근처 기기로 보내 주세요.`, "limit");
  }

  // ───── 맡기기 (근처 기기로 보낼 때 잠깐 보관) ─────
  async ownDrop(request, token) { const member = await this.tokenComputer(request); const d = this.drops.get(token); return member && d && d.owner === member ? d : null; }
  endDrop(d, state) {
    if (["done", "declined", "expired"].includes(d.state)) return;
    d.state = state;
    setTimeout(() => { this.drops.delete(d.token); this.sql.exec("DELETE FROM parts WHERE token=?", d.token); }, state === "done" ? 30000 : 5000);
  }
  async dropCreate(request, origin) {
    const member = await this.tokenComputer(request);
    if (!member) return empty(401);
    if (this.overLimit(member)) return json({ error: this.limitText(true) }, 429);
    const length = Number(request.headers.get("Content-Length") ?? -1);
    if (!(length >= 0 && length <= 65536)) return empty(411);
    if ([...this.drops.values()].filter((d) => d.owner === member).length >= 4) return json({ error: "보내는 중인 것이 너무 많습니다. 잠시 후 다시 시도하세요." }, 429);
    let root; try { root = JSON.parse(await request.text()); } catch { return empty(400); }
    const list = Array.isArray(root?.files) ? root.files : [];
    if (list.length < 1 || list.length > 256) return empty(400);
    const files = [];
    for (const item of list) {
      const name = String(item?.name ?? "").replace(/[/\\]/g, "_").trim(), bytes = Number.isSafeInteger(item?.bytes) ? item.bytes : -1;
      if (name.length < 1 || name.length > 255 || name.startsWith(".") || bytes < 0) return empty(400);
      files.push({ name, bytes });
    }
    if (files.reduce((a, f) => a + f.bytes, 0) > DROP_LIMIT) return json({ error: "근처 기기로는 한 번에 2 GB까지 보낼 수 있습니다." }, 413);
    let code = typeof root.code === "string" ? root.code : "";
    if (!/^[0-9]{2}$/.test(code)) code = String(10 + (crypto.getRandomValues(new Uint8Array(1))[0] % 90));
    const sender = String(root.sender ?? "아나").slice(0, 40) || "아나";
    const token = randomToken();
    this.drops.set(token, { token, owner: member, sender, code, files, received: files.map(() => 0), parts: files.map(() => 0), uploaded: files.map((f) => f.bytes === 0), completed: files.map(() => false), state: files.every((f) => f.bytes === 0) ? "ready" : "uploading", created: Date.now() });
    return json({ token, code, url: origin + "/s/" + DROP_ID + "/" + token });
  }
  async dropPut(request, token, index) {
    const d = await this.ownDrop(request, token);
    if (!d || index < 0 || index >= d.files.length || d.state !== "uploading") return empty(404);
    const offsetText = request.headers.get("X-Ahna-Offset");
    let offset = 0;
    if (offsetText) { if (!/^[0-9]+$/.test(offsetText)) return empty(400); offset = Number(offsetText); }
    const length = Number(request.headers.get("Content-Length") ?? -1);
    const have = d.received[index];
    if (offset !== have || !(length >= 0) || offset + length > d.files[index].bytes || (offset === 0 && length === 0 && d.files[index].bytes > 0)) return json({ received: have }, 409);
    // 1 MiB 조각으로 저장합니다. 마지막 조각이 덜 찼으면 이어서 채웁니다.
    let pending = new Uint8Array(0), seq = d.parts[index];
    if (have % PART !== 0 && seq > 0) { seq--; const row = this.sql.exec("SELECT data FROM parts WHERE token=? AND idx=? AND seq=?", token, index, seq).toArray()[0]; pending = row ? new Uint8Array(row.data) : new Uint8Array(0); }
    const flush = (bytes) => { const buf = bytes.byteOffset === 0 && bytes.byteLength === bytes.buffer.byteLength ? bytes.buffer : bytes.slice().buffer; this.sql.exec("INSERT OR REPLACE INTO parts(token,idx,seq,data) VALUES(?,?,?,?)", token, index, seq, buf); seq++; };
    let got = 0;
    if (length > 0) {
      const reader = request.body.getReader();
      for (;;) {
        const { done, value } = await reader.read(); if (done) break;
        got += value.length; if (got > length) return empty(400);
        const merged = new Uint8Array(pending.length + value.length); merged.set(pending); merged.set(value, pending.length); pending = merged;
        while (pending.length >= PART) { flush(pending.slice(0, PART)); pending = pending.slice(PART); }
      }
    }
    if (got !== length) return empty(400);
    if (pending.length) flush(pending);
    d.parts[index] = seq; d.received[index] = have + length;
    this.countBytes(d.owner, length);
    if (d.received[index] === d.files[index].bytes) { d.uploaded[index] = true; if (d.uploaded.every(Boolean) && d.state === "uploading") d.state = "ready"; }
    return json({ state: d.state, received: d.received[index] });
  }
  serveDrop(request, path) {
    const rest = path.split("?")[0].slice(36), slash = rest.indexOf("/");
    const token = slash < 0 ? rest : rest.slice(0, slash), tail = slash < 0 ? "" : rest.slice(slash);
    const d = this.drops.get(token), method = request.method;
    if (!d || d.state === "uploading") return json({ error: "이미 끝났거나 없는 링크입니다." }, 404);
    if (method === "GET" && tail === "/info") return json({ v: 1, kind: "send", owner: d.sender, state: d.state, expiresIn: Math.max(0, Math.floor((600000 - (Date.now() - d.created)) / 1000)), code: d.code, files: d.files.map((f, i) => ({ i, name: f.name, bytes: f.bytes })) });
    if (method === "GET" && tail === "/status") return json({ state: d.state, code: d.code });
    if (method === "POST" && tail === "/decline") { if (d.state === "ready") this.endDrop(d, "declined"); return json({ state: d.state }); }
    const m = tail.match(/^\/file\/([0-9]+)$/);
    if (method === "GET" && m && Number(m[1]) < d.files.length) {
      if (["done", "declined", "expired"].includes(d.state)) return empty(404);
      d.state = "transferring";
      const i = Number(m[1]), parts = d.parts[i], file = d.files[i];
      let seq = 0;
      const body = new ReadableStream({
        pull: (controller) => {
          if (seq >= parts) {
            controller.close();
            this.countBytes(d.owner, file.bytes);
            d.completed[i] = true; if (d.completed.every(Boolean)) this.endDrop(d, "done");
            return;
          }
          const row = this.sql.exec("SELECT data FROM parts WHERE token=? AND idx=? AND seq=?", token, i, seq++).toArray()[0];
          if (!row) { controller.error(new Error("맡긴 파일이 없습니다")); return; }
          controller.enqueue(new Uint8Array(row.data));
        },
      });
      return new Response(body, { headers: { "Content-Type": "application/octet-stream", "Content-Length": String(file.bytes), "Content-Disposition": "attachment; filename*=UTF-8''" + encodeURIComponent(file.name) } });
    }
    return empty(404);
  }

  // ───── 중계: 앱이 보낸 요청을 받는 기기로 넘기고, 받는 기기의 응답을 그대로 돌려줍니다 ─────
  async relay(request, url, origin) {
    const method = request.method, path = url.pathname + url.search;
    if (guestComputer(path) === DROP_ID && allowed(method, path)) return this.serveDrop(request, path);
    if (!allowed(method, path)) return empty(404);
    const lengthHeader = request.headers.get("Content-Length");
    let length = lengthHeader === null ? (method === "GET" ? 0 : null) : Number(lengthHeader);
    let small = null;
    if (method === "POST" && length === null) {
      if (largeBody(path)) return empty(411);
      small = new Uint8Array(await request.arrayBuffer()); if (small.length > SMALL_BODY) return empty(413);
      length = small.length;
    }
    if (!(length >= 0) || length > MAX_FILE) return empty(413);
    if (method === "GET" && length !== 0) return empty(400);
    if (!largeBody(path) && length > SMALL_BODY) return empty(413);
    let total = length;
    const totalText = request.headers.get("X-Ahna-Total");
    if (totalText) {
      total = /^[0-9]+$/.test(totalText) ? Number(totalText) : -1;
      if (method !== "POST" || !largeBody(path) || total < length || total > MAX_FILE || length < 1) return empty(400);
    }
    let pinHash = null;
    if (method === "POST" && path.split("?")[0] === "/api/pair") {
      const now = Date.now(), ip = this.ip(request);
      if (now - this.pairWindow > 60000) { this.pairTotal = 0; this.pairWindow = now; this.pairAttempts.clear(); }
      if (this.pairTotal >= 60 || this.limited(this.pairAttempts, ip, 10, 60000)) return empty(429);
      this.pairTotal++;
      if (!small) { small = new Uint8Array(await request.arrayBuffer()); if (small.length > SMALL_BODY) return empty(413); }
      length = total = small.length;
      try {
        const body = JSON.parse(new TextDecoder("utf-8", { fatal: true }).decode(small));
        if (!body || typeof body.pin !== "string" || !/^[0-9]{6}$/.test(body.pin)) return empty(400);
        pinHash = hex(await sha256(body.pin)).toUpperCase();
      } catch { return empty(400); }
    }
    const online = [...this.controls.values()];
    const guestHost = guestComputer(path);
    let target = guestHost ?? (request.headers.get("X-Ahna-Computer") || "");
    if (!target && pinHash === null) target = cookie(request, "ahna-computer") || "";
    let selected = null;
    if (target) selected = this.controls.get(target) ?? null;
    else if (pinHash !== null) {
      const matches = online.filter((b) => b.pinHash.toUpperCase() === pinHash);
      if (matches.length > 1) return json({ error: "연결 코드가 겹칩니다. 받는 기기에서 연결 코드를 새로 만든 뒤 다시 시도하세요." }, 409);
      if (matches.length === 1) selected = matches[0];
      else if (online.length === 1 && online[0].pinHash.length === 0) selected = online[0];
      else if (this.controls.size) return empty(401);
    } else if (online.length === 1) selected = online[0];
    if (!selected) {
      const offline = target.length > 0 || this.controls.size === 0;
      return json({ error: offline ? "상대 기기가 오프라인입니다. 자동으로 다시 연결합니다." : "여러 기기가 연결되어 있습니다. 앱에서 연결 코드로 기기를 추가하세요." }, offline ? 503 : 409);
    }
    const heavy = largeBody(path) || path.startsWith("/api/download/") || (guestHost !== null && path.split("?")[0].includes("/file/"));
    if (heavy && this.overLimit(selected.id)) return json({ error: this.limitText(false) }, 429);
    if (this.active >= 24) return empty(429);
    this.active++;
    let handedOff = false, data = null;
    const id = randomHex(16);
    const timeoutMs = heavy ? 45 * 60000 : 40000;
    try {
      if (selected.sock.closed) return empty(503);
      const waiting = new Promise((resolve, reject) => this.pending.set(id, { resolve, reject, bridge: selected }));
      selected.sock.send({ id });
      data = await withTimeout(waiting, 20000);
      const key = largeBody(path) ? progressKey(request) : null;
      if (key) data.onGot = (n) => this.progressed(key, n);
      data.send({ Method: method, Path: path, Length: total, Cookie: request.headers.get("Cookie") || "", ContentType: request.headers.get("Content-Type"), Ack: true });
      let head = await data.json(timeoutMs);
      if (head.Status === 100) {
        await sendBody(data, small ?? request.body, length);
        if (total > length) {
          const upload = randomHex(16);
          this.chunks.set(upload, { bridge: selected, sock: data, path, guestHost, total, sent: length, touched: Date.now(), busy: false, key });
          handedOff = true;
          return json({ upload, received: length }, 202);
        }
        head = await data.json(timeoutMs);
      }
      return await this.respond(request, data, head, selected, path, guestHost, total, timeoutMs);
    } finally {
      this.pending.delete(id);
      if (!handedOff) { this.active--; if (data && !data.streaming) data.abort(); }
    }
  }
  progressed(key, done) { if (this.progress.size < 5000 || this.progress.has(key)) this.progress.set(key, { done, touched: Date.now() }); }
  /** 받는 기기의 응답 머리와 본문을 그대로 돌려줍니다. 본문은 다 받은 뒤 {"received":true}로 알립니다. */
  async respond(request, data, head, selected, path, guestHost, sent, timeoutMs) {
    const status = head.Status, length = head.Length;
    if (!Number.isInteger(status) || status < 200 || status > 599 || !Number.isSafeInteger(length) || length < 0 || length > MAX_FILE) throw new Error("잘못된 응답");
    const headers = new Headers({ "X-Ahna-Computer": selected.id });
    const allow = new Set(["content-type", "content-disposition", "content-security-policy", "set-cookie", "cache-control"]);
    if (guestHost !== null) allow.delete("set-cookie");
    const secure = this.secure(request);
    for (const [k, values] of Object.entries(head.Headers || {})) {
      if (!allow.has(k.toLowerCase())) continue;
      for (const v of Array.isArray(values) ? values : [values]) {
        const value = String(v);
        if (/[\r\n]/.test(value)) continue;
        if (k.toLowerCase() === "set-cookie") headers.append("Set-Cookie", secure ? value + "; Secure" : value); else headers.append(k, value);
      }
    }
    if (status >= 200 && status < 300 && ["/api/pair", "/api/state"].includes(path.split("?")[0]))
      headers.append("Set-Cookie", `ahna-computer=${selected.id}; Path=/; Max-Age=2592000; HttpOnly; SameSite=Strict${secure ? "; Secure" : ""}`);
    const finish = () => { this.countBytes(selected.id, sent + length); try { data.send({ received: true }); } catch {} setTimeout(() => data.close(), 1000); };
    if (length === 0 || status === 204 || status === 304) {
      if (length !== 0) throw new Error("잘못된 응답");
      finish(); return new Response(null, { status, headers });
    }
    const { readable, writable } = new FixedLengthStream(length);
    const writer = writable.getWriter();
    let got = 0, idle;
    const arm = () => { clearTimeout(idle); idle = setTimeout(() => { writer.abort(new Error("시간 초과")).catch(() => {}); data.abort(); }, Math.min(timeoutMs, 120000)); };
    data.streaming = true; arm();
    data.onClose = () => { if (got < length) { clearTimeout(idle); writer.abort(new Error("상대 기기 연결 끊김")).catch(() => {}); } };
    data.binary((bytes) => {
      if (bytes.length === 0 || got + bytes.length > length) { data.abort(); return; }
      got += bytes.length; writer.write(bytes).catch(() => data.abort()); arm();
      if (got === length) { clearTimeout(idle); writer.close().catch(() => {}); finish(); }
    });
    return new Response(readable, { status, headers });
  }
  endChunk(upload, u) { if (!this.chunks.delete(upload)) return; try { u.sock.abort(); } catch {} this.active--; }
  async chunk(request, upload) {
    const u = this.chunks.get(upload);
    if (!u) return json({ error: "전송이 끊겼습니다. 처음부터 다시 보내 주세요." }, 404);
    if (u.busy) return empty(409);
    u.busy = true; let finished = false;
    try {
      const length = Number(request.headers.get("Content-Length") ?? -1), offsetText = request.headers.get("X-Ahna-Offset") || "";
      if (!/^[0-9]+$/.test(offsetText) || Number(offsetText) !== u.sent || !(length >= 1) || u.sent + length > u.total) return json({ error: "조각 순서가 맞지 않습니다.", received: u.sent }, 409);
      try {
        await sendBody(u.sock, request.body, length);
        u.sent += length; u.touched = Date.now();
        if (u.sent < u.total) return json({ upload, received: u.sent }, 202);
        finished = true;
        const head = await u.sock.json(45 * 60000);
        const response = await this.respond(request, u.sock, head, u.bridge, u.path, u.guestHost, u.total, 45 * 60000);
        this.chunks.delete(upload); this.active--;
        return response;
      } catch (e) { finished = true; throw e; }
    } finally { u.busy = false; if (finished && this.chunks.has(upload)) this.endChunk(upload, u); }
  }

  // ───── 관리자 페이지 ─────
  async adminSignature(expires) { return hmacHex(this.key, `ahna-admin:${expires}:${hex(await sha256(this.adminPassword)).toUpperCase()}`); }
  async isAdmin(request) {
    if (!this.adminPassword || request.headers.get("X-Ahna-Admin") !== "1") return false;
    const parts = (cookie(request, "ahna-admin") || "").split(".");
    return parts.length === 2 && /^[0-9]+$/.test(parts[0]) && Number(parts[0]) > Date.now() / 1000 && (await same(parts[1], await this.adminSignature(parts[0])));
  }
  adminDevice(id) { return isLowerGuid(id) && this.registry.known(id); }
  broadcastNotices() { for (const id of this.controls.keys()) if (id !== "legacy") this.notice(id, "", "notices"); }
  async admin(request, path, method) {
    const body = async () => { try { return JSON.parse(await request.text()); } catch { return null; } };
    if (method === "GET" && (path === "/admin" || path === "/_ahna/admin")) {
      if (!this.adminPassword) return empty(404);
      const nonce = btoa(String.fromCharCode(...crypto.getRandomValues(new Uint8Array(16))));
      return new Response(ADMIN_HTML.replaceAll("__NONCE__", nonce), { headers: { "Content-Type": "text/html; charset=utf-8", "X-Frame-Options": "DENY", "Content-Security-Policy": `default-src 'none'; script-src 'nonce-${nonce}'; style-src 'unsafe-inline'; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'` } });
    }
    if (method === "POST" && path === "/_ahna/admin/login") {
      if (!this.adminPassword || request.headers.get("X-Ahna-Admin") !== "1") return empty(404);
      const ip = this.ip(request), now = Date.now();
      let f = this.adminFails.get(ip); if (!f || now - f.since > 900000) f = { count: 0, since: now };
      if (this.adminFails.size > 4096) this.adminFails.clear();
      this.adminFails.set(ip, f);
      if (f.count >= 5) return json({ error: "비밀번호를 너무 많이 틀렸습니다. 15분 뒤에 다시 시도하세요." }, 429);
      const length = Number(request.headers.get("Content-Length") ?? -1);
      if (!(length >= 0 && length <= 1024)) return empty(411);
      const b = await body(); if (!b) return empty(400);
      if (!(await same(String(b.password ?? ""), this.adminPassword))) { f.count++; await sleep(800); return json({ error: "비밀번호가 맞지 않습니다." }, 403); }
      this.adminFails.delete(ip);
      const expires = Math.floor(Date.now() / 1000) + 12 * 3600;
      return json({ ok: true }, 200, { "Set-Cookie": `ahna-admin=${expires}.${await this.adminSignature(String(expires))}; Path=/_ahna/admin; Max-Age=43200; HttpOnly; SameSite=Strict${this.secure(request) ? "; Secure" : ""}` });
    }
    if (method === "POST" && path === "/_ahna/admin/logout") return new Response(null, { status: 200, headers: { "Set-Cookie": "ahna-admin=; Path=/_ahna/admin; Max-Age=0; HttpOnly; SameSite=Strict" } });
    if (!path.startsWith("/_ahna/admin/api/")) return null;
    if (!(await this.isAdmin(request))) return empty(401);
    let m;
    if (method === "GET" && path === "/_ahna/admin/api/state") {
      const s = this.registry.snapshot((id) => this.controls.has(id)); delete s._today;
      s.update = this.updateSnapshot(); s.invite = this.invite ? new URL(request.url).origin + "/i/" + this.invite : null;
      return json(s);
    }
    if (method === "POST" && path === "/_ahna/admin/api/update") {
      const b = await body(); if (!b) return empty(400);
      if (b.action === "check") await this.checkUpdates();
      else if (b.action === "publish") { if (!this.publishUpdate()) return json({ error: "받아 둔 새 버전이 없습니다. [지금 확인]을 먼저 눌러 주세요." }, 409); }
      else if (b.action === "auto") { this.updates.auto = b.auto === true; this.saveUpdates(); if (this.updates.auto && this.updates.pending) this.publishUpdate(); }
      else return empty(400);
      return json(this.updateSnapshot());
    }
    if (method === "POST" && path === "/_ahna/admin/api/settings") {
      const b = await body(); if (!b) return empty(400);
      this.registry.settings(Number.isFinite(b.limitGB) ? b.limitGB : 0, b.enforce === true); return json({ ok: true });
    }
    if (method === "POST" && (m = path.match(/^\/_ahna\/admin\/api\/device\/([^/]+)\/([a-z]+)$/))) {
      const [, id, action] = m;
      if (!this.adminDevice(id)) return json({ error: "없는 기기입니다." }, 404);
      switch (action) {
        case "notice": {
          const b = await body(); const text = cleanText(b?.text, 200);
          if (!text) return json({ error: "알림 내용을 입력하세요." }, 400);
          return json({ delivered: this.notice(id, "서버 관리자: " + text, "message") });
        }
        case "block": this.registry.setBlocked(id, true); this.notice(id, BLOCKED_TEXT, "blocked"); this.kick(id); break;
        case "unblock": this.registry.setBlocked(id, false); break;
        case "reset": this.registry.reset(id); this.notice(id, RESET_TEXT, "rejoin"); this.kick(id); break;
        case "hide": this.registry.hide(id); break;
        default: return empty(404);
      }
      return json({ ok: true });
    }
    if (method === "POST" && path === "/_ahna/admin/api/notices") {
      const b = await body();
      let text = String(b?.text ?? "").replace(/\r\n/g, "\n").trim();
      text = [...text].filter((ch) => ch === "\n" || (ch.charCodeAt(0) >= 32 && ch.charCodeAt(0) !== 127)).join("");
      if (text.length === 0 || text.length > 1000) return json({ error: "공지 내용을 1~1000자로 입력하세요." }, 400);
      const id = this.registry.announce(text); this.broadcastNotices(); return json({ id });
    }
    if (method === "POST" && (m = path.match(/^\/_ahna\/admin\/api\/notices\/([^/]+)\/delete$/))) { if (this.registry.removeNotice(m[1])) this.broadcastNotices(); return json({ ok: true }); }
    if (method === "POST" && path === "/_ahna/admin/api/reset-all") {
      this.registry.resetAll();
      for (const id of [...this.controls.keys()]) if (id !== "legacy") { this.notice(id, RESET_TEXT, "rejoin"); this.kick(id); }
      return json({ ok: true });
    }
    return empty(404);
  }
}

function newerVersion(a, b) {
  if (!b) return true;
  const p = (s) => (String(s).split(".").map((x) => parseInt(x, 10) || 0).concat([0, 0, 0])).slice(0, 3);
  const x = p(a), y = p(b);
  for (let i = 0; i < 3; i++) if (x[i] !== y[i]) return x[i] > y[i];
  return false;
}
function progressKey(request) { const k = request.headers.get("X-Ahna-Upload") || ""; return /^[0-9a-f]{32}$/.test(k) ? k : null; }
