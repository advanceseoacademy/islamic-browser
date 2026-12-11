import AppKit
import WebKit

/// Site icons for the tab strip: fetched after a page loads, cached in memory and on disk (so restored tabs show them immediately).
enum Favicons {
    static var mem: [String: NSImage] = [:]
    static let dir: URL = {
        let d = Store.dir.appendingPathComponent("favicons")
        try? FileManager.default.createDirectory(at: d, withIntermediateDirectories: true)
        return d
    }()
    static let logo: NSImage? = NSImage(contentsOf: PagesHandler.dir.appendingPathComponent("logo.png"))

    static func file(_ host: String) -> URL {
        dir.appendingPathComponent(host.replacingOccurrences(of: "/", with: "_").replacingOccurrences(of: ":", with: "_") + ".png")
    }

    static func cached(for url: URL?) -> NSImage? {
        guard let url else { return nil }
        if url.scheme == Pages.scheme { return logo }
        guard let host = url.host else { return nil }
        if let i = mem[host] { return i }
        if let img = NSImage(contentsOf: file(host)) { mem[host] = img; return img }
        return nil
    }

    static func fetch(for w: WKWebView) async -> NSImage? {
        guard let page = w.url else { return nil }
        if page.scheme == Pages.scheme { return logo }
        guard let host = page.host, page.scheme == "http" || page.scheme == "https" else { return nil }
        let js = "(function(){var l=document.querySelector('link[rel~=\"icon\"]')||document.querySelector('link[rel=\"apple-touch-icon\"]');return l?l.href:'';})()"
        var candidates: [URL] = []
        if let href = try? await w.evaluateJavaScript(js) as? String, !href.isEmpty, let u = URL(string: href) { candidates.append(u) }
        if let o = URL(string: "\(page.scheme ?? "https")://\(host)\(page.port.map { ":\($0)" } ?? "")/favicon.ico") { candidates.append(o) }
        for u in candidates where u.scheme == "http" || u.scheme == "https" {
            var req = URLRequest(url: u); req.timeoutInterval = 8
            guard let (d, resp) = try? await URLSession.shared.data(for: req), (resp as? HTTPURLResponse)?.statusCode == 200,
                  let img = NSImage(data: d), img.isValid, img.size.width > 0 else { continue }
            mem[host] = img
            if let tiff = img.tiffRepresentation, let rep = NSBitmapImageRep(data: tiff), let png = rep.representation(using: .png, properties: [:]) {
                try? png.write(to: file(host))
            }
            return img
        }
        return nil
    }
}
