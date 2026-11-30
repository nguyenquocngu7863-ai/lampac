/**
 * xn-relay — Worker relay cho media/XHR cần egress Cloudflare.
 * Dùng: https://<worker>/<host>/<path>?query  →  fetch https://<host>/<path>?query
 * - forward Range/Referer/Origin/UA (HLS segment + 206)
 * - cache GET ở edge (cacheEverything, TTL 1h) → xem lại không về origin
 * - chỉ cho host trong allowlist (env ALLOW, mặc định = xnhau.plus,xnhau.pub,xnhau.pink,xnhau.moda,jav.guru,sextb.net,thichsex.org,lh3-ggcontent.top,uptobox-ggcdn.top,javenglish.cc,javeng.b-cdn.net,javquick.com,vjav.com,tn.vjav.com,qooglevideo.shop,xvideo.lat,bytecdn.cfd,javtiful.com) để không thành open relay
 */
const UA =
  "Mozilla/5.0 (Linux; Android 14; SM-A525F) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Mobile Safari/537.36";

// HLS: rewrite moi URI trong playlist ve worker de segment cung di qua relay.
// Khong rewrite thi playlist tra ve URI goc (vd vkvd*.okcdn.ru) -> client lay
// segment truc tiep, relay chi con tac dung cho file .m3u8.
function isHls(url, ct) {
  const t = (ct || "").toLowerCase();
  return t.includes("mpegurl") || /\.m3u8(\?|$)/i.test(url);
}

function mapUrl(raw, base, origin) {
  let u;
  try {
    u = new URL(raw, base);
  } catch {
    return raw;
  }
  if (u.protocol !== "http:" && u.protocol !== "https:") return raw;
  if (u.host === new URL(origin).host) return raw; // da qua worker
  return `${origin}/${u.host}${u.pathname}${u.search}${u.search ? "&" : "?"}__rw=1`;
}

function rewriteHls(text, playlistUrl, origin) {
  return text
    .split("\n")
    .map((line) => {
      const s = line.replace(/\r$/, "");
      if (!s.trim()) return s;
      if (s.startsWith("#")) {
        return s.replace(/URI="([^"]+)"/g, (m0, u) => `URI="${mapUrl(u, playlistUrl, origin)}"`);
      }
      return mapUrl(s.trim(), playlistUrl, origin);
    })
    .join("\n");
}


function allowed(host, env) {
  const list = (env.ALLOW || "xnhau.plus,xnhau.pub,xnhau.pink,xnhau.moda,jav.guru,sextb.net,thichsex.org,lh3-ggcontent.top,uptobox-ggcdn.top,javenglish.cc,javeng.b-cdn.net,javquick.com,vjav.com,tn.vjav.com,qooglevideo.shop,xvideo.lat,bytecdn.cfd,javtiful.com").split(",").map((s) => s.trim().toLowerCase()).filter(Boolean);
  host = host.toLowerCase();
  return list.some((d) => host === d || host.endsWith("." + d));
}

export default {
  async fetch(req, env) {
    const url = new URL(req.url);
    const m = url.pathname.match(/^\/([^/]+)(\/.*)?$/);
    if (!m) return new Response("usage: /<host>/<path>", { status: 400 });

    const host = m[1];
    if (!allowed(host, env)) return new Response("host not allowed: " + host, { status: 403 });

    // `__nf=1` (opt-in): tra 3xx NGUYEN VEN (redirect: manual) de client tu di
    // tiep. Can cho gateway jav.guru `/searcho/?hr=..` 302 sang host embed that
    // (DoodStream/VOE): follow o worker thi url_effective = URL worker nen mat
    // host embed -> module khong tinh duoc baseUrl. Tham so bi cat truoc khi
    // relay de khong lot sang origin.
    const noFollow = url.searchParams.get("__nf") === "1";
    if (noFollow) url.searchParams.delete("__nf");

    // `__rw=1` (opt-in cua module): rewrite URI trong playlist HLS de segment
    // cung di qua relay. Khong bat thi giu nguyen hanh vi cu (chi file .m3u8
    // di relay, segment client lay truc tiep).
    const rewrite = url.searchParams.get("__rw") === "1";
    if (rewrite) url.searchParams.delete("__rw");

    const target = `https://${host}${m[2] || "/"}${url.search}`;
    const h = new Headers();
    for (const k of ["range", "referer", "origin", "accept", "accept-language", "cookie", "content-type", "authorization", "x-requested-with"]) {
      const v = req.headers.get(k);
      if (v) h.set(k, v);
    }
    if (!h.has("referer")) h.set("referer", `https://${host}/`);
    h.set("user-agent", req.headers.get("user-agent") || UA);

    const hasBody = req.method !== "GET" && req.method !== "HEAD";
    const up = await fetch(target, {
      method: req.method,
      headers: h,
      body: hasBody ? req.body : undefined,
      duplex: hasBody ? "half" : undefined,
      redirect: noFollow ? "manual" : "follow",
      cf: { cacheEverything: true, cacheTtl: 60 },
    });

    const out = new Headers(up.headers);
    out.set("access-control-allow-origin", "*");
    out.set("x-relay", host);

    // Playlist HLS: doc text, doi URI sang worker (segment/variant deu qua relay).
    if (rewrite && up.status === 200 && isHls(target, up.headers.get("content-type"))) {
      try {
        const text = await up.text();
        out.delete("content-encoding");
        out.delete("content-length");
        return new Response(rewriteHls(text, target, url.origin), { status: 200, headers: out });
      } catch {
        // roi xuong duong passthrough
      }
    }
    // set-cookie: worker fetch gop nhieu header thanh 1 chuoi -> phai append
    // tung cai de session (cookie phien cua trang detail) con nguyen.
    out.delete("set-cookie");
    const sc = up.headers.getSetCookie ? up.headers.getSetCookie() : [];
    for (const c of sc) out.append("set-cookie", c);
    out.delete("content-security-policy");
    return new Response(up.body, { status: up.status, headers: out });
  },
};
