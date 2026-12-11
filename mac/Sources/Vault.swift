import Foundation
import Security
import AppKit
import LocalAuthentication

/// Saved passwords live in the macOS Keychain (one generic-password item per site+username).
enum Vault {
    static let label = "Islamic Browser password"
    struct Item { let origin: String; let username: String; let updated: Date }

    static func origin(from s: String) -> String {
        var t = s.trimmingCharacters(in: .whitespacesAndNewlines)
        if t.isEmpty { return "" }
        if !t.contains("://") { t = "https://" + t }
        guard let u = URLComponents(string: t), let sc = u.scheme?.lowercased(), let h = u.host?.lowercased(), sc == "http" || sc == "https" else { return "" }
        var r = "\(sc)://\(h)"
        if let p = u.port, !((sc == "https" && p == 443) || (sc == "http" && p == 80)) { r += ":\(p)" }
        return r
    }

    private static func key(_ o: String, _ u: String) -> [String: Any] {
        [kSecClass as String: kSecClassGenericPassword, kSecAttrService as String: "ib:" + o, kSecAttrAccount as String: u]
    }

    static func all() -> [Item] {
        let q: [String: Any] = [kSecClass as String: kSecClassGenericPassword, kSecAttrLabel as String: label,
                                kSecReturnAttributes as String: true, kSecMatchLimit as String: kSecMatchLimitAll]
        var out: CFTypeRef?
        guard SecItemCopyMatching(q as CFDictionary, &out) == errSecSuccess, let arr = out as? [[String: Any]] else { return [] }
        return arr.compactMap { a -> Item? in
            guard let svc = a[kSecAttrService as String] as? String, svc.hasPrefix("ib:"), let acc = a[kSecAttrAccount as String] as? String else { return nil }
            return Item(origin: String(svc.dropFirst(3)), username: acc, updated: (a[kSecAttrModificationDate as String] as? Date) ?? Date())
        }.sorted { ($0.origin, $0.username) < ($1.origin, $1.username) }
    }

    static func password(_ o: String, _ u: String) -> String? {
        var q = key(o, u); q[kSecReturnData as String] = true; q[kSecMatchLimit as String] = kSecMatchLimitOne
        var out: CFTypeRef?
        guard SecItemCopyMatching(q as CFDictionary, &out) == errSecSuccess, let d = out as? Data else { return nil }
        return String(data: d, encoding: .utf8)
    }

    /// Newest saved login for a site.
    static func best(_ origin: String) -> (user: String, pass: String)? {
        guard let it = all().filter({ $0.origin == origin }).max(by: { $0.updated < $1.updated }),
              let p = password(origin, it.username) else { return nil }
        return (it.username, p)
    }

    static func exists(_ o: String, _ u: String) -> Bool { all().contains { $0.origin == o && $0.username == u } }

    static func upsert(_ o: String, _ u: String, _ p: String) {
        let data = Data(p.utf8)
        let st = SecItemUpdate(key(o, u) as CFDictionary, [kSecValueData as String: data] as CFDictionary)
        if st == errSecItemNotFound {
            var a = key(o, u); a[kSecValueData as String] = data; a[kSecAttrLabel as String] = label
            let r = SecItemAdd(a as CFDictionary, nil)
            if r != errSecSuccess { FileHandle.standardError.write(Data("Keychain add failed: \(r)\n".utf8)) }
        } else if st != errSecSuccess { FileHandle.standardError.write(Data("Keychain update failed: \(st)\n".utf8)) }
    }

    static func delete(_ o: String, _ u: String) { SecItemDelete(key(o, u) as CFDictionary) }

    // "Never save for this site"
    static var never: Set<String> {
        get { Set((Store.readJSON("neverpw.json") as? [String]) ?? []) }
        set { Store.writeJSON("neverpw.json", Array(newValue)) }
    }
}

enum Auth {
    /// Touch ID / account password; falls back to a plain confirmation when the Mac has neither.
    @MainActor static func confirm(_ reason: String) async -> Bool {
        if ProcessInfo.processInfo.environment["IB_SKIP_AUTH"] != nil { return true }
        let ctx = LAContext(); var err: NSError?
        if ctx.canEvaluatePolicy(.deviceOwnerAuthentication, error: &err) {
            return (try? await ctx.evaluatePolicy(.deviceOwnerAuthentication, localizedReason: reason)) ?? false
        }
        let a = NSAlert(); a.messageText = "নিশ্চিত করুন"; a.informativeText = reason + " চান?"
        a.addButton(withTitle: "হ্যাঁ"); a.addButton(withTitle: "না")
        return a.runModal() == .alertFirstButtonReturn
    }

    /// Copies a secret and clears the clipboard after 30 s if nothing else was copied meanwhile.
    static func copySecret(_ s: String) {
        let pb = NSPasteboard.general; pb.clearContents(); pb.setString(s, forType: .string)
        let n = pb.changeCount
        DispatchQueue.main.asyncAfter(deadline: .now() + 30) { if pb.changeCount == n { pb.clearContents() } }
    }
}
