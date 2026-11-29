#!/usr/bin/env node
/* decode_probe.js — thử MỌI chuỗi giải mã phổ biến trên file đã lưu, hoàn toàn offline.
 *
 * Dùng:
 *   env -u LD_PRELOAD -u LD_LIBRARY_PATH ~/lampac-native/node-bin/node decode_probe.js --dir <thu-muc-sample>
 *
 * Nó tự:
 *   1. grep URL m3u8/mp4 trần trong file
 *   2. tìm blob base64 (>=128 ký tự) → base64 → base64+XOR (brute 256 key) → hex → hex+XOR
 *   3. detect serverPlDataMap / sources / file:"..." trong HTML/JS
 *   4. unpack P.A.C.K.E.R `eval(function(p,a,c,k,e,d)...)` rồi chạy lại chuỗi trên
 *   5. in SUCCESS #EXTM3U / SUCCESS media ngay khi thấy, kèm 8 dòng đầu
 *
 * Không gọi mạng. Không cần Lampac build.
 */
"use strict";
const fs = require("fs");
const path = require("path");
const vm = require("vm");

const argv = process.argv.slice(2);
const dir = (() => {
  const i = argv.indexOf("--dir");
  return i >= 0 ? argv[i + 1] : ".";
})();

const EXTS = new Set([".html", ".htm", ".json", ".js", ".txt", ".m3u8", ".php", ".xml"]);
const MAX = 24 * 1024 * 1024;

const SKIP = new Set(["decode_probe.js", "unpack_packer.js"]);
const files = fs.readdirSync(dir)
  .filter(f => !SKIP.has(f))
  .filter(f => EXTS.has(path.extname(f).toLowerCase()))
  .map(f => path.join(dir, f))
  .filter(f => { try { return fs.statSync(f).size <= MAX; } catch { return false; } });

if (!files.length) {
  console.log("FAIL: không có file nào trong " + path.resolve(dir));
  process.exit(1);
}
console.log(`scan ${files.length} file trong ${path.resolve(dir)}`);

// playlist thật phải BẮT ĐẦU bằng #EXTM3U (tránh khớp comment/tài liệu nhắc tới nó)
const isPlaylist = s => typeof s === "string" && s.trimStart().startsWith("#EXTM3U");
const mediaUrl = s => {
  const m = String(s).match(/https?:\/\/[^\s"'<>\\]+?\.(?:m3u8|mp4|m4v|webm)(?:\?[^\s"'<>\\]*)?/i);
  return m ? m[0] : null;
};

function report(where, kind, text) {
  console.log(`\n[chain] ${where} :: ${kind}`);
  if (isPlaylist(text)) {
    const lines = text.split(/\r?\n/).map(l => l.trim()).filter(Boolean);
    const segs = lines.filter(l => !l.startsWith("#"));
    console.log(`        #EXTM3U  segments=${segs.length}  first=${(segs[0] || "").slice(0, 78)}`);
    console.log("--- 8 dòng đầu ---");
    console.log(lines.slice(0, 8).join("\n"));
    global.__ok = true;
    return true;
  }
  const u = mediaUrl(text);
  if (u) { console.log("        media url: " + u); global.__ok = true; return true; }
  return false;
}

// ---------- các bước giải mã ----------
const xorBuf = (buf, key) => {
  const out = Buffer.from(buf);
  for (let i = 0; i < out.length; i++) out[i] ^= key;
  return out;
};
const b64 = s => {
  try {
    const clean = s.replace(/[\r\n\t ]/g, "").replace(/-/g, "+").replace(/_/g, "/");
    return Buffer.from(clean, "base64");
  } catch { return null; }
};
const hexBuf = s => {
  try { return Buffer.from(s.replace(/[^0-9a-fA-F]/g, ""), "hex"); } catch { return null; }
};

function tryBuffer(where, buf, tag) {
  if (!buf || buf.length < 16) return false;
  const asUtf8 = buf.toString("utf8");
  if (/^#EXTM3U/.test(asUtf8.trim()) && report(where, tag, asUtf8)) return true;

  // brute XOR 1 byte
  for (let k = 0; k < 256; k++) {
    const t = xorBuf(buf, k).toString("utf8");
    if (isPlaylist(t)) return report(where, `${tag} + xor(0x${k.toString(16).toUpperCase()})`, t);
  }
  // ROT13 cổ điển (đôi khi dùng cho JSON)
  const rot = asUtf8.replace(/[a-zA-Z]/g, ch => {
    const b = ch <= "Z" ? 65 : 97;
    return String.fromCharCode((ch.charCodeAt(0) - b + 13) % 26 + b);
  });
  if (isPlaylist(rot)) return report(where, `${tag} + rot13`, rot);
  return false;
}

function tryText(where, text) {
  if (!text || text.length < 16) return false;

  // 1) URL/playlist trần
  if (report(where, "raw", text)) return true;

  // 2) blob base64 (kể cả trong JSON escape)
  const norm = text.replace(/\\\//g, "/").replace(/\\u0026/g, "&").replace(/\\"/g, '"');
  const blobs = new Set();
  for (const m of norm.matchAll(/[A-Za-z0-9+/_-]{128,}={0,2}/g)) blobs.add(m[0]);
  for (const m of norm.matchAll(/"([A-Za-z0-9+/=]{40,})"/g)) blobs.add(m[1]);
  for (const s of blobs) {
    const buf = b64(s);
    if (!buf || buf.length < 16) continue;
    if (tryBuffer(where, buf, "base64")) return true;
  }

  // 3) blob hex
  for (const m of norm.matchAll(/[0-9a-fA-F]{256,}/g)) {
    const buf = hexBuf(m[0]);
    if (buf && tryBuffer(where, buf, "hex")) return true;
  }

  // 4) hex trong JSON string
  for (const m of norm.matchAll(/"([0-9a-fA-F]{128,})"/g)) {
    const buf = hexBuf(m[1]);
    if (buf && tryBuffer(where, buf, "hex-string")) return true;
  }
  return false;
}

// ---------- packer ----------
function unpack(code) {
  const idx = code.search(/eval\s*\(\s*function\s*\(\s*p\s*,\s*a\s*,\s*c\s*,\s*k\s*,\s*e\s*,\s*[dr]\s*\)/);
  if (idx < 0) return null;
  let body = code.slice(idx);
  // eval(...) -> __out = (...) rồi lấy __out
  body = body.replace(/^eval\s*\(/, "__out = (");
  const sandbox = { __out: null, Math, String, RegExp, Array, Object, parseInt, parseFloat, isNaN };
  sandbox.window = sandbox; sandbox.self = sandbox;
  try {
    vm.runInNewContext(body, sandbox, { timeout: 3000 });
    if (typeof sandbox.__out === "string" && sandbox.__out.length > 20) return sandbox.__out;
  } catch (e) { /* thử tiếp kiểu khác */ }

  // kiểu Packer cũ: eval(function(p,a,c,k,e,d){...}('...',62,NN,'...'.split('|'),0,{}))
  try {
    const fn = new Function("return " + body.replace(/^__out\s*=\s*/, ""));
    const out = fn();
    if (typeof out === "string" && out.length > 20) return out;
  } catch (e) { /* im lặng */ }
  return null;
}

// ---------- chạy ----------
let found = 0;
for (const f of files) {
  const name = path.basename(f);
  const raw = fs.readFileSync(f, "utf8");
  if (tryText(name, raw)) { found++; continue; }

  const un = unpack(raw);
  if (un) {
    console.log(`[packer] ${name}: unpack ${un.length} chars`);
    if (tryText(name + " (unpacked)", un)) found++;
  }
}

// báo cáo key player nếu có
for (const f of files) {
  const raw = fs.readFileSync(f, "utf8");
  const m = raw.match(/serverPlDataMap\s*=\s*\{([\s\S]{10,300000}?)\}\s*[;<]/);
  if (m) {
    const keys = [...m[1].matchAll(/"([A-Za-z0-9_\-]+)"\s*:/g)].map(x => x[1]);
    console.log(`\n[map] ${path.basename(f)} keys: ${keys.join(",")}`);
  }
  for (const k of raw.matchAll(/["']?(?:sources|file|hls|playlist|src)["']?\s*[:=]\s*["']([^"']{20,})["']/gi))
    if (mediaUrl(k[1]) || k[1].includes(".m3u8")) console.log(`[hint] ${path.basename(f)}: ${k[1].slice(0, 120)}`);
  const plain = raw.replace(/\\\//g, "/").replace(/\\u0026/g, "&");
  for (const e of plain.matchAll(/https?:\/\/[^\s"'<>\\]+?\/embed\/[A-Za-z0-9]+(?:\?[^\s"'<>\\]*)?/gi))
    console.log(`[embed] ${path.basename(f)}: ${e[0]}`);
}

console.log(found ? `\nSUCCESS (${found} nguồn)` : "\nFAIL: chưa khớp chain nào");
process.exit(found ? 0 : 1);
