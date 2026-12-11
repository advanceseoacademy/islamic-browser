import Cocoa

/// Self-update from GitHub Releases: downloads IslamicBrowser-mac.zip, swaps the .app after quitting and relaunches.
enum Updater {
    static let api = URL(string: "https://api.github.com/repos/advanceseoacademy/islamic-browser/releases/latest")!
    static let assetName = "IslamicBrowser-mac.zip"
    static let releasePage = URL(string: "https://github.com/advanceseoacademy/islamic-browser/releases/latest")!

    static var currentVersion: String {
        ProcessInfo.processInfo.environment["IB_FAKE_VERSION"]
            ?? (Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String) ?? "0"
    }

    static func isNewer(_ a: String, than b: String) -> Bool {
        let x = a.split(separator: ".").map { Int($0) ?? 0 }, y = b.split(separator: ".").map { Int($0) ?? 0 }
        for i in 0..<max(x.count, y.count) {
            let p = i < x.count ? x[i] : 0, q = i < y.count ? y[i] : 0
            if p != q { return p > q }
        }
        return false
    }

    /// Returns (version, zip URL) when a newer release exists.
    static func check() async -> (version: String, url: URL)? {
        var req = URLRequest(url: api); req.setValue("application/vnd.github+json", forHTTPHeaderField: "Accept")
        req.timeoutInterval = 15
        guard let (d, _) = try? await URLSession.shared.data(for: req),
              let j = try? JSONSerialization.jsonObject(with: d) as? [String: Any],
              var tag = j["tag_name"] as? String,
              let assets = j["assets"] as? [[String: Any]],
              let a = assets.first(where: { ($0["name"] as? String) == assetName }),
              let s = a["browser_download_url"] as? String, let url = URL(string: s) else { return nil }
        if tag.hasPrefix("v") { tag.removeFirst() }
        return isNewer(tag, than: currentVersion) ? (tag, url) : nil
    }

    /// Downloads and stages the update, then quits; a helper script swaps the app and reopens it. Returns an error message on failure.
    static func install(_ url: URL) async -> String? {
        let fm = FileManager.default
        do {
            let (tmp, _) = try await URLSession.shared.download(from: url)
            let work = fm.temporaryDirectory.appendingPathComponent("ib-update-\(UUID().uuidString)")
            try fm.createDirectory(at: work, withIntermediateDirectories: true)
            let zip = work.appendingPathComponent("u.zip"); try fm.moveItem(at: tmp, to: zip)
            let ex = work.appendingPathComponent("x")
            let unzip = Process(); unzip.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
            unzip.arguments = ["-x", "-k", zip.path, ex.path]; try unzip.run(); unzip.waitUntilExit()
            guard unzip.terminationStatus == 0,
                  let newApp = try fm.contentsOfDirectory(at: ex, includingPropertiesForKeys: nil).first(where: { $0.pathExtension == "app" })
            else { return "আপডেট ফাইল খোলা যায়নি" }
            let target = Bundle.main.bundleURL
            guard fm.isWritableFile(atPath: target.deletingLastPathComponent().path) else { return "অ্যাপটি যে ফোল্ডারে আছে সেখানে লেখার অনুমতি নেই" }
            let script = work.appendingPathComponent("up.sh")
            try """
            #!/bin/bash
            PID="$1"; NEW="$2"; TARGET="$3"
            while kill -0 "$PID" 2>/dev/null; do sleep 0.3; done
            rm -rf "$TARGET.old"
            mv "$TARGET" "$TARGET.old" && ditto "$NEW" "$TARGET" && rm -rf "$TARGET.old" || { rm -rf "$TARGET"; mv "$TARGET.old" "$TARGET"; }
            xattr -dr com.apple.quarantine "$TARGET" 2>/dev/null
            open "$TARGET"
            """.write(to: script, atomically: true, encoding: .utf8)
            let p = Process(); p.executableURL = URL(fileURLWithPath: "/bin/bash")
            p.arguments = [script.path, String(ProcessInfo.processInfo.processIdentifier), newApp.path, target.path]
            try p.run()
            await MainActor.run { NSApp.terminate(nil) }
            return nil
        } catch { return error.localizedDescription }
    }

    /// Shows the prompt (or installs silently in the CI test) when a newer version exists.
    @MainActor static func run(userInitiated: Bool) async {
        guard let u = await check() else {
            if userInitiated {
                let a = NSAlert(); a.messageText = "আপনি সর্বশেষ ভার্সন ব্যবহার করছেন (\(currentVersion))"; a.addButton(withTitle: "ঠিক আছে"); a.runModal()
            }
            return
        }
        let auto = ProcessInfo.processInfo.environment["IB_AUTOUPDATE_TEST"] != nil
        if !auto {
            let a = NSAlert()
            a.messageText = "নতুন ভার্সন \(u.version) পাওয়া গেছে"
            a.informativeText = "এখনই আপডেট করলে ব্রাউজার বন্ধ হয়ে নতুন ভার্সনে আবার খুলবে। আপনার ট্যাব, হিস্ট্রি ও সেটিংস থেকে যাবে।"
            a.addButton(withTitle: "আপডেট করুন"); a.addButton(withTitle: "পরে")
            guard a.runModal() == .alertFirstButtonReturn else { return }
        }
        if let err = await install(u.url) {
            let a = NSAlert(); a.messageText = "আপডেট করা যায়নি"; a.informativeText = err + "\nনতুন zip হাতে ডাউনলোড করুন।"
            a.addButton(withTitle: "ডাউনলোড পেজ খুলুন"); a.addButton(withTitle: "বন্ধ")
            if a.runModal() == .alertFirstButtonReturn { NSWorkspace.shared.open(releasePage) }
        }
    }
}
