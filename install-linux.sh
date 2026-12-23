#!/usr/bin/env bash
# Установка DeepSeek Peak Widget для Linux в домашний каталог пользователя.
set -euo pipefail

SRC_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP_ID="deepseek-peak-widget"
INSTALL_DIR="${XDG_DATA_HOME:-$HOME/.local/share}/$APP_ID"
BIN_DIR="$HOME/.local/bin"
ICON_DIR="${XDG_DATA_HOME:-$HOME/.local/share}/icons/hicolor/scalable/apps"
DESKTOP_DIR="${XDG_DATA_HOME:-$HOME/.local/share}/applications"

mkdir -p "$INSTALL_DIR" "$BIN_DIR" "$ICON_DIR" "$DESKTOP_DIR"
cp "$SRC_DIR"/*.py "$INSTALL_DIR"/
cp -r "$SRC_DIR/assets" "$SRC_DIR/bin" "$INSTALL_DIR"/
cp "$SRC_DIR/assets/deepseek-peak-widget.svg" "$ICON_DIR/$APP_ID.svg"

create_launcher() {
  local name="$1"
  local script="$2"
  cat > "$BIN_DIR/$name" <<EOF
#!/usr/bin/env bash
set -u
if [ "$name" = "$APP_ID" ]; then
  export GDK_BACKEND="\${GDK_BACKEND:-x11}"
else
  unset GDK_BACKEND
fi
exec /usr/bin/python3 -W ignore "$INSTALL_DIR/$script" "\$@"
EOF
  chmod +x "$BIN_DIR/$name"
}

create_launcher "$APP_ID" "deepseek_widget.py"
create_launcher "$APP_ID-settings" "settings.py"

cat > "$DESKTOP_DIR/$APP_ID.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=DeepSeek Peak Widget
Name[ru]=Виджет пиковых часов DeepSeek
Comment=Countdown to DeepSeek API peak hours
Comment[ru]=Обратный отсчёт до пикового времени DeepSeek API
Exec=$BIN_DIR/$APP_ID
Icon=$APP_ID
Terminal=false
Categories=Utility;Clock;
StartupNotify=false
Actions=settings;

[Desktop Action settings]
Name=Настройки виджета…
Name[ru]=Настройки виджета…
Exec=$BIN_DIR/$APP_ID-settings
EOF

cat > "$DESKTOP_DIR/$APP_ID-settings.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=DeepSeek Peak Widget Settings
Name[ru]=Настройки виджета DeepSeek
Comment=Configure the DeepSeek peak-hours desktop widget
Comment[ru]=Настройка виджета пиковых часов DeepSeek
Exec=$BIN_DIR/$APP_ID-settings
Icon=$APP_ID
Terminal=false
Categories=Settings;
StartupNotify=true
EOF

chmod 644 "$DESKTOP_DIR/$APP_ID.desktop" "$DESKTOP_DIR/$APP_ID-settings.desktop"
echo "Установлено в $INSTALL_DIR"
echo "Запуск: $BIN_DIR/$APP_ID"
echo "Настройки: $BIN_DIR/$APP_ID-settings"
