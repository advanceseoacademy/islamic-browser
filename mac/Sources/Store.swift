import Foundation

/// Settings are kept as a plain dictionary so the shared HTML pages (settings.html) see the same PascalCase keys as on Windows.
struct AppSettings {
    var SearchEngine = "google"
    var Theme = "auto"
    var Blocker = true, Azan = true, Chip = true
    var SavePasswords = true, AutoFill = true, RestoreTabs = true, SearchSuggest = true
    var Method = 1
    var CityName = "", CityLat = 0.0, CityLon = 0.0   // manual location (empty = detect from IP)

    var dict: [String: Any] {
        ["SearchEngine": SearchEngine, "Theme": Theme, "Blocker": Blocker, "Azan": Azan, "Chip": Chip,
         "SavePasswords": SavePasswords, "AutoFill": AutoFill, "RestoreTabs": RestoreTabs,
         "SearchSuggest": SearchSuggest, "Method": Method,
         "CityName": CityName, "CityLat": CityLat, "CityLon": CityLon]
    }

    mutating func set(_ key: String, _ v: Any) {
        switch key {
        case "SearchEngine": if let s = v as? String { SearchEngine = s }
        case "Theme": if let s = v as? String { Theme = s }
        case "Blocker": if let b = v as? Bool { Blocker = b }
        case "Azan": if let b = v as? Bool { Azan = b }
        case "Chip": if let b = v as? Bool { Chip = b }
        case "SavePasswords": if let b = v as? Bool { SavePasswords = b }
        case "AutoFill": if let b = v as? Bool { AutoFill = b }
        case "RestoreTabs": if let b = v as? Bool { RestoreTabs = b }
        case "SearchSuggest": if let b = v as? Bool { SearchSuggest = b }
        case "Method": if let n = v as? Int { Method = n } else if let d = v as? Double { Method = Int(d) }
        case "City":
            if let o = v as? [String: Any], let n = o["name"] as? String, let la = o["lat"] as? Double, let lo = o["lon"] as? Double { CityName = n; CityLat = la; CityLon = lo }
            else { CityName = ""; CityLat = 0; CityLon = 0 }
        default: break
        }
    }
}

typealias Entry = [String: String]   // {"Title","Url"} (+ "Time" for history)

enum Store {
    static let dir: URL = {
        let base: URL
        if let o = ProcessInfo.processInfo.environment["IB_DATA_ROOT"] { base = URL(fileURLWithPath: o) }
        else { base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("IslamicBrowser") }
        try? FileManager.default.createDirectory(at: base, withIntermediateDirectories: true)
        return base
    }()

    static var settings = AppSettings()
    static var bookmarks: [Entry] = []
    static var history: [Entry] = []

    static func load() {
        if let d = readJSON("settings.json") as? [String: Any] { for (k, v) in d { settings.set(k, v) } }
        bookmarks = (readJSON("bookmarks.json") as? [Entry]) ?? []
        history = (readJSON("history.json") as? [Entry]) ?? []
    }
    static func saveSettings() { writeJSON("settings.json", settings.dict) }
    static func saveBookmarks() { writeJSON("bookmarks.json", bookmarks) }
    static func saveHistory() { if history.count > 500 { history.removeFirst(history.count - 500) }; writeJSON("history.json", history) }

    static func addHistory(title: String, url: String) {
        if let last = history.last, last["Url"] == url { return }
        let f = DateFormatter(); f.locale = Locale(identifier: "en_US_POSIX"); f.dateFormat = "yyyy-MM-dd'T'HH:mm:ss"
        history.append(["Title": title, "Url": url, "Time": f.string(from: Date())])
        saveHistory()
    }

    // Session
    static func saveSession(tabs: [[String: Any]], selected: Int) { writeJSON("session.json", ["Tabs": tabs, "Selected": selected]) }
    static func loadSession() -> (tabs: [[String: Any]], selected: Int)? {
        guard let d = readJSON("session.json") as? [String: Any], let t = d["Tabs"] as? [[String: Any]], !t.isEmpty else { return nil }
        return (t, (d["Selected"] as? Int) ?? 0)
    }

    static func searchURL(_ q: String) -> String {
        let e = q.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed.subtracting(CharacterSet(charactersIn: "&+=#"))) ?? q
        switch settings.SearchEngine {
        case "duckduckgo": return "https://duckduckgo.com/?q=" + e
        case "bing": return "https://www.bing.com/search?q=" + e
        default: return "https://www.google.com/search?q=" + e
        }
    }

    static func readJSON(_ name: String) -> Any? {
        guard let d = try? Data(contentsOf: dir.appendingPathComponent(name)) else { return nil }
        return try? JSONSerialization.jsonObject(with: d)
    }
    static func writeJSON(_ name: String, _ o: Any) {
        guard JSONSerialization.isValidJSONObject(o), let d = try? JSONSerialization.data(withJSONObject: o) else { return }
        try? d.write(to: dir.appendingPathComponent(name), options: .atomic)
    }
}
