import Foundation
import UserNotifications
import AppKit

struct PrayerTimes { var city: String; var times: [(name: String, date: Date)] }

enum PrayerService {
    static let names = ["Fajr", "Dhuhr", "Asr", "Maghrib", "Isha"]
    static let bn = ["Fajr": "ফজর", "Dhuhr": "যোহর", "Asr": "আসর", "Maghrib": "মাগরিব", "Isha": "এশা"]

    static func load(method: Int) async -> PrayerTimes? {
        var lat = 23.8103, lon = 90.4125, city = "Dhaka"
        if let (d, _) = try? await URLSession.shared.data(from: URL(string: "https://ipapi.co/json/")!),
           let j = try? JSONSerialization.jsonObject(with: d) as? [String: Any],
           let la = j["latitude"] as? Double, let lo = j["longitude"] as? Double {
            lat = la; lon = lo; city = (j["city"] as? String) ?? city
        }
        guard let url = URL(string: "https://api.aladhan.com/v1/timings?latitude=\(lat)&longitude=\(lon)&method=\(method)&school=1"),
              let (d, _) = try? await URLSession.shared.data(from: url),
              let j = try? JSONSerialization.jsonObject(with: d) as? [String: Any],
              let data = j["data"] as? [String: Any], let t = data["timings"] as? [String: String] else { return nil }
        let cal = Calendar.current
        var out: [(String, Date)] = []
        for n in names {
            guard let s = t[n], s.count >= 5 else { continue }
            let p = s.prefix(5).split(separator: ":")
            guard p.count == 2, let h = Int(p[0]), let m = Int(p[1]),
                  let dt = cal.date(bySettingHour: h, minute: m, second: 0, of: Date()) else { continue }
            out.append((n, dt))
        }
        return PrayerTimes(city: city, times: out)
    }
}

/// Keeps today's prayer times, exposes the toolbar chip text and fires the azan notification.
final class PrayerManager {
    static let shared = PrayerManager()
    var times: PrayerTimes?
    var onChange: (() -> Void)?
    private var fired = Set<String>()
    private var timer: Timer?

    func start() {
        if Bundle.main.bundleIdentifier != nil {
            UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound]) { _, _ in }
        }
        Task { await refresh() }
        timer = Timer.scheduledTimer(withTimeInterval: 20, repeats: true) { [weak self] _ in self?.tick() }
    }

    func refresh() async {
        let t = await PrayerService.load(method: Store.settings.Method)
        await MainActor.run { self.times = t; self.onChange?() }
    }

    var chipText: String {
        guard let t = times, !t.times.isEmpty else { return "নামাজের সময়..." }
        let now = Date()
        let (name, date): (String, Date)
        if let n = t.times.first(where: { $0.date > now }) { (name, date) = (n.name, n.date) }
        else { (name, date) = ("Fajr", t.times[0].date.addingTimeInterval(86400)) }
        let f = DateFormatter(); f.locale = Locale(identifier: "en_US"); f.dateFormat = "h:mm a"
        let mins = max(0, Int(date.timeIntervalSince(now) / 60))
        let left = mins >= 60 ? "\(mins / 60)ঘ \(mins % 60)মি" : "\(mins)মি"
        return "\(PrayerService.bn[name] ?? name) \(f.string(from: date)) · \(left) বাকি"
    }

    private func tick() {
        onChange?()
        guard Store.settings.Azan, let t = times else { return }
        let now = Date(); let day = Calendar.current.ordinality(of: .day, in: .era, for: now) ?? 0
        for p in t.times where abs(p.date.timeIntervalSince(now)) < 30 {
            let key = "\(day)-\(p.name)"
            if fired.contains(key) { continue }
            fired.insert(key)
            NSSound(named: "Glass")?.play()
            guard Bundle.main.bundleIdentifier != nil else { continue }
            let c = UNMutableNotificationContent()
            c.title = "\(PrayerService.bn[p.name] ?? p.name) এর ওয়াক্ত হয়েছে"
            c.body = "নামাজের সময় হয়েছে — \(t.city)"
            c.sound = .default
            UNUserNotificationCenter.current().add(UNNotificationRequest(identifier: key, content: c, trigger: nil))
        }
    }
}
