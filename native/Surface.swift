import AppKit
import SwiftUI

let dockInk = NSColor(name: nil) { appearance in
  appearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
    ? NSColor(srgbRed: 29 / 255, green: 31 / 255, blue: 37 / 255, alpha: 1)
    : NSColor(srgbRed: 252 / 255, green: 252 / 255, blue: 254 / 255, alpha: 1)
}
final class Surface: NSView {
  // Own a child CAShapeLayer so AppKit cannot reset shadowOpacity or skip
  // updateLayer(), which leaves the closed rail invisible and an open switch
  // filled with CAShapeLayer's default black.
  private let shell = CAShapeLayer()
  override init(frame frameRect: NSRect) {
    super.init(frame: frameRect)
    wantsLayer = true
    ensureShell()
    updateColor()
  }
  required init?(coder: NSCoder) {
    super.init(coder: coder)
    wantsLayer = true
    ensureShell()
    updateColor()
  }
  private func ensureShell() {
    if !wantsLayer { wantsLayer = true }
    guard let host = layer else { return }
    host.masksToBounds = false
    if shell.superlayer !== host {
      shell.shadowRadius = 7.5
      shell.shadowOffset = CGSize(width: -1, height: -1)
      shell.actions = [
        "path": NSNull(),
        "shadowPath": NSNull(),
        "fillColor": NSNull(),
        "shadowColor": NSNull(),
        "shadowOpacity": NSNull(),
        "bounds": NSNull(),
        "position": NSNull(),
      ]
      host.addSublayer(shell)
    }
  }
  func updateColor() {
    ensureShell()
    CATransaction.begin()
    CATransaction.setDisableActions(true)
    effectiveAppearance.performAsCurrentDrawingAppearance {
      let dark = effectiveAppearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
      shell.fillColor = dockInk.cgColor
      shell.shadowColor = NSColor.black.cgColor
      shell.shadowOpacity = dark ? 0.34 : 0.14
    }
    CATransaction.commit()
  }
  func syncLayer() {
    ensureShell()
    let path = band.height < 64 ? nil : SurfacePath.make(
      bounds: bounds, left: left, band: band, stretch: stretch.value, page: page,
      panel: open.value > 0.001 ? shape : nil, neck: neck.value)
    CATransaction.begin()
    CATransaction.setDisableActions(true)
    shell.frame = bounds
    shell.path = path
    shell.shadowPath = path
    CATransaction.commit()
    updateColor()
  }
  override func layout() {
    super.layout()
    if flight == nil {
      syncLayer()
    } else {
      CATransaction.begin()
      CATransaction.setDisableActions(true)
      shell.frame = bounds
      CATransaction.commit()
    }
  }
  override func viewDidChangeEffectiveAppearance() {
    super.viewDidChangeEffectiveAppearance()
    updateColor()
  }
  var left = false, band = CGRect.zero, full = CGRect.zero, compact = CGRect.zero
  var menuSize = Oscillator(0)
  var page: CGRect { pageRect(menuSize.value) }
  private func pageRect(_ amount: CGFloat) -> CGRect {
    let t = unit(amount)
    return CGRect(
      x: 0, y: full.minY + (compact.minY - full.minY) * t,
      width: full.width + (compact.width - full.width) * t,
      height: full.height + (compact.height - full.height) * t)
  }
  var open = Oscillator(0), mode = Oscillator(0), neck = Oscillator(0),
    stretch = Oscillator(0)
  var start: CGFloat = 0
  var timer: Timer?, last: TimeInterval = 0
  weak var owner: Dock?
  var reduced: Bool { NSWorkspace.shared.accessibilityDisplayShouldReduceMotion }
  var moving: Bool {
    menuSize.active || open.active || mode.active || neck.active
      || stretch.active
  }
  func present(_ on: Bool, at y: CGFloat) {
    if open.value < 0.02 {
      neck = Oscillator(y)
      mode = Oscillator(0)
    }
    if !on && open.value > 0.98 { mode = Oscillator(1) }
    if !on || open.target == 0 { start = y }
    neck.target = y
    mode.target = on ? 0 : 1
    open.target = on ? 1 : 0
    kick()
  }
  // Keep the entire contour moving on Core Animation's render server while
  // SwiftUI lays out transcripts or AppKit negotiates keyboard focus.
  // The model layer always holds the destination. Sample an interrupted trip
  // before retargeting so neither the shoulder nor the panel snaps.
  private enum Flight {
    case page(SwitchTrack)
    case panel(PanelTrack)
  }
  private var flight: (start: CFTimeInterval, kind: Flight)?
  private func interruptSwitch() {
    guard let current = flight else { return }
    flight = nil
    let elapsed = CACurrentMediaTime() - current.start
    let openTarget = open.target, modeTarget = mode.target
    let pageTarget = menuSize.target, seatTarget = neck.target
    switch current.kind {
    case .page(let track):
      let frame = track.frame(at: elapsed)
      menuSize = frame.page
      neck = frame.seat
    case .panel(let track):
      let frame = track.frame(at: elapsed)
      open = frame.open
      mode = frame.mode
      menuSize = frame.page
      neck = frame.seat
    }
    open.target = openTarget
    mode.target = modeTarget
    menuSize.target = pageTarget
    neck.target = seatTarget
    shell.removeAnimation(forKey: "dock.path")
    shell.removeAnimation(forKey: "dock.shadowPath")
    if let content = owner?.sheet.contentView?.layer {
      content.removeAnimation(forKey: "dock.opacity")
      content.removeAnimation(forKey: "dock.transform")
    }
  }
  private func panelTransform(scale s: CGFloat, width: CGFloat) -> CATransform3D {
    let ax = left ? -width / 2 : width / 2
    var t = CATransform3DIdentity
    t = CATransform3DTranslate(t, ax, 0, 0)
    t = CATransform3DScale(t, s, s, 1)
    t = CATransform3DTranslate(t, -ax, 0, 0)
    return t
  }
  private func animatePanel() -> Bool {
    guard !stretch.active, open.active || mode.active, band.height >= 64, !bounds.isEmpty,
          let d = owner, let content = d.sheet.contentView?.layer else { return false }
    ensureShell()
    let track = PanelTrack(open: open, mode: mode, page: menuSize, seat: neck)
    guard track.duration > 0 else { return false }
    let lastIndex = max(1, track.frames.count - 1)
    var indices = Array(stride(from: 0, to: lastIndex, by: 2))
    indices.append(lastIndex)
    let keyTimes = indices.map { NSNumber(value: Double($0) / Double(lastIndex)) }
    let sampled = indices.map { track.frames[$0] }
    let paths = sampled.map { frame -> CGPath in
      let rect = pageRect(frame.page.value)
      let panel = frame.open.value > 0.001
        ? Morph(progress: frame.open.value, closing: frame.mode.value, seat: start - rect.minY,
                band: band.offsetBy(dx: 0, dy: -rect.minY), size: rect.size)
        : nil
      return SurfacePath.make(bounds: bounds, left: left, band: band, stretch: 0,
                              page: rect, panel: panel, neck: frame.seat.value)
    }
    let width = max(1, d.sheet.contentView?.bounds.width ?? page.width)
    let reveals = sampled.map { frame -> CGFloat in
      let rect = pageRect(frame.page.value)
      let morph = Morph(progress: frame.open.value, closing: frame.mode.value,
                        seat: start - rect.minY, band: band.offsetBy(dx: 0, dy: -rect.minY),
                        size: rect.size)
      return morph.reveal * frame.page.pageReveal
    }
    let opacities = reveals.map { NSNumber(value: Double($0)) }
    let transforms = reveals.map {
      NSValue(caTransform3D: panelTransform(scale: 0.96 + 0.04 * $0, width: width))
    }
    let opening = open.target == 1
    let endReveal: CGFloat = opening ? 1 : 0
    open = Oscillator(open.target)
    mode = Oscillator(mode.target)
    menuSize = Oscillator(menuSize.target)
    neck = Oscillator(neck.target)
    timer?.invalidate()
    timer = nil
    let now = CACurrentMediaTime()
    flight = (now, .panel(track))
    if d.reveal != 1 { d.reveal = 1 }
    if d.sheet.alphaValue != 1 { d.sheet.alphaValue = 1 }
    d.sheet.ignoresMouseEvents = !opening || (reveals.first ?? 0) < 0.75
    func animate(_ host: CALayer, _ key: String, _ values: [Any]) {
      let motion = CAKeyframeAnimation(keyPath: key)
      motion.values = values
      motion.keyTimes = keyTimes
      motion.duration = track.duration
      motion.calculationMode = .linear
      host.add(motion, forKey: "dock." + key)
    }
    CATransaction.begin()
    CATransaction.setDisableActions(true)
    shell.frame = bounds
    shell.path = paths.last
    shell.shadowPath = paths.last
    content.opacity = Float(endReveal)
    content.transform = panelTransform(scale: 0.96 + 0.04 * endReveal, width: width)
    animate(shell, "path", paths)
    animate(shell, "shadowPath", paths)
    animate(content, "opacity", opacities)
    animate(content, "transform", transforms)
    CATransaction.commit()
    updateColor()
    if opening {
      if let readyIdx = reveals.firstIndex(where: { $0 >= 0.75 }), readyIdx > 0 {
        let readyTime = Double(indices[readyIdx]) / PanelTrack.rate
        DispatchQueue.main.asyncAfter(deadline: .now() + readyTime) { [weak self] in
          guard let self, self.flight?.start == now else { return }
          self.owner?.sheet.ignoresMouseEvents = false
        }
      }
      DispatchQueue.main.asyncAfter(deadline: .now() + track.duration + 0.016) { [weak self] in
        guard let self, self.flight?.start == now else { return }
        self.flight = nil
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        content.transform = CATransform3DIdentity
        CATransaction.commit()
        self.owner?.sheet.ignoresMouseEvents = false
      }
    } else {
      DispatchQueue.main.asyncAfter(deadline: .now() + track.duration + 0.016) { [weak self] in
        guard let self, self.flight?.start == now else { return }
        self.flight = nil
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        content.opacity = 0
        content.transform = CATransform3DIdentity
        CATransaction.commit()
        self.owner?.reveal = 0
        self.owner?.sheet.alphaValue = 0
        self.owner?.sheet.ignoresMouseEvents = true
        self.owner?.sheet.orderOut(nil)
        self.owner?.settledClose()
      }
    }
    return true
  }
  private func animateSwitch() -> Bool {
    guard open.value == 1, !open.active, !mode.active, !stretch.active,
          menuSize.active || neck.active, band.height >= 64, !bounds.isEmpty,
          let d = owner,
          let content = d.sheet.contentView?.layer else { return false }
    ensureShell()
    let track = SwitchTrack(page: menuSize, seat: neck)
    guard track.duration > 0 else { return false }
    let lastIndex = max(1, track.frames.count - 1)
    var indices = Array(stride(from: 0, to: lastIndex, by: 2))
    indices.append(lastIndex)
    let keyTimes = indices.map { NSNumber(value: Double($0) / Double(lastIndex)) }
    let sampled = indices.map { track.frames[$0] }
    let paths = sampled.map { frame in
      let rect = pageRect(frame.page.value)
      let panel = Morph(progress: 1, closing: 0, seat: start - rect.minY,
                        band: band.offsetBy(dx: 0, dy: -rect.minY), size: rect.size)
      return SurfacePath.make(bounds: bounds, left: left, band: band, stretch: 0,
                              page: rect, panel: panel, neck: frame.seat.value)
    }
    let changingPage = menuSize.active
    menuSize = Oscillator(menuSize.target)
    neck = Oscillator(neck.target)
    timer?.invalidate()
    timer = nil
    apply(syncPath: false)
    let now = CACurrentMediaTime()
    flight = (now, .page(track))
    func animate(_ host: CALayer, _ key: String, _ values: [Any]) {
      let motion = CAKeyframeAnimation(keyPath: key)
      motion.values = values
      motion.keyTimes = keyTimes
      motion.duration = track.duration
      motion.calculationMode = .linear
      host.add(motion, forKey: "dock." + key)
    }
    CATransaction.begin()
    CATransaction.setDisableActions(true)
    shell.frame = bounds
    shell.path = paths.last
    shell.shadowPath = paths.last
    animate(shell, "path", paths)
    animate(shell, "shadowPath", paths)
    if changingPage {
      animate(content, "opacity", sampled.map { NSNumber(value: Double($0.page.pageReveal)) })
      // Keep the same click guard as the timer-driven fallback.
      if let readyIdx = sampled.firstIndex(where: { $0.page.pageReveal >= 0.75 }), readyIdx > 0 {
        d.sheet.ignoresMouseEvents = true
        let readyTime = Double(indices[readyIdx]) / SwitchTrack.rate
        DispatchQueue.main.asyncAfter(deadline: .now() + readyTime) { [weak self] in
          guard let self, self.flight?.start == now else { return }
          self.owner?.sheet.ignoresMouseEvents = false
        }
      }
    } else {
      let fade = CABasicAnimation(keyPath: "opacity")
      fade.fromValue = 0.35
      fade.toValue = 1.0
      fade.duration = 0.16
      fade.timingFunction = CAMediaTimingFunction(name: .easeOut)
      content.add(fade, forKey: "dock.opacity")
    }
    CATransaction.commit()
    updateColor()
    return true
  }
  func kick() {
    interruptSwitch()
    if reduced {
      menuSize = Oscillator(menuSize.target)
      open = Oscillator(open.target)
      neck = Oscillator(neck.target)
      mode = Oscillator(mode.target)
      stretch = Oscillator(0)
      if let content = owner?.sheet.contentView?.layer {
        CATransaction.begin()
        CATransaction.setDisableActions(true)
        content.opacity = Float(open.target == 1 ? 1 : 0)
        content.transform = CATransform3DIdentity
        CATransaction.commit()
      }
    } else if animateSwitch() || animatePanel() {
      return
    }
    apply()
    schedule()
  }
  private func schedule() {
    guard moving, timer == nil else { return }
    last = ProcessInfo.processInfo.systemUptime
    let rate = max(60, min(120, window?.screen?.maximumFramesPerSecond ?? 60))
    let t = Timer(timeInterval: 1 / Double(rate), repeats: true) { [weak self] t in
      guard let self else {
        t.invalidate()
        return
      }
      let now = ProcessInfo.processInfo.systemUptime
      let dt = now - self.last
      self.last = now
      let onlyConnector = self.open.target == 1 && !self.open.active && !self.menuSize.active
        && !self.mode.active && !self.stretch.active
      self.open.stepPanel(dt)
      self.menuSize.stepPage(dt)
      self.mode.step(dt, 170, 19)
      self.neck.followSeat(dt)
      self.stretch.step(
        dt, self.stretch.target == 0 ? 210 : 300, self.stretch.target == 0 ? 13 : 30)
      if onlyConnector {
        self.syncLayer()
      } else {
        self.apply()
      }
      if !self.moving {
        t.invalidate()
        self.timer = nil
      }
    }
    timer = t
    RunLoop.main.add(t, forMode: .common)
  }
  var shape: Morph {
    Morph(
      progress: open.value, closing: mode.value, seat: start - page.minY,
      band: band.offsetBy(dx: 0, dy: -page.minY), size: page.size)
  }
  func apply(syncPath: Bool = true) {
    if syncPath { syncLayer() }
    guard let d = owner else { return }
    let a = shape.reveal * menuSize.pageReveal
    if d.reveal != a { d.reveal = a }
    if a == 0 && open.target == 0 { d.settledClose() }
    if d.sheet.alphaValue != a { d.sheet.alphaValue = a }
    let ignore = a < 0.75 || open.target == 0
    if d.sheet.ignoresMouseEvents != ignore { d.sheet.ignoresMouseEvents = ignore }
    if !open.active && open.target == 0 && d.sheet.isVisible { d.sheet.orderOut(nil) }
  }
}
