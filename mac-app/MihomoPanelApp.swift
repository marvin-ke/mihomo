import SwiftUI
import AppKit

// MARK: - Models

struct SubscriptionInfo: Decodable, Equatable {
    let upload: Double?
    let download: Double?
    let used: Double?
    let total: Double?
    let remain: Double?
    let expire: Double?
}

struct ProviderInfo: Decodable, Identifiable, Equatable {
    var id: String { name }
    let name: String
    let enabled: Bool?
    let reset_day: Int?
    let node_count: Int?
    let status: String?
    let subscription_info: SubscriptionInfo?
}

struct PanelState: Decodable {
    let ok: Bool?
    let online: Bool
    let mode: String
    let mixed_port: Int?
    let delay_cache: [String: Int]?
    let node_provider_map: [String: String]?
    let providers: [ProviderInfo]?
    let groups: [ProxyGroup]
    let nodes: [ProxyNode]?
}

struct ProxyGroup: Decodable, Identifiable, Equatable {
    var id: String { name }
    let name: String
    let type: String
    let now: String
    let chain: [String]?
    let all: [String]
    let delay: Int?

    var chainDisplay: String {
        if let c = chain, !c.isEmpty {
            return c.joined(separator: " → ")
        }
        return now
    }
}

struct ProxyNode: Decodable, Identifiable, Equatable {
    var id: String { name }
    let name: String
    let type: String?
    let provider: String?
    let delay: Int?
}

struct LiveStats: Decodable {
    let ok: Bool?
    let up: Double
    let down: Double
    let mem: Double
    let connections: Int
    let download_total: Double?
    let upload_total: Double?
    let group_rates: [String: Double]?
}

// MARK: - Store

@MainActor
final class MihomoStore: ObservableObject {
    @Published var panelURLString: String {
        didSet {
            UserDefaults.standard.set(panelURLString, forKey: "panelURL")
        }
    }
    @Published var panelUser: String {
        didSet {
            UserDefaults.standard.set(panelUser, forKey: "panelUser")
        }
    }
    @Published var panelPass: String {
        didSet {
            UserDefaults.standard.set(panelPass, forKey: "panelPass")
        }
    }
    @Published var online = false
    @Published var mode = "rule"
    @Published var groups: [ProxyGroup] = []
    @Published var providers: [ProviderInfo] = []
    @Published var nodeProviderMap: [String: String] = [:]
    @Published var nodeMap: [String: ProxyNode] = [:]
    @Published var delayCache: [String: Int] = [:]
    @Published var stats = LiveStats(
        ok: true, up: 0, down: 0, mem: 0, connections: 0,
        download_total: 0, upload_total: 0, group_rates: nil
    )
    @Published var expandedGroup: String?
    @Published var testingGroup: String?
    @Published var testingNode: String?
    @Published var searchText = ""
    @Published var statusMessage: String?
    @Published var showSettings = false
    @Published var panelWidth: Double {
        didSet {
            UserDefaults.standard.set(panelWidth, forKey: "panelWidth")
        }
    }
    @Published var panelListHeight: Double {
        didSet {
            UserDefaults.standard.set(panelListHeight, forKey: "panelListHeight")
        }
    }
    @Published var showSpeedInMenuBar: Bool {
        didSet {
            UserDefaults.standard.set(showSpeedInMenuBar, forKey: "showSpeedInMenuBar")
        }
    }

    private var statsTimer: Timer?
    private var stateTimer: Timer?
    private let session: URLSession

    init() {
        let saved = UserDefaults.standard.string(forKey: "panelURL") ?? "http://10.0.0.205:9988"
        self.panelURLString = saved
        self.panelUser = UserDefaults.standard.string(forKey: "panelUser") ?? "admin"
        self.panelPass = UserDefaults.standard.string(forKey: "panelPass") ?? ""
        let savedW = UserDefaults.standard.double(forKey: "panelWidth")
        self.panelWidth = savedW >= 360 ? min(760, savedW) : 430
        let savedH = UserDefaults.standard.double(forKey: "panelListHeight")
        self.panelListHeight = savedH >= 260 ? min(860, savedH) : 460
        self.showSpeedInMenuBar = UserDefaults.standard.object(forKey: "showSpeedInMenuBar") as? Bool ?? true

        let cfg = URLSessionConfiguration.ephemeral
        cfg.timeoutIntervalForRequest = 6
        cfg.timeoutIntervalForResource = 10
        self.session = URLSession(configuration: cfg)

        startPolling()
        Task {
            await fetchState()
            await fetchStats()
        }
    }

    var baseURL: String {
        var s = panelURLString.trimmingCharacters(in: .whitespacesAndNewlines)
        while s.hasSuffix("/") { s.removeLast() }
        if !s.hasPrefix("http://") && !s.hasPrefix("https://") {
            s = "http://" + s
        }
        return s
    }

    var zashboardURL: URL? {
        guard let url = URL(string: baseURL), let host = url.host else { return nil }
        return URL(string: "http://\(host):9999/ui/")
    }

    var panelURL: URL? {
        URL(string: baseURL)
    }

    var menuBarSpeedText: String {
        guard online else { return "离线" }
        if showSpeedInMenuBar {
            return formatCompactRate(stats.down)
        }
        return modeLabel(mode)
    }

    var sortedGroups: [ProxyGroup] {
        let priority = ["手动选择", "节点选择", "自动优选", "故障转移", "漏网之鱼", "AI服务", "YouTube", "Netflix", "Telegram", "GitHub"]
        let filtered = groups.filter { g in
            if g.name == "GLOBAL" && mode != "global" { return false }
            if searchText.isEmpty { return true }
            let q = searchText.lowercased()
            if g.name.lowercased().contains(q) { return true }
            return g.all.contains { $0.lowercased().contains(q) }
        }
        return filtered.sorted { a, b in
            let ia = priority.firstIndex(of: a.name) ?? 999
            let ib = priority.firstIndex(of: b.name) ?? 999
            if ia != ib { return ia < ib }
            return a.name.localizedStandardCompare(b.name) == .orderedAscending
        }
    }

    func startPolling() {
        statsTimer?.invalidate()
        stateTimer?.invalidate()

        statsTimer = Timer.scheduledTimer(withTimeInterval: 2.0, repeats: true) { [weak self] _ in
            guard let self else { return }
            Task { await self.fetchStats() }
        }
        stateTimer = Timer.scheduledTimer(withTimeInterval: 10.0, repeats: true) { [weak self] _ in
            guard let self else { return }
            Task { await self.fetchState() }
        }
    }

    func refreshAll() async {
        statusMessage = nil
        await fetchState()
        await fetchStats()
    }

    private func makeRequest(url: URL, method: String = "GET", timeout: TimeInterval = 8) -> URLRequest {
        var req = URLRequest(url: url)
        req.httpMethod = method
        req.timeoutInterval = timeout
        if !panelPass.isEmpty {
            let user = panelUser.trimmingCharacters(in: .whitespacesAndNewlines)
            let cred = "\(user.isEmpty ? "admin" : user):\(panelPass)"
            if let data = cred.data(using: .utf8) {
                req.setValue("Basic \(data.base64EncodedString())", forHTTPHeaderField: "Authorization")
            }
        }
        return req
    }

    func fetchState() async {
        guard let url = URL(string: "\(baseURL)/api/state") else {
            online = false
            return
        }
        do {
            let req = makeRequest(url: url)
            let (data, resp) = try await session.data(for: req)
            let code = (resp as? HTTPURLResponse)?.statusCode ?? 0
            if code == 401 {
                online = false
                statusMessage = "需要登录密码，请点右上角齿轮填写"
                showSettings = true
                return
            }
            guard code == 200 else {
                online = false
                return
            }
            let decoded = try JSONDecoder().decode(PanelState.self, from: data)
            self.online = decoded.online
            self.mode = decoded.mode
            self.groups = decoded.groups
            var map: [String: ProxyNode] = [:]
            for n in decoded.nodes ?? [] {
                map[n.name] = n
            }
            self.nodeMap = map
            self.providers = decoded.providers ?? []
            self.nodeProviderMap = decoded.node_provider_map ?? [:]
            self.delayCache = decoded.delay_cache ?? [:]
        } catch {
            self.online = false
            self.statusMessage = "状态解析失败：\(error.localizedDescription)"
        }
    }

    func fetchStats() async {
        guard let url = URL(string: "\(baseURL)/api/stats") else { return }
        do {
            let req = makeRequest(url: url)
            let (data, resp) = try await session.data(for: req)
            guard (resp as? HTTPURLResponse)?.statusCode == 200 else { return }
            let decoded = try JSONDecoder().decode(LiveStats.self, from: data)
            self.stats = decoded
        } catch {
            // Keep last stats silently
        }
    }

    func setMode(_ newMode: String) async {
        guard let url = URL(string: "\(baseURL)/api/mode") else { return }
        let old = mode
        mode = newMode
        do {
            var req = makeRequest(url: url, method: "POST")
            req.setValue("application/json", forHTTPHeaderField: "Content-Type")
            req.httpBody = try JSONEncoder().encode(["mode": newMode])
            let (_, resp) = try await session.data(for: req)
            if (resp as? HTTPURLResponse)?.statusCode != 200 {
                mode = old
                statusMessage = "切换模式失败"
            } else {
                statusMessage = "已切换为\(modeLabel(newMode))模式"
                await fetchState()
            }
        } catch {
            mode = old
            statusMessage = "连接面板失败"
        }
    }

    func selectNode(group: String, target: String) async {
        guard let url = URL(string: "\(baseURL)/api/proxy") else { return }
        do {
            var req = makeRequest(url: url, method: "POST")
            req.setValue("application/json", forHTTPHeaderField: "Content-Type")
            req.httpBody = try JSONEncoder().encode(["group": group, "target": target])
            let (_, resp) = try await session.data(for: req)
            if (resp as? HTTPURLResponse)?.statusCode == 200 {
                statusMessage = "\(group) → \(target)"
                await fetchState()
            } else {
                statusMessage = "切换节点失败"
            }
        } catch {
            statusMessage = "连接面板失败"
        }
    }

    func testGroupDelay(_ group: String) async {
        guard let url = URL(string: "\(baseURL)/api/group/delay") else { return }
        testingGroup = group
        defer { testingGroup = nil }
        do {
            var req = makeRequest(url: url, method: "POST", timeout: 12)
            req.setValue("application/json", forHTTPHeaderField: "Content-Type")
            req.httpBody = try JSONEncoder().encode(["group": group])
            let (_, resp) = try await session.data(for: req)
            if (resp as? HTTPURLResponse)?.statusCode == 200 {
                await fetchState()
            }
        } catch {
            statusMessage = "测速超时"
        }
    }

    func testNodeDelay(_ name: String) async {
        guard let url = URL(string: "\(baseURL)/api/node/delay") else { return }
        testingNode = name
        defer { testingNode = nil }
        do {
            var req = makeRequest(url: url, method: "POST", timeout: 6)
            req.setValue("application/json", forHTTPHeaderField: "Content-Type")
            req.httpBody = try JSONEncoder().encode(["name": name])
            let (_, resp) = try await session.data(for: req)
            if (resp as? HTTPURLResponse)?.statusCode == 200 {
                await fetchState()
            }
        } catch {
            statusMessage = "单节点测速失败"
        }
    }

    func delayForItem(_ name: String) -> Int? {
        if let n = nodeMap[name], let d = n.delay, d != 0 { return d }
        if let d = delayCache[name], d != 0 { return d }
        if let g = groups.first(where: { $0.name == name }), let d = g.delay, d != 0 { return d }
        return nil
    }

    func activeLeaf(for group: ProxyGroup) -> String {
        if let c = group.chain, let last = c.last, !last.isEmpty {
            return last
        }
        return group.now
    }

    func effectiveDelay(for group: ProxyGroup) -> Int? {
        let leaf = activeLeaf(for: group)
        if let d = delayForItem(leaf) { return d }
        if let d = delayForItem(group.now) { return d }
        if let d = group.delay, d != 0 { return d }
        if let d = delayCache[group.name], d != 0 { return d }
        return nil
    }
}

// MARK: - Formatting Helpers

func modeLabel(_ mode: String) -> String {
    switch mode {
    case "rule": return "规则"
    case "global": return "全局"
    case "direct": return "直连"
    default: return mode
    }
}

func formatRate(_ bps: Double) -> String {
    if bps < 1024 { return "\(Int(bps)) B/s" }
    if bps < 1024 * 1024 { return String(format: "%.1f KB/s", bps / 1024) }
    return String(format: "%.2f MB/s", bps / (1024 * 1024))
}

func formatCompactRate(_ bps: Double) -> String {
    if bps < 1024 { return "0K" }
    if bps < 1024 * 1024 { return String(format: "%.0fK", bps / 1024) }
    return String(format: "%.1fM", bps / (1024 * 1024))
}

func formatBytesGB(_ bytes: Double) -> String {
    let gb = bytes / (1024 * 1024 * 1024)
    if gb >= 1000 { return String(format: "%.2f TB", gb / 1024) }
    if gb >= 10 { return String(format: "%.1f GB", gb) }
    return String(format: "%.2f GB", gb)
}

func formatExpireDate(_ ts: Double?) -> String? {
    guard let ts = ts, ts > 0 else { return nil }
    let df = DateFormatter()
    df.dateFormat = "yyyy-MM-dd"
    return df.string(from: Date(timeIntervalSince1970: ts))
}

func formatMemory(_ bytes: Double) -> String {
    let mb = bytes / (1024 * 1024)
    return String(format: "%.1f MB", mb)
}

func delayColor(_ delay: Int?) -> Color {
    guard let d = delay else { return .secondary }
    if d <= 0 { return .red }
    if d < 250 { return Color(red: 0.62, green: 0.91, blue: 0.55) } // dim green
    if d < 500 { return .orange }
    return .red
}

func delayText(_ delay: Int?) -> String {
    guard let d = delay else { return "--" }
    if d <= 0 { return "超时" }
    return "\(d)"
}

// MARK: - Views

struct MenuContentView: View {
    @ObservedObject var store: MihomoStore
    @State private var draftURL = ""
    @State private var draftUser = "admin"
    @State private var draftPass = ""
    @State private var dragStartSize: CGSize?

    var body: some View {
        VStack(spacing: 0) {
            headerSection
            Divider().opacity(0.4)

            if store.showSettings {
                settingsSection
                Divider().opacity(0.4)
            }

            statsBar
            Divider().opacity(0.4)

            if !providersWithQuota.isEmpty {
                providersQuotaSection
                Divider().opacity(0.4)
            }

            modeSelector
            Divider().opacity(0.4)

            groupListSection
            Divider().opacity(0.4)

            footerSection
        }
        .frame(width: store.panelWidth)
        .background(Color(red: 0.16, green: 0.19, blue: 0.24)) // zashboard dim
        .foregroundColor(Color(white: 0.93))
        .onAppear {
            draftURL = store.panelURLString
            draftUser = store.panelUser
            draftPass = store.panelPass
            Task { await store.refreshAll() }
        }
    }

    private var headerSection: some View {
        HStack(spacing: 10) {
            Circle()
                .fill(store.online ? Color(red: 0.62, green: 0.91, blue: 0.55) : Color.red)
                .frame(width: 9, height: 9)
                .shadow(color: store.online ? Color(red: 0.62, green: 0.91, blue: 0.55).opacity(0.7) : .clear, radius: 4)

            VStack(alignment: .leading, spacing: 1) {
                Text("Mihomo Panel")
                    .font(.system(size: 13.5, weight: .semibold))
                Text(store.online ? "\(store.baseURL.replacingOccurrences(of: "http://", with: "")) · \(modeLabel(store.mode))模式" : "无法连接面板")
                    .font(.system(size: 10.5))
                    .foregroundColor(.secondary)
                    .lineLimit(1)
            }

            Spacer()

            Button {
                Task { await store.refreshAll() }
            } label: {
                Image(systemName: "arrow.clockwise")
                    .font(.system(size: 12, weight: .medium))
            }
            .buttonStyle(.plain)
            .help("刷新状态")

            Button {
                draftURL = store.panelURLString
                draftUser = store.panelUser
                draftPass = store.panelPass
                withAnimation(.easeInOut(duration: 0.15)) {
                    store.showSettings.toggle()
                }
            } label: {
                Image(systemName: store.showSettings ? "gearshape.fill" : "gearshape")
                    .font(.system(size: 12, weight: .medium))
            }
            .buttonStyle(.plain)
            .help("设置")
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 10)
    }

    private var settingsSection: some View {
        VStack(alignment: .leading, spacing: 8) {
            Text("面板地址")
                .font(.system(size: 11, weight: .medium))
                .foregroundColor(.secondary)
            HStack(spacing: 6) {
                TextField("http://10.0.0.205:9988", text: $draftURL)
                    .textFieldStyle(.roundedBorder)
                    .font(.system(size: 12))
                Button {
                    store.panelURLString = draftURL
                    store.panelUser = draftUser
                    store.panelPass = draftPass
                    store.showSettings = false
                    Task { await store.refreshAll() }
                } label: {
                    Text("保存")
                        .font(.system(size: 11.5, weight: .semibold))
                        .foregroundColor(Color(red: 0.12, green: 0.16, blue: 0.14))
                        .padding(.horizontal, 10)
                        .padding(.vertical, 4)
                        .background(RoundedRectangle(cornerRadius: 6).fill(Color(red: 0.62, green: 0.91, blue: 0.55)))
                }
                .buttonStyle(.plain)
            }
            HStack(spacing: 6) {
                TextField("用户名 (默认 admin)", text: $draftUser)
                    .textFieldStyle(.roundedBorder)
                    .font(.system(size: 12))
                    .frame(width: 124)
                SecureField("登录密码 (未设置留空)", text: $draftPass)
                    .textFieldStyle(.roundedBorder)
                    .font(.system(size: 12))
            }
            Toggle("菜单栏显示实时下行速度", isOn: $store.showSpeedInMenuBar)
                .font(.system(size: 11.5))
                .toggleStyle(.switch)
                .controlSize(.mini)
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 10)
        .background(Color.black.opacity(0.16))
    }

    private var statsBar: some View {
        HStack(spacing: 0) {
            statCell(title: "连接", value: "\(store.stats.connections)")
            statCell(title: "下行", value: formatRate(store.stats.down), accent: true)
            statCell(title: "上行", value: formatRate(store.stats.up))
            statCell(title: "内存", value: formatMemory(store.stats.mem))
        }
        .padding(.vertical, 8)
        .background(Color.black.opacity(0.12))
    }

    private var providersWithQuota: [ProviderInfo] {
        store.providers.filter { p in
            guard p.enabled != false else { return false }
            guard let sub = p.subscription_info else { return false }
            return (sub.total ?? 0) > 0
        }
    }

    private var providersQuotaSection: some View {
        VStack(spacing: 10) {
            ForEach(providersWithQuota) { p in
                let sub = p.subscription_info!
                let total = max(1, sub.total ?? 0)
                let remain = max(0, sub.remain ?? (total - (sub.used ?? 0)))
                let ratio = min(1.0, max(0.0, remain / total))
                let barColor: Color = ratio > 0.35
                    ? Color(red: 0.62, green: 0.91, blue: 0.55)
                    : (ratio > 0.15 ? .orange : .red)

                VStack(spacing: 6) {
                    HStack(spacing: 6) {
                        Text(p.name)
                            .font(.system(size: 11, weight: .semibold))
                            .lineLimit(1)
                        if let rd = p.reset_day, rd >= 1 && rd <= 31 {
                            Text("每月\(rd)日重置")
                                .font(.system(size: 9.5, design: .monospaced))
                                .foregroundColor(.secondary)
                        } else if let exp = formatExpireDate(sub.expire) {
                            Text("到期 \(exp)")
                                .font(.system(size: 9.5, design: .monospaced))
                                .foregroundColor(.secondary)
                        }
                        Spacer()
                        Text("剩 \(formatBytesGB(remain))")
                            .font(.system(size: 10.5, weight: .semibold, design: .monospaced))
                            .foregroundColor(barColor)
                        Text("/ \(formatBytesGB(total))")
                            .font(.system(size: 10, design: .monospaced))
                            .foregroundColor(.secondary)
                    }
                    GeometryReader { geo in
                        ZStack(alignment: .leading) {
                            RoundedRectangle(cornerRadius: 2.5)
                                .fill(Color.white.opacity(0.09))
                            RoundedRectangle(cornerRadius: 2.5)
                                .fill(barColor)
                                .frame(width: geo.size.width * ratio)
                        }
                    }
                    .frame(height: 4.5)
                }
            }
        }
        .padding(.horizontal, 14)
        .padding(.vertical, 10)
        .background(Color.black.opacity(0.10))
    }

    private func statCell(title: String, value: String, accent: Bool = false) -> some View {
        VStack(spacing: 2) {
            Text(title)
                .font(.system(size: 9.5))
                .foregroundColor(.secondary)
            Text(value)
                .font(.system(size: 11, weight: .semibold, design: .monospaced))
                .foregroundColor(accent ? Color(red: 0.62, green: 0.91, blue: 0.55) : Color(white: 0.92))
                .lineLimit(1)
                .minimumScaleFactor(0.8)
        }
        .frame(maxWidth: .infinity)
    }

    private var modeSelector: some View {
        HStack(spacing: 6) {
            modeButton(title: "规则模式", value: "rule", icon: "point.topleft.down.curvedto.point.bottomright.up")
            modeButton(title: "全局代理", value: "global", icon: "globe")
            modeButton(title: "全部直连", value: "direct", icon: "arrow.right.circle")
        }
        .padding(.horizontal, 12)
        .padding(.vertical, 9)
    }

    private func modeButton(title: String, value: String, icon: String) -> some View {
        let active = store.mode == value
        return Button {
            Task { await store.setMode(value) }
        } label: {
            HStack(spacing: 4) {
                Image(systemName: icon)
                    .font(.system(size: 10.5))
                Text(title)
                    .font(.system(size: 11.5, weight: active ? .semibold : .medium))
            }
            .frame(maxWidth: .infinity)
            .padding(.vertical, 6)
            .background(
                RoundedRectangle(cornerRadius: 7)
                    .fill(active ? Color(red: 0.62, green: 0.91, blue: 0.55) : Color.white.opacity(0.06))
            )
            .foregroundColor(active ? Color(red: 0.12, green: 0.16, blue: 0.14) : Color(white: 0.88))
        }
        .buttonStyle(.plain)
    }

    private var groupListSection: some View {
        VStack(spacing: 6) {
            HStack(spacing: 6) {
                Image(systemName: "magnifyingglass")
                    .font(.system(size: 11))
                    .foregroundColor(.secondary)
                TextField("搜索策略组或节点…", text: $store.searchText)
                    .textFieldStyle(.plain)
                    .font(.system(size: 11.5))
                if !store.searchText.isEmpty {
                    Button {
                        store.searchText = ""
                    } label: {
                        Image(systemName: "xmark.circle.fill")
                            .font(.system(size: 11))
                            .foregroundColor(.secondary)
                    }
                    .buttonStyle(.plain)
                }
            }
            .padding(.horizontal, 9)
            .padding(.vertical, 5)
            .background(RoundedRectangle(cornerRadius: 7).fill(Color.black.opacity(0.22)))
            .padding(.horizontal, 12)
            .padding(.top, 8)

            ScrollView {
                LazyVStack(spacing: 6) {
                    if store.sortedGroups.isEmpty {
                        Text(store.online ? "暂无匹配的策略组" : "等待连接到 \(store.baseURL)")
                            .font(.system(size: 11.5))
                            .foregroundColor(.secondary)
                            .padding(.vertical, 24)
                    } else {
                        ForEach(store.sortedGroups) { group in
                            groupCard(group)
                        }
                    }
                }
                .padding(.horizontal, 12)
                .padding(.bottom, 10)
            }
            .frame(height: store.panelListHeight)
        }
    }

    private func groupCard(_ group: ProxyGroup) -> some View {
        let isExpanded = store.expandedGroup == group.name
        let rate = store.stats.group_rates?[group.name] ?? 0
        return VStack(spacing: 0) {
            HStack(spacing: 8) {
                Image(systemName: isExpanded ? "chevron.down" : "chevron.right")
                    .font(.system(size: 10, weight: .semibold))
                    .foregroundColor(.secondary)
                    .frame(width: 12)

                VStack(alignment: .leading, spacing: 2) {
                    HStack(spacing: 6) {
                        Text(group.name)
                            .font(.system(size: 12.5, weight: .semibold))
                        Text("\(group.all.count)")
                            .font(.system(size: 9.5, design: .monospaced))
                            .foregroundColor(.secondary)
                            .padding(.horizontal, 4)
                            .padding(.vertical, 1)
                            .background(RoundedRectangle(cornerRadius: 4).fill(Color.white.opacity(0.07)))
                    }
                    Text(group.chainDisplay)
                        .font(.system(size: 10.5))
                        .foregroundColor(.secondary)
                        .lineLimit(1)
                }

                Spacer()

                if rate > 100 {
                    Text(formatRate(rate))
                        .font(.system(size: 10, design: .monospaced))
                        .foregroundColor(Color(red: 0.62, green: 0.91, blue: 0.55))
                }

                Button {
                    let leaf = store.activeLeaf(for: group)
                    Task { await store.testNodeDelay(leaf) }
                } label: {
                    let leaf = store.activeLeaf(for: group)
                    let d = store.effectiveDelay(for: group)
                    if store.testingNode == leaf || store.testingGroup == group.name {
                        ProgressView()
                            .controlSize(.mini)
                            .frame(width: 34)
                    } else {
                        Text(delayText(d))
                            .font(.system(size: 10.5, weight: .semibold, design: .monospaced))
                            .foregroundColor(delayColor(d))
                            .frame(minWidth: 34)
                            .padding(.horizontal, 6)
                            .padding(.vertical, 2)
                            .background(RoundedRectangle(cornerRadius: 5).fill(Color.black.opacity(0.25)))
                    }
                }
                .buttonStyle(.plain)
                .help("测速当前节点")
            }
            .padding(.horizontal, 10)
            .padding(.vertical, 8)
            .contentShape(Rectangle())
            .onTapGesture {
                withAnimation(.easeInOut(duration: 0.14)) {
                    store.expandedGroup = isExpanded ? nil : group.name
                }
            }

            if isExpanded {
                Divider().opacity(0.25)
                let providerOrder: [String: Int] = Dictionary(
                    uniqueKeysWithValues: store.providers.enumerated().map { ($1.name, $0) }
                )
                let nodes = group.all.filter { n in
                    if store.searchText.isEmpty { return true }
                    let q = store.searchText.lowercased()
                    let prov = (store.nodeProviderMap[n] ?? store.nodeMap[n]?.provider ?? "").lowercased()
                    return n.lowercased().contains(q)
                        || prov.contains(q)
                        || group.name.lowercased().contains(q)
                }.enumerated().sorted { lhs, rhs in
                    let pL = store.nodeProviderMap[lhs.element] ?? store.nodeMap[lhs.element]?.provider ?? ""
                    let pR = store.nodeProviderMap[rhs.element] ?? store.nodeMap[rhs.element]?.provider ?? ""
                    let rL = providerOrder[pL] ?? 9999
                    let rR = providerOrder[pR] ?? 9999
                    if rL != rR { return rL < rR }
                    return lhs.offset < rhs.offset
                }.map { $0.element }
                VStack(spacing: 3) {
                    ForEach(nodes, id: \.self) { name in
                        let selected = name == group.now
                        let d = store.delayForItem(name)
                        let provName = store.nodeProviderMap[name] ?? store.nodeMap[name]?.provider ?? ""
                        HStack(spacing: 6) {
                            Image(systemName: selected ? "checkmark.circle.fill" : "circle")
                                .font(.system(size: 11))
                                .foregroundColor(selected ? Color(red: 0.62, green: 0.91, blue: 0.55) : .secondary.opacity(0.6))

                            Text(name)
                                .font(.system(size: 11.5, weight: selected ? .semibold : .regular))
                                .foregroundColor(selected ? Color(red: 0.62, green: 0.91, blue: 0.55) : Color(white: 0.9))
                                .lineLimit(1)

                            if !provName.isEmpty {
                                Text(provName)
                                    .font(.system(size: 8.5, weight: .medium))
                                    .foregroundColor(.secondary)
                                    .padding(.horizontal, 4)
                                    .padding(.vertical, 1)
                                    .background(RoundedRectangle(cornerRadius: 3.5).fill(Color.white.opacity(0.08)))
                                    .lineLimit(1)
                            }

                            Spacer()

                            Button {
                                Task { await store.testNodeDelay(name) }
                            } label: {
                                if store.testingNode == name {
                                    ProgressView().controlSize(.mini).frame(width: 30)
                                } else {
                                    Text(delayText(d))
                                        .font(.system(size: 10, weight: .medium, design: .monospaced))
                                        .foregroundColor(delayColor(d))
                                        .padding(.horizontal, 5)
                                        .padding(.vertical, 1)
                                        .background(RoundedRectangle(cornerRadius: 4).fill(Color.black.opacity(0.2)))
                                }
                            }
                            .buttonStyle(.plain)
                            .help("点击单测此节点")
                        }
                        .padding(.horizontal, 10)
                        .padding(.vertical, 5)
                        .background(
                            RoundedRectangle(cornerRadius: 6)
                                .fill(selected ? Color(red: 0.62, green: 0.91, blue: 0.55).opacity(0.12) : Color.clear)
                        )
                        .contentShape(Rectangle())
                        .onTapGesture {
                            if group.type == "Selector" {
                                Task { await store.selectNode(group: group.name, target: name) }
                            }
                        }
                    }
                }
                .padding(.horizontal, 6)
                .padding(.vertical, 6)
                .background(Color.black.opacity(0.14))
            }
        }
        .background(
            RoundedRectangle(cornerRadius: 9)
                .fill(Color(red: 0.14, green: 0.16, blue: 0.20)) // slightly deeper card
        )
        .overlay(
            RoundedRectangle(cornerRadius: 9)
                .stroke(isExpanded ? Color(red: 0.62, green: 0.91, blue: 0.55).opacity(0.45) : Color.white.opacity(0.08), lineWidth: 1)
        )
    }

    private var footerSection: some View {
        VStack(spacing: 4) {
            if let msg = store.statusMessage {
                Text(msg)
                    .font(.system(size: 10.5))
                    .foregroundColor(Color(red: 0.62, green: 0.91, blue: 0.55))
                    .lineLimit(1)
                    .padding(.top, 4)
            }
            HStack(spacing: 8) {
                resizeGrip

                Button {
                    if let url = store.panelURL {
                        NSWorkspace.shared.open(url)
                    }
                } label: {
                    Label("打开面板", systemImage: "macwindow")
                        .font(.system(size: 11.5))
                }
                .buttonStyle(.plain)

                Text("·").foregroundColor(.secondary)

                Button {
                    if let url = store.zashboardURL {
                        NSWorkspace.shared.open(url)
                    }
                } label: {
                    Label("zashboard", systemImage: "gauge.medium")
                        .font(.system(size: 11.5))
                }
                .buttonStyle(.plain)

                Spacer()

                Button {
                    NSApp.terminate(nil)
                } label: {
                    Text("退出")
                        .font(.system(size: 11.5))
                        .foregroundColor(.secondary)
                }
                .buttonStyle(.plain)
            }
            .padding(.leading, 8)
            .padding(.trailing, 14)
            .padding(.vertical, 9)
        }
    }

    private var resizeGrip: some View {
        Image(systemName: "arrow.down.left.and.arrow.up.right")
            .font(.system(size: 9.5, weight: .semibold))
            .foregroundColor(.secondary.opacity(0.75))
            .frame(width: 18, height: 18)
            .background(RoundedRectangle(cornerRadius: 4).fill(Color.white.opacity(0.06)))
            .help("拖动调整窗口大小（双击恢复默认 430×460）")
            .contentShape(Rectangle())
            .onTapGesture(count: 2) {
                withAnimation(.easeInOut(duration: 0.15)) {
                    store.panelWidth = 430
                    store.panelListHeight = 460
                }
            }
            .gesture(
                DragGesture(minimumDistance: 1, coordinateSpace: .global)
                    .onChanged { value in
                        if dragStartSize == nil {
                            dragStartSize = CGSize(width: store.panelWidth, height: store.panelListHeight)
                        }
                        guard let start = dragStartSize else { return }
                        let newW = start.width - value.translation.width
                        let newH = start.height + value.translation.height
                        store.panelWidth = min(760, max(360, newW))
                        store.panelListHeight = min(860, max(260, newH))
                    }
                    .onEnded { _ in
                        dragStartSize = nil
                    }
            )
    }
}

// MARK: - Menu Bar Icon

func makeMenuBarIcon(online: Bool) -> NSImage {
    let size = NSSize(width: 18, height: 18)
    let img = NSImage(size: size, flipped: false) { rect in
        // Minimalist geometric cat silhouette (matches Option A app icon)
        let body = NSBezierPath()
        body.move(to: NSPoint(x: 2.2, y: 15.6))   // left ear tip
        body.line(to: NSPoint(x: 6.1, y: 12.6))   // left ear inner base
        body.line(to: NSPoint(x: 11.9, y: 12.6))  // right ear inner base
        body.line(to: NSPoint(x: 15.8, y: 15.6))  // right ear tip
        body.line(to: NSPoint(x: 15.8, y: 7.4))   // right cheek
        body.curve(
            to: NSPoint(x: 9.0, y: 2.2),
            controlPoint1: NSPoint(x: 15.8, y: 4.1),
            controlPoint2: NSPoint(x: 12.6, y: 2.2)
        )
        body.curve(
            to: NSPoint(x: 2.2, y: 7.4),
            controlPoint1: NSPoint(x: 5.4, y: 2.2),
            controlPoint2: NSPoint(x: 2.2, y: 4.1)
        )
        body.close()

        // Punch out sleek eye slits + small nose chevron using even-odd fill
        let leftEye = NSBezierPath()
        leftEye.move(to: NSPoint(x: 5.2, y: 9.2))
        leftEye.line(to: NSPoint(x: 7.7, y: 8.3))
        leftEye.line(to: NSPoint(x: 7.3, y: 7.3))
        leftEye.line(to: NSPoint(x: 4.9, y: 8.2))
        leftEye.close()
        body.append(leftEye)

        let rightEye = NSBezierPath()
        rightEye.move(to: NSPoint(x: 12.8, y: 9.2))
        rightEye.line(to: NSPoint(x: 10.3, y: 8.3))
        rightEye.line(to: NSPoint(x: 10.7, y: 7.3))
        rightEye.line(to: NSPoint(x: 13.1, y: 8.2))
        rightEye.close()
        body.append(rightEye)

        let chevron = NSBezierPath()
        chevron.move(to: NSPoint(x: 7.8, y: 4.9))
        chevron.line(to: NSPoint(x: 9.0, y: 6.1))
        chevron.line(to: NSPoint(x: 10.2, y: 4.9))
        chevron.line(to: NSPoint(x: 9.6, y: 4.4))
        chevron.line(to: NSPoint(x: 9.0, y: 5.0))
        chevron.line(to: NSPoint(x: 8.4, y: 4.4))
        chevron.close()
        body.append(chevron)

        body.windingRule = .evenOdd
        (online ? NSColor.black : NSColor.black.withAlphaComponent(0.42)).setFill()
        body.fill()
        return true
    }
    img.isTemplate = true
    return img
}

// MARK: - App Entry

@main
struct MihomoPanelApp: App {
    @StateObject private var store = MihomoStore()

    var body: some Scene {
        MenuBarExtra {
            MenuContentView(store: store)
        } label: {
            HStack(spacing: 4) {
                Image(nsImage: makeMenuBarIcon(online: store.online))
                Text(store.menuBarSpeedText)
                    .font(.system(size: 11, design: .monospaced))
            }
        }
        .menuBarExtraStyle(.window)
    }
}
