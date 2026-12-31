#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "$0")/.." && pwd)"
WORK_DIR="$ROOT_DIR/build-steamdeck"
APPDIR="$WORK_DIR/AppDir"
OUTPUT_APPIMAGE="$ROOT_DIR/FarmTogether2Mod-SteamDeck-x86_64.AppImage"

STEAMDECK_DLL="$ROOT_DIR/dist/SteamDeck/BepInEx/plugins/UnlockHelper/UnlockHelper.dll"
DEFAULT_CFG="$ROOT_DIR/dist/BepInEx/config/com.unlockhelper.ft2.cfg"

if [ ! -f "$STEAMDECK_DLL" ]; then
    echo "[ERRO] DLL dedicada do Steam Deck não encontrada: $STEAMDECK_DLL" >&2
    exit 1
fi

echo "==> Validando sintaxe do AppRun..."
bash -n "$ROOT_DIR/steamdeck/AppDir/AppRun"

echo "==> Montando AppDir em $APPDIR..."
rm -rf "$WORK_DIR"
mkdir -p "$APPDIR/payload"

cp "$ROOT_DIR/steamdeck/AppDir/AppRun" "$APPDIR/AppRun"
chmod 0755 "$APPDIR/AppRun"
cp "$ROOT_DIR/steamdeck/AppDir/farmtogether2-mod.desktop" "$APPDIR/farmtogether2-mod.desktop"
cp "$ROOT_DIR/steamdeck/AppDir/farmtogether2-mod.png" "$APPDIR/farmtogether2-mod.png"
cp "$ROOT_DIR/steamdeck/AppDir/farmtogether2-mod.png" "$APPDIR/.DirIcon"

cp "$STEAMDECK_DLL" "$APPDIR/payload/UnlockHelper.dll"
if [ -f "$DEFAULT_CFG" ]; then
    cp "$DEFAULT_CFG" "$APPDIR/payload/com.unlockhelper.ft2.cfg"
fi

APPIMAGETOOL="$WORK_DIR/appimagetool-x86_64.AppImage"
echo "==> Baixando appimagetool oficial..."
curl -fsSL -o "$APPIMAGETOOL" \
    "https://github.com/AppImage/appimagetool/releases/download/continuous/appimagetool-x86_64.AppImage"
chmod +x "$APPIMAGETOOL"

echo "==> Empacotando $OUTPUT_APPIMAGE..."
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
    bash -n squashfs-root/AppRun
)
rm -rf "$WORK_DIR"

echo "==> AppImage gerado e verificado com sucesso:"
ls -lh "$OUTPUT_APPIMAGE"
