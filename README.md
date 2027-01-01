# Mihomo Local Proxy Panel

超轻量的 **Mihomo (Clash.Meta) / ShellCrash** 本地 Web 管理面板，零 Node / Flask 依赖，仅需 **Python 3 + PyYAML**（Alpine Linux 运行内存仅占十几 MB）。

默认采用 **`dim` 深灰蓝主题**（支持一键切换 **暖白浅色主题**），左侧可收起导航栏，兼容保留原有 `zashboard`（`9999/ui/`）与代理端口（`7890`）。

## 界面预览

### 深色主题（默认 `dim`，左侧可收起菜单）
![Mihomo Local Proxy Panel - dim](docs/preview-dim.png)

### 暖白浅色主题（一键切换）
![Mihomo Local Proxy Panel - light](docs/preview.png)

## 功能特性

- **状态与节点（默认首页）**：
  - `规则模式` / `全部代理模式` / `全部直连模式` 一键切换
  - 实时状态栏：活跃连接数、`↓/↑` 实时网速、Mihomo 内存、累计流量
  - 策略组卡片网格：折叠态显示 `可用/总数`、右上角延迟胶囊、真实链路（`A → B → 节点 [订阅名]`）、实时网速与健康分布条（≤12 节点用圆点矩阵，>12 节点用分段进度条）
  - 点击卡片展开整行 4 列节点卡片网格，支持实时搜索、`按延迟排序`、`隐藏超时`、`全部展开/折叠`
  - **点击节点卡片切换节点**；**单独点击右下角延迟数字仅测这一个节点**（不切换当前节点）
  - **持久化保留上次测速结果**（后端 `state.json` + 浏览器 `localStorage`），刷新页面/重启面板立即显示
- **多订阅管理**：
  - 同时合并多个 `proxy-providers` 机场订阅
  - 新增、**编辑（改名 / 改链接 / 自定义自动刷新间隔小时数）**、启用/停用、手动刷新、删除（二次确认）
  - **订阅链接默认隐藏**，仅在「编辑」弹窗内可见，方便截图分享不泄露 token
  - **重载自动快照并恢复策略组手动选择，失败自动回滚旧备份**
- **自定义规则与 `hosts` 映射**：
  - 支持 `DOMAIN` / `DOMAIN-SUFFIX` / `DOMAIN-KEYWORD` / `DOMAIN-WILDCARD` / `IP-CIDR` / `IP-CIDR6` / `SRC-IP-CIDR` / `DST-PORT` / `GEOIP` / `RULE-SET`
  - 保存前严格校验域名/网段/端口格式，防止配置错误导致 Mihomo 启动失败
  - 「自有域名映射」填写内网 IP 后自动写入 `hosts:`（根域名与 `+.根域名`）+ `DIRECT` 规则
  - 支持编辑、置顶、上移、下移、删除
- **实时日志**：独立全屏高度深色终端，支持关键词过滤与一键导出当日日志
- **节点检测**：32 并发高速测速，显示订阅来源徽章与失败分类（`超时` / `503` / `连接失败` / `不可用`）

## 目录结构

```text
.
├── app.py               # Python 3 后端 API + 配置同步/回滚 + 实时流量与日志采集
├── index.html           # 单文件原生 HTML/CSS/JS 前端（含 dim / 暖白双主题）
├── install.sh           # 一键安装脚本（自动适配 Alpine OpenRC 与 Debian/Ubuntu systemd）
├── config.example.yaml  # 脱敏版多订阅 + 完整 .mrs 规则集配置示例
├── docs/                # 界面预览图
└── README.md
```

## 快速安装

> **前置条件**：目标机器或容器里已经运行 **Mihomo (Clash.Meta)** 或 **ShellCrash**，并开启了控制 API（默认 `http://127.0.0.1:9999`）。

### 方式一：直接在目标 Linux / LXC 容器内安装（最简单）

SSH 登录到运行 Mihomo 的机器或容器后执行：

```sh
git clone https://github.com/marvin-ke/mihomo.git
cd mihomo
chmod +x install.sh && ./install.sh
```

脚本会自动安装 `python3` 与 `py3-yaml`，复制文件到 `/opt/mihomo-panel/`，并注册开机自启服务（Alpine 使用 `OpenRC`，Debian/Ubuntu 使用 `systemd`）。

### 方式二：在 PVE 宿主机中通过 `pct push` 部署到 LXC 容器

如果目标容器无法直接访问 GitHub，可以先克隆到自己电脑，再上传到 PVE 宿主机并推入容器。

> 以下 `<PVE_IP>` 替换为你的 PVE 宿主机 IP，`<CT_ID>` 替换为你的 LXC 容器 ID（例如 `105`、`205` 等）。

**1. 上传文件到 PVE 宿主机（二选一）：**

- **macOS / Linux 终端**：
  ```bash
  git clone https://github.com/marvin-ke/mihomo.git
  scp mihomo/app.py mihomo/index.html root@<PVE_IP>:/tmp/
  ```

- **Windows（PowerShell）**：
  ```powershell
  git clone https://github.com/marvin-ke/mihomo.git
  scp .\mihomo\app.py .\mihomo\index.html root@<PVE_IP>:/tmp/
  ```

**2. SSH 登录 PVE 宿主机，推入目标 LXC 容器并安装：**

```bash
CT_ID=<CT_ID>
pct exec "$CT_ID" -- sh -c 'apk add -q python3 py3-yaml && mkdir -p /opt/mihomo-panel'
pct push "$CT_ID" /tmp/app.py /opt/mihomo-panel/app.py
pct push "$CT_ID" /tmp/index.html /opt/mihomo-panel/index.html
pct exec "$CT_ID" -- sh -c '
cat > /etc/init.d/mihomo-panel <<'\''EOF'\''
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
chmod +x /etc/init.d/mihomo-panel /opt/mihomo-panel/app.py
rc-update add mihomo-panel default
service mihomo-panel restart
service mihomo-panel status
'
rm -f /tmp/app.py /tmp/index.html
```

### 访问地址

安装完成后打开浏览器：
- **本面板**：`http://<目标IP>:9988/`
- **zashboard（如已安装）**：`http://<目标IP>:9999/ui/`
- **HTTP / HTTPS / SOCKS5 混合代理**：`http://<目标IP>:7890`

## 使用完整规则模板（可选）

仓库附带了脱敏的 [config.example.yaml](config.example.yaml)，内置：
- `手动选择` / `节点选择` / `自动优选` / `故障转移` + 5 个地区自动优选组（港/台/日/新/美）
- `AI服务`（OpenAI / Claude / Gemini）、`YouTube`、`Netflix`、`Telegram`、`TikTok`、`PayPal`、`GitHub`、`游戏平台`、`Apple`、`Microsoft`、`广告拦截`
- 18 个 `MetaCubeX` 官方 `.mrs` 二进制规则集（每日自动更新）
- 已开启 `unified-delay: true` 与 `tcp-concurrent: true`

使用方法：将 `config.example.yaml` 中的 `url: "https://example.com/sub1"` 替换为你自己的订阅链接，覆盖到 Mihomo 配置路径（如 `/etc/ShellCrash/yamls/config.yaml`）后重启核心即可。之后在面板「订阅管理」中新增的订阅会自动合并并沿用该套规则。

## 更新面板

只需替换 `app.py` 和 `index.html`（若只改了前端 `index.html` 无需重启服务）：

```sh
# 方式一：容器内 git 更新
cd mihomo && git pull && ./install.sh

# 方式二：PVE 宿主机更新（将 <CT_ID> 替换为容器 ID）
pct push <CT_ID> /tmp/app.py /opt/mihomo-panel/app.py
pct push <CT_ID> /tmp/index.html /opt/mihomo-panel/index.html
pct exec <CT_ID> -- service mihomo-panel restart
```

## 环境变量（可选）

可通过修改 `/etc/init.d/mihomo-panel` 或 systemd unit 文件覆盖默认参数：

| 变量名 | 默认值 | 说明 |
| :--- | :--- | :--- |
| `PANEL_HOST` | `0.0.0.0` | 监听地址 |
| `PANEL_PORT` | `9988` | 面板端口 |
| `MIHOMO_API` | `http://127.0.0.1:9999` | Mihomo 控制 API 地址 |
| `MIHOMO_SECRET` | `""` | Mihomo API `secret` |
| `MIHOMO_CONFIG` | `/etc/ShellCrash/yamls/config.yaml` | Mihomo 配置文件路径 |
| `PANEL_STATE` | `/opt/mihomo-panel/state.json` | 面板状态文件（停用订阅 / 自定义规则 / hosts / 延迟缓存） |

## 常用维护命令

```sh
# Alpine Linux (OpenRC)
service mihomo-panel status
service mihomo-panel restart
tail -f /var/log/mihomo-panel.log

# Debian / Ubuntu (systemd)
systemctl status mihomo-panel
systemctl restart mihomo-panel
journalctl -u mihomo-panel -f
```

## 常见问题

1. **延迟数字比 Clash Verge 高一倍？**
   在 Mihomo 配置中加上 `unified-delay: true` 与 `tcp-concurrent: true` 并重载配置即可去掉首次 TLS 握手耗时，使延迟显示与 Clash Verge 对齐。
2. **其他局域网设备连不上 `7890` 代理？**
   确认 Mihomo 配置中 `allow-lan: true` 且 `bind-address: "*"`。
3. **修改订阅或规则后节点选择会不会重置？**
   不会。面板在重载前会自动快照所有策略组当前选中的节点并在重载后恢复；若新配置校验失败会自动回滚到上一份可用备份。
4. **安全提示**
   本面板面向可信局域网使用（无登录鉴权），请勿直接暴露到公网。
