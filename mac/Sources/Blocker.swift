import Foundation
import WebKit

/// Host / keyword based filter for haram content and ads (same lists as the Windows build).
enum Blocker {
    static let blockedDomains = [
        "pornhub.com","xvideos.com","xnxx.com","xhamster.com","redtube.com","youporn.com","brazzers.com",
        "onlyfans.com","chaturbate.com","stripchat.com","livejasmin.com","spankbang.com","eporner.com",
        "bet365.com","1xbet.com","betway.com","pokerstars.com","888casino.com","stake.com","melbet.com","parimatch.com",
    ]
    static let adDomains = [
        "doubleclick.net","googlesyndication.com","googleadservices.com","adservice.google.com",
        "adnxs.com","taboola.com","outbrain.com","popads.net","propellerads.com","exoclick.com","juicyads.com",
    ]
    static let hostKeywords = ["porn", "xxx", "sexcam", "hentai", "casino", "betting", "nudes"]

    static func matches(_ host: String, _ list: [String]) -> Bool {
        list.contains { host == $0 || host.hasSuffix("." + $0) }
    }

    static func isHaram(_ host: String) -> Bool {
        guard Store.settings.Blocker else { return false }
        let h = host.lowercased()
        return matches(h, blockedDomains) || hostKeywords.contains { h.contains($0) }
    }

    static let page = """
    <!doctype html><meta charset=utf-8><title>Blocked</title>
    <body style="font-family:-apple-system,sans-serif;background:#0b3d2e;color:#fff;text-align:center;padding-top:15vh">
    <h1>🚫 এই সাইটটি ব্লক করা হয়েছে</h1>
    <p style="font-size:20px">أعوذ بالله من الشيطان الرجيم</p>
    <p>Islamic Browser এই সাইটটিকে অনুচিত কনটেন্ট হিসেবে চিহ্নিত করেছে। আল্লাহ আমাদের হেফাজত করুন।</p>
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
