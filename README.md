# Mihomo Local Proxy Panel

超轻量的 **Mihomo (Clash.Meta) / ShellCrash** 本地 Web 管理面板，零 Node/Flask 依赖，仅需 **Python 3 + PyYAML**（Alpine Linux 内存仅占十几 MB）。

暖白青绿主题（`#fbfbf7` / `#166153`），兼容保留原有 `zashboard`（`9999/ui/`）与代理端口（`7890`）。

## 界面预览

### 深色主题（默认 `dim`，左侧可收起菜单）
![Mihomo Local Proxy Panel - dim](docs/preview-dim.png)

### 暖白浅色主题（一键切换）
![Mihomo Local Proxy Panel - light](docs/preview.png)

## 功能特性

- **运行状态**：`规则模式` / `全部代理模式` / `全部直连模式` 一键切换
- **节点切换（可展开卡片网格）**：
  - 折叠状态展示策略组、`可用/总数`、右上角延迟胶囊、真实链路（`A → B → 节点 [订阅名]`）及红/黄/绿/灰健康分布条
  - 点击卡片展开整行 4 列节点卡片网格，支持实时搜索过滤（节点名 / 订阅名）
  - **点击节点卡片切换节点**；**单独点击右下角延迟数字仅测这一个节点**（不切换当前节点）
- **多订阅管理**：
  - 同时合并多个 `proxy-providers` 机场订阅
  - 新增、**编辑（改名/改链接/自动刷新）**、启用/停用、手动刷新、删除（二次确认）
  - **重载自动快照并恢复策略组手动选择，失败自动回滚旧备份**
- **自定义规则与 `hosts` 映射**：
  - 支持 `DOMAIN` / `DOMAIN-SUFFIX` / `DOMAIN-KEYWORD` / `DOMAIN-WILDCARD` / `IP-CIDR` / `IP-CIDR6` / `SRC-IP-CIDR` / `DST-PORT` / `GEOIP` / `RULE-SET`
  - 严格格式校验，防止填错逗号/网段搞挂 Mihomo
  - 「自有域名映射」填写内网 IP 后自动写入 `hosts:`（根域名与 `+.根域名`）+ `DIRECT`
  - 支持编辑、置顶、上下移、删除
- **实时日志**：深色等宽终端流、关键词过滤、一键导出当日日志
- **节点检测**：折叠式列表，限制 8 并发测速，带订阅徽章与失败分类（`超时` / `503` / `连接失败` / `不可用`）

## 目录结构

```
.
├── app.py        # Python 3 后端 API + 配置同步/回滚 + 实时日志缓冲
├── index.html    # 单文件原生 HTML/CSS/JS 前端
├── install.sh    # 一键安装脚本（支持 Alpine OpenRC 与 Debian/Ubuntu systemd）
└── README.md
```

## 快速安装

### 方式一：在目标容器 / 主机内一键安装
```sh
git clone https://github.com/marvin-ke/mihomo.git
cd mihomo
chmod +x install.sh && ./install.sh
```

### 方式二：PVE LXC 宿主机推入安装（如 CT 205）
```bash
pct exec 205 -- sh -c 'apk add -q python3 py3-yaml && mkdir -p /opt/mihomo-panel'
pct push 205 app.py /opt/mihomo-panel/app.py
pct push 205 index.html /opt/mihomo-panel/index.html
pct exec 205 -- sh -c 'chmod +x /opt/mihomo-panel/app.py && service mihomo-panel restart'
```

安装完成后访问：
- **本面板**：`http://<IP>:9988/`
- **zashboard（如已安装）**：`http://<IP>:9999/ui/`
- **HTTP / SOCKS5 代理端口**：`http://<IP>:7890`

## 环境变量（可选）

| 变量名 | 默认值 | 说明 |
| :--- | :--- | :--- |
| `PANEL_HOST` | `0.0.0.0` | 监听地址 |
| `PANEL_PORT` | `9988` | 面板端口 |
| `MIHOMO_API` | `http://127.0.0.1:9999` | Mihomo 控制 API 地址 |
| `MIHOMO_SECRET` | `""` | Mihomo API `secret` |
| `MIHOMO_CONFIG` | `/etc/ShellCrash/yamls/config.yaml` | Mihomo 配置文件路径 |
| `PANEL_STATE` | `/opt/mihomo-panel/state.json` | 面板状态文件（停用订阅/自定义规则/hosts 记录） |

## 常用维护命令

```sh
# Alpine (OpenRC)
service mihomo-panel status
service mihomo-panel restart
tail -f /var/log/mihomo-panel.log

# Debian / Ubuntu (systemd)
systemctl status mihomo-panel
systemctl restart mihomo-panel
journalctl -u mihomo-panel -f
```

## 推荐 Mihomo 配置项（与 Clash Verge 延迟对齐）

```yaml
unified-delay: true
tcp-concurrent: true
allow-lan: true
bind-address: "*"
mixed-port: 7890
```

> 开启 `unified-delay: true` 可去除首次 TLS 握手耗时，使延迟显示与 Clash Verge 一致。
