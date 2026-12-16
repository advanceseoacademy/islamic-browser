import Cocoa
import WebKit
import LocalAuthentication

// MARK: Palette
extension NSColor {
    static func hex(_ v: UInt32, _ a: CGFloat = 1) -> NSColor {
        NSColor(srgbRed: CGFloat((v >> 16) & 255) / 255, green: CGFloat((v >> 8) & 255) / 255, blue: CGFloat(v & 255) / 255, alpha: a)
    }
    static func dyn(_ light: NSColor, _ dark: NSColor) -> NSColor {
        NSColor(name: nil) { a in a.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua ? dark : light }
    }
}
enum Palette {
    static let strip = NSColor.dyn(.hex(0xD3E3DA), .hex(0x0A1612))
    static let tabActive = NSColor.dyn(.hex(0xF3F7F4), .hex(0x20312A))
    static let toolbar = NSColor.dyn(.hex(0xF3F7F4), .hex(0x20312A))
    static let field = NSColor.dyn(.hex(0xE0EBE5), .hex(0x2E433A))
    static let text = NSColor.dyn(.hex(0x13322A), .hex(0xE3F0EA))
    static let dim = NSColor.dyn(.hex(0x5E7A70), .hex(0x8FB0A2))
    static let gold = NSColor.hex(0xD4AF37)
    static let green = NSColor.hex(0x14705A)
}

// MARK: Tab bar (custom drawn)
final class TabBarView: NSView {
    struct Item { var title: String; var pinned: Bool; var muted: Bool; var icon: NSImage? = nil }
    var items: [Item] = [] { didSet { needsDisplay = true } }
    var selected = 0 { didSet { needsDisplay = true } }
    var onSelect: ((Int) -> Void)?, onClose: ((Int) -> Void)?, onNew: (() -> Void)?
    var onContext: ((Int, NSEvent) -> Void)?
    var onMove: ((Int, Int) -> Void)?
    var dragFrom: Int?
    var dragStartX: CGFloat = 0, dragging = false
    override var isFlipped: Bool { true }

    let inset: CGFloat = 8, plusW: CGFloat = 36, pinW: CGFloat = 46
    var normalW: CGFloat {
        let pins = items.filter { $0.pinned }.count
        let n = CGFloat(max(items.count - pins, 1))
        return min(220, max(56, (bounds.width - inset - plusW - 8 - CGFloat(pins) * pinW) / n))
    }
    func tabRect(_ i: Int) -> NSRect {
        var x = inset
        for j in 0..<i { x += items[j].pinned ? pinW : normalW }
        return NSRect(x: x, y: 6, width: items[i].pinned ? pinW : normalW, height: bounds.height - 6)
    }
    func closeRect(_ i: Int) -> NSRect { let r = tabRect(i); return NSRect(x: r.maxX - 26, y: r.minY + (r.height - 18) / 2, width: 18, height: 18) }
    func plusRect() -> NSRect {
        let x = items.indices.last.map { tabRect($0).maxX } ?? inset
        return NSRect(x: x + 4, y: 9, width: 26, height: 22)
    }
    func canClose(_ i: Int) -> Bool { !items[i].pinned && normalW >= 70 }

    static func glyph(_ name: String, _ color: NSColor, _ pt: CGFloat = 11) -> NSImage? {
        guard let img = NSImage(systemSymbolName: name, accessibilityDescription: nil)?.withSymbolConfiguration(.init(pointSize: pt, weight: .regular)) else { return nil }
        return NSImage(size: img.size, flipped: false) { r in img.draw(in: r); color.set(); r.fill(using: .sourceAtop); return true }
    }

    override func draw(_ dirty: NSRect) {
        Palette.strip.setFill(); bounds.fill()
        let para = NSMutableParagraphStyle(); para.lineBreakMode = .byTruncatingTail
        for (i, it) in items.enumerated() {
            let r = tabRect(i)
            let sel = i == selected
            if sel {
                Palette.tabActive.setFill()
                NSBezierPath(roundedRect: NSRect(x: r.minX + 2, y: r.minY, width: r.width - 4, height: r.height + 10), xRadius: 9, yRadius: 9).fill()
                Palette.gold.setFill()
                NSBezierPath(roundedRect: NSRect(x: r.minX + 14, y: r.minY, width: r.width - 28, height: 2.5), xRadius: 1, yRadius: 1).fill()
            } else if i + 1 < items.count && i + 1 != selected {
                Palette.dim.withAlphaComponent(0.35).setFill()
                NSRect(x: r.maxX - 0.5, y: r.minY + 10, width: 1, height: r.height - 20).fill()
            }
            if it.pinned {
                if let ic = it.icon {
                    ic.draw(in: NSRect(x: r.midX - 9, y: r.minY + (r.height - 18) / 2 + 1, width: 18, height: 18), from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
                    if it.muted, let g = TabBarView.glyph("speaker.slash.fill", Palette.gold, 9) {
                        g.draw(in: NSRect(x: r.midX + 3, y: r.maxY - 16, width: g.size.width, height: g.size.height), from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
                    }
                    continue
                }
                // icon-only: first letter in a green disc
                let d = NSRect(x: r.midX - 11, y: r.minY + (r.height - 22) / 2 + 1, width: 22, height: 22)
                Palette.green.setFill(); NSBezierPath(ovalIn: d).fill()
                let ch = String(it.title.first(where: { $0.isLetter || $0.isNumber }) ?? "•").uppercased()
                let a: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 12, weight: .bold), .foregroundColor: NSColor.white]
                let sz = (ch as NSString).size(withAttributes: a)
                (ch as NSString).draw(at: NSPoint(x: d.midX - sz.width / 2, y: d.midY - sz.height / 2), withAttributes: a)
                if it.muted, let g = TabBarView.glyph("speaker.slash.fill", Palette.gold, 9) {
                    g.draw(in: NSRect(x: d.maxX - 4, y: d.maxY - 6, width: g.size.width, height: g.size.height), from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
                }
                continue
            }
            let attrs: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 12), .foregroundColor: sel ? Palette.text : Palette.dim, .paragraphStyle: para]
            let showClose = normalW >= 70
            var tw = r.width - (showClose ? 66 : 48)
            if it.muted { tw -= 18 }
            let iconRect = NSRect(x: r.minX + 14, y: r.minY + (r.height - 16) / 2 + 1, width: 16, height: 16)
            if let ic = it.icon { ic.draw(in: iconRect, from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil) }
            else if let g = TabBarView.glyph("globe", Palette.dim, 12) { g.draw(in: NSRect(x: iconRect.minX + 1, y: iconRect.minY + 1, width: g.size.width, height: g.size.height), from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil) }
            (it.title as NSString).draw(in: NSRect(x: r.minX + 36, y: r.minY + (r.height - 16) / 2, width: tw, height: 16), withAttributes: attrs)
            if it.muted, let g = TabBarView.glyph("speaker.slash.fill", Palette.gold) {
                g.draw(in: NSRect(x: r.minX + 36 + tw + 2, y: r.midY - g.size.height / 2 + 2, width: g.size.width, height: g.size.height), from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
            }
            if showClose {
                let c = closeRect(i)
                ("✕" as NSString).draw(at: NSPoint(x: c.minX + 4, y: c.minY + 1), withAttributes: [.font: NSFont.systemFont(ofSize: 11), .foregroundColor: Palette.dim])
            }
        }
        ("+" as NSString).draw(at: NSPoint(x: plusRect().minX + 6, y: plusRect().minY - 1),
                               withAttributes: [.font: NSFont.systemFont(ofSize: 20, weight: .light), .foregroundColor: Palette.dim])
    }

    func hit(_ p: NSPoint) -> Int? { items.indices.first { tabRect($0).contains(p) } }

    override func mouseDown(with e: NSEvent) {
        let p = convert(e.locationInWindow, from: nil)
        if let i = hit(p) {
            if canClose(i) && closeRect(i).insetBy(dx: -3, dy: -3).contains(p) { onClose?(i) }
            else { onSelect?(i); dragFrom = i; dragStartX = p.x; dragging = false }
        } else if plusRect().insetBy(dx: -4, dy: -4).contains(p) { onNew?() }
        else if e.clickCount == 2 { onNew?() }
    }
    override func mouseDragged(with e: NSEvent) {
        guard var from = dragFrom, items.indices.contains(from) else { return }
        let x = convert(e.locationInWindow, from: nil).x
        if !dragging && abs(x - dragStartX) > 6 { dragging = true }
        guard dragging, !items.isEmpty else { return }
        var to = x < tabRect(0).minX ? 0 : items.count - 1
        for j in items.indices { let r = tabRect(j); if x >= r.minX && x < r.maxX + 2 { to = j; break } }
        let pins = items.filter { $0.pinned }.count
        to = items[from].pinned ? min(to, pins - 1) : max(to, pins)
        if items.indices.contains(to), to != from { onMove?(from, to); from = to; dragFrom = to }
    }
    override func mouseUp(with e: NSEvent) { dragFrom = nil; dragging = false }
    override func rightMouseDown(with e: NSEvent) {
        if let i = hit(convert(e.locationInWindow, from: nil)) { onContext?(i, e) }
    }
    override func otherMouseDown(with e: NSEvent) {
        if e.buttonNumber == 2, let i = hit(convert(e.locationInWindow, from: nil)) { onClose?(i) }
    }
}

final class FlippedView: NSView { override var isFlipped: Bool { true } }

/// Dropdown under the address bar (past searches, history, bookmarks, live suggestions).
final class SuggestView: NSView {
    struct Row { var text: String; var value: String; var kind: String }   // kind: T typed search, G go-to, S suggestion, H history, B bookmark
    static let rowH: CGFloat = 32
    var rows: [Row] = [] { didSet { needsDisplay = true } }
    var selected = -1 { didSet { needsDisplay = true } }
    var onPick: ((Row) -> Void)?
    override var isFlipped: Bool { true }
    override var acceptsFirstResponder: Bool { false }

    static func icon(_ kind: String) -> NSImage? {
        let name = ["S": "magnifyingglass", "T": "magnifyingglass", "G": "globe", "H": "clock", "B": "star"][kind] ?? "magnifyingglass"
        guard let img = NSImage(systemSymbolName: name, accessibilityDescription: nil)?.withSymbolConfiguration(.init(pointSize: 12, weight: .regular)) else { return nil }
        return NSImage(size: img.size, flipped: false) { r in img.draw(in: r); Palette.dim.set(); r.fill(using: .sourceAtop); return true }
    }

    override func draw(_ dirty: NSRect) {
        let path = NSBezierPath(roundedRect: bounds.insetBy(dx: 0.5, dy: 0.5), xRadius: 14, yRadius: 14)
        Palette.tabActive.setFill(); path.fill()
        Palette.dim.withAlphaComponent(0.4).setStroke(); path.lineWidth = 1; path.stroke()
        let para = NSMutableParagraphStyle(); para.lineBreakMode = .byTruncatingTail
        for (i, row) in rows.enumerated() {
            let rr = NSRect(x: 6, y: 6 + CGFloat(i) * SuggestView.rowH, width: bounds.width - 12, height: SuggestView.rowH)
            if i == selected { Palette.field.setFill(); NSBezierPath(roundedRect: rr, xRadius: 8, yRadius: 8).fill() }
            if let ic = SuggestView.icon(row.kind) {
                ic.draw(in: NSRect(x: rr.minX + 10, y: rr.midY - ic.size.height / 2, width: ic.size.width, height: ic.size.height),
                        from: .zero, operation: .sourceOver, fraction: 1, respectFlipped: true, hints: nil)
            }
            let hasSub = row.kind == "H" || row.kind == "B"
            let tw = hasSub ? (rr.width - 44) * 0.55 : rr.width - 44
            (row.text as NSString).draw(in: NSRect(x: rr.minX + 36, y: rr.midY - 8, width: tw, height: 17),
                withAttributes: [.font: NSFont.systemFont(ofSize: 13), .foregroundColor: Palette.text, .paragraphStyle: para])
            if hasSub {
                (row.value as NSString).draw(in: NSRect(x: rr.minX + 36 + tw + 10, y: rr.midY - 7, width: rr.width - 44 - tw - 10, height: 15),
                    withAttributes: [.font: NSFont.systemFont(ofSize: 11.5), .foregroundColor: Palette.dim, .paragraphStyle: para])
            }
        }
    }
    override func mouseDown(with e: NSEvent) {
        let p = convert(e.locationInWindow, from: nil)
        let i = Int((p.y - 6) / SuggestView.rowH)
        if rows.indices.contains(i) { onPick?(rows[i]) }
    }
}

final class RootView: NSView {
    weak var owner: BrowserController?
    override var isFlipped: Bool { true }
    override func resizeSubviews(withOldSize o: NSSize) { super.resizeSubviews(withOldSize: o); owner?.layoutAll() }
    override func viewDidChangeEffectiveAppearance() { super.viewDidChangeEffectiveAppearance(); owner?.applyColors() }
}

// MARK: Tab model
final class Tab {
    let webView: WKWebView
    var pendingURL: URL?
    var pinned = false
    var muted = false
    var favicon: NSImage?
    var title = "নতুন ট্যাব"
    var shownURL: String?       // overrides the address bar (blocked pages)
    var obs: [NSKeyValueObservation] = []
    init(_ w: WKWebView) { webView = w }
}

/// Avoids the retain cycle WKUserContentController -> handler.
final class WeakHandler: NSObject, WKScriptMessageHandler {
    weak var target: WKScriptMessageHandler?
    init(_ t: WKScriptMessageHandler) { target = t }
    func userContentController(_ c: WKUserContentController, didReceive m: WKScriptMessage) { target?.userContentController(c, didReceive: m) }
}

// MARK: Window controller
final class BrowserController: NSObject, NSWindowDelegate, WKNavigationDelegate, WKUIDelegate, WKScriptMessageHandler, WKDownloadDelegate, NSTextFieldDelegate {
    let window: NSWindow
    let root = RootView()
    let tabBar = TabBarView()
    let toolbar = FlippedView()
    let container = FlippedView()
    let progress = NSView()
    let findBar = FlippedView()
    let findField = NSTextField()
    let addressPill = FlippedView()
    let address = NSTextField()
    let chip = NSButton(title: "", target: nil, action: nil)
    var backBtn: NSButton!, fwdBtn: NSButton!, reloadBtn: NSButton!, homeBtn: NSButton!, starBtn: NSButton!
    var tabs: [Tab] = []
    var selected = 0
    var closed: [URL] = []
    var onClose: ((BrowserController) -> Void)?
    var progressFraction: CGFloat = 0
    let suggest = SuggestView()
    let saveBar = FlippedView()
    let saveLabel = NSTextField(labelWithString: "")
    var saveButtons: [NSButton] = []
    var pendingSave: (origin: String, user: String, pass: String)?
    var typed = ""
    var suggestTask: Task<Void, Never>?
    var sid = 0

    var current: Tab? { tabs.indices.contains(selected) ? tabs[selected] : nil }

    init(restore: Bool) {
        window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1280, height: 820),
                          styleMask: [.titled, .closable, .miniaturizable, .resizable], backing: .buffered, defer: false)
        super.init()
        window.title = "Islamic Browser"
        window.minSize = NSSize(width: 640, height: 420)
        window.delegate = self
        window.isReleasedWhenClosed = false
        if let vf = NSScreen.main?.visibleFrame { window.setContentSize(NSSize(width: min(1280, vf.width - 40), height: min(820, vf.height - 60))) }
        window.center()
        root.owner = self
        window.contentView = root
        buildChrome()
        PrayerManager.shared.onChange = { [weak self] in self?.updateChip() }
        if restore, Store.settings.RestoreTabs, let s = Store.loadSession() {
            for (i, t) in s.tabs.enumerated() {
                let url = (t["Url"] as? String).flatMap(URL.init(string:))
                let tab = addTab(url: url, select: false, lazy: i != s.selected)
                tab.title = (t["Title"] as? String) ?? tab.title
                tab.pinned = (t["Pinned"] as? Bool) ?? false
                tab.favicon = Favicons.cached(for: url)
            }
            select(min(max(s.selected, 0), tabs.count - 1))
        } else {
            addTab(url: nil)
        }
        updateChip()
        if let q = ProcessInfo.processInfo.environment["IB_TEST_SUGGEST"] {   // CI screenshot hook
            DispatchQueue.main.asyncAfter(deadline: .now() + 3) { [weak self] in
                guard let self else { return }
                self.window.makeFirstResponder(self.address); self.address.stringValue = q; self.typed = q; self.scheduleSuggest()
                DispatchQueue.main.asyncAfter(deadline: .now() + 3) { self.moveSel(2) }
            }
        }
    }

    func showWindow() { window.makeKeyAndOrderFront(nil); NSApp.activate(ignoringOtherApps: true); layoutAll() }

    // MARK: Chrome
    func symbol(_ name: String, _ sel: Selector) -> NSButton {
        let b = NSButton(image: NSImage(systemSymbolName: name, accessibilityDescription: nil) ?? NSImage(), target: self, action: sel)
        b.isBordered = false; b.imagePosition = .imageOnly; b.contentTintColor = Palette.text
        b.bezelStyle = .regularSquare
        return b
    }

    func buildChrome() {
        root.addSubview(container); root.addSubview(findBar); root.addSubview(toolbar); root.addSubview(tabBar); root.addSubview(progress)
        tabBar.onSelect = { [weak self] in self?.select($0) }
        tabBar.onClose = { [weak self] in self?.closeTab($0) }
        tabBar.onNew = { [weak self] in self?.addTab(url: nil); self?.focusAddress() }
        tabBar.onContext = { [weak self] i, e in self?.tabMenu(i, e) }
        tabBar.onMove = { [weak self] from, to in self?.moveTab(from, to) }

        backBtn = symbol("chevron.left", #selector(goBack)); fwdBtn = symbol("chevron.right", #selector(goForward))
        reloadBtn = symbol("arrow.clockwise", #selector(reloadOrStop)); homeBtn = symbol("house", #selector(goHome))
        starBtn = symbol("star", #selector(starClicked))
        [backBtn, fwdBtn, reloadBtn, homeBtn, starBtn].forEach { toolbar.addSubview($0!) }

        addressPill.wantsLayer = true; addressPill.layer?.cornerRadius = 16
        toolbar.addSubview(addressPill)
        address.isBordered = false; address.drawsBackground = false; address.focusRingType = .none
        address.font = .systemFont(ofSize: 13); address.placeholderString = "সার্চ করুন বা ঠিকানা লিখুন"
        address.target = self; address.action = #selector(addressEntered); address.delegate = self
        address.lineBreakMode = .byTruncatingTail; address.cell?.isScrollable = true
        addressPill.addSubview(address)

        chip.isBordered = false; chip.bezelStyle = .regularSquare; chip.refusesFirstResponder = true
        chip.wantsLayer = true; chip.layer?.cornerRadius = 15
        toolbar.addSubview(chip)

        progress.wantsLayer = true; progress.isHidden = true
        findBar.isHidden = true
        findField.placeholderString = "পেজে খুঁজুন..."; findField.target = self; findField.action = #selector(findNext)
        findBar.addSubview(findField)
        for (i, (sym, sel)) in [("chevron.up", #selector(findPrev)), ("chevron.down", #selector(findNext)), ("xmark", #selector(hideFind))].enumerated() {
            let b = symbol(sym, sel); b.tag = 100 + i; findBar.addSubview(b)
        }
        root.addSubview(saveBar); saveBar.isHidden = true
        saveLabel.font = .systemFont(ofSize: 13); saveBar.addSubview(saveLabel)
        for (i, (title, sel)) in [("সংরক্ষণ করুন", #selector(saveYes)), ("এখন না", #selector(saveNo)), ("এই সাইটের জন্য কখনো না", #selector(saveNever))].enumerated() {
            let b = NSButton(title: title, target: self, action: sel); b.bezelStyle = .rounded; b.tag = i; saveBar.addSubview(b); saveButtons.append(b)
        }
        root.addSubview(suggest); suggest.isHidden = true
        suggest.onPick = { [weak self] r in
            guard let self else { return }
            self.address.stringValue = r.value; self.hideSuggest(); self.addressEntered()
        }
        applyColors()
    }

    func applyColors() {
        root.effectiveAppearance.performAsCurrentDrawingAppearance {
            root.wantsLayer = true
            toolbar.wantsLayer = true; toolbar.layer?.backgroundColor = Palette.toolbar.cgColor
            findBar.wantsLayer = true; findBar.layer?.backgroundColor = Palette.toolbar.cgColor
            saveBar.wantsLayer = true; saveBar.layer?.backgroundColor = Palette.field.cgColor
            addressPill.layer?.backgroundColor = Palette.field.cgColor
            chip.layer?.backgroundColor = Palette.green.withAlphaComponent(0.16).cgColor
            progress.layer?.backgroundColor = Palette.gold.cgColor
        }
        address.textColor = Palette.text
        [backBtn, fwdBtn, reloadBtn, homeBtn].forEach { $0?.contentTintColor = Palette.text }
        tabBar.needsDisplay = true
    }

    func layoutAll() {
        guard backBtn != nil, starBtn != nil else { return }
        let w = root.bounds.width, h = root.bounds.height
        tabBar.frame = NSRect(x: 0, y: 0, width: w, height: 40)
        toolbar.frame = NSRect(x: 0, y: 40, width: w, height: 46)
        var y: CGFloat = 86
        findBar.frame = NSRect(x: 0, y: y, width: w, height: 34)
        if !findBar.isHidden {
            y += 34
            findField.frame = NSRect(x: 12, y: 5, width: 260, height: 24)
            for (i, tag) in [100, 101, 102].enumerated() { findBar.viewWithTag(tag)?.frame = NSRect(x: 282 + CGFloat(i) * 32, y: 2, width: 30, height: 30) }
        }
        if !saveBar.isHidden {
            saveBar.frame = NSRect(x: 0, y: y, width: w, height: 42); y += 42
            saveLabel.sizeToFit(); saveLabel.frame = NSRect(x: 14, y: 12, width: min(saveLabel.frame.width, max(100, w - 520)), height: 18)
            var bx = saveLabel.frame.maxX + 16
            for b in saveButtons { b.sizeToFit(); b.frame = NSRect(x: bx, y: 8, width: b.frame.width + 8, height: 26); bx += b.frame.width + 8 }
        }
        container.frame = NSRect(x: 0, y: y, width: w, height: max(0, h - y))
        progress.frame = NSRect(x: 0, y: 84, width: w * progressFraction, height: 2)

        var x: CGFloat = 12
        for b in [backBtn!, fwdBtn!, reloadBtn!, homeBtn!] { b.frame = NSRect(x: x, y: 8, width: 30, height: 30); x += 34 }
        starBtn.frame = NSRect(x: w - 44, y: 8, width: 30, height: 30)
        var right = w - 52
        chip.isHidden = !Store.settings.Chip
        if Store.settings.Chip { chip.frame = NSRect(x: right - 240, y: 8, width: 240, height: 30); right -= 250 }
        addressPill.frame = NSRect(x: x + 6, y: 7, width: max(120, right - x - 6), height: 32)
        address.frame = NSRect(x: 16, y: 6, width: addressPill.frame.width - 32, height: 20)
        tabBar.needsDisplay = true
        positionSuggest()
    }

    func updateChip() {
        chip.attributedTitle = NSAttributedString(string: PrayerManager.shared.chipText, attributes: [
            .font: NSFont.systemFont(ofSize: 11.5, weight: .semibold), .foregroundColor: Palette.green])
        layoutAll()
    }

    func updateChrome() {
        guard let t = current else { return }
        let wv = t.webView
        backBtn.isEnabled = wv.canGoBack; fwdBtn.isEnabled = wv.canGoForward
        backBtn.alphaValue = wv.canGoBack ? 1 : 0.35; fwdBtn.alphaValue = wv.canGoForward ? 1 : 0.35
        reloadBtn.image = NSImage(systemSymbolName: wv.isLoading ? "xmark" : "arrow.clockwise", accessibilityDescription: nil)
        if address.currentEditor() == nil {
            if let s = t.shownURL { address.stringValue = s }
            else if let u = wv.url ?? t.pendingURL, u.scheme != Pages.scheme { address.stringValue = u.absoluteString }
            else { address.stringValue = "" }
        }
        let url = (wv.url ?? t.pendingURL)?.absoluteString ?? ""
        let marked = Store.bookmarks.contains { $0["Url"] == url }
        starBtn.image = NSImage(systemSymbolName: marked ? "star.fill" : "star", accessibilityDescription: nil)
        starBtn.contentTintColor = marked ? Palette.gold : Palette.text
        progressFraction = wv.isLoading ? CGFloat(max(0.06, wv.estimatedProgress)) : 0
        progress.isHidden = !wv.isLoading
        window.title = t.title.isEmpty ? "Islamic Browser" : t.title
        tabBar.items = tabs.map { .init(title: $0.title.isEmpty ? "নতুন ট্যাব" : $0.title, pinned: $0.pinned, muted: $0.muted, icon: $0.favicon) }
        tabBar.selected = selected
        layoutAll()
    }

    // MARK: Tabs
    func makeWebView() -> WKWebView {
        let c = WKWebViewConfiguration()
        c.setURLSchemeHandler(PagesHandler(), forURLScheme: Pages.scheme)
        c.applicationNameForUserAgent = "Version/17.0 Safari/605.1.15"
        let u = c.userContentController
        u.addUserScript(WKUserScript(source: Pages.shim, injectionTime: .atDocumentStart, forMainFrameOnly: true))
        u.add(WeakHandler(self), name: "ib")
        u.addUserScript(WKUserScript(source: PasswordScript.source, injectionTime: .atDocumentStart, forMainFrameOnly: true, in: PasswordScript.world))
        u.add(WeakHandler(self), contentWorld: PasswordScript.world, name: "pm")
        if Store.settings.Blocker, let r = Blocker.adRules { u.add(r) }
        let w = WKWebView(frame: .zero, configuration: c)
        w.navigationDelegate = self; w.uiDelegate = self
        w.allowsBackForwardNavigationGestures = true
        if #available(macOS 13.3, *) { w.isInspectable = true }
        w.autoresizingMask = [.width, .height]
        return w
    }

    @discardableResult
    func addTab(url: URL?, select sel: Bool = true, lazy: Bool = false, at index: Int? = nil) -> Tab {
        let tab = Tab(makeWebView())
        let target = url ?? Pages.home
        if lazy { tab.pendingURL = target } else { tab.webView.load(URLRequest(url: target)) }
        tab.obs = [
            tab.webView.observe(\.title) { [weak self, weak tab] w, _ in
                guard let self, let tab, let t = w.title, !t.isEmpty else { return }
                tab.title = t; self.updateChrome()
            },
            tab.webView.observe(\.url) { [weak self] _, _ in self?.updateChrome() },
            tab.webView.observe(\.estimatedProgress) { [weak self] _, _ in self?.updateChrome() },
            tab.webView.observe(\.isLoading) { [weak self] _, _ in self?.updateChrome() },
            tab.webView.observe(\.canGoBack) { [weak self] _, _ in self?.updateChrome() },
        ]
        if let i = index, i <= tabs.count { tabs.insert(tab, at: i) } else { tabs.append(tab) }
        if sel { select(tabs.firstIndex { $0 === tab }!) } else { updateChrome() }
        if sel && url == nil { focusAddress() }
        return tab
    }

    func select(_ i: Int) {
        guard tabs.indices.contains(i) else { return }
        hideSuggest()
        container.subviews.forEach { $0.removeFromSuperview() }
        selected = i
        let t = tabs[i]
        t.webView.frame = container.bounds
        container.addSubview(t.webView)
        if let p = t.pendingURL { t.pendingURL = nil; t.webView.load(URLRequest(url: p)) }
        window.makeFirstResponder(t.webView)
        updateChrome(); saveSession()
    }

    func closeTab(_ i: Int) {
        guard tabs.indices.contains(i) else { return }
        let t = tabs[i]
        if let u = t.webView.url ?? t.pendingURL, u.scheme != Pages.scheme { closed.append(u) }
        t.webView.stopLoading()
        detach(t)
        t.webView.removeFromSuperview()
        tabs.remove(at: i)
        if tabs.isEmpty { window.close(); return }
        select(min(i, tabs.count - 1))
    }
    func detach(_ t: Tab) {
        let u = t.webView.configuration.userContentController
        u.removeScriptMessageHandler(forName: "ib")
        u.removeScriptMessageHandler(forName: "pm", contentWorld: PasswordScript.world)
    }
    func printPage() {
        guard let w = current?.webView else { return }
        let op = w.printOperation(with: NSPrintInfo.shared)
        op.view?.frame = w.bounds
        op.runModal(for: window, delegate: nil, didRun: nil, contextInfo: nil)
    }
    func selectTabNumber(_ n: Int) {
        guard !tabs.isEmpty else { return }
        select(n >= 9 ? tabs.count - 1 : min(n - 1, tabs.count - 1))
    }
    func closeCurrent() { closeTab(selected) }
    func reopenClosed() { if let u = closed.popLast() { addTab(url: u) } }
    func cycleTab(_ d: Int) { guard !tabs.isEmpty else { return }; select((selected + d + tabs.count) % tabs.count) }

    func tabMenu(_ i: Int, _ e: NSEvent) {
        let m = NSMenu()
        func add(_ t: String, _ f: @escaping () -> Void) { m.addItem(ClosureItem(t, f)) }
        add("রিলোড") { [weak self] in self?.tabs[safe: i]?.webView.reload() }
        add("ডুপ্লিকেট") { [weak self] in
            guard let self, let u = self.tabs[safe: i]?.webView.url else { return }
            self.addTab(url: u, at: i + 1)
        }
        add(tabs[safe: i]?.pinned == true ? "পিন সরান" : "পিন করুন") { [weak self] in self?.togglePin(i) }
        add(tabs[safe: i]?.muted == true ? "ট্যাব আনমিউট করুন" : "ট্যাব মিউট করুন") { [weak self] in self?.toggleMute(i) }
        add("নতুন উইন্ডোতে সরান") { [weak self] in self?.moveToNewWindow(i) }
        m.addItem(.separator())
        add("ট্যাব বন্ধ করুন") { [weak self] in self?.closeTab(i) }
        add("অন্য ট্যাব বন্ধ করুন") { [weak self] in
            guard let self, let keep = self.tabs[safe: i] else { return }
            for j in self.tabs.indices.reversed() where self.tabs[j] !== keep && !self.tabs[j].pinned { self.closeTab(j) }
        }
        add("ডানদিকের ট্যাব বন্ধ করুন") { [weak self] in
            guard let self else { return }
            while self.tabs.count > i + 1 { self.closeTab(self.tabs.count - 1) }
        }
        NSMenu.popUpContextMenu(m, with: e, for: tabBar)
    }

    func moveTab(_ from: Int, _ to: Int) {
        guard tabs.indices.contains(from), tabs.indices.contains(to), from != to else { return }
        let cur = current
        let t = tabs.remove(at: from); tabs.insert(t, at: to)
        if let c = cur, let k = tabs.firstIndex(where: { $0 === c }) { selected = k }
        updateChrome(); saveSession()
    }
    func togglePin(_ i: Int) {
        guard tabs.indices.contains(i) else { return }
        let cur = current, t = tabs[i]
        t.pinned.toggle()
        tabs.remove(at: i)
        tabs.insert(t, at: tabs.filter { $0.pinned }.count)
        if let c = cur, let k = tabs.firstIndex(where: { $0 === c }) { selected = k }
        updateChrome(); saveSession()
    }
    func applyMute(_ t: Tab) {
        let sel = NSSelectorFromString("_setPageMuted:")
        guard t.webView.responds(to: sel), let imp = t.webView.method(for: sel) else { return }
        typealias F = @convention(c) (AnyObject, Selector, UInt) -> Void
        unsafeBitCast(imp, to: F.self)(t.webView, sel, t.muted ? 1 : 0)
    }
    func toggleMute(_ i: Int) {
        guard tabs.indices.contains(i) else { return }
        tabs[i].muted.toggle(); applyMute(tabs[i]); updateChrome()
    }
    func moveToNewWindow(_ i: Int) {
        guard tabs.indices.contains(i), let app = NSApp.delegate as? AppDelegate else { return }
        let t = tabs[i]
        guard let u = t.webView.url ?? t.pendingURL else { return }
        let c = app.newWindow(restore: false)
        c.current?.webView.load(URLRequest(url: u))
        closeTab(i)
    }

    // MARK: Session
    func saveSession() {
        guard !tabs.isEmpty else { return }
        let arr: [[String: Any]] = tabs.compactMap { t in
            guard let u = t.webView.url ?? t.pendingURL else { return nil }
            return ["Url": u.absoluteString, "Title": t.title, "Pinned": t.pinned]
        }
        Store.saveSession(tabs: arr, selected: min(selected, max(arr.count - 1, 0)))
    }

    // MARK: Actions
    @objc func goBack() { current?.webView.goBack() }
    @objc func goForward() { current?.webView.goForward() }
    @objc func reloadOrStop() { guard let w = current?.webView else { return }; if w.isLoading { w.stopLoading() } else { w.reload() } }
    @objc func goHome() { current?.webView.load(URLRequest(url: Pages.home)) }
    @objc func starClicked() { toggleBookmark() }
    func focusAddress() { window.makeFirstResponder(address); address.selectText(nil) }
    func zoom(_ d: CGFloat) {
        guard let w = current?.webView else { return }
        w.pageZoom = d == 0 ? 1 : min(3, max(0.3, w.pageZoom + d))
    }
    func toggleBookmark() {
        guard let t = current, let u = t.webView.url?.absoluteString, t.webView.url?.scheme != Pages.scheme else { return }
        if let i = Store.bookmarks.firstIndex(where: { $0["Url"] == u }) { Store.bookmarks.remove(at: i) }
        else { Store.bookmarks.insert(["Title": t.title, "Url": u], at: 0) }
        Store.saveBookmarks(); updateChrome()
    }

    @objc func addressEntered() {
        let s = address.stringValue.trimmingCharacters(in: .whitespacesAndNewlines)
        hideSuggest()
        guard !s.isEmpty, let w = current?.webView else { return }
        current?.shownURL = nil
        w.load(URLRequest(url: resolve(s)))
        window.makeFirstResponder(w)
    }
    func resolve(_ s: String) -> URL {
        let lower = s.lowercased()
        if lower.hasPrefix("http://") || lower.hasPrefix("https://") || lower.hasPrefix("file://"), let u = URL(string: s) { return u }
        // "site:https://…" and similar operators are searches, not hosts
        let isOperator = s.range(of: #"^[A-Za-z]+:(?!\d)"#, options: .regularExpression) != nil
        let looksHost = !s.contains(" ") && !isOperator && (s.contains(".") || s.hasPrefix("localhost"))
        if looksHost {
            let local = s.hasPrefix("localhost") || (s.first?.isNumber ?? false)
            if let u = URL(string: (local ? "http://" : "https://") + s) { return u }
        }
        return URL(string: Store.searchURL(s))!
    }
    func control(_ c: NSControl, textView: NSTextView, doCommandBy sel: Selector) -> Bool {
        if c === address, !suggest.isHidden {
            if sel == #selector(NSResponder.moveDown(_:)) { moveSel(1); return true }
            if sel == #selector(NSResponder.moveUp(_:)) { moveSel(-1); return true }
            if sel == #selector(NSResponder.cancelOperation(_:)) { address.stringValue = typed; hideSuggest(); return true }
        }
        if sel == #selector(NSResponder.cancelOperation(_:)), c === address {
            window.makeFirstResponder(current?.webView); updateChrome(); return true
        }
        return false
    }

    // MARK: Address bar suggestions
    func controlTextDidChange(_ n: Notification) {
        guard (n.object as? NSTextField) === address else { return }
        typed = address.stringValue; scheduleSuggest()
    }
    func controlTextDidEndEditing(_ n: Notification) {
        if (n.object as? NSTextField) === address { hideSuggest() }
    }
    func typedRow(_ q: String) -> SuggestView.Row {
        let urlLike = q.lowercased().hasPrefix("http://") || q.lowercased().hasPrefix("https://") || (!q.contains(" ") && q.range(of: #"^[A-Za-z]+:(?!\d)"#, options: .regularExpression) == nil && q.contains("."))
        return .init(text: q, value: q, kind: urlLike ? "G" : "T")
    }
    func scheduleSuggest() {
        suggestTask?.cancel()
        let q = typed.trimmingCharacters(in: .whitespaces)
        guard !q.isEmpty else { hideSuggest(); return }
        sid += 1; let my = sid
        showSuggest([typedRow(q)])
        suggestTask = Task { [weak self] in
            try? await Task.sleep(nanoseconds: 120_000_000)
            if Task.isCancelled { return }
            let res = await Pages.suggestions(for: q)
            await MainActor.run {
                guard let self, self.sid == my, self.address.currentEditor() != nil else { return }
                var rows = [self.typedRow(q)]
                for r in res {
                    let kind = r["kind"] ?? "S"
                    let value = kind == "S" ? (r["text"] ?? "") : (r["url"] ?? "")
                    if value.isEmpty || value.lowercased() == q.lowercased() { continue }
                    rows.append(.init(text: r["text"] ?? value, value: value, kind: kind))
                }
                self.showSuggest(rows)
            }
        }
    }
    func showSuggest(_ rows: [SuggestView.Row]) { suggest.rows = rows; suggest.selected = -1; suggest.isHidden = false; positionSuggest() }
    func hideSuggest() { suggestTask?.cancel(); sid += 1; suggest.isHidden = true }
    func positionSuggest() {
        guard !suggest.isHidden else { return }
        suggest.frame = NSRect(x: addressPill.frame.minX, y: toolbar.frame.maxY - 2, width: addressPill.frame.width,
                               height: CGFloat(suggest.rows.count) * SuggestView.rowH + 12)
    }
    func moveSel(_ d: Int) {
        let n = suggest.rows.count; guard n > 0 else { return }
        var i = suggest.selected + d
        if i < -1 { i = n - 1 } else if i >= n { i = -1 }
        suggest.selected = i
        address.stringValue = i >= 0 ? suggest.rows[i].value : typed
        (address.currentEditor() as? NSTextView)?.setSelectedRange(NSRange(location: address.stringValue.count, length: 0))
    }

    // Find in page
    func showFind() { findBar.isHidden = false; layoutAll(); window.makeFirstResponder(findField) }
    @objc func hideFind() { findBar.isHidden = true; layoutAll(); window.makeFirstResponder(current?.webView) }
    func runFind(backwards: Bool) {
        let q = findField.stringValue; guard !q.isEmpty, let w = current?.webView else { return }
        let cfg = WKFindConfiguration(); cfg.backwards = backwards; cfg.wraps = true; cfg.caseSensitive = false
        w.find(q, configuration: cfg) { _ in }
    }
    @objc func findNext() { runFind(backwards: false) }
    @objc func findPrev() { runFind(backwards: true) }

    // MARK: Window
    func windowWillClose(_ n: Notification) {
        saveSession()
        tabs.forEach { $0.webView.stopLoading(); detach($0) }
        onClose?(self)
    }
    func windowDidResize(_ n: Notification) { layoutAll() }

    // MARK: Messages from our own pages
    func userContentController(_ c: WKUserContentController, didReceive m: WKScriptMessage) {
        if m.name == "pm" { handlePm(m); return }
        guard m.frameInfo.securityOrigin.protocol == Pages.scheme, let d = m.body as? [String: Any], let type = d["type"] as? String,
              let wv = m.webView else { return }
        func reply(_ o: Any) {
            guard let data = try? JSONSerialization.data(withJSONObject: o), let s = String(data: data, encoding: .utf8) else { return }
            wv.evaluateJavaScript("window.__ibRecv(\(s))", completionHandler: nil)
        }
        switch type {
        case "getSettings":
            var o = Store.settings.dict; o["HasPin"] = Pin.has; o["ListSize"] = Blocker.listSize; reply(o)
        case "setPin":
            let ok = Pin.verify(d["old"] as? String) && Pin.set((d["pin"] as? String) ?? "")
            reply(["pinResult": ok ? "set" : "bad"]); var o = Store.settings.dict; o["HasPin"] = Pin.has; o["ListSize"] = Blocker.listSize; reply(o)
        case "removePin":
            let ok = Pin.verify(d["pin"] as? String); if ok { Pin.clear() }
            reply(["pinResult": ok ? "removed" : "bad"]); var o = Store.settings.dict; o["HasPin"] = Pin.has; o["ListSize"] = Blocker.listSize; reply(o)
        case "set":
            guard let k = d["key"] as? String, let v = d["value"] else { return }
            if k == "Blocker", (v as? Bool) == false, Pin.has, !Pin.verify(d["pin"] as? String) {
                reply(["pinResult": "bad"]); var o = Store.settings.dict; o["HasPin"] = Pin.has; o["ListSize"] = Blocker.listSize; reply(o); return
            }
            Store.settings.set(k, v); Store.saveSettings()
            if k == "Theme" { (NSApp.delegate as? AppDelegate)?.applyTheme() }
            if k == "Chip" { layoutAll() }
            if k == "Method" || k == "City" { Task { await PrayerManager.shared.refresh() } }
        case "search":
            if let q = d["q"] as? String, let u = URL(string: Store.searchURL(q)) { wv.load(URLRequest(url: u)) }
        case "go":
            if let s = d["url"] as? String, let u = URL(string: s), ["http", "https"].contains(u.scheme ?? "") { wv.load(URLRequest(url: u)) }
        case "suggest":
            let q = (d["q"] as? String) ?? "", id = (d["id"] as? Int) ?? 0
            Task { let s = await Pages.suggestions(for: q); await MainActor.run { reply(["suggestions": s, "id": id]) } }
        case "getHistory": reply(["history": Array(Store.history.reversed().prefix(500))])
        case "deleteHistory": if let u = d["url"] as? String { Store.history.removeAll { $0["Url"] == u }; Store.saveHistory() }
        case "clearHistory": Store.history.removeAll(); Store.saveHistory()
        case "getDownloads": reply(["downloads": DownloadManager.shared.json])
        case "clearDownloads": DownloadManager.shared.clear()
        case "openDownload", "revealDownload":
            if let path = d["path"] as? String, DownloadManager.shared.contains(path: path), FileManager.default.fileExists(atPath: path) {
                if type == "openDownload" { NSWorkspace.shared.open(URL(fileURLWithPath: path)) }
                else { NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: path)]) }
            }
        case "getPasswords":
            reply(["passwords": Vault.all().map { ["origin": $0.origin, "username": $0.username] }])
        case "revealPassword", "copyPassword":
            guard let o = d["origin"] as? String, let u = d["username"] as? String else { return }
            let copy = type == "copyPassword"
            Task { @MainActor in
                guard await Auth.confirm(copy ? "পাসওয়ার্ড কপি করতে" : "পাসওয়ার্ড দেখতে"), let pw = Vault.password(o, u) else { return }
                if copy { Auth.copySecret(pw); reply(["copied": true]) }
                else { reply(["reveal": ["origin": o, "username": u, "password": pw]]) }
            }
        case "deletePassword":
            if let o = d["origin"] as? String, let u = d["username"] as? String { Vault.delete(o, u) }
        case "addPassword":
            let o = Vault.origin(from: (d["origin"] as? String) ?? "")
            if !o.isEmpty, let p = d["password"] as? String, !p.isEmpty { Vault.upsert(o, (d["username"] as? String) ?? "", p) }
        case "importPasswords":
            Task { @MainActor in
                let panel = NSOpenPanel(); panel.message = "Chrome থেকে এক্সপোর্ট করা পাসওয়ার্ড CSV ফাইল বাছুন"
                panel.allowedContentTypes = [.commaSeparatedText, .plainText]
                guard panel.runModal() == .OK, let url = panel.url else { return }
                let (ok, skip) = Importer.passwords(path: url.path)
                let a = NSAlert(); a.messageText = "\(ok) টি পাসওয়ার্ড ইমপোর্ট হয়েছে" + (skip > 0 ? " (\(skip) টি বাদ গেছে)" : "")
                a.informativeText = "নিরাপত্তার জন্য ইমপোর্টের পর CSV ফাইলটি মুছে ফেলুন, কারণ এতে পাসওয়ার্ড সাধারণ টেক্সটে থাকে।"
                a.addButton(withTitle: "ঠিক আছে"); a.runModal()
                reply(["passwords": Vault.all().map { ["origin": $0.origin, "username": $0.username] }])
            }
        case "clearData":
            WKWebsiteDataStore.default().removeData(ofTypes: WKWebsiteDataStore.allWebsiteDataTypes(), modifiedSince: .distantPast) {
                Store.history.removeAll(); Store.saveHistory()
                reply(["done": "clear"])
            }
        default: break
        }
    }

    // MARK: Password save / autofill (traffic from ordinary web pages)
    static func originString(_ f: WKFrameInfo) -> String {
        let o = f.securityOrigin; var r = "\(o.protocol)://\(o.host)"
        let def = o.protocol == "https" ? 443 : 80
        if o.port != 0 && o.port != def { r += ":\(o.port)" }
        return r.lowercased()
    }
    func handlePm(_ m: WKScriptMessage) {
        guard let d = m.body as? [String: Any], let a = d["a"] as? String, let wv = m.webView, m.frameInfo.isMainFrame else { return }
        let so = m.frameInfo.securityOrigin
        let origin = BrowserController.originString(m.frameInfo)
        guard origin.hasPrefix("http") else { return }
        let secure = so.protocol == "https" || so.host == "localhost" || so.host == "127.0.0.1"
        switch a {
        case "req":
            guard Store.settings.AutoFill, secure, let c = Vault.best(origin),
                  let data = try? JSONSerialization.data(withJSONObject: ["u": c.user, "p": c.pass]), let js = String(data: data, encoding: .utf8) else { return }
            wv.evaluateJavaScript("window.__ibFill(\(js))", in: m.frameInfo, in: PasswordScript.world) { _ in }
        case "sub":
            guard Store.settings.SavePasswords, !Vault.never.contains(origin) else { return }
            let u = (d["u"] as? String) ?? "", p = (d["p"] as? String) ?? ""
            guard !p.isEmpty else { return }
            let exists = Vault.exists(origin, u)
            if exists, Vault.password(origin, u) == p { return }
            pendingSave = (origin, u, p)
            let host = URL(string: origin)?.host ?? origin
            saveLabel.stringValue = exists ? "\(host) এর পাসওয়ার্ড আপডেট করবেন? (\(u))" : "\(host) এর জন্য পাসওয়ার্ড সংরক্ষণ করবেন? (\(u.isEmpty ? "ইউজারনেম নেই" : u))"
            saveButtons[0].title = exists ? "আপডেট করুন" : "সংরক্ষণ করুন"
            saveBar.isHidden = false; layoutAll()
        default: break
        }
    }
    func hideSaveBar() { saveBar.isHidden = true; pendingSave = nil; layoutAll() }
    @objc func saveYes() { if let p = pendingSave { Vault.upsert(p.origin, p.user, p.pass) }; hideSaveBar() }
    @objc func saveNo() { hideSaveBar() }
    @objc func saveNever() { if let p = pendingSave { var n = Vault.never; n.insert(p.origin); Vault.never = n }; hideSaveBar() }

    // MARK: Navigation
    func webView(_ w: WKWebView, decidePolicyFor a: WKNavigationAction, decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        let tab = tabs.first { $0.webView === w }
        if let u = a.request.url, a.targetFrame?.isMainFrame ?? true, let host = u.host, ["http", "https"].contains(u.scheme ?? "") {
            if Blocker.isHaram(host) || Blocker.isBadSearch(u) {
                decisionHandler(.cancel)
                tab?.shownURL = u.absoluteString
                w.loadHTMLString(Blocker.isHaram(host) ? Blocker.page : Blocker.searchPage, baseURL: URL(string: "https://blocked.invalid/"))
                return
            }
            if let safe = Blocker.safeSearchURL(u) { decisionHandler(.cancel); w.load(URLRequest(url: safe)); return }
            if Blocker.needsYouTubeRestrict(host), a.request.value(forHTTPHeaderField: "YouTube-Restrict") == nil {
                decisionHandler(.cancel); var r = a.request; r.setValue("Strict", forHTTPHeaderField: "YouTube-Restrict"); w.load(r); return
            }
        }
        if (a.targetFrame?.isMainFrame ?? false), a.request.url?.host != "blocked.invalid" { tab?.shownURL = nil }
        decisionHandler(a.shouldPerformDownload ? .download : .allow)
    }
    func webView(_ w: WKWebView, decidePolicyFor r: WKNavigationResponse, decisionHandler: @escaping (WKNavigationResponsePolicy) -> Void) {
        decisionHandler(r.canShowMIMEType ? .allow : .download)
    }
    func refreshFavicon(_ t: Tab) {
        Task { [weak self] in
            let img = await Favicons.fetch(for: t.webView)
            await MainActor.run { if let img { t.favicon = img; self?.updateChrome() } }
        }
    }
    func webView(_ w: WKWebView, didFinish n: WKNavigation!) {
        if let t = tabs.first(where: { $0.webView === w }) { refreshFavicon(t) }
        guard let t = tabs.first(where: { $0.webView === w }), let u = w.url, ["http", "https"].contains(u.scheme ?? ""), t.shownURL == nil else { return }
        Store.addHistory(title: w.title ?? "", url: u.absoluteString)
        if t.muted { applyMute(t) }
        saveSession()
    }
    func webView(_ w: WKWebView, didFail n: WKNavigation!, withError e: Error) { showError(w, e) }
    func webView(_ w: WKWebView, didFailProvisionalNavigation n: WKNavigation!, withError e: Error) { showError(w, e) }
    func showError(_ w: WKWebView, _ e: Error) {
        let ns = e as NSError
        if ns.code == NSURLErrorCancelled || ns.code == 102 { return }
        let msg = ns.localizedDescription.replacingOccurrences(of: "<", with: "&lt;")
        w.loadHTMLString("<!doctype html><meta charset=utf-8><body style=\"font-family:-apple-system;text-align:center;padding-top:15vh;color:#888\"><h2>পেজ লোড করা যায়নি</h2><p>\(msg)</p></body>", baseURL: nil)
    }

    // Downloads
    func webView(_ w: WKWebView, navigationAction: WKNavigationAction, didBecome d: WKDownload) { d.delegate = self }
    func webView(_ w: WKWebView, navigationResponse: WKNavigationResponse, didBecome d: WKDownload) { d.delegate = self }
    func download(_ d: WKDownload, decideDestinationUsing r: URLResponse, suggestedFilename: String, completionHandler: @escaping (URL?) -> Void) {
        let dir = FileManager.default.urls(for: .downloadsDirectory, in: .userDomainMask)[0]
        var dest = dir.appendingPathComponent(suggestedFilename); var n = 1
        let base = dest.deletingPathExtension().lastPathComponent, ext = dest.pathExtension
        while FileManager.default.fileExists(atPath: dest.path) {
            dest = dir.appendingPathComponent(ext.isEmpty ? "\(base) (\(n))" : "\(base) (\(n)).\(ext)"); n += 1
        }
        DownloadManager.shared.add(id: dlId(d), name: dest.lastPathComponent, path: dest.path)
        completionHandler(dest)
    }
    func dlId(_ d: WKDownload) -> String { String(UInt(bitPattern: ObjectIdentifier(d).hashValue)) }
    func downloadDidFinish(_ d: WKDownload) {
        DownloadManager.shared.finish(id: dlId(d), state: "done")
        if let e = DownloadManager.shared.entries.first(where: { $0.id == dlId(d) }) {
            DistributedNotificationCenter.default().post(name: Notification.Name("com.apple.DownloadFileFinished"), object: e.path)
            NSApp.requestUserAttention(.informationalRequest)
        }
    }
    func download(_ d: WKDownload, didFailWithError e: Error, resumeData: Data?) { DownloadManager.shared.finish(id: dlId(d), state: "failed") }

    // MARK: UI delegate
    func webView(_ w: WKWebView, createWebViewWith c: WKWebViewConfiguration, for a: WKNavigationAction, windowFeatures: WKWindowFeatures) -> WKWebView? {
        if let u = a.request.url { addTab(url: u) }
        return nil
    }
    func webView(_ w: WKWebView, runJavaScriptAlertPanelWithMessage m: String, initiatedByFrame f: WKFrameInfo, completionHandler: @escaping () -> Void) {
        let a = NSAlert(); a.messageText = m; a.addButton(withTitle: "ঠিক আছে"); a.beginSheetModal(for: window) { _ in completionHandler() }
    }
    func webView(_ w: WKWebView, runJavaScriptConfirmPanelWithMessage m: String, initiatedByFrame f: WKFrameInfo, completionHandler: @escaping (Bool) -> Void) {
        let a = NSAlert(); a.messageText = m; a.addButton(withTitle: "ঠিক আছে"); a.addButton(withTitle: "বাতিল")
        a.beginSheetModal(for: window) { completionHandler($0 == .alertFirstButtonReturn) }
    }
    func webView(_ w: WKWebView, runJavaScriptTextInputPanelWithPrompt p: String, defaultText: String?, initiatedByFrame f: WKFrameInfo, completionHandler: @escaping (String?) -> Void) {
        let a = NSAlert(); a.messageText = p; a.addButton(withTitle: "ঠিক আছে"); a.addButton(withTitle: "বাতিল")
        let tf = NSTextField(frame: NSRect(x: 0, y: 0, width: 260, height: 24)); tf.stringValue = defaultText ?? ""; a.accessoryView = tf
        a.beginSheetModal(for: window) { completionHandler($0 == .alertFirstButtonReturn ? tf.stringValue : nil) }
    }
    func webView(_ w: WKWebView, runOpenPanelWith p: WKOpenPanelParameters, initiatedByFrame f: WKFrameInfo, completionHandler: @escaping ([URL]?) -> Void) {
        let o = NSOpenPanel(); o.allowsMultipleSelection = p.allowsMultipleSelection; o.canChooseDirectories = p.allowsDirectories
        o.beginSheetModal(for: window) { completionHandler($0 == .OK ? o.urls : nil) }
    }
}

final class ClosureItem: NSMenuItem {
    let fn: () -> Void
    init(_ t: String, _ f: @escaping () -> Void) {
        fn = f; super.init(title: t, action: #selector(run), keyEquivalent: ""); target = self
    }
    required init(coder: NSCoder) { fatalError() }
    @objc func run() { fn() }
}
extension Array { subscript(safe i: Int) -> Element? { indices.contains(i) ? self[i] : nil } }
