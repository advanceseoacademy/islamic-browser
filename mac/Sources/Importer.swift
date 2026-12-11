import Foundation

/// Imports data exported from Chrome / Edge / Firefox (passwords CSV, bookmarks HTML).
enum Importer {
    static func parseCSV(_ text: String) -> [[String]] {
        var rows: [[String]] = [], row: [String] = [], f = "", q = false
        var chars = Array(text.unicodeScalars)
        if chars.first == "\u{FEFF}" { chars.removeFirst() }
        var i = 0
        while i < chars.count {
            let c = chars[i]
            if q {
                if c == "\"" {
                    if i + 1 < chars.count, chars[i + 1] == "\"" { f.unicodeScalars.append("\""); i += 1 } else { q = false }
                } else { f.unicodeScalars.append(c) }
            } else if c == "\"" { q = true }
            else if c == "," { row.append(f); f = "" }
            else if c == "\n" || c == "\r" {
                if c == "\r", i + 1 < chars.count, chars[i + 1] == "\n" { i += 1 }
                row.append(f); f = ""
                if row.count > 1 || !(row.first ?? "").isEmpty { rows.append(row) }
                row = []
            } else { f.unicodeScalars.append(c) }
            i += 1
        }
        if !f.isEmpty || !row.isEmpty { row.append(f); rows.append(row) }
        return rows
    }

    /// Returns (imported, skipped).
    static func passwords(path: String) -> (ok: Int, skipped: Int) {
        guard let text = try? String(contentsOfFile: path, encoding: .utf8) else { return (0, 0) }
        let rows = parseCSV(text)
        guard rows.count >= 2 else { return (0, 0) }
        let h = rows[0].map { $0.trimmingCharacters(in: .whitespaces).lowercased() }
        let iu = h.firstIndex(of: "url") ?? h.firstIndex(of: "origin") ?? h.firstIndex(of: "name")
        let iun = h.firstIndex(of: "username"), ip = h.firstIndex(of: "password")
        guard let iu, let ip else { return (0, rows.count - 1) }
        var ok = 0, skip = 0
        for r in rows.dropFirst() {
            func g(_ i: Int?) -> String { if let i, i < r.count { return r[i] }; return "" }
            let origin = Vault.origin(from: g(iu)), pass = g(ip)
            if origin.isEmpty || pass.isEmpty { skip += 1; continue }
            Vault.upsert(origin, g(iun), pass); ok += 1
        }
        return (ok, skip)
    }

    static func bookmarks(path: String) -> Int {
        guard let html = try? String(contentsOfFile: path, encoding: .utf8),
              let re = try? NSRegularExpression(pattern: "<A[^>]*?HREF=\"([^\"]+)\"[^>]*>(.*?)</A>", options: [.caseInsensitive, .dotMatchesLineSeparators]) else { return 0 }
        var n = 0
        let ns = html as NSString
        for m in re.matches(in: html, range: NSRange(location: 0, length: ns.length)) {
            let url = decode(ns.substring(with: m.range(at: 1)))
            guard url.lowercased().hasPrefix("http"), !Store.bookmarks.contains(where: { $0["Url"] == url }) else { continue }
            let title = decode(ns.substring(with: m.range(at: 2)).replacingOccurrences(of: "<[^>]*>", with: "", options: .regularExpression))
            Store.bookmarks.append(["Title": title, "Url": url]); n += 1
        }
        if n > 0 { Store.saveBookmarks() }
        return n
    }

    private static func decode(_ s: String) -> String {
        s.replacingOccurrences(of: "&amp;", with: "&").replacingOccurrences(of: "&lt;", with: "<").replacingOccurrences(of: "&gt;", with: ">")
         .replacingOccurrences(of: "&quot;", with: "\"").replacingOccurrences(of: "&#39;", with: "'")
    }
}
