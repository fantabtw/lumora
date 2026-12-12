// Lumora website worker: counts downloads, then hands the visitor to the real file on GitHub.
//   /download        counts one download and redirects to the latest Lumora.exe
//   /api/downloads   the numbers as JSON
//   /stats           a small page showing them
// Everything else is the static site in ./docs.
const FILE = "https://github.com/fantabtw/lumora/releases/latest/download/Lumora.exe";
const BOT = /bot|crawl|spider|slurp|preview|facebookexternalhit|discord|whatsapp|telegram|curl|wget|python|monitor|headless|lighthouse/i;
const day = (d = new Date()) => d.toISOString().slice(0, 10);

async function numbers(env) {
  const total = parseInt((await env.DOWNLOADS.get("total")) || "0", 10);
  const days = [];
  for (let i = 0; i < 14; i++) {
    const d = day(new Date(Date.now() - i * 86400000));
    days.push({ day: d, count: parseInt((await env.DOWNLOADS.get("day:" + d)) || "0", 10) });
  }
  return { total, today: days[0].count, last7: days.slice(0, 7).reduce((a, b) => a + b.count, 0), days };
}

export default {
  async fetch(request, env, ctx) {
    const url = new URL(request.url);
    if (url.pathname === "/download") {
      const ua = request.headers.get("user-agent") || "";
      // count real people clicking the button: not link previews, crawlers or prefetches
      if (request.method === "GET" && !BOT.test(ua) && request.headers.get("purpose") !== "prefetch" && request.headers.get("sec-purpose") !== "prefetch") {
        ctx.waitUntil((async () => {
          const d = "day:" + day();
          const [t, n] = await Promise.all([env.DOWNLOADS.get("total"), env.DOWNLOADS.get(d)]);
          await Promise.all([
            env.DOWNLOADS.put("total", String(parseInt(t || "0", 10) + 1)),
            env.DOWNLOADS.put(d, String(parseInt(n || "0", 10) + 1), { expirationTtl: 60 * 60 * 24 * 400 }),
          ]);
        })());
      }
      return new Response(null, { status: 302, headers: { location: FILE, "cache-control": "no-store" } });
    }
    if (url.pathname === "/api/downloads") {
      return new Response(JSON.stringify(await numbers(env)), { headers: { "content-type": "application/json", "cache-control": "no-store" } });
    }
    if (url.pathname === "/stats") {
      const n = await numbers(env);
      const max = Math.max(1, ...n.days.map((x) => x.count));
      const rows = n.days.map((x) => `<div class="r"><span>${x.day}</span><i style="width:${Math.round((x.count / max) * 100)}%"></i><b>${x.count}</b></div>`).join("");
      const html = `<!doctype html><html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><meta name="robots" content="noindex"><title>Lumora downloads</title>
<style>body{margin:0;background:#07070b;color:#fff;font:16px/1.5 system-ui,Segoe UI,sans-serif;padding:40px 16px}main{max-width:560px;margin:0 auto}h1{font-size:22px;margin:0 0 20px}
.big{display:flex;gap:14px;margin-bottom:26px}.c{flex:1;background:rgba(255,255,255,.07);border:1px solid rgba(255,255,255,.16);border-radius:18px;padding:16px 18px}.c b{display:block;font-size:34px;line-height:1.1}.c span{color:#a9a9b8;font-size:13px}
.r{display:grid;grid-template-columns:104px 1fr 44px;align-items:center;gap:10px;padding:5px 0;color:#c9c9d6;font-size:14px}.r i{height:8px;border-radius:4px;background:linear-gradient(90deg,#ff4fd8,#4fc3ff);min-width:2px}.r b{text-align:right;color:#fff}
p{color:#8d8d9c;font-size:13px;margin-top:22px}</style></head><body><main><h1>Lumora downloads</h1>
<div class="big"><div class="c"><b>${n.total}</b><span>all time</span></div><div class="c"><b>${n.last7}</b><span>last 7 days</span></div><div class="c"><b>${n.today}</b><span>today</span></div></div>
${rows}<p>Counts clicks on the website's download buttons since tracking was switched on. Days are in UTC. Downloads straight from GitHub are not included.</p></main></body></html>`;
      return new Response(html, { headers: { "content-type": "text/html; charset=utf-8", "cache-control": "no-store" } });
    }
    return env.ASSETS.fetch(request);
  },
};
