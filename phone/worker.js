// The private page between Project Tracker and a phone widget. Runs free on Cloudflare Workers.
// Needs one KV namespace, bound as LIST.
// The app makes a long random secret. The page's address is that secret's SHA-256, so a widget that knows
// the address can read the list but can't change it. The first app that sends something owns the page.
const LIMIT = 16000, HEAD = { "content-type": "application/json; charset=utf-8", "cache-control": "no-store", "x-robots-tag": "noindex", "x-content-type-options": "nosniff" };
const say = (status, body) => new Response(JSON.stringify(body), { status, headers: HEAD });
const hash = async text => [...new Uint8Array(await crypto.subtle.digest("SHA-256", new TextEncoder().encode(text)))].map(b => b.toString(16).padStart(2, "0")).join("");

export default {
  async fetch(request, env) {
    const id = new URL(request.url).pathname.match(/^\/j\/([0-9a-f]{64})$/)?.[1];
    if (!id) return say(404, { error: "Nothing here" });
    if (request.method === "GET") {
      const list = await env.LIST.get("list:" + id);
      return list === null ? say(404, { error: "Nothing here" }) : new Response(list, { headers: HEAD });
    }
    if (request.method !== "POST" && request.method !== "DELETE") return say(405, { error: "Not allowed" });
    const secret = (request.headers.get("authorization") ?? "").match(/^Bearer ([A-Za-z0-9_-]{40,100})$/)?.[1];
    if (!secret || await hash(secret) !== id) return say(403, { error: "Wrong secret" });
    const owner = await env.LIST.get("owner");
    if (owner !== null && owner !== id) return say(409, { error: "This page belongs to another copy of the app" });
    if (request.method === "DELETE") { await env.LIST.delete("list:" + id); return say(200, { ok: true }); }
    const text = await request.text(); let list;
    if (text.length > LIMIT) return say(413, { error: "Too long" });
    try { list = JSON.parse(text); } catch { return say(400, { error: "Not a list" }); }
    if (!list || !Array.isArray(list.jobs)) return say(400, { error: "Not a list" });
    if (owner === null) await env.LIST.put("owner", id);
    await env.LIST.put("list:" + id, text);
    return say(200, { ok: true });
  },
};
