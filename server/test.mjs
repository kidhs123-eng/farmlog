// Проверка без интернета: настоящий worker.js, база SQLite в памяти и поддельный Discord.
//   node server/test.mjs          проверки
//   node server/test.mjs --serve  сервер на localhost для проверки приложения
import { DatabaseSync } from "node:sqlite";
import { createServer } from "node:http";
import { readFileSync } from "node:fs";
import assert from "node:assert/strict";
import worker from "./worker.js";

const sql = new DatabaseSync(":memory:");
sql.exec(readFileSync(new URL("schema.sql", import.meta.url), "utf8"));
const statement = (text, args = []) => ({
  bind: (...a) => statement(text, a),
  all: async () => ({ results: sql.prepare(text).all(...args) }),
  first: async column => { const row = sql.prepare(text).get(...args); return row ? (column ? row[column] : row) : null; },
  run: async () => ({ meta: { changes: Number(sql.prepare(text).run(...args).changes) } }),
});

const channel = new Map(), nonces = new Map(), commands = [];
let nextId = 1, down = false;
globalThis.fetch = async (url, { method, headers, body }) => {
  assert.equal(headers.Authorization, "Bot test");
  const path = url.replace("http://discord.test", ""), data = body && JSON.parse(body), id = path.split("/")[4];
  if (down) return new Response("down", { status: 503 });
  if (path === "/channels/42") return Response.json({ guild_id: "7" });
  if (path === "/applications/9/guilds/7/commands") { commands.push(data.name); return Response.json({}); }
  if (path === "/applications/@me") { commands.push(data.interactions_endpoint_url); return Response.json({}); }
  if (method === "POST") {
    if (data.nonce && nonces.has(data.nonce)) return Response.json({ id: nonces.get(data.nonce) });
    assert.ok(!data.nonce || data.nonce.length <= 25);
    const made = String(nextId++); channel.set(made, data); nonces.set(data.nonce, made); return Response.json({ id: made });
  }
  if (!channel.has(id)) return new Response("{}", { status: 404 });
  if (method === "PATCH") { channel.set(id, data); return Response.json({ id }); }
  channel.delete(id); return new Response(null, { status: 204 });
};

const keys = await crypto.subtle.generateKey("Ed25519", true, ["sign", "verify"]);
const hex = b => Buffer.from(b).toString("hex");
const env = {
  DB: { prepare: statement }, DISCORD_API: "http://discord.test", DISCORD_TOKEN: "test", DISCORD_APP_ID: "9", CHANNEL_ID: "42",
  DISCORD_PUBLIC_KEY: hex(await crypto.subtle.exportKey("raw", keys.publicKey)), TIMEZONE: "Europe/Moscow", DAY_START: "5",
};

if (process.argv.includes("--serve")) {
  createServer(async (req, res) => {
    const chunks = []; for await (const c of req) chunks.push(c);
    if (req.url === "/test/channel") return res.end(JSON.stringify([...channel.values()].map(m => m.embeds[0])));
    if (req.url.startsWith("/test/down/")) { down = req.url.endsWith("1"); return res.end(); }
    const r = await worker.fetch(new Request("http://local" + req.url, { method: req.method, body: chunks.length ? Buffer.concat(chunks) : undefined }), env);
    res.writeHead(r.status, { "Content-Type": "application/json" }); res.end(await r.text());
  }).listen(8799, "127.0.0.1", () => console.log("ready"));
} else {
  console.error = () => {};
  const call = (method, path, body, headers) => worker.fetch(new Request("http://local" + path, { method, headers, body: body && JSON.stringify(body) }), env);
  const uid = n => `${String(n).padStart(8, "0")}-0000-4000-8000-000000000000`;
  const run = (nick, amount, day = "2026-12-25") => ({ nick, amount, day, time: "2026-12-25T18:00:00+03:00", resource: "Аномальная икра" });
  const put = async (n, r) => (await call("PUT", "/runs/" + uid(n), r)).status;
  const day = async d => (await call("GET", "/days/" + d)).json();
  const press = async (event, tamper = "") => {
    const body = JSON.stringify(event), stamp = "1";
    const sign = hex(await crypto.subtle.sign("Ed25519", keys.privateKey, new TextEncoder().encode(stamp + body)));
    return worker.fetch(new Request("http://local/discord", { method: "POST", body: body + tamper, headers: { "X-Signature-Ed25519": sign, "X-Signature-Timestamp": stamp } }), env);
  };

  // два человека на одном персонаже: 300 + 400 = 700, регистр ника не важен
  assert.equal(await put(1, run("Сидор", 300)), 200);
  assert.equal(await put(2, run("сидор", 400)), 200);
  assert.equal((await day("2026-12-25"))[0].amount, 700);
  assert.equal((await day("2026-12-25")).length, 1);
  assert.equal(channel.get("2").embeds[0].fields[1].value, "700");
  // повтор запроса не считает дважды и не плодит сообщения
  await put(2, run("сидор", 400)); assert.equal((await day("2026-12-25"))[0].amount, 700); assert.equal(channel.size, 2);
  // правка, удаление, возврат
  await put(2, run("сидор", 1450)); assert.match(channel.get("2").embeds[0].fields[0].value, /1 450/);
  await call("DELETE", "/runs/" + uid(2)); assert.equal(channel.size, 1); assert.equal((await day("2026-12-25"))[0].amount, 300);
  await put(2, run("сидор", 400)); assert.equal(channel.size, 2);
  assert.equal((await call("DELETE", "/runs/" + uid(99))).status, 200);
  // Discord лежит: ошибка, повтор досылает одно сообщение
  down = true; assert.equal(await put(3, run("Strelok_*1*", 5000)), 502); down = false;
  assert.equal(await put(3, run("Strelok_*1*", 5000)), 200); assert.equal(channel.size, 3); assert.equal((await day("2026-12-25"))[0].amount, 5000);
  // мусор
  for (const bad of [run("", 1), run("a", -1), run("a", 1.5), run("a", "7"), run("a", 1, "2026-13-45"), null]) assert.equal(await put(4, bad), 400);
  assert.equal((await call("GET", "/nope")).status, 404);
  // Discord: подпись, ping, команда, листание
  assert.equal((await press({ type: 1 }, " ")).status, 401);
  assert.equal((await call("POST", "/discord", { type: 1 })).status, 401);
  assert.deepEqual(await (await press({ type: 1 })).json(), { type: 1 });
  await put(5, run("Сидор", 10, "2026-12-20"));
  assert.equal((await (await press({ type: 2, data: { name: "leaderboard" } })).json()).type, 4);
  const page = (await (await press({ type: 3, data: { custom_id: "lb:p:2026-12-25" } })).json());
  assert.equal(page.type, 7); console.log(page.data.embeds[0].title + "\n" + page.data.embeds[0].description + "\n" + page.data.embeds[0].footer.text);
  console.log(page.data.components[0].components.map(b => `[${b.label}] ${b.custom_id} ${b.disabled}`).join("\n"));
  assert.equal(page.data.components[0].components[0].custom_id, "lb:p:2026-12-20");
  assert.equal(new Set(page.data.components[0].components.map(b => b.custom_id)).size, 2);
  // итоги дня: только в 05:xx, один раз, за прошедший день; сбой не съедает итоги
  const tick = iso => worker.scheduled({ scheduledTime: Date.parse(iso) }, env), before = channel.size;
  await tick("2026-12-26T04:05:00+03:00"); assert.equal(channel.size, before);
  down = true; await assert.rejects(tick("2026-12-26T05:05:00+03:00")); down = false;
  await tick("2026-12-26T05:05:00+03:00"); await tick("2026-12-26T05:06:00+03:00"); assert.equal(channel.size, before + 1);
  console.log([...channel.values()].at(-1).embeds[0].title);
  await tick("2026-12-28T05:05:00+03:00"); assert.equal(channel.size, before + 1);
  await call("GET", "/setup"); assert.deepEqual(commands, ["leaderboard", "http://local/discord"]);
  console.log("OK");
}
