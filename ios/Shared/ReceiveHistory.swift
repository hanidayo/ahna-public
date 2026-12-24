import Foundation
import Combine
import Security
@MainActor final class ReceiveHistory: ObservableObject {
    struct Entry: Codable, Identifiable { var id: String; var name: String; var source: String; var url: URL; var received: Date }
    static let shared = ReceiveHistory()
    @Published private(set) var entries: [Entry]
    private let defaults: UserDefaults
    private var seen: [String]
    init(defaults: UserDefaults = .standard) {
        self.defaults = defaults
        entries = Array((defaults.data(forKey: "receivedHistory060").flatMap { try? JSONDecoder().decode([Entry].self, from: $0) } ?? []).prefix(10))
        seen = defaults.stringArray(forKey: "receivedHistorySeen060") ?? []
    }
    func record(id: String, url: URL, source: String) {
        guard !seen.contains(id) else { return }
        seen.append(id); if seen.count > 512 { seen.removeFirst(seen.count - 512) }
        entries.insert(Entry(id: id, name: url.lastPathComponent, source: source, url: url, received: Date()), at: 0)
        let bytes = Int64((try? url.resourceValues(forKeys: [.fileSizeKey]))?.fileSize ?? 0)
        TransferLog.shared.record(sent: false, name: url.lastPathComponent, device: source, bytes: bytes)
        entries = Array(entries.prefix(10)); persist()
    }
    func clear() { entries.removeAll(); persist() }
    /// 사진 앱에만 저장: 사진 앱에 넣은 뒤 파일 앱 쪽 사본과 그 기록을 지웁니다.
    func movedToPhotos(_ url: URL) {
        try? FileManager.default.removeItem(at: url)
        let before = entries.count
        entries.removeAll { $0.url.standardizedFileURL == url.standardizedFileURL }
        if entries.count != before { persist() }
    }
    private func persist() {
        if let data = try? JSONEncoder().encode(entries) { defaults.set(data, forKey: "receivedHistory060") }
        defaults.set(seen, forKey: "receivedHistorySeen060")
    }
}

/// 전송 기록: 이 기기에서 보내고 받은 파일·글자 (최근 30개). 글자는 text에 전체를 남겨 다시 복사할 수 있습니다.
@MainActor final class TransferLog: ObservableObject {
    struct Entry: Codable, Identifiable { var id: String; var at: Date; var sent: Bool; var name: String; var device: String; var bytes: Int64; var preview: String?; var text: String? }
    static let shared = TransferLog()
    @Published private(set) var entries: [Entry]
    private let defaults = UserDefaults.standard
    private var seen: [String]
    init() {
        entries = Array((defaults.data(forKey: "transferLog") .flatMap { try? JSONDecoder().decode([Entry].self, from: $0) } ?? []).prefix(30))
        seen = defaults.stringArray(forKey: "transferLogSeen") ?? []
        mergeShared()
    }
    /// 공유 메뉴(확장)는 본체와 저장소가 달라, 보낸 기록을 공통 Keychain에 맡겨 두고 본체가 열릴 때 가져옵니다.
    static var isExtension: Bool { Bundle.main.object(forInfoDictionaryKey: "NSExtension") != nil }
    func mergeShared() {
        guard !Self.isExtension else { return }
        let pending = SharedTransferInbox.take()
        guard !pending.isEmpty else { return }
        let known = Set(entries.map(\.id))
        entries = Array((pending.filter { !known.contains($0.id) } + entries).sorted { $0.at > $1.at }.prefix(30)); persist()
    }
    /// 글자 미리보기(한 줄, 앞 80자)
    nonisolated static func preview(_ text: String) -> String {
        let line = text.split(whereSeparator: { $0.isWhitespace || $0.isNewline }).joined(separator: " ")
        return line.count > 80 ? String(line.prefix(80)) + "…" : line
    }
    /// key: 같은 일을 두 번 적지 않도록(예: 받은 글자 ID)
    func record(sent: Bool, name: String, device: String, bytes: Int64, preview: String? = nil, text: String? = nil, key: String? = nil) {
        if let key { guard !seen.contains(key) else { return }; seen.append(key); if seen.count > 512 { seen.removeFirst(seen.count - 512) } }
        let entry = Entry(id: UUID().uuidString, at: Date(), sent: sent, name: name, device: device, bytes: bytes, preview: preview ?? text.map(Self.preview), text: text)
        if Self.isExtension { SharedTransferInbox.add(entry) }
        entries.insert(entry, at: 0)
        entries = Array(entries.prefix(30)); persist()
    }
    func seenKey(_ key: String) -> Bool { seen.contains(key) }
    func clear() { entries.removeAll(); persist() }
    private func persist() {
        if let data = try? JSONEncoder().encode(entries) { defaults.set(data, forKey: "transferLog") }
        defaults.set(seen, forKey: "transferLogSeen")
    }
}

/// 공유 메뉴에서 보낸 기록을 본체로 넘기는 공통 Keychain 칸(본체·공유 메뉴가 같은 그룹을 씀)
enum SharedTransferInbox {
    private static var query: [String: Any]? {
        guard let group = try? InstalledKeychainGroups.resolved.get() else { return nil }
        return [kSecClass as String: kSecClassGenericPassword,
                kSecUseDataProtectionKeychain as String: true,
                kSecAttrService as String: "Ahna.SharedConfiguration.v1",
                kSecAttrAccount as String: "share-transfer-log",
                kSecAttrAccessGroup as String: group]
    }
    private static func read() -> [TransferLog.Entry] {
        guard var lookup = query else { return [] }
        lookup[kSecReturnData as String] = true
        var result: CFTypeRef?
        guard SecItemCopyMatching(lookup as CFDictionary, &result) == errSecSuccess, let data = result as? Data else { return [] }
        return (try? JSONDecoder().decode([TransferLog.Entry].self, from: data)) ?? []
    }
    static func add(_ entry: TransferLog.Entry) {
        guard let item = query else { return }
        var list = [entry] + read()
        list = Array(list.prefix(30))
        guard let data = try? JSONEncoder().encode(list) else { return }
        let attributes: [String: Any] = [kSecValueData as String: data, kSecAttrAccessible as String: kSecAttrAccessibleAfterFirstUnlockThisDeviceOnly]
        if SecItemUpdate(item as CFDictionary, attributes as CFDictionary) == errSecItemNotFound {
            SecItemAdd(item.merging(attributes) { _, new in new } as CFDictionary, nil)
        }
    }
    /// 맡겨 둔 기록을 꺼내고 비웁니다.
    static func take() -> [TransferLog.Entry] {
        let list = read()
        if !list.isEmpty, let item = query { SecItemDelete(item as CFDictionary) }
        return list
    }
}
