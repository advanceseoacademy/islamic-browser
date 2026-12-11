import Foundation
import WebKit

/// Serves the bundled HTML pages (home, settings, history) at islamic://home/<file>.
final class PagesHandler: NSObject, WKURLSchemeHandler {
    static let dir: URL = {
        if let o = ProcessInfo.processInfo.environment["IB_PAGES_DIR"] { return URL(fileURLWithPath: o) }
        return Bundle.main.resourceURL!.appendingPathComponent("pages")
    }()

    func webView(_ webView: WKWebView, start task: WKURLSchemeTask) {
        guard let url = task.request.url else { task.didFailWithError(URLError(.badURL)); return }
        var name = url.path
        if name.isEmpty || name == "/" { name = "/home.html" }
        let file = PagesHandler.dir.appendingPathComponent(String(name.dropFirst()))
        guard !name.contains(".."), let data = try? Data(contentsOf: file) else {
            task.didFailWithError(URLError(.fileDoesNotExist)); return
        }
        let ext = file.pathExtension.lowercased()
        let mime = ["html": "text/html", "png": "image/png", "css": "text/css", "js": "text/javascript", "json": "application/json", "ico": "image/x-icon"][ext] ?? "application/octet-stream"
        let enc: String? = ["html", "css", "js", "json"].contains(ext) ? "utf-8" : nil
        task.didReceive(URLResponse(url: url, mimeType: mime, expectedContentLength: data.count, textEncodingName: enc))
        task.didReceive(data)
        task.didFinish()
    }
    func webView(_ webView: WKWebView, stop task: WKURLSchemeTask) {}
}

enum Pages {
    static let scheme = "islamic"
    static let home = URL(string: "islamic://home/home.html")!
    static func url(_ file: String) -> URL { URL(string: "islamic://home/\(file)")! }

    /// Makes the shared pages (written for WebView2's chrome.webview API) work unchanged on WKWebView.
    static let shim = """
    (function(){
      if (location.protocol !== 'islamic:') return;
      var L = [];
      window.chrome = window.chrome || {};
      window.chrome.webview = {
        postMessage: function(m){ window.webkit.messageHandlers.ib.postMessage(m); },
        addEventListener: function(t, f, o){ if (t === 'message') L.push({f: f, once: !!(o && o.once)}); },
        removeEventListener: function(t, f){ L = L.filter(function(x){ return x.f !== f; }); }
      };
      window.__ibRecv = function(d){
        var cur = L.slice();
        L = L.filter(function(x){ return !x.once; });
        cur.forEach(function(x){ try { x.f({data: d}); } catch(e) {} });
      };
    })();
    """

    static func suggestions(for q: String) async -> [[String: String]] {
        var out: [[String: String]] = []
        let ql = q.lowercased()
        if q.count >= 2 {
            for e in Store.bookmarks where (e["Title"] ?? "").lowercased().contains(ql) || (e["Url"] ?? "").lowercased().contains(ql) {
                out.append(["text": e["Title"] ?? e["Url"] ?? "", "url": e["Url"] ?? "", "kind": "B"]); if out.count >= 2 { break }
            }
            var seen = Set(out.compactMap { $0["url"] })
            for e in Store.history.reversed() where (e["Title"] ?? "").lowercased().contains(ql) || (e["Url"] ?? "").lowercased().contains(ql) {
                let u = e["Url"] ?? ""; if seen.contains(u) { continue }
                seen.insert(u); out.append(["text": e["Title"] ?? u, "url": u, "kind": "H"]); if out.count >= 4 { break }
            }
        }
        if Store.settings.SearchSuggest, let enc = q.addingPercentEncoding(withAllowedCharacters: .urlQueryAllowed),
           let url = URL(string: "https://suggestqueries.google.com/complete/search?client=firefox&q=\(enc)"),
           let (d, _) = try? await URLSession.shared.data(from: url),
           let j = try? JSONSerialization.jsonObject(with: d) as? [Any], j.count > 1, let list = j[1] as? [String] {
            for s in list.prefix(6) { out.append(["text": s, "url": "", "kind": "S"]) }
        }
        return Array(out.prefix(8))
    }
}
