#!/bin/sh
set -e

INSTALL_DIR="/opt/mihomo-panel"
REPO_RAW="https://raw.githubusercontent.com/marvin-ke/mihomo-panel/main"

echo "Installing dependencies..."
if command -v apk >/dev/null 2>&1; then
  apk add -q python3 py3-yaml curl
elif command -v apt-get >/dev/null 2>&1; then
  apt-get update -qq && apt-get install -y -qq python3 python3-yaml curl
fi

mkdir -p "$INSTALL_DIR"
SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
if [ -f "$SCRIPT_DIR/app.py" ] && [ -f "$SCRIPT_DIR/index.html" ]; then
  cp -f "$SCRIPT_DIR/app.py" "$INSTALL_DIR/app.py"
  cp -f "$SCRIPT_DIR/index.html" "$INSTALL_DIR/index.html"
else
  curl -fsSL "$REPO_RAW/app.py" -o "$INSTALL_DIR/app.py"
  curl -fsSL "$REPO_RAW/index.html" -o "$INSTALL_DIR/index.html"
fi
chmod +x "$INSTALL_DIR/app.py"

if [ -d /etc/init.d ] && command -v rc-update >/dev/null 2>&1; then
  cat > /etc/init.d/mihomo-panel <<'EOF'
#!/sbin/openrc-run
name="mihomo-panel"
command="/usr/bin/python3"
command_args="/opt/mihomo-panel/app.py"
command_background="yes"
pidfile="/run/mihomo-panel.pid"
output_log="/var/log/mihomo-panel.log"
error_log="/var/log/mihomo-panel.log"

depend() {
    need net
}
EOF
  chmod +x /etc/init.d/mihomo-panel
  rc-update add mihomo-panel default
  service mihomo-panel restart
  service mihomo-panel status
elif command -v systemctl >/dev/null 2>&1; then
  cat > /etc/systemd/system/mihomo-panel.service <<'EOF'
[Unit]
Description=Mihomo Local Proxy Panel
After=network-online.target

[Service]
Type=simple
ExecStart=/usr/bin/python3 /opt/mihomo-panel/app.py
Restart=always
RestartSec=3

[Install]
WantedBy=multi-user.target
EOF
  systemctl daemon-reload
  systemctl enable --now mihomo-panel
  systemctl status mihomo-panel --no-pager
fi

echo "Done! Open http://<HOST_IP>:9988/"
