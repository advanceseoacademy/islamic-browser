import Foundation
import WebKit
import CryptoKit

/// Haram-content protection (same rules as the Windows build): ~83k-domain adult + gambling list, keyword rules,
/// forced Safe Search, blocked adult searches and proxy / VPN sites. Gated by the single "Blocker" switch.
enum Blocker {
    static let blockedDomains = [
        "pornhub.com","xvideos.com","xnxx.com","xhamster.com","redtube.com","youporn.com","brazzers.com",
        "onlyfans.com","chaturbate.com","stripchat.com","livejasmin.com","spankbang.com","eporner.com",
        "redgifs.com","nhentai.net","rule34.xxx","motherless.com","tnaflix.com","fansly.com","cam4.com","bongacams.com",
        "bet365.com","1xbet.com","betway.com","pokerstars.com","888casino.com","stake.com","melbet.com","parimatch.com",
    ]
    static let adDomains = [
        "doubleclick.net","googlesyndication.com","googleadservices.com","adservice.google.com",
        "adnxs.com","taboola.com","outbrain.com","popads.net","propellerads.com","exoclick.com","juicyads.com",
    ]
    static let proxyDomains = [
        "proxysite.com","hide.me","hidemyass.com","hidester.com","kproxy.com","croxyproxy.com","proxyium.com","4everproxy.com",
        "filterbypass.me","unblock-websites.com","vpnbook.com","whoer.net","anonymouse.org","youtubeunblocked.live","proxfree.com",
        "nordvpn.com","expressvpn.com","protonvpn.com","surfshark.com","cyberghostvpn.com","windscribe.com","tunnelbear.com",
        "hotspotshield.com","privateinternetaccess.com","psiphon.ca","torproject.org","ultrasurf.us","freegate-download.com",
        "translate.goog","translate.googleusercontent.com","webcache.googleusercontent.com",
    ]
    static let hostKeywords = ["porn", "xxx", "sexcam", "hentai", "casino", "betting", "nudes"]
    static let queryParams: Set<String> = ["q", "query", "p", "text", "search_query", "wd", "k"]

    static let searchHost = try! NSRegularExpression(pattern: "(^|\\.)(google\\.[a-z.]+|bing\\.com|duckduckgo\\.com|yahoo\\.com|yandex\\.[a-z]+|brave\\.com|ecosia\\.org|startpage\\.com|qwant\\.com|ask\\.com|youtube\\.com|baidu\\.com)$", options: .caseInsensitive)
    static let badQuery = try! NSRegularExpression(pattern:
        "(?<![\\p{L}\\p{N}])(porn\\w*|xxx+|nsfw|nudes?|naked|hentai|erotic\\w*|milf|blowjob|handjob|bdsm|fetish|incest|onlyfans|camgirls?|cam girls?|escorts?|call girls?|boobs|pussy|dick pic|rape videos?|" +
        "sex (video|videos|vedio|tape|story|stories|chat|cam|cams|photo|photos|pic|pics|image|images|tube|movie|movies|scandal|clip|clips|film|films|site|sites)|" +
        "(video|videos|tape|chat|cam|story|stories|photo|photos|pics?|movie|movies|clip|clips) sex|" +
        "sexy (video|videos|girl|girls|photo|photos|pic|pics|bhabi|bhabhi)|adult (video|videos|movie|movies|content|site|sites)|desi sex|bhabhi sex|chudai\\w*|" +
        "পর্ন\\p{L}*|সেক্স\\p{L}*|নগ্ন\\p{L}*|ন্যাংটা|নেংটা|ন্যুড|চটি|যৌন (ভিডিও|গল্প|ছবি)|হট ভিডিও|খারাপ ভিডিও|চোদা\\p{L}*|চুদা\\p{L}*|মাগি)(?![\\p{L}\\p{N}])",
        options: .caseInsensitive)

    static var listed = Set<String>()
    static var listSize: Int { listed.count }
    static var cacheURL: URL { Store.dir.appendingPathComponent("blocklist.txt") }

    static func load() {
        var set = Set<String>()
        let bundled = Bundle.main.resourceURL?.appendingPathComponent("pages/blocklist.txt")
        for u in [bundled, cacheURL].compactMap({ $0 }) {
            guard let txt = try? String(contentsOf: u, encoding: .utf8) else { continue }
            for l in txt.split(whereSeparator: \.isNewline) {
                let d = l.trimmingCharacters(in: .whitespaces).lowercased()
                if d.count > 2, !d.hasPrefix("#") { set.insert(d) }
            }
        }
        listed = set
    }

    /// Once a week fetches the newest open-source lists (StevenBlack/hosts: adult + gambling) in the background.
    static func refresh() async {
        if let m = (try? FileManager.default.attributesOfItem(atPath: cacheURL.path))?[.modificationDate] as? Date,
           Date().timeIntervalSince(m) < 7 * 86400 { return }
        var set = Set<String>()
        for u in ["https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/porn-only/hosts",
                  "https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/gambling-only/hosts"] {
            guard let url = URL(string: u), let (d, _) = try? await URLSession.shared.data(from: url),
                  let txt = String(data: d, encoding: .utf8) else { return }
            for line in txt.split(whereSeparator: \.isNewline) {
                let t = line.split(separator: "#", maxSplits: 1, omittingEmptySubsequences: false)[0].split(whereSeparator: { $0 == " " || $0 == "\t" })
                if t.count >= 2, t[0] == "0.0.0.0" || t[0] == "127.0.0.1", t[1].contains(".") { set.insert(t[1].lowercased()) }
            }
        }
        guard set.count > 50000 else { return }
        try? set.sorted().joined(separator: "\n").write(to: cacheURL, atomically: true, encoding: .utf8)
        await MainActor.run { load() }
    }

    static func matches(_ host: String, _ list: [String]) -> Bool {
        list.contains { host == $0 || host.hasSuffix("." + $0) }
    }
    static func inList(_ host: String) -> Bool {
        var h = Substring(host)
        while true {
            if listed.contains(String(h)) { return true }
            guard let i = h.firstIndex(of: "."), h[h.index(after: i)...].contains(".") else { return false }
            h = h[h.index(after: i)...]
        }
    }

    static func isHaram(_ host: String) -> Bool {
        guard Store.settings.Blocker else { return false }
        let h = host.lowercased()
        return matches(h, blockedDomains) || inList(h) || matches(h, proxyDomains) || hostKeywords.contains { h.contains($0) }
    }

    static func isBadSearch(_ u: URL) -> Bool {
        guard Store.settings.Blocker, let host = u.host?.lowercased(),
              searchHost.firstMatch(in: host, range: NSRange(host.startIndex..., in: host)) != nil,
              let items = URLComponents(url: u, resolvingAgainstBaseURL: false)?.queryItems else { return false }
        for it in items where queryParams.contains(it.name.lowercased()) {
            if let v = it.value, badQuery.firstMatch(in: v, range: NSRange(v.startIndex..., in: v)) != nil { return true }
        }
        return false
    }

    /// Same search URL with Safe Search forced on (Google / Bing / DuckDuckGo / Yahoo), or nil if nothing to change.
    static func safeSearchURL(_ u: URL) -> URL? {
        guard Store.settings.Blocker, let host = u.host?.lowercased() else { return nil }
        let p = u.path
        var rule: (String, String)?
        if host.range(of: "(^|\\.)google\\.[a-z.]+$", options: .regularExpression) != nil, p == "/search" || p.hasPrefix("/imgres") { rule = ("safe", "active") }
        else if host.hasSuffix("bing.com"), p.contains("/search") { rule = ("adlt", "strict") }
        else if host.hasSuffix("duckduckgo.com"), p == "/" || p == "/html" || p == "/html/", (u.query ?? "").contains("q=") { rule = ("kp", "1") }
        else if host.hasSuffix("search.yahoo.com"), p.contains("/search") { rule = ("vm", "r") }
        guard let (k, v) = rule, var c = URLComponents(url: u, resolvingAgainstBaseURL: false) else { return nil }
        var items = c.queryItems ?? []
        if let i = items.firstIndex(where: { $0.name.lowercased() == k }) {
            if items[i].value == v { return nil }
            items[i].value = v
        } else { items.append(URLQueryItem(name: k, value: v)) }
        c.queryItems = items
        return c.url
    }

    static func needsYouTubeRestrict(_ host: String) -> Bool {
        guard Store.settings.Blocker else { return false }
        let h = host.lowercased()
        return h.hasSuffix("youtube.com") || h.hasSuffix("youtube-nocookie.com")
    }

    static let page = """
    <!doctype html><meta charset=utf-8><title>Blocked</title>
    <body style="font-family:-apple-system,sans-serif;background:#0b3d2e;color:#fff;text-align:center;padding-top:15vh">
    <h1>🚫 এই সাইটটি ব্লক করা হয়েছে</h1>
    <p style="font-size:20px">أعوذ بالله من الشيطان الرجيم</p>
    <p>Islamic Browser এই সাইটটিকে অনুচিত কনটেন্ট হিসেবে চিহ্নিত করেছে। আল্লাহ আমাদের হেফাজত করুন।</p>
    </body>
    """
    static let searchPage = """
    <!doctype html><meta charset=utf-8><title>Blocked</title>
    <body style="font-family:-apple-system,sans-serif;background:#0b3d2e;color:#fff;text-align:center;padding-top:15vh">
    <h1>🚫 এই সার্চটি ব্লক করা হয়েছে</h1>
    <p style="font-size:20px">قُل لِّلْمُؤْمِنِينَ يَغُضُّوا مِنْ أَبْصَارِهِمْ</p>
    <p>মুমিনদের বলুন, তারা যেন তাদের দৃষ্টি নত রাখে। (সূরা নূর ২৪:৩০)</p>
    </body>
    """

    /// Native content-blocking rules for ad networks (compiled once at launch).
    static var adRules: WKContentRuleList?
    static func compileAdRules(_ done: @escaping () -> Void) {
        let rules: [[String: Any]] = adDomains.map {
            let esc = $0.replacingOccurrences(of: ".", with: "\\.")
            return ["trigger": ["url-filter": "^https?://([^/]+\\.)?" + esc + "[/:]"], "action": ["type": "block"]]
        }
        guard let d = try? JSONSerialization.data(withJSONObject: rules), let json = String(data: d, encoding: .utf8) else { done(); return }
        WKContentRuleListStore.default().compileContentRuleList(forIdentifier: "ib-ads", encodedContentRuleList: json) { list, _ in
            adRules = list; done()
        }
    }
}

/// Optional PIN protecting the blocker switch. Only a salted, iterated SHA-256 hash is stored.
enum Pin {
    private struct Rec: Codable { var salt: String; var hash: String }
    private static var url: URL { Store.dir.appendingPathComponent("pin.json") }
    private static var data: Rec? = { try? JSONDecoder().decode(Rec.self, from: Foundation.Data(contentsOf: url)) }()
    static var has: Bool { data != nil }
    private static func hash(_ pin: String, _ salt: [UInt8]) -> String {
        var h = Array(SHA256.hash(data: salt + Array(pin.utf8)))
        for _ in 0..<100_000 { h = Array(SHA256.hash(data: h + salt)) }
        return Foundation.Data(h).base64EncodedString()
    }
    static func verify(_ pin: String?) -> Bool {
        guard let d = data else { return true }
        guard let pin = pin, !pin.isEmpty, let salt = Foundation.Data(base64Encoded: d.salt) else { return false }
        return hash(pin, [UInt8](salt)) == d.hash
    }
    @discardableResult static func set(_ pin: String) -> Bool {
        guard pin.count >= 4, pin.count <= 32 else { return false }
        let salt = (0..<16).map { _ in UInt8.random(in: 0...255) }
        let d = Rec(salt: Foundation.Data(salt).base64EncodedString(), hash: hash(pin, salt))
        data = d
        try? JSONEncoder().encode(d).write(to: url)
        return true
    }
    static func clear() { data = nil; try? FileManager.default.removeItem(at: url) }
}
