#!/usr/bin/env bash
# Builds ShareX and installs it for the current user (no root needed).
#
#   Scripts/install-linux.sh                    build and install to ~/.local
#   Scripts/install-linux.sh --package DIR      build a self-contained ShareX-<version>-linux-<cpu>.tar.gz into DIR
#   ./install.sh                                inside an extracted package: install it (no SDK needed)
#   Scripts/install-linux.sh --uninstall        remove it again (settings and screenshots are kept)
#
# Set PREFIX to install somewhere else than ~/.local. Building needs the .NET 11 SDK; the installed copy is self-contained.
# Set DESTDIR as well to stage the files under another root, as Scripts/package-linux.sh does for the .deb, .rpm and AppImage:
#   DESTDIR=/tmp/root PREFIX=/usr ./install.sh       files land in /tmp/root/usr, and refer to /usr
# "Start ShareX when I log in" is a setting inside ShareX.
set -euo pipefail

prefix="${PREFIX:-$HOME/.local}"
destdir="${DESTDIR:-}"
app_dir="$prefix/lib/sharex/app"
bin_link="$prefix/bin/sharex"
# The portal looks ShareX up by this name (application id "sharex"); global hotkeys need it.
desktop_file="$prefix/share/applications/sharex.desktop"
icon_file="$prefix/share/icons/hicolor/256x256/apps/sharex.png"
# The browser extension sends pages, images and text to ShareX through this program.
browser_host="$app_dir/ShareX_NativeMessagingHost"
config_home="${XDG_CONFIG_HOME:-$HOME/.config}"
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo="$(cd "$here/.." && pwd)"
# An extracted package has the published application next to this script.
packaged=false
[ -x "$here/app/ShareX" ] && packaged=true

# The installed ShareX processes, found by executable because the sharex link changes their command line.
running_pids() {
  for pid in $(pgrep -i -x sharex 2>/dev/null); do
    [ "$(readlink "/proc/$pid/exe" 2>/dev/null)" = "$app_dir/ShareX" ] && echo "$pid"
  done
  return 0
}

# The folders the browsers read native messaging manifests from, for this user. As in ShareX's own setting: the browsers that
# are installed, or Chrome and Firefox when none is yet. Packages use the system folders instead.
user_manifest_folders() {
  local found=false folder
  for folder in google-chrome google-chrome-beta google-chrome-unstable chromium BraveSoftware/Brave-Browser microsoft-edge vivaldi; do
    [ -d "$config_home/$folder" ] && { echo "chrome $config_home/$folder/NativeMessagingHosts"; found=true; }
  done
  $found || echo "chrome $config_home/google-chrome/NativeMessagingHosts"
  found=false
  for folder in .mozilla .librewolf .waterfox; do
    [ -d "$HOME/$folder" ] && { echo "firefox $HOME/$folder/native-messaging-hosts"; found=true; }
  done
  $found || echo "firefox $HOME/.mozilla/native-messaging-hosts"
}

manifest_name() { [ "$1" = chrome ] && echo com.getsharex.sharex.json || echo ShareX.json; }

# Writes ShareX's manifest for a browser family into a folder, pointing at the installed host (browsers need an absolute path).
write_manifest() {
  mkdir -p "$2"
  sed -e '1s/^\xEF\xBB\xBF//' -e "s|\"path\": \".*\"|\"path\": \"$browser_host\"|" \
    "$source_app/host-manifest-$1.json" >"$2/$(manifest_name "$1")"
}

# ShareX saves its settings and closes when it receives SIGTERM.
stop_running() {
  local pids
  pids="$(running_pids)"
  [ -n "$pids" ] || return 0
  kill -TERM $pids 2>/dev/null || true
  for _ in $(seq 1 50); do
    [ -n "$(running_pids)" ] || return 0
    sleep 0.1
  done
  kill -KILL $(running_pids) 2>/dev/null || true
}

case "${1:-}" in
  --uninstall)
    stop_running
    rm -rf "$app_dir"
    rm -f "$bin_link" "$desktop_file" "$icon_file"
    # Only manifests for this copy; another ShareX install may own the others.
    user_manifest_folders | while read -r family folder; do
      manifest="$folder/$(manifest_name "$family")"
      if grep -qsF "\"$browser_host\"" "$manifest"; then rm -f "$manifest"; fi
    done
    rmdir "$prefix/lib/sharex" 2>/dev/null || true
    command -v update-desktop-database >/dev/null && update-desktop-database "$prefix/share/applications" 2>/dev/null || true
    echo "ShareX removed. Settings (~/.config/ShareX, or ~/Documents/ShareX from earlier builds) and screenshots were kept."
    exit 0
    ;;
  --package)
    out="${2:?--package needs an output directory}"
    ;;
  "") ;;
  *) echo "Unknown option '$1'" >&2; exit 2 ;;
esac

case "$(uname -m)" in
  x86_64) rid=linux-x64; platform=x64 ;;
  aarch64|arm64) rid=linux-arm64; platform=ARM64 ;;
  *) echo "Unsupported CPU: $(uname -m)" >&2; exit 1 ;;
esac

staging="$(mktemp -d)"
trap 'rm -rf "$staging"' EXIT

if $packaged; then
  source_app="$here/app"
  icon_source="$here/sharex.png"
else
  command -v dotnet >/dev/null || { echo "The .NET 11 SDK is required (https://dot.net)." >&2; exit 1; }

  echo "Building ShareX for $rid..."
  dotnet publish "$repo/ShareX/ShareX.csproj" -c Release -r "$rid" --self-contained true \
    -p:Platform="$platform" -p:PublishTrimmed=false -p:DebugType=none -p:DebugSymbols=false -o "$staging/app" >"$staging/build.log" 2>&1 \
    || { cat "$staging/build.log" >&2; exit 1; }
  source_app="$staging/app"
  icon_source="$repo/ShareX.HelpersLib/Resources/ShareX_Logo.png"
fi

if [ -n "${out:-}" ]; then
  # Same convention as the release files: ShareX-<version>-<os>-<arch> (ShareX-22.3.0-portable-x64.zip, ShareX-22.3.0-macos-arm64.dmg).
  version="$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$repo/Directory.Build.props" | head -1)"
  name="ShareX-$version-$rid"
  mkdir -p "$out" "$staging/$name"
  cp -r "$source_app" "$staging/$name/app"
  cp "$icon_source" "$staging/$name/sharex.png"
  cp "${BASH_SOURCE[0]}" "$staging/$name/install.sh"
  chmod +x "$staging/$name/install.sh"
  tar -C "$staging" -czf "$out/$name.tar.gz" "$name"
  echo "Package: $out/$name.tar.gz (extract it and run ./install.sh)"
  exit 0
fi

[ -n "$destdir" ] || stop_running
mkdir -p "$destdir$prefix/lib/sharex" "$destdir$prefix/bin" "$destdir$(dirname "$desktop_file")" "$destdir$(dirname "$icon_file")"
rm -rf "$destdir$app_dir"
cp -r "$source_app" "$destdir$app_dir"
chmod +x "$destdir$app_dir/ShareX"
ln -sf "$app_dir/ShareX" "$destdir$bin_link"
cp "$icon_source" "$destdir$icon_file"

# KWin matches Exec against the running executable, so Exec must be an absolute path (a symlink to it is fine).
cat >"$destdir$desktop_file" <<DESKTOP
[Desktop Entry]
Type=Application
Name=ShareX
GenericName=Screenshot and upload tool
Comment=Capture, annotate and share screenshots
Exec=$bin_link %F
Icon=sharex
Terminal=false
StartupWMClass=ShareX
Categories=Graphics;Utility;
Actions=Region;FullScreen;Window;
# KDE Plasma: lets ShareX capture through KWin without the portal's permission dialog.
X-KDE-DBUS-Restricted-Interfaces=org.kde.KWin.ScreenShot2

[Desktop Action Region]
Name=Capture region
Exec=$bin_link -RectangleRegion

[Desktop Action FullScreen]
Name=Capture full screen
Exec=$bin_link -PrintScreen

[Desktop Action Window]
Name=Capture active window
Exec=$bin_link -ActiveWindow
DESKTOP

# Browser extension support is on by default, as in the Windows setup. For a user install, the "Enable Chrome extension support"
# and "Enable Firefox add-on support" settings in ShareX turn it off again.
if [ -n "$destdir" ]; then
  # Packages register the host for every user in the folders Chrome, Chromium, Edge and Firefox read system wide.
  for folder in /etc/opt/chrome/native-messaging-hosts /etc/chromium/native-messaging-hosts /etc/opt/edge/native-messaging-hosts; do
    write_manifest chrome "$destdir$folder"
  done
  write_manifest firefox "$destdir$prefix/lib/mozilla/native-messaging-hosts"
  echo "Staged in $destdir$prefix"
  exit 0
fi

user_manifest_folders | while read -r family folder; do write_manifest "$family" "$folder"; done

command -v update-desktop-database >/dev/null && update-desktop-database "$prefix/share/applications" 2>/dev/null || true

echo "Installed to $app_dir"
echo "Start it from your application menu or run: sharex"

if [ "${XDG_CURRENT_DESKTOP:-}" = "Hyprland" ]; then
  cat <<'HYPRLAND'

On Hyprland ShareX binds its hotkeys while it runs. Keys your configuration already uses (Print Screen in Omarchy) are
reported as in use; pick other keys in ShareX's hotkey settings. "hyprctl binds" lists ShareX's binds.
HYPRLAND
fi
