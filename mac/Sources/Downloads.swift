import Foundation

/// Remembers what was downloaded so the downloads page can list it.
final class DownloadManager {
    static let shared = DownloadManager()
    struct Entry { var id: String; var name: String; var path: String; var time: Date; var state: String }   // downloading / done / failed
    var entries: [Entry] = []
    private let iso: ISO8601DateFormatter = ISO8601DateFormatter()

    init() {
        if let arr = Store.readJSON("downloads.json") as? [[String: String]] {
            entries = arr.compactMap { d in
                guard let n = d["name"], let p = d["path"], let s = d["state"] else { return nil }
                return Entry(id: UUID().uuidString, name: n, path: p, time: d["time"].flatMap { iso.date(from: $0) } ?? Date(), state: s == "downloading" ? "failed" : s)
            }
        }
    }
    func add(id: String, name: String, path: String) { entries.insert(Entry(id: id, name: name, path: path, time: Date(), state: "downloading"), at: 0); save() }
    func finish(id: String, state: String) { if let i = entries.firstIndex(where: { $0.id == id }) { entries[i].state = state; save() } }
    func clear() { entries.removeAll(); save() }
    func contains(path: String) -> Bool { entries.contains { $0.path == path } }
    var json: [[String: Any]] { entries.map { ["name": $0.name, "path": $0.path, "time": iso.string(from: $0.time), "state": $0.state] } }
    private func save() {
        Store.writeJSON("downloads.json", entries.prefix(200).map { ["name": $0.name, "path": $0.path, "time": iso.string(from: $0.time), "state": $0.state] })
    }
}
