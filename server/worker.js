// Общий учёт ходок и Discord-бот. Персонажи с одинаковым ником складываются.

const json = (body, status = 200) => Response.json(body, { status });
const num = n => String(n).replace(/\B(?=(\d{3})+$)/g, " ");
const keyOf = nick => nick.toLowerCase();
const plain = text => text.replace(/[\\*_~`|>\[\]()#]/g, "\\$&");

const runsWord = n => {
  const tens = n % 100, ones = n % 10;
  return tens > 10 && tens < 15 ? "ходок" : ones === 1 ? "ходка" : ones > 1 && ones < 5 ? "ходки" : "ходок";
};

/** Игровой день и час по местному времени: до DAY_START ещё идёт предыдущий день. */
function clock(env, now = Date.now()) {
  const part = (ms, options) => new Intl.DateTimeFormat("en-CA", { timeZone: env.TIMEZONE, ...options }).format(ms);
  return {
    day: part(now - env.DAY_START * 3600e3, { year: "numeric", month: "2-digit", day: "2-digit" }),
    hour: Number(part(now, { hour: "2-digit", hourCycle: "h23" })),
  };
}

const dayTitle = day =>
  new Intl.DateTimeFormat("ru-RU", { day: "numeric", month: "long", weekday: "short", timeZone: "UTC" }).format(new Date(day + "T12:00:00Z"));

async function discord(env, method, path, body) {
  const response = await fetch((env.DISCORD_API ?? "https://discord.com/api/v10") + path, {
    method,
    headers: {
      Authorization: `Bot ${env.DISCORD_TOKEN}`,
      "Content-Type": "application/json",
      "User-Agent": "DiscordBot (https://workers.dev, 1.0)",
    },
    body: body && JSON.stringify(body),
  });
  // 404: сообщение уже удалили руками, это не ошибка
  if (!response.ok && !(response.status === 404 && method !== "POST"))
    throw new Error(`Discord ${response.status}: ${(await response.text()).slice(0, 200)}`);
  return response.ok && response.status !== 204 ? response.json() : null;
}

const totals = (env, day) => env.DB.prepare(
  `SELECT nick, SUM(amount) AS amount, COUNT(*) AS runs, MAX(time) FROM runs WHERE day = ? GROUP BY nick_key ORDER BY amount DESC, nick_key`)
  .bind(day).all().then(r => r.results.map(({ nick, amount, runs }) => ({ nick, amount, runs })));

async function runMessage(env, run) {
  const sum = await env.DB.prepare("SELECT SUM(amount) AS n FROM runs WHERE day = ? AND nick_key = ?")
    .bind(run.day, keyOf(run.nick)).first("n");
  return {
    embeds: [{
      author: { name: run.nick },
      color: 0xff8a1f,
      fields: [
        { name: run.resource, value: `**+${num(run.amount)}**`, inline: true },
        { name: "За день", value: num(sum), inline: true },
      ],
      timestamp: new Date(run.time).toISOString(),
    }],
  };
}

async function putRun(env, id, data) {
  const run = {
    id, nick: String(data?.nick ?? "").trim(), amount: data?.amount, day: data?.day,
    time: Date.parse(data?.time), resource: String(data?.resource ?? "").trim().slice(0, 40) || "Икра",
  };
  if (!run.nick || run.nick.length > 40 || !Number.isSafeInteger(run.amount) || run.amount < 0 || run.amount > 1e12
    || !/^\d{4}-\d\d-\d\d$/.test(run.day) || Number.isNaN(Date.parse(run.day)) || Number.isNaN(run.time))
    return json({ error: "bad run" }, 400);

  await env.DB.prepare(
    `INSERT INTO runs (id, nick, nick_key, amount, day, time, created) VALUES (?, ?, ?, ?, ?, ?, ?)
     ON CONFLICT (id) DO UPDATE SET nick = excluded.nick, nick_key = excluded.nick_key, amount = excluded.amount, day = excluded.day`)
    .bind(id, run.nick, keyOf(run.nick), run.amount, run.day, run.time, Date.now()).run();

  // Если Discord не ответил, приложение повторит запрос: ходка уже в базе и второй раз не посчитается.
  const saved = await env.DB.prepare("SELECT message_id, created FROM runs WHERE id = ?").bind(id).first();
  const message = await runMessage(env, run);
  if (saved.message_id) {
    await discord(env, "PATCH", `/channels/${env.CHANNEL_ID}/messages/${saved.message_id}`, message);
  } else {
    const sent = await discord(env, "POST", `/channels/${env.CHANNEL_ID}/messages`,
      { ...message, nonce: `${saved.created}-${id.slice(0, 8)}`, enforce_nonce: true });
    await env.DB.prepare("UPDATE runs SET message_id = ? WHERE id = ?").bind(sent.id, id).run();
  }
  return json({ ok: true });
}

async function deleteRun(env, id) {
  const messageId = await env.DB.prepare("SELECT message_id FROM runs WHERE id = ?").bind(id).first("message_id");
  if (messageId)
    await discord(env, "DELETE", `/channels/${env.CHANNEL_ID}/messages/${messageId}`);
  await env.DB.prepare("DELETE FROM runs WHERE id = ?").bind(id).run();
  return json({ ok: true });
}

async function leaderboard(env, day, heading = "Лидерборд") {
  const today = clock(env).day;
  const [rows, near] = await Promise.all([
    totals(env, day),
    env.DB.prepare("SELECT (SELECT MAX(day) FROM runs WHERE day < ?1) AS prev, (SELECT MIN(day) FROM runs WHERE day > ?1) AS next").bind(day).first(),
  ]);
  const next = near.next ?? (day < today ? today : null);
  const lines = rows.slice(0, 25).map((r, i) =>
    `${["🥇", "🥈", "🥉"][i] ?? `**${i + 1}.**`} ${plain(r.nick)}: **${num(r.amount)}** (${r.runs} ${runsWord(r.runs)})`);
  // Скрытая приставка p/n: у двух кнопок не может быть одинаковый id
  const button = (kind, target, label) =>
    ({ type: 2, style: 2, label, custom_id: `lb:${kind}:${target ?? "none"}`, disabled: !target });
  return {
    embeds: [{
      title: `🏆 ${heading}: ${dayTitle(day)}`,
      description: lines.join("\n") || "В этот день никто не фармил.",
      color: 0xff8a1f,
      ...(rows.length > 1 && { footer: { text: `Всего ${num(rows.reduce((sum, r) => sum + r.amount, 0))}` } }),
    }],
    components: [{ type: 1, components: [
      button("p", near.prev, near.prev ? `◀ ${dayTitle(near.prev)}` : "◀"),
      button("n", next, next ? `${dayTitle(next)} ▶` : "▶"),
    ] }],
  };
}

const bytes = hex => Uint8Array.from(hex.match(/../g) ?? [], b => parseInt(b, 16));

async function interaction(env, request) {
  const body = await request.text();
  const signature = request.headers.get("X-Signature-Ed25519") ?? "", stamp = request.headers.get("X-Signature-Timestamp") ?? "";
  const key = await crypto.subtle.importKey("raw", bytes(env.DISCORD_PUBLIC_KEY), "Ed25519", false, ["verify"]);
  if (!/^[0-9a-f]{128}$/i.test(signature) || !await crypto.subtle.verify("Ed25519", key, bytes(signature), new TextEncoder().encode(stamp + body)))
    return new Response("bad signature", { status: 401 });

  const event = JSON.parse(body);
  if (event.type === 1)
    return json({ type: 1 });
  if (event.type === 2 && event.data.name === "leaderboard")
    return json({ type: 4, data: await leaderboard(env, clock(env).day) });
  const day = event.type === 3 && /^lb:[pn]:(\d{4}-\d\d-\d\d)$/.exec(event.data.custom_id)?.[1];
  if (day)
    return json({ type: 7, data: await leaderboard(env, day) });
  return json({ error: "unknown interaction" }, 400);
}

/** Раз в час проверяет, не закончился ли игровой день, и один раз скидывает его итоги. */
async function dailySummary(env, now) {
  const { hour } = clock(env, now);
  if (hour !== Number(env.DAY_START))
    return;
  const day = clock(env, now - 24 * 3600e3).day;
  if ((await totals(env, day)).length === 0)
    return;
  const claimed = await env.DB.prepare("INSERT OR IGNORE INTO summaries (day) VALUES (?)").bind(day).run();
  if (claimed.meta.changes === 0)
    return;
  try {
    await discord(env, "POST", `/channels/${env.CHANNEL_ID}/messages`, await leaderboard(env, day, "Итоги дня"));
  } catch (error) {
    await env.DB.prepare("DELETE FROM summaries WHERE day = ?").bind(day).run();
    throw error;
  }
}

export default {
  async fetch(request, env) {
    const { pathname } = new URL(request.url);
    const route = `${request.method} ${pathname}`;
    try {
      const id = /^\/runs\/([0-9a-f-]{36})$/.exec(pathname)?.[1];
      if (id && request.method === "PUT")
        return await putRun(env, id, await request.json().catch(() => null));
      if (id && request.method === "DELETE")
        return await deleteRun(env, id);
      const day = /^GET \/days\/(\d{4}-\d\d-\d\d)$/.exec(route)?.[1];
      if (day)
        return json(await totals(env, day));
      if (route === "POST /discord")
        return await interaction(env, request);
      if (route === "GET /setup") { // один раз после установки: добавляет команду на сервер Discord
        const { guild_id } = await discord(env, "GET", `/channels/${env.CHANNEL_ID}`);
        await discord(env, "POST", `/applications/${env.DISCORD_APP_ID}/guilds/${guild_id}/commands`,
          { name: "leaderboard", description: "Кто сколько нафармил за день", type: 1 });
        // Discord сразу проверяет адрес запросом с подписью, поэтому DISCORD_PUBLIC_KEY уже должен быть верным
        await discord(env, "PATCH", "/applications/@me", { interactions_endpoint_url: new URL("/discord", request.url).href });
        return new Response("Готово: команда /leaderboard добавлена.");
      }
      return json({ error: "not found" }, 404);
    } catch (error) {
      console.error(error);
      return json({ error: "server error" }, 502);
    }
  },

  async scheduled(event, env) {
    await dailySummary(env, event.scheduledTime);
  },
};
