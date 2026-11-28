// Meshmesh for macOS — window, input, menu, settings and updates.

import AppKit
import ApplicationServices
import ServiceManagement

let appVersion = "1.0.0"
let appRepo = "MustafaAswany/meshmesh"

// MARK: - Window + view

final class PetPanel: NSPanel {
    override var canBecomeKey: Bool { false }
    override var canBecomeMain: Bool { false }
}

final class PetView: NSView {
    weak var app: AppDelegate?
    override var isFlipped: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }

    override func draw(_ dirtyRect: NSRect) {
        guard let app = app, let ctx = NSGraphicsContext.current?.cgContext else { return }
        ctx.clear(bounds)
        app.pet.draw(ctx, scale: app.scale)
    }

    private var downMouse = NSPoint.zero, downOrigin = NSPoint.zero
    private var dragging = false

    override func mouseDown(with e: NSEvent) {
        guard let app = app, let win = window else { return }
        downMouse = NSEvent.mouseLocation; downOrigin = win.frame.origin; dragging = false
        let p = convert(e.locationInWindow, from: nil)
        if app.pet.hitHead(p.x / app.scale, p.y / app.scale) { app.pet.petting = true; app.pet.lastInput = app.pet.time }
    }
    override func mouseDragged(with e: NSEvent) {
        guard let win = window else { return }
        let m = NSEvent.mouseLocation
        if !dragging && (abs(m.x - downMouse.x) > 4 || abs(m.y - downMouse.y) > 4) { dragging = true; app?.pet.petting = false }
        if dragging { win.setFrameOrigin(NSPoint(x: downOrigin.x + m.x - downMouse.x, y: downOrigin.y + m.y - downMouse.y)) }
    }
    override func mouseUp(with e: NSEvent) {
        app?.pet.petting = false
        if dragging { dragging = false; app?.saveSettings() }
    }
    override func rightMouseDown(with e: NSEvent) {
        guard let app = app else { return }
        NSMenu.popUpContextMenu(app.buildMenu(), with: e, for: self)
    }
}

// MARK: - App

final class AppDelegate: NSObject, NSApplicationDelegate {
    let pet = Pet(macLabels: true)
    var panel: PetPanel!
    var view: PetView!
    var statusItem: NSStatusItem!
    var timer: Timer?
    var lastTick = CACurrentMediaTime()
    var frame = 0

    // settings
    var sizeIndex = 1
    let sizes: [F] = [0.7, 1.0, 1.3, 1.7, 2.2]
    var scale: F { sizes[sizeIndex] }
    var opacity = 100
    var onTop = true
    var arabic = true
    var locked = false

    // input
    var monitors: [Any] = []
    var keyMonitorsTrusted = false
    var lastMouse = NSEvent.mouseLocation
    var moveAcc: F = 0
    var downMods = Set<Int>()
    var lastWheel = 0.0

    // updates
    var updateTag: String?
    var updateURL: URL?
    var updating = false

    func T(_ en: String, _ ar: String) -> String { arabic ? ar : en }

    func applicationDidFinishLaunching(_ n: Notification) {
        loadSettings()
        let size = NSSize(width: Pet.BW * scale, height: Pet.BH * scale)
        panel = PetPanel(contentRect: NSRect(origin: .zero, size: size), styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.isMovableByWindowBackground = false
        panel.hidesOnDeactivate = false
        panel.isReleasedWhenClosed = false
        view = PetView(frame: NSRect(origin: .zero, size: size))
        view.app = self
        view.wantsLayer = true
        panel.contentView = view

        let d = UserDefaults.standard
        if d.object(forKey: "x") != nil, isOnScreen(NSPoint(x: d.double(forKey: "x"), y: d.double(forKey: "y")), size) {
            panel.setFrameOrigin(NSPoint(x: d.double(forKey: "x"), y: d.double(forKey: "y")))
        } else if let vf = NSScreen.main?.visibleFrame {
            panel.setFrameOrigin(NSPoint(x: vf.maxX - size.width - 24, y: vf.minY + 8))
        }
        applyLevel()
        panel.alphaValue = F(opacity) / 100
        panel.orderFrontRegardless()

        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.variableLength)
        statusItem.button?.image = makeIcon(size: 20)
        statusItem.button?.toolTip = "Meshmesh"
        statusItem.menu = buildMenu()

        installMonitors()
        if !AXIsProcessTrusted() {
            let opts = [kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary
            _ = AXIsProcessTrustedWithOptions(opts)
        }

        let t = Timer(timeInterval: 1.0 / 60.0, repeats: true) { [weak self] _ in self?.tick() }
        RunLoop.main.add(t, forMode: .common)
        timer = t

        DispatchQueue.main.asyncAfter(deadline: .now() + 8) { [weak self] in self?.checkForUpdate(manual: false) }
        Timer.scheduledTimer(withTimeInterval: 6 * 3600, repeats: true) { [weak self] _ in self?.checkForUpdate(manual: false) }
    }

    func isOnScreen(_ p: NSPoint, _ s: NSSize) -> Bool {
        let r = NSRect(origin: p, size: s)
        return NSScreen.screens.contains { $0.frame.intersects(r.insetBy(dx: s.width * 0.3, dy: s.height * 0.3)) }
    }

    // Above everything, or just above the desktop icons (under every normal window).
    func applyLevel() {
        if onTop {
            panel.level = .floating
            panel.collectionBehavior = [.canJoinAllSpaces, .stationary, .fullScreenAuxiliary, .ignoresCycle]
        } else {
            panel.level = NSWindow.Level(rawValue: Int(CGWindowLevelForKey(.desktopIconWindow)) + 1)
            panel.collectionBehavior = [.canJoinAllSpaces, .stationary, .ignoresCycle]
        }
        panel.ignoresMouseEvents = locked
    }

    func applySize() {
        let size = NSSize(width: Pet.BW * scale, height: Pet.BH * scale)
        let f = panel.frame
        panel.setFrame(NSRect(x: f.maxX - size.width, y: f.minY, width: size.width, height: size.height), display: true)
        view.frame = NSRect(origin: .zero, size: size)
        view.needsDisplay = true
    }

    // MARK: input

    func installMonitors() {
        for m in monitors { NSEvent.removeMonitor(m) }
        monitors.removeAll()
        let keyMask: NSEvent.EventTypeMask = [.keyDown, .keyUp, .flagsChanged]
        if let g = NSEvent.addGlobalMonitorForEvents(matching: keyMask, handler: { [weak self] e in self?.handleKey(e) }) { monitors.append(g) }
        if let l = NSEvent.addLocalMonitorForEvents(matching: keyMask, handler: { [weak self] e in self?.handleKey(e); return e }) { monitors.append(l) }
        if let w = NSEvent.addGlobalMonitorForEvents(matching: [.scrollWheel], handler: { [weak self] e in self?.handleScroll(e) }) { monitors.append(w) }
        if let w = NSEvent.addLocalMonitorForEvents(matching: [.scrollWheel], handler: { [weak self] e in self?.handleScroll(e); return e }) { monitors.append(w) }
        keyMonitorsTrusted = AXIsProcessTrusted()
    }

    func handleScroll(_ e: NSEvent) {
        let now = CACurrentMediaTime()
        if now - lastWheel < 0.05 || e.scrollingDeltaY == 0 { return }
        lastWheel = now
        pet.wheel(e.scrollingDeltaY > 0 ? -1 : 1)
    }

    // device-dependent modifier bits (left/right)
    static let modBits: [UInt16: UInt] = [0x38: 0x02, 0x3C: 0x04, 0x3B: 0x01, 0x3E: 0x2000, 0x3A: 0x20, 0x3D: 0x40, 0x37: 0x08, 0x36: 0x10]

    func handleKey(_ e: NSEvent) {
        let code = e.keyCode
        guard let vk = AppDelegate.macToVK[code] else { return }
        switch e.type {
        case .keyDown:
            if e.modifierFlags.contains([.command, .option]) && code == 0x25 { setLocked(!locked); return }
            var label: String? = nil
            if let ch = e.charactersIgnoringModifiers, ch.count == 1, let u = ch.unicodeScalars.first, u.value > 32, u.value < 0xF700 {
                label = ch.uppercased()
            }
            pet.keyDown(vk, label, countsForAnger: !e.isARepeat)
        case .keyUp:
            pet.keyUp(vk)
        case .flagsChanged:
            if code == 0x39 { // caps lock: tap
                pet.keyDown(vk, nil)
                DispatchQueue.main.asyncAfter(deadline: .now() + 0.12) { [weak self] in self?.pet.keyUp(vk) }
                return
            }
            guard let bit = AppDelegate.modBits[code] else { return }
            let down = (e.modifierFlags.rawValue & bit) != 0
            if down { pet.keyDown(vk, nil, countsForAnger: false) } else { pet.keyUp(vk) }
        default: break
        }
    }

    func tick() {
        let now = CACurrentMediaTime()
        let dt = F(now - lastTick); lastTick = now

        let m = NSEvent.mouseLocation
        let moved = abs(m.x - lastMouse.x) + abs(m.y - lastMouse.y)
        if moved > 0 { moveAcc += moved; if moveAcc > 10 { pet.mouseActivity(); moveAcc = 0 } } else { moveAcc = max(0, moveAcc - 0.5) }
        lastMouse = m

        let b = NSEvent.pressedMouseButtons
        let l = b & 1 != 0, r = b & 2 != 0, mid = b & 4 != 0
        if (l && !pet.btnL) || (r && !pet.btnR) || (mid && !pet.btnM) { pet.mouseActivity() }
        pet.btnL = l; pet.btnR = r; pet.btnM = mid

        var all = NSRect.null
        for s in NSScreen.screens { all = all.union(s.frame) }
        if !all.isNull && all.width > 0 {
            let nx = (m.x - all.minX) / all.width * 2 - 1
            let ny = 1 - (m.y - all.minY) / all.height * 2
            pet.mouseOffTarget = P(max(-1, min(1, nx)), max(-1, min(1, ny)))
        }
        let f = panel.frame
        let hx = f.minX + (Pet.CX + Pet.OX) * scale, hy = f.maxY - Pet.HY * scale
        let dx = m.x - hx, dy = hy - m.y
        let dist = sqrt(dx * dx + dy * dy)
        if dist < 1 { pet.gazeTarget = .zero } else {
            let amt = min(1, dist / (220 * scale))
            pet.gazeTarget = P(dx / dist * amt, dy / dist * amt)
        }

        pet.update(dt)
        frame += 1
        let draw = pet.busy || (pet.asleep ? frame % 6 == 0 : frame % 2 == 0)
        if draw { view.needsDisplay = true }

        if frame % 120 == 0 && !keyMonitorsTrusted && AXIsProcessTrusted() { installMonitors(); statusItem.menu = buildMenu() }
    }

    func setLocked(_ v: Bool) {
        locked = v
        panel.ignoresMouseEvents = v
        statusItem.menu = buildMenu()
    }

    // MARK: menu

    final class Action: NSObject {
        let run: () -> Void
        init(_ r: @escaping () -> Void) { run = r }
        @objc func fire(_ s: Any?) { run() }
    }
    var actions: [Action] = []

    func item(_ title: String, checked: Bool = false, _ run: @escaping () -> Void) -> NSMenuItem {
        let a = Action(run); actions.append(a)
        let i = NSMenuItem(title: title, action: #selector(Action.fire(_:)), keyEquivalent: "")
        i.target = a; i.state = checked ? .on : .off
        return i
    }
    func sub(_ title: String, _ names: [String], _ current: Int, _ pick: @escaping (Int) -> Void) -> NSMenuItem {
        let parent = NSMenuItem(title: title, action: nil, keyEquivalent: "")
        let m = NSMenu()
        for (i, n) in names.enumerated() {
            m.addItem(item(n, checked: i == current) { [weak self] in pick(i); self?.saveSettings(); self?.refresh() })
        }
        parent.submenu = m
        return parent
    }

    func refresh() {
        statusItem.menu = buildMenu()
        statusItem.button?.image = makeIcon(size: 20)
        view.needsDisplay = true
    }

    func buildMenu() -> NSMenu {
        actions.removeAll()
        let menu = NSMenu()
        menu.userInterfaceLayoutDirection = arabic ? .rightToLeft : .leftToRight
        let coats = pet.currentCoats
        menu.addItem(sub(T("Character", "الشكل"), arabic ? Pet.speciesAr : Pet.speciesEn, pet.species) { [weak self] i in self?.pet.species = i; self?.pet.coatIndex = 0 })
        menu.addItem(sub(T("Color", "اللون"), coats.map { arabic ? $0.nameAr : $0.name }, pet.coatIndex) { [weak self] i in self?.pet.coatIndex = i })
        menu.addItem(sub(T("Keyboard color", "لون الكيبورد"), Pet.boards.map { arabic ? $0.nameAr : $0.name }, pet.boardIndex) { [weak self] i in self?.pet.boardIndex = i })
        let sizeNames = arabic ? ["صغير جدًا", "صغير", "متوسط", "كبير", "كبير جدًا"] : ["Mini", "Small", "Medium", "Large", "Huge"]
        menu.addItem(sub(T("Size", "الحجم"), sizeNames, sizeIndex) { [weak self] i in self?.sizeIndex = i; self?.applySize() })
        let opv = [100, 80, 60, 40]
        menu.addItem(sub(T("Opacity", "الشفافية"), opv.map { "\($0)%" }, opv.firstIndex(of: opacity) ?? 0) { [weak self] i in self?.opacity = opv[i]; self?.panel.alphaValue = F(opv[i]) / 100 })
        menu.addItem(sub(T("Show", "مكان الظهور"), [T("Above all programs", "فوق كل البرامج"), T("On the desktop only", "على الديسكتوب بس")], onTop ? 0 : 1) { [weak self] i in self?.onTop = i == 0; self?.applyLevel() })
        menu.addItem(.separator())
        menu.addItem(item(T("Gets angry when you type fast", "تتعصب لما تكتب بسرعة"), checked: pet.angerOn) { [weak self] in
            guard let s = self else { return }; s.pet.angerOn.toggle(); s.saveSettings(); s.refresh() })
        menu.addItem(item(T("Privacy mode (hide key names)", "وضع الخصوصية (إخفاء أسماء الزراير)"), checked: pet.privacy) { [weak self] in
            guard let s = self else { return }; s.pet.privacy.toggle(); s.saveSettings(); s.refresh() })
        menu.addItem(item(T("Lock - clicks pass through (⌘⌥L)", "قفل - الكليك يعدّي من خلالها (⌘⌥L)"), checked: locked) { [weak self] in
            guard let s = self else { return }; s.setLocked(!s.locked) })
        if #available(macOS 13.0, *) {
            let on = SMAppService.mainApp.status == .enabled
            menu.addItem(item(T("Open at login", "التشغيل مع فتح الجهاز"), checked: on) { [weak self] in
                do { if on { try SMAppService.mainApp.unregister() } else { try SMAppService.mainApp.register() } } catch {}
                self?.refresh() })
        }
        if !AXIsProcessTrusted() {
            menu.addItem(item(T("⚠︎ Allow keyboard access…", "⚠︎ اسمح بقراءة الكيبورد…")) {
                if let u = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility") { NSWorkspace.shared.open(u) }
            })
        }
        menu.addItem(.separator())
        menu.addItem(sub("اللغة / Language", ["العربية", "English"], arabic ? 0 : 1) { [weak self] i in self?.arabic = i == 0 })
        if let tag = updateTag {
            menu.addItem(item(T("Update to ", "حدّث لـ ") + tag) { [weak self] in self?.startUpdate(announce: true) })
        } else {
            menu.addItem(item(T("Check for updates", "دوّر على تحديث")) { [weak self] in self?.checkForUpdate(manual: true) })
        }
        menu.addItem(item(T("Meshmesh ", "مشمش ") + "v" + appVersion) {
            if let u = URL(string: "https://github.com/" + appRepo) { NSWorkspace.shared.open(u) }
        })
        menu.addItem(item(T("Uninstall Meshmesh…", "إلغاء التثبيت…")) { [weak self] in self?.uninstall() })
        menu.addItem(item(T("Quit", "خروج")) { NSApp.terminate(nil) })
        return menu
    }

    func makeIcon(size: F) -> NSImage {
        let p = Pet(macLabels: true)
        p.species = pet.species; p.coatIndex = pet.coatIndex
        p.update(0.01)
        let s: F = size / 185
        let img = NSImage(size: NSSize(width: size, height: size), flipped: true) { _ in
            guard let ctx = NSGraphicsContext.current?.cgContext else { return false }
            ctx.translateBy(x: size / 2 - (Pet.CX + Pet.OX) * s, y: size / 2 - (p.species == 2 ? 92 : 96) * s)
            p.draw(ctx, scale: s)
            return true
        }
        return img
    }

    // MARK: settings

    func loadSettings() {
        let d = UserDefaults.standard
        if d.object(forKey: "species") != nil { pet.species = max(0, min(Pet.allCoats.count - 1, d.integer(forKey: "species"))) }
        pet.coatIndex = d.integer(forKey: "coat"); if pet.coatIndex >= pet.currentCoats.count { pet.coatIndex = 0 }
        pet.boardIndex = max(0, min(Pet.boards.count - 1, d.integer(forKey: "board")))
        if d.object(forKey: "size") != nil { sizeIndex = max(0, min(sizes.count - 1, d.integer(forKey: "size"))) }
        if d.object(forKey: "opacity") != nil { opacity = d.integer(forKey: "opacity") }
        if d.object(forKey: "ontop") != nil { onTop = d.bool(forKey: "ontop") }
        if d.object(forKey: "lang") != nil { arabic = d.string(forKey: "lang") != "en" }
        if d.object(forKey: "anger") != nil { pet.angerOn = d.bool(forKey: "anger") }
        pet.privacy = d.bool(forKey: "privacy")
    }

    func saveSettings() {
        let d = UserDefaults.standard
        d.set(pet.species, forKey: "species"); d.set(pet.coatIndex, forKey: "coat"); d.set(pet.boardIndex, forKey: "board")
        d.set(sizeIndex, forKey: "size"); d.set(opacity, forKey: "opacity"); d.set(onTop, forKey: "ontop")
        d.set(arabic ? "ar" : "en", forKey: "lang"); d.set(pet.angerOn, forKey: "anger"); d.set(pet.privacy, forKey: "privacy")
        if let f = panel?.frame { d.set(Double(f.minX), forKey: "x"); d.set(Double(f.minY), forKey: "y") }
    }

    func applicationWillTerminate(_ n: Notification) { saveSettings() }

    // Removes the login item and settings, moves the app to the Trash and quits.
    func uninstall() {
        let a = NSAlert()
        a.messageText = T("Remove Meshmesh from this Mac?", "متأكد إنك عايز تمسح مشمش من الجهاز؟")
        a.addButton(withTitle: T("Remove", "امسح"))
        a.addButton(withTitle: T("Cancel", "إلغاء"))
        NSApp.activate(ignoringOtherApps: true)
        guard a.runModal() == .alertFirstButtonReturn else { return }
        if #available(macOS 13.0, *) { try? SMAppService.mainApp.unregister() }
        if let id = Bundle.main.bundleIdentifier { UserDefaults.standard.removePersistentDomain(forName: id) }
        try? FileManager.default.trashItem(at: Bundle.main.bundleURL, resultingItemURL: nil)
        exit(0)
    }

    // MARK: updates (GitHub Releases)

    static func parseVer(_ v: String) -> [Int] {
        let parts = v.trimmingCharacters(in: CharacterSet(charactersIn: "vV")).split(separator: ".")
        return (0..<3).map { i in i < parts.count ? Int(parts[i].prefix { $0.isNumber }) ?? 0 : 0 }
    }
    static func newer(_ a: String, than b: String) -> Bool {
        let x = parseVer(a), y = parseVer(b)
        for i in 0..<3 where x[i] != y[i] { return x[i] > y[i] }
        return false
    }

    func notify(_ text: String) {
        statusItem.button?.toolTip = text
        let a = NSAlert(); a.messageText = T("Meshmesh", "مشمش"); a.informativeText = text
        NSApp.activate(ignoringOtherApps: true); a.runModal()
    }

    func checkForUpdate(manual: Bool) {
        if updating { return }
        guard let url = URL(string: "https://api.github.com/repos/\(appRepo)/releases/latest") else { return }
        var req = URLRequest(url: url); req.setValue("Meshmesh/\(appVersion)", forHTTPHeaderField: "User-Agent")
        URLSession.shared.dataTask(with: req) { [weak self] data, _, err in
            var tag: String?, dl: URL?
            if let data = data, let j = try? JSONSerialization.jsonObject(with: data) as? [String: Any] {
                tag = j["tag_name"] as? String
                for a in (j["assets"] as? [[String: Any]]) ?? [] where (a["name"] as? String) == "Meshmesh-mac.zip" {
                    dl = (a["browser_download_url"] as? String).flatMap { URL(string: $0) }
                }
            }
            DispatchQueue.main.async {
                guard let s = self else { return }
                if let tag = tag, let dl = dl, AppDelegate.newer(tag, than: appVersion) {
                    s.updateTag = tag; s.updateURL = dl
                    s.statusItem.menu = s.buildMenu()
                    s.startUpdate(announce: manual)
                } else if manual {
                    s.notify(err != nil || tag == nil ? s.T("Couldn't check for updates. Check your internet.", "معرفتش أدوّر على تحديث. اتأكد من النت.")
                                                     : s.T("You have the latest version (v\(appVersion)).", "عندك آخر نسخة (v\(appVersion))."))
                }
            }
        }.resume()
    }

    // Downloads the new app, swaps it in place of this one and relaunches.
    func startUpdate(announce: Bool) {
        guard !updating, let url = updateURL else { return }
        updating = true
        statusItem.button?.toolTip = T("Downloading update…", "بنزّل التحديث…")
        URLSession.shared.downloadTask(with: url) { [weak self] tmp, _, err in
            var failure: String? = err?.localizedDescription
            let fm = FileManager.default
            let dest = Bundle.main.bundleURL
            if failure == nil, let tmp = tmp {
                do {
                    let work = fm.temporaryDirectory.appendingPathComponent("meshmesh-update-\(UUID().uuidString)")
                    try fm.createDirectory(at: work, withIntermediateDirectories: true)
                    let zip = work.appendingPathComponent("u.zip")
                    try fm.moveItem(at: tmp, to: zip)
                    let p = Process()
                    p.executableURL = URL(fileURLWithPath: "/usr/bin/ditto")
                    p.arguments = ["-x", "-k", zip.path, work.path]
                    try p.run(); p.waitUntilExit()
                    let fresh = work.appendingPathComponent("Meshmesh.app")
                    guard fm.fileExists(atPath: fresh.path) else { throw NSError(domain: "Meshmesh", code: 1, userInfo: [NSLocalizedDescriptionKey: "bad download"]) }
                    let old = dest.deletingLastPathComponent().appendingPathComponent(".Meshmesh-old.app")
                    try? fm.removeItem(at: old)
                    try fm.moveItem(at: dest, to: old)
                    do { try fm.moveItem(at: fresh, to: dest) } catch { try? fm.moveItem(at: old, to: dest); throw error }
                    try? fm.removeItem(at: old)
                    try? fm.removeItem(at: work)
                } catch { failure = error.localizedDescription }
            }
            DispatchQueue.main.async {
                guard let s = self else { return }
                if let f = failure {
                    s.updating = false
                    if announce { s.notify(s.T("Update failed: ", "التحديث فشل: ") + f) }
                    return
                }
                s.saveSettings()
                let p = Process()
                p.executableURL = URL(fileURLWithPath: "/bin/sh")
                p.arguments = ["-c", "sleep 1; /usr/bin/open \"$0\"", dest.path]
                try? p.run()
                NSApp.terminate(nil)
            }
        }.resume()
    }

    // MARK: key codes (macOS virtual key code -> Windows virtual-key code used by the shared layout)

    static let macToVK: [UInt16: Int] = [
        0x00: 0x41, 0x01: 0x53, 0x02: 0x44, 0x03: 0x46, 0x04: 0x48, 0x05: 0x47, 0x06: 0x5A, 0x07: 0x58, 0x08: 0x43, 0x09: 0x56,
        0x0A: 0xC0, 0x0B: 0x42, 0x0C: 0x51, 0x0D: 0x57, 0x0E: 0x45, 0x0F: 0x52, 0x10: 0x59, 0x11: 0x54,
        0x12: 0x31, 0x13: 0x32, 0x14: 0x33, 0x15: 0x34, 0x16: 0x36, 0x17: 0x35, 0x18: 0xBB, 0x19: 0x39, 0x1A: 0x37, 0x1B: 0xBD,
        0x1C: 0x38, 0x1D: 0x30, 0x1E: 0xDD, 0x1F: 0x4F, 0x20: 0x55, 0x21: 0xDB, 0x22: 0x49, 0x23: 0x50, 0x24: 0x0D, 0x25: 0x4C,
        0x26: 0x4A, 0x27: 0xDE, 0x28: 0x4B, 0x29: 0xBA, 0x2A: 0xDC, 0x2B: 0xBC, 0x2C: 0xBF, 0x2D: 0x4E, 0x2E: 0x4D, 0x2F: 0xBE,
        0x30: 0x09, 0x31: 0x20, 0x32: 0xC0, 0x33: 0x08, 0x35: 0x1B,
        0x37: 0xA4, 0x36: 0xA5, 0x38: 0xA0, 0x3C: 0xA1, 0x39: 0x14, 0x3A: 0x5B, 0x3D: 0x5C, 0x3B: 0xA2, 0x3E: 0xA3,
        0x7A: 0x70, 0x78: 0x71, 0x63: 0x72, 0x76: 0x73, 0x60: 0x74, 0x61: 0x75, 0x62: 0x76, 0x64: 0x77, 0x65: 0x78, 0x6D: 0x79,
        0x67: 0x7A, 0x6F: 0x7B,
        0x7B: 0x25, 0x7C: 0x27, 0x7D: 0x28, 0x7E: 0x26, 0x75: 0x2E, 0x73: 0x24, 0x77: 0x23, 0x74: 0x21, 0x79: 0x22,
        0x52: 0x60, 0x53: 0x61, 0x54: 0x62, 0x55: 0x63, 0x56: 0x64, 0x57: 0x65, 0x58: 0x66, 0x59: 0x67, 0x5B: 0x68, 0x5C: 0x69,
        0x4C: 0x0D, 0x45: 0x6B, 0x4E: 0x6D, 0x43: 0x6A, 0x4B: 0x6F, 0x41: 0x6E,
    ]
}

// MARK: - entry point

// Developer preview: Meshmesh --snapshot out.png scenario species coat board scale
let args = CommandLine.arguments
if args.count >= 4 && args[1] == "--snapshot" {
    let p = Pet(macLabels: true)
    let out = args[2], scen = args[3]
    func arg(_ i: Int) -> Int { args.count > i ? Int(args[i]) ?? 0 : 0 }
    p.species = arg(4); p.coatIndex = arg(5); p.boardIndex = arg(6)
    let sc: F = args.count > 7 ? F(Double(args[7]) ?? 2) : 2
    p.update(0.016)
    if scen == "type" { p.gazeTarget = P(-0.6, 0.7); p.keyDown(0x41, "A"); p.keyDown(0x4B, "K"); for _ in 0..<20 { p.update(0.016) } }
    else if scen == "angry" {
        p.gazeTarget = P(0.2, 0.8)
        for i in 0..<90 { if i % 2 == 0 { p.keyUp(0x41); p.keyUp(0x4B); p.keyDown(i % 4 == 0 ? 0x41 : 0x4B, i % 4 == 0 ? "A" : "K") }; p.update(0.016) }
    }
    else if scen == "mouse" { p.gazeTarget = P(0.9, -0.3); p.mouseOffTarget = P(0.8, -0.7); p.btnL = true; p.mouseActivity(); p.keyDown(0xA0, nil); for _ in 0..<40 { p.update(0.016) } }
    else { for _ in 0..<30 { p.update(0.016) } }
    let w = Int(Pet.BW * sc), h = Int(Pet.BH * sc)
    let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: w, pixelsHigh: h, bitsPerSample: 8, samplesPerPixel: 4, hasAlpha: true,
                               isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
    NSGraphicsContext.saveGraphicsState()
    let gc = NSGraphicsContext(bitmapImageRep: rep)!
    NSGraphicsContext.current = gc
    let ctx = gc.cgContext
    ctx.setFillColor(CGColor(srgbRed: 0.925, green: 0.933, blue: 0.957, alpha: 1))
    ctx.fill(CGRect(x: 0, y: 0, width: w, height: h))
    ctx.translateBy(x: 0, y: CGFloat(h)); ctx.scaleBy(x: 1, y: -1)
    p.draw(ctx, scale: sc)
    NSGraphicsContext.restoreGraphicsState()
    try? rep.representation(using: .png, properties: [:])?.write(to: URL(fileURLWithPath: out))
    exit(0)
}

let app = NSApplication.shared
let delegate = AppDelegate()
app.delegate = delegate
app.setActivationPolicy(.accessory)
app.run()
