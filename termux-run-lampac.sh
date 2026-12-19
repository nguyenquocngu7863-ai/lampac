#!/data/data/com.termux/files/usr/bin/bash
# Lampac native launcher (Termux glibc, no proot).
#
# SOURCE OF TRUTH — this file is tracked in the repo so the env fixes survive a
# native reinstall. ~/lampac-native/ is NOT a git repo, so if you only edit the
# deployed copy the change is lost the next time native is rebuilt.
#
# Deploy after editing:
#   cp ~/lampac/termux-run-lampac.sh ~/lampac-native/run-lampac.sh
#   chmod +x ~/lampac-native/run-lampac.sh
#
# Usage: run-lampac.sh  (foreground, Ctrl+C to stop)
set -euo pipefail

# HOME có thể bị harness đổi (vd free-pi -> ~/.fp-old) -> nếu không thấy native thì dùng home thật
[ -f "$HOME/lampac-run/init.conf" ] || HOME="/data/data/com.termux/files/home"
export HOME

R=/data/data/com.termux/files/usr/var/lib/proot-distro/containers/ubuntu/rootfs
LAMPAC_DIR="$HOME/lampac-run"
NATIVE="$HOME/lampac-native"

unset LD_PRELOAD
export LD_PRELOAD="$HOME/lampac-native/libseccomp-shim.so"
# NOTE: no LD_LIBRARY_PATH here on purpose — it leaks into bionic children
# (chrome wrapper's bash shebang) and kills them. dotnet finds Ubuntu libs
# (libicu) via RUNPATH baked into dotnet-host/dotnet; chrome-run.sh sets
# LD_LIBRARY_PATH itself after its bionic bash has started.
# LD_LIBRARY_PATH is safe again: chrome-run.sh / run-resolver.sh now use a
# glibc-bash shebang (bionic bash dies on glibc libc in path). Order matters:
# Termux prefix first, then vendor (Adreno OpenCL stack), then Ubuntu sysroot.
export LD_LIBRARY_PATH="$PREFIX/glibc/lib:/vendor/lib64:$R/usr/lib/aarch64-linux-gnu:$R/lib/aarch64-linux-gnu"
# Adreno OpenCL via ocl-icd (kgsl is readable; mesa/DRI is not)
export OCL_ICD_FILENAMES="$NATIVE/opencl/adreno.icd"
export DOTNET_ROOT="$R/opt/dotnet"
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
# Build (dotnet wrapper) resolve NuGet tu cache cua proot Ubuntu — runtime
# phai dung chung cache do, neu khong package nao duoc bump (vd Playwright
# 1.61 -> 1.63) se khong tim thay luc chay (default ~/.nuget chi co ban cu)
# va module Chrome tạch ("timeout: expected float, got undefined").
export NUGET_PACKAGES="$R/root/.nuget/packages"
export PLAYWRIGHT_BROWSERS_PATH="$R/root/.cache/ms-playwright"
# Playwright's driver builds an artifacts dir with mkdtemp(os.tmpdir()+...).
# Node falls back to /tmp when TMPDIR is unset — but Android has no /tmp, so
# launch dies with "ENOENT ... mkdtemp '/tmp/playwright-artifacts-XXXX'" and
# Chromium never starts (every Chrome module 503s). Pin it to a dir we own so
# startup does not depend on who launched the server.
#   Repro: env -u TMPDIR node -e 'require("fs").mkdtempSync("/tmp/z-")'  → ENOENT
export TMPDIR="$NATIVE/tmp"; export TMP="$TMPDIR"; export TEMP="$TMPDIR"
# mkdir la binary bionic: phai xoa LD_LIBRARY_PATH/LD_PRELOAD glibc keo theo,
# neu khong linker se gap $PREFIX/glibc/lib/libc.so (linker script, khong phai
# ELF) va bao "has bad ELF magic".
LD_LIBRARY_PATH= LD_PRELOAD= mkdir -p "$TMPDIR"
# GStreamer (Ubuntu plugins via rootfs sysroot, patchelf'd scanner)
export GST_PLUGIN_SYSTEM_PATH="$R/usr/lib/aarch64-linux-gnu/gstreamer-1.0"
export GST_PLUGIN_SCANNER="$NATIVE/gst-plugin-scanner"
export GST_PLUGIN_SCANNER_1_0="$NATIVE/gst-plugin-scanner"
export GST_REGISTRY="$NATIVE/gst-registry.bin"
# GIO TLS backend (libgiognutls) + CA redirect (see ca-redirect.c) for soup https
export GIO_MODULE_DIR="$NATIVE/gio-modules"
# native helpers first (gst-discoverer-1.0, …) — PATH lookup, no rebuild needed
export PATH="$NATIVE/bin:$PATH"
# data dir for modules that log to disk (HeoVl…); same dir, single source
export LAMPAC_DATA="$HOME/lampac-run"
# glibc node for module-spawned JS (Po85 resolver, DevFetch sniff);
# bionic $PREFIX/bin/node reports platform=android and breaks playwright
export LAMPAC_NODE="$NATIVE/node-bin/node"
# Playwright driver (1.63) bundle node linux-arm64 voi interpreter /lib/ld-linux
# (khong co tren bionic) -> CreateAsync bao "No such file". Ep driver dung
# node glibc cua native. PLAYWRIGHT_NODEJS_PATH la env chinh thuc cua driver.
export PLAYWRIGHT_NODEJS_PATH="$NATIVE/node-bin/node"
# cap managed heap so spikes get GC'd instead of growing into swap (tune freely)
export DOTNET_GCHeapHardLimit="${DOTNET_GCHeapHardLimit:-600000000}"
# XNhau: day trang + media qua Cloudflare Worker (egress CF). Ly do: TLS tu IP
# may toi xnhauvn.com hay bi reset (SSL EOF) -> list rong (503 playlists) va media
# 0 byte sau ~15s. Worker: termux-native/cf-relay/ (deploy bang deploy.py).
# Tat relay: doi thanh XNHAU_RELAY=''  (dau '-' khong co ':' nen rong van thang).
export XNHAU_RELAY="${XNHAU_RELAY-https://xn-relay.nguyenquocngu7863.workers.dev}"
export JAVGURU_RELAY="${JAVGURU_RELAY-https://xn-relay.nguyenquocngu7863.workers.dev}"
# JavTiful: cung ly do (TLS tu IP may bi reset: list 503 "playlists"). Host da
# trong ALLOW cua worker; JAVTIFUL_RELAY rong -> fallback XNHAU_RELAY.
export JAVTIFUL_RELAY="${JAVTIFUL_RELAY-https://xn-relay.nguyenquocngu7863.workers.dev}"
export VNCCHICH2_RELAY="${VNCCHICH2_RELAY-https://xn-relay.nguyenquocngu7863.workers.dev}"
# SexTb: site bat CF challenge voi moi request server-side (curl_cffi/.NET deu
# bi tiep) -> di qua cung Worker. Bat buoc UA trinh duyet (Chrome) moi qua.
export SEXTB_RELAY="${SEXTB_RELAY-https://xn-relay.nguyenquocngu7863.workers.dev}"
# JavQuick: javquick.com + ie2.javquick.com (sau Cloudflare) cat TLS tu IP may nay
# (ca h1.1) -> html/detail/anh deu 503. Di qua Worker (allow javquick.com).
export JAVQUICK_RELAY="${JAVQUICK_RELAY-https://xn-relay.nguyenquocngu7863.workers.dev}"
# Vjav: TLS tu IP may nay bi cat (SSL_connect closed) cho ca api/list/detail/stream
# -> wrap qua worker (deploy.py: ALLOW co vjav.com, tn.vjav.com). Tat: VJAV_RELAY=''
export VJAV_RELAY="${VJAV_RELAY-https://xn-relay.nguyenquocngu7863.workers.dev}"
# VkMovie (TÙY CHỌN, mặc định TẮT): VK CDN (vkvd*.okcdn.ru) giới hạn ~2 Mbit/s
# mỗi kết nối từ IP này. Đo 2026-11-30: trực tiếp 0.21–0.77 MB/s, qua worker
# 0.18–0.52 MB/s → relay KHÔNG nhanh hơn. Chỉ bật khi okcdn.ru bị chặn:
#   export VKMOVIE_RELAY="https://xn-relay.nguyenquocngu7863.workers.dev"
# (worker rewrite URI playlist khi có __rw=1 → segment cũng qua relay)

PORT=$(grep -o '"port": *[0-9]*' "$LAMPAC_DIR/init.conf" 2>/dev/null | head -1 | grep -o '[0-9]*' || echo 9118)
echo ""
echo "  Lampac NextGen (native, no proot)"
echo "  ─────────────────────────────────"
echo "  Local:  http://localhost:$PORT"
echo "  App:    $LAMPAC_DIR"
echo "  Stop:   Ctrl+C (rollback: lampac start)"
echo ""

cd "$LAMPAC_DIR"
exec "$NATIVE/dotnet-host/dotnet" "$LAMPAC_DIR/Core.dll" "$@"