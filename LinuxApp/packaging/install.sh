#!/bin/sh
# Installs Basalt for this person only. Never needs sudo.
# To remove it: ./install.sh --uninstall (history and settings are kept)
set -eu
here=$(cd "$(dirname "$0")" && pwd)
share=${XDG_DATA_HOME:-$HOME/.local/share}
bin=$HOME/.local/bin
desktop=$share/applications/basalt.desktop
icon=$share/icons/hicolor/256x256/apps/basalt.png

if [ "${1:-}" = --uninstall ]; then
    rm -f "$bin/basalt" "$desktop" "$icon"
    echo "Basalt is removed. Your history and settings are still in $share/basalt."
    exit
fi
mkdir -p "$bin" "$share/applications" "$(dirname "$icon")"
install -m 755 "$here/basalt" "$bin/basalt"
install -m 644 "$here/basalt.png" "$icon"
sed "s|^Exec=.*|Exec=\"$bin/basalt\"|" "$here/basalt.desktop" > "$desktop"
echo "Basalt is installed. Open it from your app launcher."
