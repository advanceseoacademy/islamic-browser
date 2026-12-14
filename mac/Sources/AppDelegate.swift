import Cocoa

final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    var controllers: [BrowserController] = []
    var pendingURLs: [URL] = []
    var ready = false
    let bookmarksMenu = NSMenu(title: "বুকমার্ক")
    let historyMenu = NSMenu(title: "হিস্ট্রি")

    var active: BrowserController? {
        if let c = NSApp.keyWindow?.delegate as? BrowserController { return c }
        return controllers.first
    }

    func applicationDidFinishLaunching(_ n: Notification) {
        Store.load()
        applyTheme()
        buildMenu()
        NSEvent.addLocalMonitorForEvents(matching: .keyDown) { [weak self] e in
            let f = e.modifierFlags.intersection(.deviceIndependentFlagsMask)
            let ch = e.charactersIgnoringModifiers ?? ""
            if f == .command, let d = Int(ch), (1...9).contains(d) { self?.active?.selectTabNumber(d); return nil }
            if f == [.command, .shift], ch == "{" || ch == "[" { self?.active?.cycleTab(-1); return nil }
            if f == [.command, .shift], ch == "}" || ch == "]" { self?.active?.cycleTab(1); return nil }
            return e
        }
        Blocker.load(); Task { await Blocker.refresh() }
        Blocker.compileAdRules { [self] in
            ready = true
            let c = newWindow(restore: pendingURLs.isEmpty)
            for u in pendingURLs { c.addTab(url: u) }
            pendingURLs.removeAll()
            PrayerManager.shared.start()
            runTestHooks(c)
            Task { try? await Task.sleep(nanoseconds: 3_000_000_000); await Updater.run(userInitiated: false) }
        }
    }

    func applyTheme() {
        switch Store.settings.Theme {
        case "dark": NSApp.appearance = NSAppearance(named: .darkAqua)
        case "light": NSApp.appearance = NSAppearance(named: .aqua)
        default: NSApp.appearance = nil
        }
    }

    @discardableResult
    func newWindow(restore: Bool = false) -> BrowserController {
        let c = BrowserController(restore: restore)
        controllers.append(c)
        c.onClose = { [weak self] c in self?.controllers.removeAll { $0 === c } }
        c.showWindow()
        return c
    }

    func application(_ app: NSApplication, open urls: [URL]) {
        let web = urls.filter { $0.scheme == "http" || $0.scheme == "https" || $0.isFileURL }
        guard ready else { pendingURLs += web; return }
        for u in web { (active ?? newWindow()).addTab(url: u) }
    }

    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        if !flag { newWindow(restore: false) }
        return true
    }
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }
    func applicationWillTerminate(_ n: Notification) { controllers.forEach { $0.saveSession() } }

    // MARK: Menu
    func item(_ title: String, _ sel: Selector, _ key: String = "", _ mods: NSEvent.ModifierFlags = [.command]) -> NSMenuItem {
        let i = NSMenuItem(title: title, action: sel, keyEquivalent: key)
        i.keyEquivalentModifierMask = mods; i.target = self; return i
    }
    func sub(_ title: String, _ items: [NSMenuItem]) -> NSMenuItem {
        let m = NSMenu(title: title); items.forEach { m.addItem($0) }
        let i = NSMenuItem(title: title, action: nil, keyEquivalent: ""); i.submenu = m; return i
    }

    func buildMenu() {
        let main = NSMenu()
        let appItems: [NSMenuItem] = [
            item("Islamic Browser সম্পর্কে", #selector(NSApplication.orderFrontStandardAboutPanel(_:))),
            .separator(),
            item("আপডেট আছে কিনা দেখুন...", #selector(checkUpdate)),
            item("পাসওয়ার্ড ম্যানেজার", #selector(openPasswords), "p", [.command, .option]),
            item("সেটিংস...", #selector(openSettings), ","),
            .separator(),
            item("Islamic Browser লুকান", #selector(NSApplication.hide(_:)), "h"),
            item("বন্ধ করুন", #selector(NSApplication.terminate(_:)), "q"),
        ]
        appItems[0].target = NSApp; appItems[6].target = NSApp; appItems[7].target = NSApp
        main.addItem(sub("Islamic Browser", appItems))

        main.addItem(sub("ফাইল", [
            item("নতুন ট্যাব", #selector(newTab), "t"),
            item("নতুন উইন্ডো", #selector(newWin), "n"),
            item("ট্যাব বন্ধ করুন", #selector(closeTab), "w"),
            item("বন্ধ করা ট্যাব আবার খুলুন", #selector(reopenTab), "t", [.command, .shift]),
            item("প্রিন্ট...", #selector(printPage), "p"),
            .separator(),
            item("ঠিকানা বারে যান", #selector(focusAddress), "l"),
        ]))
        let edit: [NSMenuItem] = [
            NSMenuItem(title: "কাট", action: #selector(NSText.cut(_:)), keyEquivalent: "x"),
            NSMenuItem(title: "কপি", action: #selector(NSText.copy(_:)), keyEquivalent: "c"),
            NSMenuItem(title: "পেস্ট", action: #selector(NSText.paste(_:)), keyEquivalent: "v"),
            NSMenuItem(title: "সব সিলেক্ট", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a"),
            .separator(),
            item("পেজে খুঁজুন...", #selector(find), "f"),
        ]
        main.addItem(sub("এডিট", edit))
        main.addItem(sub("ভিউ", [
            item("রিলোড", #selector(reload), "r"),
            item("জুম বাড়ান", #selector(zoomIn), "="),
            item("জুম কমান", #selector(zoomOut), "-"),
            item("আসল সাইজ", #selector(zoomReset), "0"),
        ]))
        historyMenu.delegate = self
        let hm = NSMenuItem(title: "হিস্ট্রি", action: nil, keyEquivalent: ""); hm.submenu = historyMenu
        main.addItem(hm)
        bookmarksMenu.delegate = self
        let bm = NSMenuItem(title: "বুকমার্ক", action: nil, keyEquivalent: ""); bm.submenu = bookmarksMenu
        main.addItem(bm)
        main.addItem(sub("উইন্ডো", [
            item("মিনিমাইজ", #selector(NSWindow.miniaturize(_:)), "m"),
            item("পরের ট্যাব", #selector(nextTab), "\t", [.control]),
            item("আগের ট্যাব", #selector(prevTab), "\t", [.control, .shift]),
        ]))
        NSApp.mainMenu = main
        NSApp.windowsMenu = main.items.last?.submenu
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        if menu === historyMenu {
            menu.removeAllItems()
            menu.addItem(item("পেছনে", #selector(back), "["))
            menu.addItem(item("সামনে", #selector(forward), "]"))
            menu.addItem(item("হোম", #selector(goHome), "h", [.command, .shift]))
            menu.addItem(.separator())
            menu.addItem(item("সব হিস্ট্রি দেখুন", #selector(openHistory), "y"))
            menu.addItem(item("ডাউনলোড", #selector(openDownloads), "j", [.command, .shift]))
            let recent = Store.history.suffix(15).reversed()
            if !recent.isEmpty { menu.addItem(.separator()) }
            for h in recent {
                let t = (h["Title"] ?? "").isEmpty ? (h["Url"] ?? "") : (h["Title"] ?? "")
                let i = NSMenuItem(title: String(t.prefix(50)), action: #selector(openBookmark(_:)), keyEquivalent: "")
                i.target = self; i.representedObject = h["Url"]; menu.addItem(i)
            }
            return
        }
        guard menu === bookmarksMenu else { return }
        menu.removeAllItems()
        menu.addItem(item("এই পেজ বুকমার্ক করুন / সরান", #selector(toggleBookmark), "d"))
        menu.addItem(item("Chrome থেকে বুকমার্ক ইমপোর্ট...", #selector(importBookmarks)))
        if !Store.bookmarks.isEmpty { menu.addItem(.separator()) }
        for b in Store.bookmarks.prefix(40) {
            let t = b["Title"].flatMap { $0.isEmpty ? nil : $0 } ?? b["Url"] ?? ""
            let i = NSMenuItem(title: String(t.prefix(50)), action: #selector(openBookmark(_:)), keyEquivalent: "")
            i.target = self; i.representedObject = b["Url"]; menu.addItem(i)
        }
    }

    @objc func checkUpdate() { Task { await Updater.run(userInitiated: true) } }
    @objc func newTab() { active?.addTab(url: nil); active?.focusAddress() }
    @objc func newWin() { newWindow(restore: false) }
    @objc func closeTab() { active?.closeCurrent() }
    @objc func reopenTab() { active?.reopenClosed() }
    @objc func focusAddress() { active?.focusAddress() }
    @objc func find() { active?.showFind() }
    @objc func reload() { active?.current?.webView.reload() }
    @objc func zoomIn() { active?.zoom(0.1) }
    @objc func zoomOut() { active?.zoom(-0.1) }
    @objc func zoomReset() { active?.zoom(0) }
    @objc func back() { active?.current?.webView.goBack() }
    @objc func forward() { active?.current?.webView.goForward() }
    @objc func goHome() { active?.current?.webView.load(URLRequest(url: Pages.home)) }
    @objc func printPage() { active?.printPage() }
    @objc func openDownloads() { (active ?? newWindow()).addTab(url: Pages.url("downloads.html")) }
    @objc func openHistory() { active?.addTab(url: Pages.url("history.html")) }
    @objc func openPasswords() { (active ?? newWindow()).addTab(url: Pages.url("passwords.html")) }
    @objc func importBookmarks() {
        let p = NSOpenPanel(); p.message = "Chrome থেকে এক্সপোর্ট করা বুকমার্ক (HTML) বাছুন"; p.allowedContentTypes = [.html]
        guard p.runModal() == .OK, let u = p.url else { return }
        let n = Importer.bookmarks(path: u.path)
        let a = NSAlert(); a.messageText = "\(n) টি বুকমার্ক ইমপোর্ট হয়েছে"; a.addButton(withTitle: "ঠিক আছে"); a.runModal()
    }
    @objc func openSettings() { (active ?? newWindow()).addTab(url: Pages.url("settings.html")) }
    @objc func toggleBookmark() { active?.toggleBookmark() }
    @objc func nextTab() { active?.cycleTab(1) }
    @objc func prevTab() { active?.cycleTab(-1) }
    @objc func openBookmark(_ s: NSMenuItem) {
        if let u = (s.representedObject as? String).flatMap(URL.init(string:)) { active?.addTab(url: u) }
    }

    /// CI-only hooks (inactive unless the env vars are set).
    func runTestHooks(_ c: BrowserController) {
        let env = ProcessInfo.processInfo.environment
        if let seed = env["IB_TEST_SEED"] {
            let p = seed.split(separator: "|", omittingEmptySubsequences: false).map(String.init)
            if p.count == 3 { Vault.upsert(p[0], p[1], p[2]) }
        }
        if let csv = env["IB_TEST_IMPORT_CSV"] {
            let r = Importer.passwords(path: csv)
            FileHandle.standardError.write(Data("IMPORT ok=\(r.ok) skipped=\(r.skipped)\n".utf8))
        }
        if let tabs = env["IB_TEST_TABS"] {
            for t in tabs.split(separator: ",") { if let u = URL(string: String(t)) { c.addTab(url: u) } }
        }
        if env["IB_TEST_PIN"] != nil {
            c.togglePin(1); c.togglePin(2); c.toggleMute(c.tabs.count - 1)
        }
        if env["IB_TEST_DRAG"] != nil {
            DispatchQueue.main.asyncAfter(deadline: .now() + 3) { c.moveTab(1, 3) }
        }
        if env["IB_TEST_MOVE"] != nil {
            DispatchQueue.main.asyncAfter(deadline: .now() + 4) { c.moveToNewWindow(c.tabs.count - 1) }
        }
    }
}
