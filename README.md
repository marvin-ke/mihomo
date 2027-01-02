# mihomo-panel

轻量的 Mihomo / ShellCrash Web 管理面板，支持多订阅合并、自定义规则、实时日志与节点测速。

## 界面预览

![mihomo-panel](docs/preview-dim.png)

## 目录结构

```text
.
├── app.py               # Python 3 后端 API（配置同步、自动回滚、测速、实时流量与日志）
├── index.html           # 单文件前端（dim / 暖白双主题、可收起侧边栏）
├── install.sh           # 一键安装脚本（Alpine OpenRC / Debian systemd）
├── config.example.yaml  # 多订阅 + 完整 .mrs 规则集配置模板（已脱敏）
├── mac-app/             # macOS 菜单栏轻量客户端（Swift / SwiftUI）
├── win-app/             # Windows 系统托盘轻量客户端（C# WinForms）
├── miniforge/           # iOS MiniForge 小应用包（含 :9988 登录鉴权）
├── docs/                # 界面预览图
└── README.md
```

---

## 从零部署（PVE + Alpine LXC + ShellCrash + 本面板）

按下面 **6 步顺序执行**即可完成全部部署（全程无多余步骤）。

> 以下占位符按你的实际网络替换：
> - `<PVE_IP>`：PVE 宿主机 IP
> - `<CT_ID>`：新建容器 ID（如 `105`）
> - `<LXC_IP>`：容器静态 IP（如 `192.168.0.105/24`）
> - `<GATEWAY>`：局域网可用网关 IP（如 `192.168.0.1`）

### 第 1 步：确认 PVE 网络与模板（在 PVE 宿主机 Shell 执行）

```bash
# 查看网桥网段与当前默认网关
ip -br addr show vmbr0
ip route

# 测试外网连通性（不通则先修复 PVE 网关或 /etc/resolv.conf）
ping -c 2 223.5.5.5

# 更新并下载最新 Alpine amd64 模板
pveam update
TPL=$(pveam available -section system | awk '/alpine-3.*_amd64/{print $2}' | sort -V | tail -n1)
pveam download local "$TPL"
```

成功标志：`/var/lib/vz/template/cache/` 下出现 `alpine-3.xx-default_..._amd64.tar.xz`（约 3MB）。

### 第 2 步：创建 Alpine LXC 容器并开启 `TUN`（在 PVE 宿主机 Shell 执行）

```bash
CT_ID=105
LXC_IP=192.168.0.105/24
GATEWAY=192.168.0.1

pct create "$CT_ID" "local:vztmpl/${TPL}" \
  --hostname shellcrash \
  --cores 1 \
  --memory 256 \
  --swap 128 \
  --rootfs local:2 \
  --net0 "name=eth0,bridge=vmbr0,ip=${LXC_IP},gw=${GATEWAY}" \
  --nameserver 223.5.5.5 \
  --features nesting=1 \
  --unprivileged 0 \
  --onboot 1 \
  --start 0

printf "lxc.cgroup2.devices.allow: c 10:200 rwm\nlxc.mount.entry: /dev/net/tun dev/net/tun none bind,create=file\n" >> "/etc/pve/lxc/${CT_ID}.conf"

pct start "$CT_ID"
pct status "$CT_ID"
```

成功标志：输出 `status: running`。

> 若你的 PVE 存储名不是 `local`（如 `local-lvm`），把 `--rootfs local:2` 改成对应存储名。

### 第 3 步：安装依赖与 ShellCrash（在 PVE 宿主机 Shell 执行）

```bash
pct exec "$CT_ID" -- sh -c '
apk update && apk add curl tar bash nftables iptables iproute2 openssh python3 py3-yaml
rc-update add sshd default && service sshd start
export url="https://fastly.jsdelivr.net/gh/juewuy/ShellCrash@master"
sh -c "$(curl -kfsSL $url/install.sh)"
'
```

安装向导依次输入：
1. `1`（公测版）
2. `1`（安装到 `/etc` 目录）
3. `1`（确认安装）
4. `1`（别名 `crash`）

然后创建全局 `crash` 命令并进入初始化引导：

```bash
pct exec "$CT_ID" -- sh -c 'ln -sf /etc/ShellCrash/menu.sh /usr/local/bin/crash && chmod +x /etc/ShellCrash/menu.sh'
pct enter "$CT_ID"
crash
```

引导依次选择：`1`（简体中文）→ `1`（路由设备配置局域网透明代理）→ `1`（启用 IP 转发）→ `0`（暂不导入配置）。

### 第 4 步：安装 Mihomo 内核（在容器内执行）

```sh
mkdir -p /tmp/ShellCrash /etc/ShellCrash/ui
for u in \
  "https://gh-proxy.com/https://github.com/MetaCubeX/mihomo/releases/download/v1.19.17/mihomo-linux-amd64-v1.19.17.gz" \
  "https://github.com/MetaCubeX/mihomo/releases/download/v1.19.17/mihomo-linux-amd64-v1.19.17.gz"
do
  curl -fSL --connect-timeout 15 --max-time 180 "$u" -o /tmp/mihomo.gz && gzip -t /tmp/mihomo.gz && break
  rm -f /tmp/mihomo.gz
done
gzip -d -f /tmp/mihomo.gz
chmod +x /tmp/mihomo
cp -f /tmp/mihomo /tmp/ShellCrash/CrashCore
tar -czf /etc/ShellCrash/CrashCore.tar.gz -C /tmp/ShellCrash CrashCore
rm -f /tmp/mihomo
/tmp/ShellCrash/CrashCore -v
```

成功标志：输出 `Mihomo Meta v1.19.17 linux amd64 ...`。

### 第 5 步：写入配置并启动 Mihomo（在容器内执行）

将本仓库 [config.example.yaml](config.example.yaml) 下载或复制到 `/etc/ShellCrash/yamls/config.yaml`，把其中的 `url: "https://example.com/sub1"`、`sub2` 替换为你自己的机场订阅链接，然后执行：

```sh
mkdir -p /etc/ShellCrash/configs
grep -q "^crashcore=" /etc/ShellCrash/configs/ShellCrash.cfg 2>/dev/null \
  && sed -i "s/^crashcore=.*/crashcore=meta/" /etc/ShellCrash/configs/ShellCrash.cfg \
  || echo "crashcore=meta" >> /etc/ShellCrash/configs/ShellCrash.cfg

service shellcrash restart
service shellcrash status
```

成功标志：`status: started`。

> 也可先保持示例配置启动，在第 6 步打开面板后直接在「订阅管理」页面新增/编辑你的订阅链接。

### 第 6 步：安装本 Web 管理面板

**在容器内直接安装（推荐）：**

```sh
git clone https://github.com/marvin-ke/mihomo-panel.git
cd mihomo-panel
chmod +x install.sh && ./install.sh
```

**若容器无法直连 GitHub（从自己电脑上传到 PVE 再推入容器）：**

1. 在自己电脑终端执行：
   - **macOS / Linux**：
     ```bash
     git clone https://github.com/marvin-ke/mihomo-panel.git
     scp mihomo-panel/app.py mihomo-panel/index.html mihomo-panel/install.sh root@<PVE_IP>:/tmp/
     ```
   - **Windows PowerShell**：
     ```powershell
     git clone https://github.com/marvin-ke/mihomo-panel.git
     scp .\mihomo-panel\app.py .\mihomo-panel\index.html .\mihomo-panel\install.sh root@<PVE_IP>:/tmp/
     ```
2. 在 **PVE 宿主机 Shell** 执行：
   ```bash
   CT_ID=<CT_ID>
   pct exec "$CT_ID" -- mkdir -p /opt/mihomo-panel
   pct push "$CT_ID" /tmp/app.py /opt/mihomo-panel/app.py
   pct push "$CT_ID" /tmp/index.html /opt/mihomo-panel/index.html
   pct push "$CT_ID" /tmp/install.sh /opt/mihomo-panel/install.sh
   pct exec "$CT_ID" -- sh -c 'chmod +x /opt/mihomo-panel/install.sh && /opt/mihomo-panel/install.sh'
   rm -f /tmp/app.py /tmp/index.html /tmp/install.sh
   ```

### 完成，常用地址与端口

| 用途 | 地址 |
| :--- | :--- |
| **本管理面板** | `http://<LXC_IP>:9988/` |
| **HTTP / HTTPS 代理** | `http://<LXC_IP>:7890` |
| **SOCKS5 代理** | `socks5://<LXC_IP>:7890` |
| **zashboard 面板（如已安装）** | `http://<LXC_IP>:9999/ui/` |
| **Mihomo 控制 API** | `http://<LXC_IP>:9999` |
| **透明网关（可选）** | 将设备默认网关与 DNS 指向 `<LXC_IP>`（需开启 `tun`） |
| **ShellCrash 菜单** | SSH 登录容器或 `pct enter <CT_ID>` 后执行 `crash` |

---

## 简单使用教程

1. **添加订阅**：左侧进入「**订阅管理**」→ 点「`+ 新增订阅`」填入名称、Clash 订阅链接和自动刷新间隔（小时）→ 保存后点「`↻ 刷新`」拉取节点（链接默认隐藏，点「`✎ 编辑`」可查看或修改）。
2. **切换节点与测速**：回到「**状态与节点**」，点击任意策略组卡片（如 `手动选择`、`AI服务`）展开 4 列节点网格：
   - 点节点卡片即可切换（可配合 `搜索`、`按延迟排序`、`隐藏超时`）。
   - 只点右下角延迟数字，仅测这一个节点（不切换）。
   - 刷新网页后仍会保留上次测速结果。
3. **切换运行模式**：首页顶部一键切换 `规则模式`（推荐，国内直连国外代理）/ `全部代理模式` / `全部直连模式`。
4. **添加自定义规则**：左侧进入「**自定义规则**」→ 点「`+ 添加规则`」；若分组选「`自有域名映射`」并填写内网 IP，会自动写入 `hosts:`（含子域名）并直连，保存后自动保留当前节点选择。
5. **客户端接入**：
   - 单个设备/软件（MoviePilot、Docker、浏览器等）：填 `http://<LXC_IP>:7890` 或 `socks5://<LXC_IP>:7890`。
   - 整台设备透明代理：将默认网关和 DNS 指向 `<LXC_IP>`（需在 Mihomo 配置中开启 `tun`）。

---

## macOS 菜单栏客户端（可选）

仓库内置原生 Swift / SwiftUI 轻量菜单栏小工具 `mac-app/`（零第三方依赖，约 `720 KB`），默认 `dim` 深灰蓝主题，支持：
- 顶部菜单栏实时显示下行速率与在线状态
- 实时查看连接数 / 上下行速率 / 内存
- 一键切换 `规则模式` / `全局代理` / `全部直连`
- 策略组展开快切节点、追踪末端节点真实延迟、点击延迟数字单测当前节点
- 一键打开完整 Web 面板与 `zashboard`（`9999/ui/`）

**直接下载预编译包（推荐，免编译）：**

- 下载 [`MihomoPanel-macOS-arm64.zip`（Releases 最新版）](https://github.com/marvin-ke/mihomo-panel/releases/latest/download/MihomoPanel-macOS-arm64.zip)（约 `1.7 MB`，适用 Apple Silicon `macOS 13+`）
- 解压后将 `MihomoPanel.app` 拖进「应用程序」目录；若首次打开提示“无法验证开发者”，在终端执行：
  ```bash
  xattr -cr /Applications/MihomoPanel.app && open /Applications/MihomoPanel.app
  ```

**或在 Apple Silicon macOS 上从源码一键编译安装：**

```bash
cd mac-app
chmod +x build.sh && ./build.sh
pkill -x MihomoPanel 2>/dev/null; rm -rf /Applications/MihomoPanel.app && cp -r build/MihomoPanel.app /Applications/ && open /Applications/MihomoPanel.app
```

> 首次打开后点右上角齿轮可修改面板地址（默认 `http://10.0.0.205:9988`）。

## Windows 托盘客户端（可选，免安装单文件）

仓库内置原生 C# WinForms 轻量系统托盘小工具 `win-app/`（零第三方依赖，基于 Windows 自带 `.NET Framework 4.8`，无需安装任何运行时），与 macOS 版保持同款 `dim` 配色与功能：
- 系统托盘常驻（左键弹出面板、右键快捷切模式 / 打开面板 / 开机自启 / 退出）
- 实时显示连接数 / 上下行速率 / 内存
- 订阅流量条（同步 Web 端排序与每月重置日 / 到期时间）
- 一键切换 `规则模式` / `全局代理` / `全部直连`
- 策略组展开快切节点（按订阅顺序置顶、显示 `[订阅名]` 标签、点击延迟数字单测）
- 支持自由拉伸窗口大小并自动保存

**直接下载运行（推荐）：**

- 下载 [`MihomoPanel-Windows-x64.exe`（Releases 最新版）](https://github.com/marvin-ke/mihomo-panel/releases/latest/download/MihomoPanel-Windows-x64.exe)，双击即可运行。

**或自行编译：**

```bat
cd win-app
build.bat
```

## iOS 客户端（MiniForge 小应用 / Safari PWA）

### 方式 A：Safari 添加到主屏幕（推荐，零安装）

直接在 iPhone **Safari** 打开 `http://<LXC_IP>:9988/`（或你的 HTTPS 反代域名）→ 底部 **分享** → **「添加到主屏幕」**，即可获得无地址栏的全屏 App 体验，完整支持：
- 登录页鉴权（反代公网访问更安全）
- 订阅排序、每月重置日、到期时间与流量进度条
- 策略组切换、测速、连接管理、日志、自定义规则与核心运维

### 方式 B：MiniForge 小应用包（直连 `:9999` + 可选 `:9988` 账号密码）

1. **安装 MiniForge**：在 iPhone App Store 搜索 **`MiniForge`**（开发者：**泽超 林**，Bundle ID：`com.reallinzc.miniforge.app`）并安装。
2. **下载小应用包**：
   - 下载 [`Mihomo-Control-Auth.miniforge`（Releases 最新版）](https://github.com/marvin-ke/mihomo-panel/releases/latest/download/Mihomo-Control-Auth.miniforge)
   - 或直接通过文件链接下载：[`miniforge/Mihomo-Control-Auth.miniforge`](miniforge/Mihomo-Control-Auth.miniforge)
3. **导入到 MiniForge**：
   - 在 iPhone「文件」App 中长按 **`Mihomo-Control-Auth.miniforge`** → **共享** → 选择 **MiniForge**（或在 MiniForge App 内选择从文件导入）。
   - Mac 上也可以直接右键文件 → **隔空投送** → 选 iPhone 并选择用 **MiniForge** 打开。
4. **连接设备**：
   - 打开「**Mihomo 控制台**」→ 点 **「连接设备」**
   - **Mihomo 控制地址**：填 `<LXC_IP>:9999`（例如 `10.0.0.205:9999`）
   - **控制密钥 · Secret**：填你 Mihomo 的 `secret`（未设置留空）
   - **ShellCrash 管理服务**（用于订阅 / 自定义规则）：打开开关，地址留空自动连接 `<LXC_IP>:9988`；如果面板开启了登录密码，填入 **管理服务用户名**（默认 `admin`）和 **管理服务密码**
   - 勾选 **「记住密钥」**（密码会保存在 iOS 钥匙串 `$keychain` 中）→ 点 **「验证并连接」**
   - 首次弹窗询问「本地网络权限」时请选择 **「允许」**。

> **升级提示**：如果之前装过老版本 `app.py` 导致 MiniForge 提示「管理服务不可用」，请在容器中更新到最新 `app.py` 并重启 `mihomo-panel`（已内置 `/api/health`、`/api/subscriptions`、`/api/rules`、`/api/apply` 兼容接口）。

---

## 日常更新与维护

```sh
# 容器内更新面板
cd /root/mihomo-panel && git pull && ./install.sh

# 查看状态 / 重启 / 看日志（Alpine OpenRC）
service mihomo-panel status
service mihomo-panel restart
tail -f /var/log/mihomo-panel.log
```

> 安全提示：如需通过反代访问，请务必设置 `PANEL_PASS` 启用登录验证并配合 HTTPS，切勿将 `9999` API 端口暴露到公网。

## 环境变量（可选）

| 变量名 | 默认值 | 说明 |
| :--- | :--- | :--- |
| `PANEL_HOST` | `0.0.0.0` | 监听地址 |
| `PANEL_PORT` | `9988` | 面板端口 |
| `PANEL_USER` | `admin` | 登录用户名（设置 `PANEL_PASS` 后生效） |
| `PANEL_PASS` | `""` | 登录密码（留空免密；设置后启用 HTTP Basic Auth 全站校验） |
| `MIHOMO_API` | `http://127.0.0.1:9999` | Mihomo 控制 API 地址 |
| `MIHOMO_SECRET` | `""` | Mihomo API `secret` |
| `MIHOMO_CONFIG` | `/etc/ShellCrash/yamls/config.yaml` | Mihomo 配置文件路径 |
| `PANEL_STATE` | `/opt/mihomo-panel/state.json` | 面板状态文件（订阅元数据 / 规则 / hosts / 延迟缓存） |
