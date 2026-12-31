#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "$0")/.." && pwd)"
WORK_DIR="$ROOT_DIR/build-steamdeck"
APPDIR="$WORK_DIR/AppDir"
OUTPUT_APPIMAGE="$ROOT_DIR/FarmTogether2Mod-SteamDeck-x86_64.AppImage"

STEAMDECK_DLL="$ROOT_DIR/dist/SteamDeck/BepInEx/plugins/UnlockHelper/UnlockHelper.dll"
DEFAULT_CFG="$ROOT_DIR/dist/BepInEx/config/com.unlockhelper.ft2.cfg"
BEPINEX_INDEX_URL="https://builds.bepinex.dev/projects/bepinex_be"

if [ ! -f "$STEAMDECK_DLL" ]; then
    echo "[ERRO] DLL dedicada do Steam Deck não encontrada: $STEAMDECK_DLL" >&2
    exit 1
fi

echo "==> Validando sintaxe do AppRun..."
bash -n "$ROOT_DIR/steamdeck/AppDir/AppRun"

echo "==> Montando AppDir em $APPDIR..."
rm -rf "$WORK_DIR"
mkdir -p "$APPDIR/payload/bepinex"

cp "$ROOT_DIR/steamdeck/AppDir/AppRun" "$APPDIR/AppRun"
chmod 0755 "$APPDIR/AppRun"
cp "$ROOT_DIR/steamdeck/AppDir/farmtogether2-mod.desktop" "$APPDIR/farmtogether2-mod.desktop"
cp "$ROOT_DIR/steamdeck/AppDir/farmtogether2-mod.png" "$APPDIR/farmtogether2-mod.png"
cp "$ROOT_DIR/steamdeck/AppDir/farmtogether2-mod.png" "$APPDIR/.DirIcon"

cp "$STEAMDECK_DLL" "$APPDIR/payload/UnlockHelper.dll"
if [ -f "$DEFAULT_CFG" ]; then
    cp "$DEFAULT_CFG" "$APPDIR/payload/com.unlockhelper.ft2.cfg"
fi

echo "==> Resolvendo última build oficial do BepInEx 6 (IL2CPP win-x64)..."
BEPINEX_DL_URL="$(python3 - "$BEPINEX_INDEX_URL" <<'PYEOF'
import re, sys, urllib.request
url = sys.argv[1]
req = urllib.request.Request(url, headers={"User-Agent": "FarmTogether2Mod-AppImageBuilder/1.0"})
html = urllib.request.urlopen(req, timeout=30).read().decode("utf-8", errors="ignore")
m = re.search(r'href="([^"]*BepInEx-Unity\.IL2CPP-win-x64[^"]*\.zip)"', html)
if not m:
    sys.stderr.write("Could not find BepInEx-Unity.IL2CPP-win-x64 link\n")
    sys.exit(1)
href = m.group(1)
if not href.startswith("http"):
    href = "https://builds.bepinex.dev" + href
print(href)
PYEOF
)"
echo "==> Baixando BepInEx 6: $BEPINEX_DL_URL"
BEPINEX_ZIP="$WORK_DIR/BepInEx6_IL2CPP.zip"
curl -fSL -o "$BEPINEX_ZIP" "$BEPINEX_DL_URL"

echo "==> Extraindo BepInEx 6 para dentro do payload do AppImage..."
unzip -oq "$BEPINEX_ZIP" -d "$APPDIR/payload/bepinex"
rm -f "$BEPINEX_ZIP"

test -f "$APPDIR/payload/bepinex/winhttp.dll"
test -f "$APPDIR/payload/bepinex/BepInEx/core/BepInEx.Unity.IL2CPP.dll"

APPIMAGETOOL="$WORK_DIR/appimagetool-x86_64.AppImage"
echo "==> Baixando appimagetool oficial..."
curl -fsSL -o "$APPIMAGETOOL" \
    "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage"
chmod +x "$APPIMAGETOOL"

echo "==> Empacotando $OUTPUT_APPIMAGE (com BepInEx 6 + UnlockHelper embutidos)..."
rm -f "$OUTPUT_APPIMAGE"
ARCH=x86_64 "$APPIMAGETOOL" --appimage-extract-and-run "$APPDIR" "$OUTPUT_APPIMAGE"
chmod +x "$OUTPUT_APPIMAGE"

echo "==> Executando smoke test (--appimage-extract)..."
SMOKE_DIR="$WORK_DIR/smoke"
mkdir -p "$SMOKE_DIR"
(
    cd "$SMOKE_DIR"
    "$OUTPUT_APPIMAGE" --appimage-extract >/dev/null
    test -x squashfs-root/AppRun
    test -f squashfs-root/farmtogether2-mod.desktop
    test -f squashfs-root/farmtogether2-mod.png
    test -f squashfs-root/payload/UnlockHelper.dll
    test -f squashfs-root/payload/bepinex/winhttp.dll
    test -f squashfs-root/payload/bepinex/BepInEx/core/BepInEx.Unity.IL2CPP.dll
    bash -n squashfs-root/AppRun
)
rm -rf "$WORK_DIR"

echo "==> AppImage offline gerado e verificado com sucesso:"
ls -lh "$OUTPUT_APPIMAGE"
