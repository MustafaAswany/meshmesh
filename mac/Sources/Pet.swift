// Meshmesh for macOS — the pet model and all of its drawing.
// A direct port of the Windows version (windows/Meshmesh.cs) so both look the same.
// Coordinates are y-down (the view is flipped), in "design units" of 370 x 292.

import AppKit

typealias F = CGFloat

// MARK: - Colors

struct RGBA {
    var r: F, g: F, b: F, a: F
    init(_ r: F, _ g: F, _ b: F, _ a: F = 1) { self.r = r; self.g = g; self.b = b; self.a = a }
    static func hex(_ s: String) -> RGBA {
        var h = s; if h.hasPrefix("#") { h.removeFirst() }
        let v = UInt32(h, radix: 16) ?? 0
        return RGBA(F((v >> 16) & 255) / 255, F((v >> 8) & 255) / 255, F(v & 255) / 255)
    }
    /// Same meaning as GDI Color.FromArgb(a, r, g, b) with 0...255 values.
    static func argb(_ a: Int, _ r: Int, _ g: Int, _ b: Int) -> RGBA {
        RGBA(F(r) / 255, F(g) / 255, F(b) / 255, F(max(0, min(255, a))) / 255)
    }
    func alpha(_ a: Int) -> RGBA { RGBA(r, g, b, F(max(0, min(255, a))) / 255) }
    var cg: CGColor { CGColor(srgbRed: r, green: g, blue: b, alpha: a) }
    var ns: NSColor { NSColor(srgbRed: r, green: g, blue: b, alpha: a) }
    static let white = RGBA(1, 1, 1)
    static let black = RGBA(0, 0, 0)
    static let clear = RGBA(0, 0, 0, 0)
}

func mix(_ a: RGBA, _ b: RGBA, _ t0: F) -> RGBA {
    let t = max(0, min(1, t0))
    return RGBA(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t)
}
func lum(_ c: RGBA) -> F { 0.299 * c.r + 0.587 * c.g + 0.114 * c.b }

struct Coat {
    let name: String, nameAr: String
    let fur: RGBA, stripe: RGBA, light: RGBA, outline: RGBA
    init(_ n: String, _ ar: String, _ f: String, _ s: String, _ l: String, _ o: String) {
        name = n; nameAr = ar; fur = .hex(f); stripe = .hex(s); light = .hex(l); outline = .hex(o)
    }
}

struct Board {
    let name: String, nameAr: String
    let casing: RGBA, under: RGBA, cap: RGBA, accent: RGBA, pad: RGBA
    init(_ n: String, _ ar: String, _ c: String, _ u: String, _ k: String, _ a: String, _ p: String) {
        name = n; nameAr = ar; casing = .hex(c); under = .hex(u); cap = .hex(k); accent = .hex(a); pad = .hex(p)
    }
}

final class Key {
    var x: F = 0, y: F = 0, w: F = 1
    var label = "", shown = ""
    var left = false, held = false, layout = false
    var glow: F = 0
    var vk = 0
}

// MARK: - Drawing helpers (GDI-like, on a y-down CGContext)

struct G {
    let c: CGContext

    func save() { c.saveGState() }
    func restore() { c.restoreGState() }
    func translate(_ x: F, _ y: F) { c.translateBy(x: x, y: y) }
    func scale(_ x: F, _ y: F) { c.scaleBy(x: x, y: y) }
    func rotate(deg: F) { c.rotate(by: deg * .pi / 180) }

    func fillEllipse(_ col: RGBA, _ x: F, _ y: F, _ w: F, _ h: F) {
        c.setFillColor(col.cg); c.fillEllipse(in: CGRect(x: x, y: y, width: w, height: h))
    }
    func strokeEllipse(_ col: RGBA, _ lw: F, _ x: F, _ y: F, _ w: F, _ h: F) {
        c.setStrokeColor(col.cg); c.setLineWidth(lw); c.strokeEllipse(in: CGRect(x: x, y: y, width: w, height: h))
    }
    func ellipse(_ fill: RGBA, _ line: RGBA, _ lw: F, _ cx: F, _ cy: F, _ rx: F, _ ry: F) {
        fillEllipse(fill, cx - rx, cy - ry, rx * 2, ry * 2)
        if lw > 0 { strokeEllipse(line, lw, cx - rx, cy - ry, rx * 2, ry * 2) }
    }
    func pen(_ col: RGBA, _ lw: F, round: Bool) {
        c.setStrokeColor(col.cg); c.setLineWidth(lw)
        c.setLineCap(round ? .round : .butt); c.setLineJoin(round ? .round : .miter)
    }
    func line(_ col: RGBA, _ lw: F, round: Bool, _ x1: F, _ y1: F, _ x2: F, _ y2: F) {
        pen(col, lw, round: round)
        c.beginPath(); c.move(to: CGPoint(x: x1, y: y1)); c.addLine(to: CGPoint(x: x2, y: y2)); c.strokePath()
    }
    func polyPath(_ pts: [CGPoint]) -> CGPath {
        let p = CGMutablePath(); p.addLines(between: pts); p.closeSubpath(); return p
    }
    func fillPoly(_ col: RGBA, _ pts: [CGPoint]) {
        c.setFillColor(col.cg); c.addPath(polyPath(pts)); c.fillPath()
    }
    func strokePoly(_ col: RGBA, _ lw: F, round: Bool, _ pts: [CGPoint]) {
        pen(col, lw, round: round); c.addPath(polyPath(pts)); c.strokePath()
    }
    func fillPath(_ col: RGBA, _ p: CGPath) { c.setFillColor(col.cg); c.addPath(p); c.fillPath() }
    func strokePath(_ col: RGBA, _ lw: F, round: Bool, _ p: CGPath) { pen(col, lw, round: round); c.addPath(p); c.strokePath() }
    func clip(_ p: CGPath) { c.addPath(p); c.clip() }

    /// GDI+ style arc: angles in degrees, clockwise (y-down), measured as rays from the ellipse center.
    func arcPath(_ x: F, _ y: F, _ w: F, _ h: F, _ start: F, _ sweep: F) -> CGPath {
        let p = CGMutablePath()
        let rx = w / 2, ry = h / 2, cx = x + rx, cy = y + ry
        let n = 28
        for i in 0...n {
            let th = (start + sweep * F(i) / F(n)) * .pi / 180
            let t = atan2(rx * sin(th), ry * cos(th))
            let pt = CGPoint(x: cx + rx * cos(t), y: cy + ry * sin(t))
            if i == 0 { p.move(to: pt) } else { p.addLine(to: pt) }
        }
        return p
    }
    func arc(_ col: RGBA, _ lw: F, round: Bool, _ x: F, _ y: F, _ w: F, _ h: F, _ start: F, _ sweep: F) {
        strokePath(col, lw, round: round, arcPath(x, y, w, h, start, sweep))
    }
    func bezier(_ col: RGBA, _ lw: F, round: Bool, _ p: [CGPoint]) {
        pen(col, lw, round: round)
        c.beginPath(); c.move(to: p[0]); c.addCurve(to: p[3], control1: p[1], control2: p[2]); c.strokePath()
    }
    /// GDI+ DrawCurve (cardinal spline) with the given tension.
    func curve(_ col: RGBA, _ lw: F, round: Bool, _ pts: [CGPoint], tension: F) {
        pen(col, lw, round: round)
        c.beginPath(); c.move(to: pts[0])
        let n = pts.count
        for i in 0..<(n - 1) {
            let p0 = pts[max(0, i - 1)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[min(n - 1, i + 2)]
            let k = tension / 3
            let c1 = CGPoint(x: p1.x + (p2.x - p0.x) * k, y: p1.y + (p2.y - p0.y) * k)
            let c2 = CGPoint(x: p2.x - (p3.x - p1.x) * k, y: p2.y - (p3.y - p1.y) * k)
            c.addCurve(to: p2, control1: c1, control2: c2)
        }
        c.strokePath()
    }
    static func round(_ r: CGRect, _ rad: F) -> CGPath {
        let d = min(rad * 2, min(r.width, r.height))
        return CGPath(roundedRect: r, cornerWidth: d / 2, cornerHeight: d / 2, transform: nil)
    }
    func fillRound(_ col: RGBA, _ r: CGRect, _ rad: F) { fillPath(col, G.round(r, rad)) }

    /// Draws text centered on (x, y).
    func text(_ s: String, _ font: NSFont, _ col: RGBA, _ x: F, _ y: F) {
        let attr: [NSAttributedString.Key: Any] = [.font: font, .foregroundColor: col.ns]
        let a = NSAttributedString(string: s, attributes: attr)
        let sz = a.size()
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current = NSGraphicsContext(cgContext: c, flipped: true)
        a.draw(at: CGPoint(x: x - sz.width / 2, y: y - sz.height / 2))
        NSGraphicsContext.restoreGraphicsState()
    }
    static func measure(_ s: String, _ font: NSFont) -> CGSize {
        NSAttributedString(string: s, attributes: [.font: font]).size()
    }
}

@inline(__always) func P(_ x: F, _ y: F) -> CGPoint { CGPoint(x: x, y: y) }

// MARK: - Pet

final class Pet {
    static let BW: F = 370, BH: F = 292, OX: F = 40
    static let KX: F = 28, KY: F = 208, U: F = 13, RH: F = 13, KW: F = 195, KH: F = 65
    static let CX: F = KX + KW / 2
    static let MX0: F = 279, MY0: F = 247
    static let HY: F = 100

    static let speciesEn = ["Cat", "Lizard", "Crocodile"]
    static let speciesAr = ["قطة", "سحلية", "تمساح"]
    static let catCoats = [
        Coat("Meshmesh (orange)", "مشمش (برتقالي)", "#F6A545", "#DE7F26", "#FFE7C2", "#40302E"),
        Coat("Cream", "كريمي", "#F5DFB8", "#E0BC88", "#FFF6E4", "#40302E"),
        Coat("Gray", "رمادي", "#A9AEB8", "#858B97", "#E4E7EC", "#33343C"),
        Coat("Black", "أسود", "#3F404C", "#2C2D37", "#5E6070", "#17171C"),
        Coat("White", "أبيض", "#FBFAF7", "#E6E1D8", "#FFFFFF", "#40302E"),
        Coat("Brown", "بني", "#A97C5B", "#84593C", "#E6CDB5", "#3A2820"),
        Coat("Blue", "أزرق", "#8FA3BF", "#6F84A3", "#D5DEEA", "#2E3644"),
        Coat("Pink", "وردي", "#F7B4C6", "#EE8FA9", "#FFE3EA", "#4A2F38"),
        Coat("Mint", "نعناعي", "#A8DCC4", "#7FC4A6", "#E0F5EB", "#2C4038"),
        Coat("Lavender", "بنفسجي", "#BDB1E6", "#9D8ED6", "#E7E1F8", "#332E4A"),
    ]
    static let lizardCoats = [
        Coat("Green", "أخضر", "#9AD46F", "#6DB04A", "#E9F8D2", "#2F3B27"),
        Coat("Leopard gecko", "أصفر منقّط", "#F7D46A", "#8A6440", "#FFF4CF", "#3E3022"),
        Coat("Turquoise", "تركواز", "#7CD3D0", "#4CA9A6", "#DDF5F3", "#24393B"),
        Coat("Blue", "أزرق", "#8DB4F0", "#5F8BD6", "#E1ECFC", "#27324A"),
        Coat("Purple", "بنفسجي", "#C3A6EC", "#9A7AD5", "#EFE6FB", "#352C47"),
        Coat("Pink", "وردي", "#F6AFC4", "#E584A2", "#FFE6EE", "#4A2F38"),
    ]
    static let crocCoats = [
        Coat("Green", "أخضر", "#71B35B", "#4D8B3E", "#E3EFB8", "#253322"),
        Coat("Olive", "زيتوني", "#9AAA5A", "#72803C", "#EEF0C6", "#30341F"),
        Coat("Swamp", "غامق", "#557F55", "#3B5E3D", "#D6E3B5", "#1C281D"),
        Coat("Teal", "أزرق مخضر", "#5FAFA0", "#3F877A", "#D9F0E6", "#1F3530"),
        Coat("Pink", "وردي", "#F2A7BD", "#D97F9C", "#FFE5EC", "#4A2F38"),
    ]
    static let allCoats = [catCoats, lizardCoats, crocCoats]
    static let boards = [
        Board("Cream", "كريمي", "#FFF3DC", "#E0C49A", "#FFFFFF", "#FF8A5C", "#FBE3BE"),
        Board("Dark", "غامق", "#2A2C3A", "#1A1B25", "#44475E", "#FFC53D", "#3A3D52"),
        Board("Light", "فاتح", "#E6E8EF", "#BFC4D2", "#FFFFFF", "#FF8A3D", "#CDD2DE"),
        Board("Pink", "وردي", "#F4B6C9", "#D98BA4", "#FFE8EF", "#FF5E8A", "#F9D3DE"),
        Board("Mint", "نعناعي", "#9AD6BF", "#6CB498", "#E8F9F1", "#2FA37A", "#C4EBDB"),
    ]

    var species = 0
    var coatIndex = 0, boardIndex = 0
    var currentCoats: [Coat] { Pet.allCoats[species % Pet.allCoats.count] }
    var angerOn = true, privacy = false
    var heat: F = 0
    private var mad: F = 0
    private var lastKeyT: Double = -10

    var keys: [Key] = []
    private var vkToKey: [Int: Int] = [:]
    private var vkAlias: [Int: String] = [:]
    private var homeL = 0, homeR = 0

    var time: Double = 0
    var lastInput: Double = 0
    var gaze = CGPoint.zero, gazeTarget = CGPoint.zero
    var mouseOff = CGPoint.zero, mouseOffTarget = CGPoint.zero
    var rightOnMouse = true
    private var pawL = CGPoint.zero, pawR = CGPoint.zero
    private var liftL: F = 1, liftR: F = 0
    private var lastKeyL = -1, lastKeyR = -1
    private var lastPressL: Double = -10, lastPressR: Double = -10
    var btnL = false, btnR = false, btnM = false
    private var glowBL: F = 0, glowBR: F = 0, glowBM: F = 0
    private var wheelPhase: F = 0, wheelGlow: F = 0
    private var bob: F = 0, blink: F = 0
    private var nextBlink: Double = 2.5
    var petting = false
    private var pet: F = 0
    private var sleep: F = 0

    private let labelFont = NSFont.systemFont(ofSize: 9, weight: .bold)
    private let zFont = NSFont.systemFont(ofSize: 15, weight: .bold)

    init(macLabels: Bool = true) {
        buildKeys(mac: macLabels)
        pawL = keyPaw(keys[homeL]); pawR = mousePaw()
    }

    // MARK: keyboard layout (keys are identified by Windows virtual-key codes on both platforms)

    private func addRow(_ row: F, _ spec: [(Int, String, F)]) {
        var x: F = 0
        for (vk, label, w) in spec {
            let k = Key()
            k.vk = vk; k.label = label; k.w = w; k.x = x; k.y = row; k.shown = label
            k.layout = label.count == 1 && w == 1
            let c = x + w / 2
            k.left = c < 6.9 || vk == 0x20
            vkToKey[vk] = keys.count
            keys.append(k)
            x += w
        }
    }
    private func alias(_ vk: Int, _ target: Int, _ label: String) { vkToKey[vk] = vkToKey[target]; vkAlias[vk] = label }

    private func buildKeys(mac: Bool) {
        addRow(0, [(0x1B, "Esc", 1), (0x31, "1", 1), (0x32, "2", 1), (0x33, "3", 1), (0x34, "4", 1), (0x35, "5", 1), (0x36, "6", 1),
                   (0x37, "7", 1), (0x38, "8", 1), (0x39, "9", 1), (0x30, "0", 1), (0xBD, "-", 1), (0xBB, "=", 1), (0x08, mac ? "Delete" : "Back", 2)])
        addRow(1, [(0x09, "Tab", 1.5), (0x51, "Q", 1), (0x57, "W", 1), (0x45, "E", 1), (0x52, "R", 1), (0x54, "T", 1), (0x59, "Y", 1),
                   (0x55, "U", 1), (0x49, "I", 1), (0x4F, "O", 1), (0x50, "P", 1), (0xDB, "[", 1), (0xDD, "]", 1), (0xDC, "\\", 1.5)])
        addRow(2, [(0x14, "Caps", 1.75), (0x41, "A", 1), (0x53, "S", 1), (0x44, "D", 1), (0x46, "F", 1), (0x47, "G", 1), (0x48, "H", 1),
                   (0x4A, "J", 1), (0x4B, "K", 1), (0x4C, "L", 1), (0xBA, ";", 1), (0xDE, "'", 1), (0x0D, mac ? "Return" : "Enter", 2.25)])
        addRow(3, [(0xA0, "Shift", 2.25), (0x5A, "Z", 1), (0x58, "X", 1), (0x43, "C", 1), (0x56, "V", 1), (0x42, "B", 1), (0x4E, "N", 1),
                   (0x4D, "M", 1), (0xBC, ",", 1), (0xBE, ".", 1), (0xBF, "/", 1), (0xA1, "Shift", 2.75)])
        addRow(4, [(0xA2, mac ? "Ctrl" : "Ctrl", 1.5), (0x5B, mac ? "Opt" : "Win", 1.25), (0xA4, mac ? "Cmd" : "Alt", 1.25), (0x20, "Space", 6),
                   (0xA5, mac ? "Cmd" : "Alt", 1.25), (0x25, "<", 1.25), (0x28, "v", 1.25), (0x27, ">", 1.25)])
        homeL = vkToKey[0x46]!; homeR = vkToKey[0x4A]!

        alias(0xC0, 0x1B, "`"); alias(0x26, 0x28, "^"); alias(0xA3, 0xA5, "Ctrl")
        alias(0x5C, 0xA5, mac ? "Opt" : "Win"); alias(0x5D, 0xA5, "Menu")
        let top = [0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39, 0x30, 0xBD, 0xBB]
        for i in 0..<12 { alias(0x70 + i, top[i], "F\(i + 1)") }
        alias(0x2D, 0x08, "Ins"); alias(0x2E, 0x08, "Del"); alias(0x24, 0x08, "Home"); alias(0x23, 0x08, "End")
        alias(0x21, 0x08, "PgUp"); alias(0x22, 0x08, "PgDn"); alias(0x2C, 0x08, "PrtSc"); alias(0x90, 0x08, "Num")
        alias(0x91, 0x08, "ScrLk"); alias(0x13, 0x08, "Pause")
        for i in 0..<10 { alias(0x60 + i, 0x0D, "\(i)") }
        alias(0x6A, 0x0D, "*"); alias(0x6B, 0x0D, "+"); alias(0x6D, 0x0D, "-"); alias(0x6E, 0x0D, "."); alias(0x6F, 0x0D, "/")
    }

    private func keyRect(_ k: Key) -> CGRect {
        CGRect(x: Pet.KX + k.x * Pet.U + 1, y: Pet.KY + k.y * Pet.RH + 1, width: k.w * Pet.U - 2, height: Pet.RH - 2)
    }
    private func keyPaw(_ k: Key) -> CGPoint { let r = keyRect(k); return P(r.midX, r.midY - 12) }
    private func mouseCenter() -> CGPoint { P(Pet.MX0 + mouseOff.x * 12, Pet.MY0 + mouseOff.y * 8) }
    private func mousePaw() -> CGPoint { let m = mouseCenter(); return P(m.x - 1, m.y - 9) }

    // MARK: input

    func knows(_ vk: Int) -> Bool { vkToKey[vk] != nil }

    func keyDown(_ vk: Int, _ layoutLabel: String?, countsForAnger: Bool = true) {
        guard var idx = vkToKey[vk] else { return }
        lastInput = time
        var k = keys[idx]
        bob = 1
        if countsForAnger { heat = min(1.3, heat + 0.07); lastKeyT = time }
        if privacy {
            idx = k.left ? homeL : homeR; k = keys[idx]
        } else {
            if let a = vkAlias[vk] { k.shown = a }
            else if k.layout, let l = layoutLabel { k.shown = l }
            else { k.shown = k.label }
            k.held = true; k.glow = 1
        }
        if k.left { lastKeyL = idx; lastPressL = time }
        else { lastKeyR = idx; lastPressR = time; rightOnMouse = false }
    }
    func keyUp(_ vk: Int) { if let idx = vkToKey[vk] { keys[idx].held = false } }
    func mouseActivity() { lastInput = time; rightOnMouse = true }
    func wheel(_ dir: Int) { wheelPhase += F(dir) * 0.5; wheelGlow = 1; mouseActivity() }
    var asleep: Bool { sleep > 0.5 }
    var busy: Bool { time - lastInput < 2.5 || petting || pet > 0.02 || mad > 0.02 }

    func hitHead(_ x: F, _ y: F) -> Bool {
        let dx = (x - Pet.OX - Pet.CX) / 86, dy = (y - Pet.HY) / 70
        return dx * dx + dy * dy <= 1
    }

    // MARK: simulation

    private func ease(_ cur: F, _ target: F, _ rate: F, _ dt: F) -> F {
        let t = 1 - exp(-rate * dt)
        return cur + (target - cur) * t
    }

    func update(_ dt0: F) {
        let dt = min(dt0, 0.1)
        time += Double(dt)
        gaze = P(ease(gaze.x, gazeTarget.x, 14, dt), ease(gaze.y, gazeTarget.y, 14, dt))
        mouseOff = P(ease(mouseOff.x, mouseOffTarget.x, 16, dt), ease(mouseOff.y, mouseOffTarget.y, 16, dt))

        let idleLong = time - lastInput > 60 && !petting
        sleep = ease(sleep, idleLong ? 1 : 0, idleLong ? 1.5 : 12, dt)
        pet = ease(pet, petting ? 1 : 0, 10, dt)
        bob = ease(bob, 0, 12, dt)
        heat = max(0, heat - (time - lastKeyT > 0.7 ? 1.6 : 0.25) * dt)
        let madT: F = angerOn ? max(0, min(1, (heat - 0.55) / 0.4)) : 0
        mad = ease(mad, madT, madT > mad ? 5 : 7, dt)

        var heldL = lastKeyL >= 0 && keys[lastKeyL].held
        if privacy { heldL = time - lastPressL < 0.09 }
        let tL = (lastKeyL >= 0 && time - lastPressL < 1.2) ? keyPaw(keys[lastKeyL]) : keyPaw(keys[homeL])
        pawL = P(ease(pawL.x, tL.x, 38, dt), ease(pawL.y, tL.y, 38, dt))
        liftL = ease(liftL, heldL ? 0 : 1, heldL ? 60 : 16, dt)

        var heldR = lastKeyR >= 0 && keys[lastKeyR].held
        if privacy { heldR = time - lastPressR < 0.09 }
        let tR: CGPoint
        if rightOnMouse { tR = mousePaw() }
        else { tR = (lastKeyR >= 0 && time - lastPressR < 1.2) ? keyPaw(keys[lastKeyR]) : keyPaw(keys[homeR]) }
        let rr: F = rightOnMouse ? 26 : 38
        pawR = P(ease(pawR.x, tR.x, rr, dt), ease(pawR.y, tR.y, rr, dt))
        let liftTarget: F = rightOnMouse ? 0 : (heldR ? 0 : 1)
        liftR = ease(liftR, liftTarget, liftTarget == 0 ? 60 : 16, dt)

        for k in keys {
            if k.held { k.glow = 1 } else if k.glow > 0 { k.glow = max(0, k.glow - dt * 5) }
        }
        glowBL = btnL ? 1 : max(0, glowBL - dt * 6)
        glowBR = btnR ? 1 : max(0, glowBR - dt * 6)
        glowBM = btnM ? 1 : max(0, glowBM - dt * 6)
        wheelGlow = max(0, wheelGlow - dt * 3)

        if time > nextBlink { blink = 1; nextBlink = time + 2.5 + Double.random(in: 0..<4) }
        if blink > 0 { blink = max(0, blink - dt * 7) }
    }

    // MARK: drawing

    func draw(_ ctx: CGContext, scale: F) {
        let g = G(c: ctx)
        ctx.setShouldAntialias(true)
        g.save()
        g.scale(scale, scale)
        g.translate(Pet.OX, 0)
        let CX = Pet.CX

        let coats = currentCoats
        let coat = coats[coatIndex % coats.count]
        let kb = Pet.boards[boardIndex % Pet.boards.count]
        let ol = coat.outline
        let t = F(time)
        let breathe = sin(t * (1.6 - 0.7 * sleep)) * (1.2 + sleep)

        // soft ground shadow
        let sh = RGBA.argb(34, 0, 0, 0)
        g.fillEllipse(sh, species == 0 ? 10 : -24, 273, species == 0 ? 312 : 346, 16)
        g.fillEllipse(sh, 34, 276, 262, 10)

        // tail
        let wagSpeed = 2.2 + pet * 5 + mad * 9
        let wag = sin(t * wagSpeed) * (7 + pet * 5 + mad * 3) * (1 - 0.8 * sleep)
        drawTail(g, coat, wag)

        // body
        g.ellipse(coat.fur, ol, 3, CX, 192 - breathe * 0.4, 60 + breathe * 0.5, 54)
        g.ellipse(coat.light, ol, 0, CX, 198, 33, 38)
        if species == 2 {
            for i in 0..<4 {
                let y = 176 + F(i) * 11
                let q = (y - 198) / 38
                let w = sqrt(max(0, 1 - q * q)) * 30
                g.line(ol.alpha(70), 1.6, round: true, CX - w, y, CX + w, y)
            }
        }
        if species == 1 {
            g.fillEllipse(coat.stripe, CX - 52, 168, 8, 8); g.fillEllipse(coat.stripe, CX + 44, 172, 7, 7); g.fillEllipse(coat.stripe, CX + 38, 158, 5, 5)
        }

        // mouse pad
        g.fillRound(mix(kb.pad, .black, 0.25), CGRect(x: 242, y: 217, width: 76, height: 64), 14)
        g.fillRound(kb.pad, CGRect(x: 242, y: 213, width: 76, height: 64), 14)

        drawKeyboard(g, kb)
        drawMouse(g, kb)

        // head
        let hx = gaze.x * 3.5 * (1 - sleep)
        let hy = gaze.y * 2.2 * (1 - sleep) + bob * 1.6 + sleep * 5 + pet * 2 + breathe * 0.5
        g.save()
        g.translate(hx + sin(t * 55) * 1.3 * mad, hy)
        if pet > 0.01 { g.translate(CX, 160); g.rotate(deg: sin(t * 9) * 1.6 * pet); g.translate(-CX, -160) }
        drawHead(g, coat, t)
        g.restore()

        // arms
        drawArm(g, coat, P(CX - 38, 186), P(pawL.x, pawL.y - liftL * 7), -1)
        drawArm(g, coat, P(CX + 38, 186), P(pawR.x, pawR.y - liftR * 7), 1)

        // sleeping Zs
        if sleep > 0.05 {
            for i in 0..<3 {
                let ph = (t * 0.35 + F(i) / 3).truncatingRemainder(dividingBy: 1)
                let a = Int(255 * sleep * sin(ph * .pi))
                if a < 4 { continue }
                let zx = CX + 64 + ph * 30 + sin(ph * 6) * 4, zy = 62 - ph * 50
                g.save(); g.translate(zx, zy); g.scale(0.6 + ph * 0.7, 0.6 + ph * 0.7)
                g.text("Z", zFont, RGBA.argb(a, 120, 150, 230), 0, 0)
                g.restore()
            }
        }
        // petting hearts
        if pet > 0.05 {
            for i in 0..<3 {
                let ph = (t * 0.7 + F(i) / 3).truncatingRemainder(dividingBy: 1)
                let a = Int(255 * pet * sin(ph * .pi))
                if a < 4 { continue }
                let x = CX - 46 + F(i) * 46 + sin(ph * 7 + F(i)) * 5, y = 32 - ph * 22
                drawHeart(g, x, y, 5.5 + ph * 2.5, RGBA.argb(a, 255, 94, 138))
            }
        }
        g.restore()
    }

    private func drawHeart(_ g: G, _ x: F, _ y: F, _ s: F, _ c: RGBA) {
        let p = CGMutablePath()
        p.move(to: P(x, y + s))
        p.addCurve(to: P(x, y - s * 0.45), control1: P(x - s * 1.6, y - s * 0.2), control2: P(x - s * 0.8, y - s * 1.3))
        p.addCurve(to: P(x, y + s), control1: P(x + s * 0.8, y - s * 1.3), control2: P(x + s * 1.6, y - s * 0.2))
        p.closeSubpath()
        g.fillPath(c, p)
    }

    private func drawArm(_ g: G, _ coat: Coat, _ s: CGPoint, _ p: CGPoint, _ side: F) {
        let m = P((s.x + p.x) / 2 + side * 3, (s.y + p.y) / 2 - 4)
        g.curve(coat.outline, 24, round: true, [s, m, p], tension: 0.5)
        g.curve(coat.fur, 18, round: true, [s, m, p], tension: 0.5)
        g.ellipse(coat.fur, coat.outline, 0, s.x, s.y, 13, 13)
        if species == 1 {
            for i in -1...1 {
                let fi = F(i)
                g.ellipse(coat.light, coat.outline, 1.6, p.x + fi * 6.5, p.y + 7.5 - abs(fi) * 2, 3.6, 3.4)
            }
        } else if species == 2 {
            for i in -1...1 {
                let x = p.x + F(i) * 5.5, y = p.y + 8
                let tri = [P(x - 2.2, y), P(x + 2.2, y), P(x, y + 4.5)]
                g.fillPoly(RGBA.argb(255, 250, 246, 230), tri); g.strokePoly(coat.outline, 1.2, round: false, tri)
            }
        } else {
            let toe = coat.outline.alpha(150)
            g.line(toe, 1.6, round: true, p.x - 3, p.y + 4, p.x - 3, p.y + 8)
            g.line(toe, 1.6, round: true, p.x + 3, p.y + 4, p.x + 3, p.y + 8)
        }
    }

    /// Fills several ellipses (cx, cy, rx, ry groups) as one shape with one outline.
    private func union(_ g: G, _ fill: RGBA, _ ol: RGBA, _ lw: F, _ e: [F]) {
        if lw > 0 {
            var i = 0
            while i < e.count { g.strokeEllipse(ol, lw * 2, e[i] - e[i + 2], e[i + 1] - e[i + 3], e[i + 2] * 2, e[i + 3] * 2); i += 4 }
        }
        let p = CGMutablePath()
        var i = 0
        while i < e.count { p.addEllipse(in: CGRect(x: e[i] - e[i + 2], y: e[i + 1] - e[i + 3], width: e[i + 2] * 2, height: e[i + 3] * 2)); i += 4 }
        g.c.setFillColor(fill.cg); g.c.addPath(p); g.c.fillPath(using: .winding)
    }

    private func bez(_ bz: [CGPoint], _ u: F) -> CGPoint {
        let v = 1 - u
        let a = v * v * v, b = 3 * v * v * u, c = 3 * v * u * u, d = u * u * u
        return P(a * bz[0].x + b * bz[1].x + c * bz[2].x + d * bz[3].x, a * bz[0].y + b * bz[1].y + c * bz[2].y + d * bz[3].y)
    }

    private func taperTail(_ g: G, _ bz: [CGPoint], _ r0: F, _ r1: F, _ fill: RGBA, _ ol: RGBA, _ lw: F, _ n: Int) {
        var pts: [CGPoint] = [], rad: [F] = []
        for i in 0..<n { let u = F(i) / F(n - 1); pts.append(bez(bz, u)); rad.append(r0 + (r1 - r0) * u) }
        for i in 0..<n { let r = rad[i] + lw; g.fillEllipse(ol, pts[i].x - r, pts[i].y - r, r * 2, r * 2) }
        for i in 0..<n { let r = rad[i]; g.fillEllipse(fill, pts[i].x - r, pts[i].y - r, r * 2, r * 2) }
    }

    private func drawTail(_ g: G, _ coat: Coat, _ wag: F) {
        let ol = coat.outline, CX = Pet.CX
        if species == 1 {
            let bz = [P(CX - 44, 214), P(CX - 118, 252), P(CX - 150 + wag * 0.5, 196), P(CX - 112 + wag, 178)]
            taperTail(g, bz, 13, 3.5, coat.fur, ol, 3, 46)
            for i in 1...4 {
                let q = bez(bz, 0.16 + F(i) * 0.15), r = 4.2 - F(i) * 0.6
                g.fillEllipse(coat.stripe, q.x - r, q.y - r, r * 2, r * 2)
            }
        } else if species == 2 {
            let bz = [P(CX - 40, 222), P(CX - 100, 262), P(CX - 136, 250), P(CX - 156 + wag * 0.4, 226 + wag * 0.3)]
            for i in 1...5 {
                let u = 0.18 + F(i) * 0.13
                let q = bez(bz, u), q2 = bez(bz, u + 0.02)
                var dx = q2.x - q.x, dy = q2.y - q.y
                let len = sqrt(dx * dx + dy * dy); dx /= len; dy /= len
                var nx = dy, ny = -dx
                if ny > 0 { nx = -nx; ny = -ny }
                let r = 18 - 13 * u, h = 9.5 - 5 * u, w = 5.5 - 2.5 * u
                let tri = [P(q.x + nx * (r - 2) - dx * w, q.y + ny * (r - 2) - dy * w),
                           P(q.x + nx * (r + h), q.y + ny * (r + h)),
                           P(q.x + nx * (r - 2) + dx * w, q.y + ny * (r - 2) + dy * w)]
                g.fillPoly(coat.stripe, tri); g.strokePoly(ol, 2.6, round: false, tri)
            }
            taperTail(g, bz, 18, 5, coat.fur, ol, 3, 50)
        } else {
            let tail = [P(CX - 46, 196), P(CX - 98, 208), P(CX - 106 + wag * 0.4, 164), P(CX - 84 + wag, 148)]
            g.bezier(ol, 18, round: true, tail)
            g.bezier(coat.fur, 12, round: true, tail)
            g.line(coat.stripe, 12, round: true, tail[3].x, tail[3].y, tail[3].x + 0.01, tail[3].y + 0.01)
        }
    }

    private func drawHead(_ g: G, _ coat: Coat, _ t: F) {
        let CX = Pet.CX, HY = Pet.HY
        let ol = coat.outline
        let pink = RGBA.argb(255, 255, 166, 178)
        let hot = RGBA.argb(255, 255, 70, 50)
        let skin = mix(coat.fur, hot, 0.24 * mad)
        let dark = lum(coat.fur) < 0.35
        let eyeC = dark ? RGBA.argb(255, 250, 248, 240) : RGBA.argb(255, 44, 34, 40)
        let shine = dark ? RGBA.argb(255, 60, 60, 76) : RGBA.white
        let lineC = dark ? eyeC : ol
        var eyeY: F, eyeDX: F, erx: F, ery: F, blushY: F, blushDX: F, markX: F, markY: F

        if species == 1 {
            // ---- lizard ----
            for i in 0..<5 {
                let ang = (232 + F(i) * 19) * .pi / 180
                let bx = CX + cos(ang) * 70, by = 98 + sin(ang) * 60
                let nx = cos(ang), ny = sin(ang), tx = -ny, ty = nx
                let h: F = i == 2 ? 20 : ((i == 1 || i == 3) ? 17 : 13)
                let sp = [P(bx - tx * 9 - nx * 4, by - ty * 9 - ny * 4), P(bx + nx * h, by + ny * h), P(bx + tx * 9 - nx * 4, by + ty * 9 - ny * 4)]
                g.fillPoly(coat.stripe, sp); g.strokePoly(ol, 2.6, round: true, sp)
            }
            union(g, skin, ol, 3, [CX, 98, 76, 62, CX, 124, 60, 34])
            let st = coat.stripe
            g.fillEllipse(st, CX - 10, 48, 8, 8); g.fillEllipse(st, CX + 4, 44, 6, 6); g.fillEllipse(st, CX + 4, 58, 5, 5)
            g.fillEllipse(st, CX - 68, 84, 7, 7); g.fillEllipse(st, CX + 60, 78, 8, 8); g.fillEllipse(st, CX + 64, 94, 5, 5)
            eyeY = 94; eyeDX = 40; erx = 15; ery = 17; blushY = 122; blushDX = 52; markX = CX + 50; markY = 58
        } else if species == 2 {
            // ---- crocodile ----
            let skull: [F] = [CX, 82, 76, 44, CX - 40, 52, 27, 26, CX + 40, 52, 27, 26]
            union(g, skin, ol, 3, skull)
            let sp = G.round(CGRect(x: CX - 56, y: 70, width: 112, height: 98), 44)
            g.strokePath(ol, 6, round: false, sp)
            union(g, skin, ol, 0, skull)
            g.fillPath(skin, sp)
            g.save(); g.clip(sp)
            g.fillEllipse(coat.light, CX - 70, 146, 140, 60)
            g.restore()
            let st = coat.stripe
            g.fillEllipse(st, CX - 9, 40, 7, 9); g.fillEllipse(st, CX + 2, 40, 7, 9); g.fillEllipse(st, CX - 4, 52, 8, 9)
            g.fillEllipse(st, CX - 30, 92, 8, 6); g.fillEllipse(st, CX + 22, 96, 7, 5); g.fillEllipse(st, CX - 6, 104, 6, 5)
            g.fillEllipse(st, CX - 72, 74, 9, 7); g.fillEllipse(st, CX + 63, 74, 9, 7)
            eyeY = 54; eyeDX = 40; erx = 12.5; ery = 14; blushY = 92; blushDX = 64; markX = CX + 58; markY = 30
        } else {
            // ---- cat ----
            for si in [-1, 1] {
                let s = F(si)
                let tw: F = (si == 1 && sleep < 0.5) ? max(0, sin(t * 0.9) - 0.97) * 90 : 0
                let ear = [P(CX + s * 78, 76), P(CX + s * (68 + tw + 6 * mad), 20 + 8 * mad), P(CX + s * 28, 44)]
                g.fillPoly(skin, ear); g.strokePoly(ol, 3.4, round: true, ear)
                let inner = [P(CX + s * 66, 62), P(CX + s * (63 + tw + 4 * mad), 34 + 8 * mad), P(CX + s * 44, 47)]
                g.fillPoly(pink, inner); g.strokePoly(pink, 4, round: true, inner)
            }
            g.ellipse(skin, ol, 3, CX, HY, 86, 68)
            g.line(coat.stripe, 4.5, round: true, CX - 11, 39, CX - 11, 45)
            g.line(coat.stripe, 4.5, round: true, CX, 37, CX, 47)
            g.line(coat.stripe, 4.5, round: true, CX + 11, 39, CX + 11, 45)
            g.ellipse(coat.light, ol, 0, CX, 127, 25, 15)
            eyeY = 110; eyeDX = 37; erx = 11; ery = 13; blushY = 125.5; blushDX = 58; markX = CX + 44; markY = 62
        }

        // blush
        let blush = RGBA.argb(Int(min(255, 120 + 100 * pet + 110 * mad)), 255, 128 - Int(50 * mad), 150 - Int(70 * mad))
        g.fillEllipse(blush, CX - blushDX - 12, blushY - 6.5, 24, 13)
        g.fillEllipse(blush, CX + blushDX - 12, blushY - 6.5, 24, 13)

        // eyes
        let closed = max(sleep, blink > 0.35 ? 1 : 0)
        for si in [-1, 1] {
            let s = F(si)
            let ex = CX + s * eyeDX, ey = eyeY
            if pet > 0.5 {
                g.arc(eyeC, 3.6, round: true, ex - erx, ey - 6, erx * 2, 18, 200, 140)
            } else if closed > 0.5 {
                g.arc(eyeC, 3.6, round: true, ex - erx, ey - 11, erx * 2, 16, 20, 140)
            } else {
                let px = ex + gaze.x * erx * 0.55, py = ey + gaze.y * ery * 0.35
                g.ellipse(eyeC, ol, 0, px, py, erx, ery)
                g.ellipse(shine, ol, 0, px - erx * 0.31 + gaze.x * 1.5, py - ery * 0.38 + gaze.y * 1.5, erx * 0.36, ery * 0.34)
                g.ellipse(shine, ol, 0, px + erx * 0.38, py + ery * 0.43, erx * 0.17, erx * 0.17)
                if mad > 0.02 {
                    let inX = px - s * (erx + 2.5), outX = px + s * (erx + 2.5)
                    let inY = py - (ery + 1) + ery * mad, outY = py - (ery + 1) + 3 * mad
                    g.fillPoly(skin, [P(outX, py - ery - 3), P(inX, py - ery - 3), P(inX, inY), P(outX, outY)])
                    g.line(eyeC.alpha(Int(255 * min(1, mad * 1.5))), 4, round: true, outX + s * 2.5, outY - 2.5, inX - s * 1.5, inY - 0.5)
                }
            }
        }

        // mouth
        let noseC = RGBA.argb(255, 244, 126, 148)
        if species == 1 {
            g.fillEllipse(lineC, CX - 11, 116, 4, 3.4); g.fillEllipse(lineC, CX + 7, 116, 4, 3.4)
            let flick = F(time.truncatingRemainder(dividingBy: 4.5) / 4.5)
            if mad < 0.5 && sleep < 0.5 && flick > 0.82 && flick < 0.94 {
                let tl = sin((flick - 0.82) / 0.12 * .pi) * 15
                let tc = RGBA.argb(255, 238, 90, 120)
                g.line(tc, 4, round: true, CX, 134, CX, 134 + tl)
                g.line(tc, 3, round: true, CX, 134 + tl, CX - 4, 138 + tl)
                g.line(tc, 3, round: true, CX, 134 + tl, CX + 4, 138 + tl)
            }
            if mad > 0.5 { g.arc(lineC, 2.6, round: true, CX - 20, 134, 40, 16, 205, 130) }
            else { g.arc(lineC, 2.6, round: true, CX - 38, 104, 76, 30, 25, 130) }
        } else if species == 2 {
            for k in [-1, 1] {
                let kx = F(k)
                g.ellipse(mix(skin, coat.stripe, 0.5), ol, 0, CX + kx * 12, 128, 7.5, 5.5)
                g.ellipse(ol, ol, 0, CX + kx * 12, 128.5, 2.6, 1.8)
            }
            let frown = mad > 0.5
            let ar = frown ? CGRect(x: CX - 40, y: 150, width: 80, height: 22) : CGRect(x: CX - 50, y: 124, width: 100, height: 30)
            let start: F = frown ? 200 : 20, sweep: F = 140
            for i in 0..<6 {
                let ang = (start + sweep * (0.1 + F(i) * 0.16)) * .pi / 180
                let x = ar.midX + cos(ang) * ar.width / 2, y = ar.midY + sin(ang) * ar.height / 2
                let dir: F = i % 2 == 0 ? -1 : 1
                let tri = [P(x - 3.4, y), P(x + 3.4, y), P(x, y + dir * 6.5)]
                g.fillPoly(.white, tri); g.strokePoly(ol, 1.5, round: false, tri)
            }
            g.arc(ol, 2.8, round: true, ar.minX, ar.minY, ar.width, ar.height, start, sweep)
        } else {
            let nose = [P(CX - 3.5, 121), P(CX + 3.5, 121), P(CX, 124.5)]
            g.fillPoly(noseC, nose); g.strokePoly(noseC, 2.4, round: true, nose)
            if mad > 0.5 { g.arc(lineC, 2.2, round: true, CX - 7, 125.5, 14, 9, 205, 130) }
            else {
                g.arc(lineC, 2.2, round: true, CX - 8, 122, 8, 8, 10, 170)
                g.arc(lineC, 2.2, round: true, CX, 122, 8, 8, 0, 170)
            }
            let wc = ol.alpha(150)
            for si in [-1, 1] {
                let s = F(si)
                g.line(wc, 1.5, round: true, CX + s * 74, 113, CX + s * 98, 109)
                g.line(wc, 1.5, round: true, CX + s * 74, 120, CX + s * 99, 122)
            }
        }

        // cartoon anger mark
        if mad > 0.03 {
            let sc = (0.6 + 0.4 * mad) * (1 + 0.14 * sin(t * 11))
            g.save(); g.translate(markX, markY); g.scale(sc, sc)
            let mc = RGBA.argb(Int(255 * min(1, mad * 1.4)), 235, 50, 60)
            for q in 0..<4 {
                let ang = 45 + F(q) * 90
                let ox = cos(ang * .pi / 180) * 10.5, oy = sin(ang * .pi / 180) * 10.5
                g.arc(mc, 3.4, round: true, ox - 6.5, oy - 6.5, 13, 13, ang + 180 - 48, 96)
            }
            g.restore()
        }
    }

    private func drawKeyboard(_ g: G, _ kb: Board) {
        let cs = CGRect(x: Pet.KX - 7, y: Pet.KY - 7, width: Pet.KW + 14, height: Pet.KH + 14)
        g.fillRound(kb.under, cs.offsetBy(dx: 0, dy: 5), 10)
        g.fillRound(kb.casing, cs, 10)
        let capShade = mix(kb.cap, .black, 0.18)
        for k in keys where k.glow <= 0 {
            let r = keyRect(k)
            g.fillRound(capShade, CGRect(x: r.minX, y: r.minY + 1.2, width: r.width, height: r.height), 3)
            g.fillRound(kb.cap, CGRect(x: r.minX, y: r.minY, width: r.width, height: r.height - 1.2), 3)
        }
        let ink = lum(kb.accent) > 0.6 ? RGBA.argb(255, 40, 36, 30) : RGBA.white
        for k in keys where k.glow > 0 {
            let r = keyRect(k)
            let pop = 1 + 0.6 * k.glow
            var w = r.width * pop, h = r.height * pop
            if k.w > 1.6 { w = r.width + 6 * k.glow; h = r.height * (1 + 0.35 * k.glow) }
            let rr = CGRect(x: r.midX - w / 2, y: r.midY - h / 2 + (k.held ? 1.5 : 0), width: w, height: h)
            let c = mix(kb.cap, kb.accent, min(1, k.glow * 1.6))
            g.fillRound(mix(c, .black, 0.25), rr.offsetBy(dx: 0, dy: 2), 4)
            g.fillRound(c, rr, 4)
            if !privacy && !k.shown.isEmpty {
                let sz = G.measure(k.shown, labelFont)
                let fit = min(1, (rr.width - 1) / max(1, sz.width - 1))
                g.save(); g.translate(r.midX, rr.midY); g.scale(fit, fit)
                g.text(k.shown, labelFont, ink.alpha(Int(255 * min(1, k.glow * 2))), 0, 0.3)
                g.restore()
            }
        }
    }

    private func drawMouse(_ g: G, _ kb: Board) {
        let m = mouseCenter()
        let body = CGRect(x: m.x - 12, y: m.y - 17, width: 24, height: 34)
        let shell = mix(kb.cap, .white, 0.6)
        let line = mix(kb.under, .black, 0.25)
        g.fillEllipse(RGBA.argb(50, 0, 0, 0), body.minX - 1, body.minY + 5, 26, 34)
        let p = G.round(body, 11.5)
        g.fillPath(shell, p)
        g.save(); g.clip(p)
        let split = m.y + 1
        if glowBL > 0 { g.fillPath(kb.accent.alpha(Int(255 * glowBL)), CGPath(rect: CGRect(x: body.minX, y: split, width: 12, height: 30), transform: nil)) }
        if glowBR > 0 { g.fillPath(kb.accent.alpha(Int(255 * glowBR)), CGPath(rect: CGRect(x: m.x, y: split, width: 12, height: 30), transform: nil)) }
        g.line(line, 1.6, round: false, body.minX, split, body.maxX, split)
        g.line(line, 1.6, round: false, m.x, split, m.x, body.maxY)
        g.restore()
        g.strokePath(line, 2.2, round: false, p)
        // wheel
        let wr = CGRect(x: m.x - 2.8, y: m.y + 4, width: 5.6, height: 9)
        let wc = mix(line, kb.accent, max(wheelGlow, glowBM))
        let wp = G.round(wr, 2.8)
        g.fillPath(wc, wp)
        g.save(); g.clip(wp)
        let off = ((wheelPhase.truncatingRemainder(dividingBy: 1)) + 1).truncatingRemainder(dividingBy: 1) * 4
        var y = wr.minY - 4 + off * 0.75
        while y < wr.maxY + 1 { g.line(shell.alpha(150), 1.1, round: false, wr.minX, y, wr.maxX, y); y += 3 }
        g.restore()
    }
}
