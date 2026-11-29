#!/usr/bin/env node
/* unpack_packer.js — giải P.A.C.K.E.R offline, in ra JS đã unpack.
 * Dùng: node unpack_packer.js <file.js>  > unpacked.js
 */
"use strict";
const fs = require("fs");
const vm = require("vm");

const f = process.argv[2];
if (!f) { console.error("usage: node unpack_packer.js <file.js>"); process.exit(1); }
const code = fs.readFileSync(f, "utf8");

const idx = code.search(/eval\s*\(\s*function\s*\(\s*p\s*,\s*a\s*,\s*c\s*,\s*k\s*,\s*e\s*,\s*[dr]\s*\)/);
if (idx < 0) { console.error("không thấy mẫu eval(function(p,a,c,k,e,d))"); process.exit(1); }

const body = code.slice(idx).replace(/^eval\s*\(/, "__out = (");
const sb = { __out: null, Math, String, RegExp, Array, Object, parseInt, parseFloat, isNaN };
sb.window = sb; sb.self = sb;

try {
  vm.runInNewContext(body, sb, { timeout: 5000 });
  if (typeof sb.__out === "string") { process.stdout.write(sb.__out); process.exit(0); }
} catch (e) { /* fallthrough */ }

try {
  const out = new Function("return " + body.replace(/^__out\s*=\s*/, ""))();
  if (typeof out === "string") { process.stdout.write(out); process.exit(0); }
} catch (e) {
  console.error("unpack thất bại: " + e.message);
}
process.exit(1);
