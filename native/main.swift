import AppKit
import SwiftUI

struct Turn: Decodable, Equatable, Identifiable {
  var number: Int
  let user, assistant: String
  var steps: [ToolStep]?
  var omitted: Int?
  var id: Int { number }
  init(number: Int = 1, user: String, assistant: String) {
    self.number = number
    self.user = user
    self.assistant = assistant
  }
}
struct Packet: Decodable {
  let type: String
  var title, id, operation, tool, command, detail, colorMode, display, grouping: String?
  var paths, projectOrder: [String]?
  var row: Row?
  var rows: [Row]?
  var turns: [Turn]?
  var before, moreBefore, first, token: Int?
  var updated: Double?
  var queued, preview, left, auto, quiet: Bool?
}
func send(_ dict: [String: Any]) {
  guard var data = try? JSONSerialization.data(withJSONObject: dict) else { return }
  data.append(10)
  FileHandle.standardOutput.write(data)
}
let prefs = UserDefaults.standard
final class FloatWindow: NSPanel {
  var interactive = false
  override var canBecomeKey: Bool { interactive }
  override var canBecomeMain: Bool { false }
  override func cancelOperation(_ sender: Any?) { dock.close() }
  init(_ keys: Bool = false) {
    super.init(
      contentRect: NSRect(x: 0, y: 0, width: 64, height: 100),
      styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
    interactive = keys
    isFloatingPanel = true
    isOpaque = false
    backgroundColor = .clear
    hidesOnDeactivate = false
    isReleasedWhenClosed = false
    level = .floating
    hasShadow = true
    collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .ignoresCycle]
    animationBehavior = .none
  }
}
final class Dock: NSObject, ObservableObject, NSApplicationDelegate {
  let rail = FloatWindow(), sheet = FloatWindow(true), toast = FloatWindow()
  let backing = FloatWindow(), fluid = Surface()
  let railHost = NSView(), backdrop = EdgeBackdrop()
  let bubble = FloatWindow()
  var hinted = ""
  func hint(_ id: String, _ on: Bool) {
    if !on && id != hinted { return }
    hinted = ""
    bubble.orderOut(nil)
    guard on, selected.isEmpty, !tucked, origin == nil, notices.isEmpty, tip == nil else { return }
    hinted = id
    DispatchQueue.main.asyncAfter(deadline: .now() + 0.08) { [weak self] in
      guard let self, self.hinted == id, self.selected.isEmpty, !self.tucked,
        let y = self.seatCenters[id], let row = self.rows[id]
      else { return }
      let title = self.avatars[id]?.name ?? row.title
      let text =
        row.activityLabel.isEmpty ? (row.bot && row.title != title ? row.title : row.project) : row.activityLabel
      let view = NSHostingView(rootView: HintView(title: title, text: text))
      let size = view.fittingSize
      view.sizingOptions = []
      let rail = self.rail.frame
      self.bubble.contentView = view
      self.bubble.ignoresMouseEvents = true
      self.bubble.hasShadow = false
      self.bubble.setFrame(
        NSRect(
          x: self.left ? rail.maxX + 4 : rail.minX - 4 - size.width,
          y: rail.maxY - 44 - y - size.height / 2, width: size.width, height: size.height),
        display: true)
      self.fadeIn(self.bubble)
    }
  }
  func fadeIn(_ panel: NSPanel) {
    panel.alphaValue = fluid.reduced ? 1 : 0
    panel.orderFrontRegardless()
    if !fluid.reduced {
      NSAnimationContext.runAnimationGroup { context in
        context.duration = 0.14
        context.timingFunction = CAMediaTimingFunction(name: .easeOut)
        panel.animator().alphaValue = 1
      }
    }
  }
  // Session events drive the small chat window. A channel request has a
  // different identifier and is never matched by title, timestamp, or order.
  @Published var approvalQueue: [String] = []
  @Published var automaticID: String?
  var seenApprovals = Set<String>()
  var searchingLibrary = false
  func enqueueApproval(_ id: String) {
    refreshCards(id)
    guard seenApprovals.insert(id).inserted else { return }
    if selected == id && !closing {
      read()
      return
    }
    approvalQueue.append(id)
    advanceApproval()
  }
  func advanceApproval() {
    guard !closing, automaticID == nil, !searchingLibrary, !showSettings,
      !dragging, (drafts[selected] ?? "").isEmpty,
      rows[selected]?.waiting != true, let next = approvalQueue.first
    else { return }
    show(next, automatic: true)
  }
  func resolveApproval(_ id: String) {
    clearCards(id)
    guard seenApprovals.remove(id) != nil else { return }
    approvalQueue.removeAll { $0 == id }
    if automaticID == id {
      automaticID = nil
      if !(drafts[id] ?? "").isEmpty || sheet.isKeyWindow { return }
      if approvalQueue.isEmpty {
        close()
        return
      }
    }
    advanceApproval()
  }
  var picker = false
  var closing = false
  @Published var showSettings = false
  @Published var handleHover = false
  @Published var dragging = false
  let presentation = PanelPresentation()
  var reveal: CGFloat {
    get { presentation.amount }
    set { presentation.amount = newValue }
  }
  @Published var avatars: [String: BotIcon] = [:]
  func settledClose() {
    guard closing else { return }
    closing = false
    send(["type": "unwatch"])
    selected = ""
    if !notices.isEmpty { redraw() }
    resetHistory()
    error = ""
    showSettings = false
    searchingLibrary = false
    tick()
    if !approvalQueue.isEmpty { DispatchQueue.main.async { self.advanceApproval() } }
  }
  var seatCenters: [String: CGFloat] = [:]
  var dragTime: TimeInterval = 0, dragY: CGFloat = 0
  var currentCenter: CGFloat {
    let b = fluid.band
    guard let y = seatCenters[selected], visible.contains(where: { $0.id == selected }) else {
      return b.maxY - 32
    }
    return max(b.minY + 32, min(b.maxY - 86, b.minY + y))
  }
  func follow(_ centers: [String: CGFloat]) {
    if !hinted.isEmpty && centers[hinted] != seatCenters[hinted] { hint(hinted, false) }
    seatCenters = centers
    if !selected.isEmpty && fluid.open.target == 1 && fluid.neck.target != currentCenter {
      fluid.neck.target = currentCenter
      fluid.kick()
    }
  }
  @Published var projectOrder = [String]()
  @Published var rows = [String: Row]()
  @Published var pins =
    prefs.stringArray(forKey: "railPins") ?? prefs.stringArray(forKey: "pins") ?? []
  var hiddenBots = Set(prefs.stringArray(forKey: "hiddenBots") ?? [])
  func organize(_ icons: [String: BotIcon]) {
    avatars = icons
    let old = pins
    let groups = Dictionary(grouping: icons.keys.filter { rows[$0]?.bot == true }) {
      icons[$0]!.botKey
    }
    let defaults = groups.values.compactMap { ids -> String? in
      guard let id = ids.first, let icon = icons[id], !hiddenBots.contains(icon.botKey) else {
        return nil
      }
      if let main = icon.mainID, ids.contains(main) { return main }
      return ids.sorted { a, b in
        let x = rows[a]?.updated ?? 0
        let y = rows[b]?.updated ?? 0
        return x == y ? a < b : x > y
      }.first
    }
    // Preserve the original "pins" key. The old first-run sample was two bots and one recent chat.
    let sample =
      prefs.object(forKey: "railPins") == nil && old.count == 3
      && old.prefix(2).allSatisfy { rows[$0]?.bot == true } && rows[old[2]]?.bot == false
    var bots = old.filter { rows[$0]?.bot == true }
    if sample {
      var seen = Set<String>()
      bots = bots.compactMap { id in
        guard let icon = icons[id] else { return id }
        guard seen.insert(icon.botKey).inserted else { return nil }
        return defaults.first { icons[$0]?.botKey == icon.botKey } ?? id
      }
    }
    let chats = sample ? [] : old.filter { rows[$0]?.bot != true }
    var keys = Set(bots.compactMap { icons[$0]?.botKey })
    for id in defaults.sorted() where bots.count + chats.count < 25 {
      if let key = icons[id]?.botKey, keys.insert(key).inserted { bots.append(id) }
    }
    let next = bots + chats
    if next != old { pins = next }
    if !rows.isEmpty && prefs.stringArray(forKey:"railPins") != next {
      prefs.set(next, forKey:"railPins")
    }
    if next != old || railHeight.target != railTarget(lane.height) { layout() }
  }
  @Published var left = prefs.bool(forKey: "left")
  @Published var hide = prefs.object(forKey: "auto") as? Bool ?? true
  @Published private(set) var tucked = false
  private(set) var running = false
  var colorMode: String?
  func applyColorMode(_ mode: String?) {
    guard let mode, ["light", "dark", "system"].contains(mode) else { return }
    let next = mode == "system" ? nil : mode
    let appearance: NSAppearance? =
      next == "dark" ? NSAppearance(named: .darkAqua)
      : next == "light" ? NSAppearance(named: .aqua)
      : nil
    let changed = colorMode != next || NSApp.appearance?.name != appearance?.name
    colorMode = next
    if changed {
      NSApp.appearance = appearance
      for window in [rail, sheet, toast, backing, bubble] {
        window.appearance = appearance
      }
      fluid.updateColor()
      backdrop.updateColor()
    }
  }
  @Published var selected = ""
  @Published var turns = [Turn]()
  @Published var awaitingHistory = false
  private var recent = RecentPages<Turn>(maxEntries: 12, maxAge: 180)
  private var prefetchedAt = [String: TimeInterval]()
  @Published var moreBefore: Int?
  @Published var fetchingOlder = false
  var latestToken = 0
  var olderToken = 0
  var pageStart: Int?
  func resetHistory() {
    // The preview never participates in pagination. read() still checks the
    // latest page, and only that response can establish fresh page bounds.
    let preview = rows[selected].flatMap { recent.preview($0.id, updated: $0.updated) }
    turns = preview ?? []
    awaitingHistory = !selected.isEmpty && selected != "+" && preview == nil
    if moreBefore != nil { moreBefore = nil }
    if fetchingOlder { fetchingOlder = false }
    pageStart = nil
    latestToken += 1
    olderToken += 1
  }
  @Published var drafts = [String: String]()
  @Published var busy = Set<String>()
  @Published var error = ""
  @Published var notices = [Packet]()
  @Published var cards = [String: [PendingCard]]()
  @Published var replies = [String: PendingCard.Reply]()
  @Published var cardErrors = [String: String]()
  @Published var questionInFlight: String?
  @Published var canRelayQuestions = false
  var questionAccess: () -> Bool = { AXIsProcessTrusted() }
  var openSessionURL: (URL) -> Bool = { NSWorkspace.shared.open($0) }
  let cardQueue = DispatchQueue(label: "local.kettu.edge-dock.cards", qos: .userInitiated)
  @Published var loads = [String: UUID]()
  var readCards: (String) -> [PendingCard]? = { PendingStore.load($0) }
  @Published var pending = Set<String>()
  @Published var tip: Row?
  @Published var loading = true
  @Published var quiet = prefs.bool(forKey: "quiet")
  var screens: NSScreen {
    NSScreen.screens.first(where: { $0.localizedName == prefs.string(forKey: "display") })
      ?? NSScreen.screens[0]
  }
  var lane: NSRect {
    var f = screens.visibleFrame
    f.origin.y += 10
    f.size.height -= min(132, f.height * 0.19)
    return f
  }
  var yKey: String { "offset." + screens.localizedName }
  var visible: [Row] { pins.compactMap { rows[$0] } }
  private var tuckTimer: Timer?
  private var tuckWatch: Timer?
  private var pointerMonitors: [Any] = []
  var origin: CGFloat?
  var outside: Any?
  var avatarRevision = 0
  var reported = false
  func reportLayout() {
    DispatchQueue.main.asyncAfter(deadline: .now() + 0.35) {
      let edge = self.left ? "left" : "right"
      let safe = [self.rail, self.sheet, self.toast, self.backing].allSatisfy {
        $0.frame.maxY <= self.lane.maxY + 1
      }
      let images = self.visible.filter { $0.bot && self.avatars[$0.id]?.picture != nil }.count
      let botCount = self.visible.filter { $0.bot }.count
      let info =
        "Dock pinnedAvatars=\(images)/\(botCount) edge=\(edge) visible=\(self.rail.isVisible) pinned=\(self.visible.count) panel=\(self.sheet.isVisible) topSafe=\(safe) rail=\(self.rail.frame) sheet=\(self.sheet.frame)"
      FileHandle.standardError.write(Data((info + "\n").utf8))
    }
  }
  func applicationDidFinishLaunching(_ n: Notification) {
    send(["type": "boot"])
    Thread.detachNewThread {
      while let str = readLine() {
        guard let p = try? JSONDecoder().decode(Packet.self, from: Data(str.utf8)) else { continue }
        // Parse the latest replies before dispatching so the open chat appears
        // immediately; warm older turns right after.
        if p.type == "history" || p.type == "live" || p.type == "prefetch" {
          let list = p.turns ?? []
          let headCount = max(0, list.count - 2)
          for turn in list.suffix(2) where !turn.assistant.isEmpty {
            autoreleasepool { ReplyText.prepare(turn.assistant) }
          }
          DispatchQueue.main.async { self.accept(p) }
          if headCount > 0 {
            for turn in list.prefix(headCount).reversed() where !turn.assistant.isEmpty {
              autoreleasepool { ReplyText.prepare(turn.assistant) }
            }
          }
          continue
        }
        DispatchQueue.main.async { self.accept(p) }
      }
      DispatchQueue.main.async { NSApp.terminate(nil) }
    }
  }

  func prepareDock() {
    running = true
    fluid.owner = self
    backing.hasShadow = false
    backing.ignoresMouseEvents = true
    backing.contentView = backdrop
    backdrop.install(fluid, rail: railHost)
    rail.acceptsMouseMovedEvents = true
    rail.hasShadow = false
    sheet.hasShadow = false
    let host = NSHostingView(rootView: Rail(d: self))
    host.sizingOptions = []
    rail.contentView = railHost
    railHost.addSubview(host)
    host.autoresizingMask = [.width, .height]
    host.frame = railHost.bounds
    let content = NSHostingView(rootView: Details(d: self))
    content.sizingOptions = []
    content.wantsLayer = true
    sheet.contentView = content
    let notice = NSHostingView(rootView: Notice(d: self))
    notice.sizingOptions = []
    toast.contentView = notice
    toast.hasShadow = false
    layout()
    if hide { setTucked(true, animated: false) }
    startMonitoring()
  }

  func startDock() {
    guard !running else { return }
    prepareDock()
    backing.orderFrontRegardless()
    rail.orderFrontRegardless()
    sync()
    sendPrefs()
    outside = NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown]) {
      [weak self] _ in self?.close()
    }
    NSEvent.addLocalMonitorForEvents(matching: .keyDown) { e in
      if e.keyCode == 53 {
        if self.showSettings {
          self.showSettings = false
          self.advanceApproval()
          return nil
        }
        self.close()
        return nil
      }
      if e.modifierFlags.intersection(.deviceIndependentFlagsMask) == [.command],
        let k = e.charactersIgnoringModifiers,
        let cmd = ["v": "paste:", "c": "copy:", "x": "cut:", "a": "selectAll:", "z": "undo:"][k],
        NSApp.sendAction(NSSelectorFromString(cmd), to: nil, from: nil)
      {
        return nil
      }
      return e
    }
    Timer.scheduledTimer(withTimeInterval: 60, repeats: true) { _ in self.sync() }
  }
  func applicationDidChangeScreenParameters(_ n: Notification) {
    guard running else { return }
    layout()
    tick()
    sendPrefs()
  }
  func sync() { send(["type": "hello", "pins": pins]) }

  func sendPrefs() {
    guard running else { return }
    send([
      "type": "prefs",
      "left": left,
      "auto": hide,
      "quiet": quiet,
      "display": prefs.string(forKey: "display") ?? "",
      "screens": NSScreen.screens.map(\.localizedName),
      "grouping": prefs.string(forKey: "dockListGrouping") ?? ListGrouping.recent.rawValue,
      "pinnedCount": pins.count,
      "version": Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "0.8.10",
    ])
  }

  func applyConfig(_ p: Packet) {
    if let side = p.left { left = side }
    if let auto = p.auto { setAutoHide(auto) }
    if let muted = p.quiet { quiet = muted }
    if let display = p.display {
      if display.isEmpty {
        prefs.removeObject(forKey: "display")
      } else if NSScreen.screens.contains(where: { $0.localizedName == display }) {
        prefs.set(display, forKey: "display")
      }
    }
    if let grouping = p.grouping, ListGrouping(rawValue: grouping) != nil {
      prefs.set(grouping, forKey: "dockListGrouping")
    }
    save()
    objectWillChange.send()
  }

  func setAutoHide(_ on: Bool) {
    guard hide != on else { return }
    hide = on
    prefs.set(on, forKey: "auto")
    startMonitoring()
    sendPrefs()
  }

  func stopDock() {
    guard running else { return }
    running = false
    recent.clear()
    stopMonitoring()
    hint(hinted, false)
    for window in [rail, backing, sheet, toast, bubble] { window.orderOut(nil) }
    // Ask Kettu to stop its auto-started program, so it won't respawn.
    send(["type": "close"])
  }

  private func stopMonitoring() {
    tuckTimer?.invalidate()
    tuckTimer = nil
    tuckWatch?.invalidate()
    tuckWatch = nil
    for monitor in pointerMonitors { NSEvent.removeMonitor(monitor) }
    pointerMonitors.removeAll()
  }

  private func startMonitoring() {
    stopMonitoring()
    if hide {
      // A tucked rail passes mouse events through to the app underneath.
      // AppKit delivers events from our own windows only to the local monitor.
      let mask: NSEvent.EventTypeMask = [.mouseMoved, .leftMouseDragged]
      let external = NSEvent.addGlobalMonitorForEvents(matching: mask) { [weak self] _ in
        self?.tick()
      }
      let local = NSEvent.addLocalMonitorForEvents(matching: mask) { [weak self] event in
        self?.tick()
        return event
      }
      pointerMonitors = [external, local].compactMap { $0 }
    }
    tick()
  }

  private func syncTuckWatch() {
    guard running, hide, !tucked else {
      tuckWatch?.invalidate()
      tuckWatch = nil
      return
    }
    guard tuckWatch == nil else { return }
    let timer = Timer(timeInterval: 0.5, repeats: true) { [weak self] _ in
      self?.tick()
    }
    tuckWatch = timer
    RunLoop.main.add(timer, forMode: .common)
  }

  private func setTucked(_ value: Bool, animated: Bool = true) {
    guard value != tucked else {
      syncTuckWatch()
      return
    }
    if value { hint(hinted, false) }
    tucked = value
    rail.ignoresMouseEvents = value
    backdrop.setTucked(value, rail: railHost, animated: animated && !fluid.reduced)
    syncTuckWatch()
  }

  var pointerLocation: () -> CGPoint = { NSEvent.mouseLocation }
  func tick(afterDelay: Bool = false) {
    guard running else { return }
    if !hide || origin != nil || !selected.isEmpty || tip != nil || !notices.isEmpty {
      tuckTimer?.invalidate()
      tuckTimer = nil
      setTucked(false)
      return
    }
    let mouse = pointerLocation()
    let frame = rail.frame
    let dx = abs(mouse.x - (left ? frame.minX : frame.maxX))
    let dy = max(0, abs(mouse.y - frame.midY) - fluid.band.height / 2)
    let distance = hypot(dx, dy)
    if tucked ? distance <= 28 : frame.insetBy(dx: -4, dy: -6).contains(mouse) {
      tuckTimer?.invalidate()
      tuckTimer = nil
      setTucked(false)
    } else if tucked || afterDelay {
      setTucked(true)
      backdrop.approach(unit((160 - distance) / 132), animated: !fluid.reduced)
    } else if tuckTimer == nil {
      // Match OpenBot's one-shot leave delay. Recheck before hiding in case
      // the pointer returned or the user opened a panel during the delay.
      let timer = Timer(timeInterval: 0.9, repeats: false) { [weak self] _ in
        self?.tuckTimer = nil
        self?.tick(afterDelay: true)
      }
      tuckTimer = timer
      RunLoop.main.add(timer, forMode: .common)
    }
  }
  private var railHeight = Oscillator(0)
  private var resizing: Timer?
  private var previousFrameTime: TimeInterval = 0
  private func railTarget(_ height: CGFloat) -> CGFloat {
    // Let the rail grow cleanly for many Bots up to the screen's safe height,
    // then scroll without clipping or a visible scrollbar.
    min(height, CGFloat(visible.count) * 54 + 152)
  }
  func resizeRail(to target: CGFloat) {
    if railHeight.value == 0 || fluid.reduced || !rail.isVisible {
      railHeight = Oscillator(target)
      return
    }
    railHeight.target = target
    guard resizing == nil, railHeight.active else { return }
    previousFrameTime = ProcessInfo.processInfo.systemUptime
    let timer = Timer(
      timeInterval: 1 / Double(max(60, min(120, screens.maximumFramesPerSecond))), repeats: true
    ) { [weak self] timer in
      guard let self else {
        timer.invalidate()
        return
      }
      let now = ProcessInfo.processInfo.systemUptime
      let previous = self.railHeight.value.rounded()
      self.railHeight.step(now - self.previousFrameTime, 320, 26)
      self.previousFrameTime = now
      if self.railHeight.value.rounded() != previous { self.layout() }
      if !self.railHeight.active {
        timer.invalidate()
        self.resizing = nil
      }
    }
    resizing = timer
    RunLoop.main.add(timer, forMode: .common)
  }
  func layout(presenting: Bool = false) {
    let f = lane
    let width: CGFloat = 64
    resizeRail(to: railTarget(f.height))
    let height = min(f.height, max(152, railHeight.value.rounded()))
    let offset = (prefs.object(forKey: yKey) as? Double) ?? 0.5
    let y = (f.minY + (f.height - height) * max(0, min(1, offset))).rounded()
    // Opening a page often leaves every frame unchanged. Let AppKit coalesce
    // actual resizes with the next display pass, including the new content.
    func place(_ panel: NSPanel, _ frame: NSRect) {
      if panel.frame != frame { panel.setFrame(frame, display: false) }
    }
    place(rail, NSRect(x: left ? f.minX : f.maxX - width, y: y, width: width, height: height))
    let w = min(380, f.width - 90)
    let h = min(560, f.height)
    let mid = y + height / 2
    func rect(_ a: CGFloat, _ b: CGFloat) -> NSRect {
      NSRect(
        x: left ? f.minX + 82 : f.maxX - 82 - a, y: min(max(f.minY, mid - b / 2), f.maxY - b),
        width: a, height: b)
    }
    let menuWidth = min(320, w)
    let menuHeight = min(h, max(468, height - 88))
    let full = rect(w, h)
    var menuSize = rect(menuWidth, menuHeight)
    let shift = max(0, min(39, (menuHeight - height + 88) / 2 - 28))
    menuSize.origin.y = max(f.minY, min(mid - menuHeight / 2 - shift, f.maxY - menuHeight))
    place(sheet, picker ? menuSize : full)
    let sw = min(f.width, w + 110)
    let floorY = max(f.minY, min(rail.frame.minY, full.minY - 32))
    let ceiling = min(f.maxY, max(rail.frame.maxY, full.maxY + 32))
    place(backing, CGRect(x: left ? f.minX : f.maxX - sw, y: floorY,
                          width: sw, height: ceiling - floorY))
    fluid.left = left
    fluid.full = CGRect(x: 0, y: backing.frame.maxY - full.maxY, width: w, height: h)
    fluid.compact = CGRect(
      x: 0, y: backing.frame.maxY - menuSize.maxY, width: menuWidth, height: menuHeight)
    fluid.menuSize.target = picker ? 1 : 0
    if fluid.open.value < 0.02 { fluid.menuSize = Oscillator(fluid.menuSize.target) }
    fluid.band = CGRect(
      x: 0, y: backing.frame.maxY - rail.frame.maxY + 44, width: 64, height: rail.frame.height - 88)
    backdrop.place(fluid, rail: railHost, tucked: tucked)
    if presenting {
      fluid.present(true, at: currentCenter)
    } else {
      if !selected.isEmpty && fluid.open.target == 1 { fluid.neck.target = currentCenter }
      fluid.kick()
    }
    let th = min(f.height, notices.isEmpty ? 72.0 : 236.0)
    let tf = noticeFrame(
      rect(min(350, w), th), panel: selected.isEmpty ? nil : sheet.frame,
      lane: f, left: left)
    place(toast, tf)
  }
  func move(_ end: Bool) {
    if end {
      dragging = false
      advanceApproval()
      fluid.stretch.target = 0
      fluid.kick()
      origin = nil
      tick()
      return
    }
    let mouse = NSEvent.mouseLocation
    let now = ProcessInfo.processInfo.systemUptime
    if origin == nil {
      dragging = true
      origin = mouse.y - rail.frame.minY
    } else {
      fluid.stretch.target = max(
        -14, min(14, -9 * (mouse.y - dragY) / max(1, (now - dragTime) * 1000)))
    }
    dragY = mouse.y
    dragTime = now
    let f = lane
    let t = (mouse.y - (origin ?? 0) - f.minY) / max(1, f.height - rail.frame.height)
    prefs.set(min(1, max(0, t)), forKey: yKey)
    layout()
  }
  func toggle(_ id: String) {
    if pins.contains(id) {
      pins.removeAll { $0 == id }
      if let key = avatars[id]?.botKey { hiddenBots.insert(key) }
    } else if pins.count < 25 {
      if let key = avatars[id]?.botKey { hiddenBots.remove(key) }
      pins.append(id)
    }
    save()
  }
  func save() {
    pins = pins.filter { rows[$0]?.bot == true } + pins.filter { rows[$0]?.bot != true }
    prefs.set(pins, forKey: "railPins")
    prefs.set(Array(hiddenBots), forKey: "hiddenBots")
    prefs.set(left, forKey: "left")
    prefs.set(quiet, forKey: "quiet")
    layout()
    sendPrefs()
  }
  func close() {
    guard !selected.isEmpty, !closing else { return }
    automaticID = nil
    closing = true
    fluid.present(false, at: currentCenter)
  }
  func show(_ id: String, automatic: Bool = false) {
    if selected == id && !closing {
      close()
      return
    }
    // Chats share the same frame. Only the connector needs a new target.
    let switching = !selected.isEmpty && !picker && id != "+" && !closing
      && sheet.isVisible && tip == nil && notices.isEmpty
    if !approvalQueue.isEmpty { approvalQueue.removeAll { $0 == id } }
    automaticID = automatic ? id : nil
    searchingLibrary = false
    hint(hinted, false)
    closing = false
    picker = id == "+"
    showSettings = false
    selected = id
    resetHistory()
    error = ""
    if switching {
      fluid.present(true, at: currentCenter)
    } else {
      tip = nil
      redraw(presenting: true)
    }
    if picker { send(["type": "unwatch"]); sync() } else { read() }
    if automatic {
      if sheet.isKeyWindow { sheet.resignKey() }
      sheet.orderFrontRegardless()
    } else if !switching || !sheet.isKeyWindow {
      sheet.makeKeyAndOrderFront(nil)
    }
    if !floatingNotices.isEmpty { toast.orderFrontRegardless() }
    if rows[id]?.waiting == true && loads[id] == nil { refreshCards(id) }
  }
  func prefetch(_ id: String) {
    guard running, !id.isEmpty, id != "+", id != selected, let row = rows[id] else { return }
    let now = ProcessInfo.processInfo.systemUptime
    if recent.preview(id, updated: row.updated, now: now) != nil { return }
    if let last = prefetchedAt[id], now - last < 10 { return }
    prefetchedAt[id] = now
    send(["type": "prefetch", "id": id, "updated": row.updated])
  }
  func read() {
    if selected.isEmpty || selected == "+" { return }
    latestToken += 1
    var msg: [String: Any] = ["type": "history", "id": selected, "token": latestToken]
    if turns.isEmpty { msg["quick"] = true }
    send(msg)
  }
  func older() {
    guard let before = moreBefore, before > 1, !fetchingOlder, !selected.isEmpty, selected != "+"
    else { return }
    fetchingOlder = true
    olderToken += 1
    send(["type": "history", "id": selected, "before": before, "token": olderToken])
  }
  func receiveHistory(_ p: Packet) {
    guard selected == p.id else { return }
    let batch = p.turns ?? []
    if let before = p.before {
      guard p.token == olderToken else { return }
      fetchingOlder = false
      guard before == moreBefore else { return }
      moreBefore = (p.moreBefore ?? before) < before ? p.moreBefore : nil
      pageStart = p.first ?? pageStart
      turns = batch.filter { $0.number < before } + turns
    } else {
      guard p.token == latestToken else { return }
      if p.preview == true {
        if turns.isEmpty && !batch.isEmpty {
          turns = batch
          if awaitingHistory { awaitingHistory = false }
        }
        return
      }
      if awaitingHistory { awaitingHistory = false }
      if let row = rows[selected] {
        recent.store(batch, for: selected, updated: row.updated)
      }
      let first = p.first ?? Int.max
      let keepEarlier = pageStart.map { $0 < first } ?? false
      if !keepEarlier {
        pageStart = p.first
        moreBefore = p.moreBefore
      }
      let refreshed = (keepEarlier ? turns.filter { $0.number < first } : []) + batch
      if turns != refreshed { turns = refreshed }
    }
  }
  func submit(_ id: String) {
    guard rows[id]?.waiting != true, let text = drafts[id], !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty,
      !busy.contains(id)
    else { return }
    busy.insert(id)
    error = ""
    send(["type": "send", "text": text, "id": id])
  }
  func open(_ id: String) {
    guard !id.isEmpty, let encoded = id.addingPercentEncoding(withAllowedCharacters: .alphanumerics),
      let url = URL(string: "kettu://session/" + encoded), openSessionURL(url)
    else {
      error = "无法打开原会话，请在 Kettu 中查看"
      return
    }
    close()
    dismissTip()
  }
  func redraw(presenting: Bool = false) {
    tick()
    layout(presenting: presenting)
    if floatingNotices.isEmpty && tip == nil {
      toast.orderOut(nil)
    } else {
      hint(hinted, false)
      if toast.isVisible { toast.orderFrontRegardless() } else { fadeIn(toast) }
    }
  }
  func dismissTip() {
    tip = nil
    redraw()
  }
  func flash(_ r: Row) {
    guard selected != r.id, notices.isEmpty else { return }
    tip = r
    redraw()
    DispatchQueue.main.asyncAfter(deadline: .now() + 7) {
      if self.tip?.id == r.id && self.tip?.updated == r.updated { self.dismissTip() }
    }
  }
  func answer(_ id: String, _ decision: String) {
    guard running, ["allow_once", "deny"].contains(decision),
      notices.contains(where: { $0.id == id && $0.detail == nil }), !pending.contains(id) else { return }
    pending.insert(id)
    send(["type": "answer", "id": id, "decision": decision])
  }
  func accept(_ p: Packet) {
    applyColorMode(p.colorMode)
    if p.type == "start" || p.type == "show" { startDock() }
    guard running else { return }
    let id = p.id ?? ""
    if let order = p.projectOrder, order != projectOrder { projectOrder = order }
    switch p.type {
    case "colorMode": break
    case "config": applyConfig(p)
    case "show":
      if selected != "+" || closing { show("+") } else { sheet.makeKeyAndOrderFront(nil) }
      reportLayout()
    case "list":
      let list = p.rows ?? []
      var refreshed = Dictionary(list.map { ($0.id, $0) }, uniquingKeysWith: { a, _ in a })
      // A waiting chat may be older than the list limit or belong to a child.
      for id in seenApprovals where refreshed[id] == nil { refreshed[id] = rows[id] }
      if rows != refreshed { rows = refreshed }
      for id in Array(seenApprovals) where rows[id]?.waiting != true { resolveApproval(id) }
      if rows[selected]?.waiting == true && loads[selected] == nil { refreshCards(selected) }
      let bots = Set(list.filter(\.bot).map(\.id))
      avatarRevision += 1
      let revision = avatarRevision
      DispatchQueue.global(qos: .utility).async {
        let icons = BotIcon.read(sessions: bots)
        DispatchQueue.main.async { if self.avatarRevision == revision { self.organize(icons) } }
      }
      if loading { loading = false }
      if !reported {
        reported = true
        reportLayout()
      }

    case "remove":
      if let r = p.row {
        recent.remove(r.id)
        rows.removeValue(forKey: r.id)
        pins.removeAll { $0 == r.id }
        if selected == r.id { close() }
        resolveApproval(r.id)
        save()
        if r.bot { sync() }
      }
    case "update", "finished", "approval":
      if let r = p.row {
        let before = rows[r.id]
        if before != r {
          if before?.updated != r.updated || before?.active != r.active { recent.remove(r.id) }
          rows[r.id] = r
        }
        if r.waiting && (p.type == "approval" || before?.waiting != true) { enqueueApproval(r.id) }
        if r.waiting && before?.waiting == true && p.type != "approval" && before?.waitingCount != r.waitingCount {
          refreshCards(r.id)
        }
        if !r.waiting { resolveApproval(r.id) }
        if !r.waiting && p.type == "finished" && pins.contains(r.id) && !quiet {
          flash(r)
        }
        if selected == r.id && (p.type == "finished" || before?.active != r.active) {
          read()
        }
        if before == nil && pins.contains(r.id) { layout() }
        if before == nil && r.bot { sync() }
      }
    case "live":
      guard id == selected, p.token == latestToken, let next = p.turns?.last else { return }
      if let last = turns.last, next.number == last.number {
        if last != next { turns[turns.count - 1] = next }
      } else if next.number > (turns.last?.number ?? 0) {
        turns.append(next)
      }
      if let row = rows[id] {
        recent.store(turns, for: id, updated: row.updated)
      }
    case "prefetch":
      guard let updated = p.updated, let batch = p.turns, !batch.isEmpty,
            let row = rows[id], row.updated == updated,
            recent.preview(id, updated: updated) == nil
      else { return }
      recent.store(batch, for: id, updated: updated)
    case "history": receiveHistory(p)
    case "sent":
      busy.remove(id)
      drafts[id] = ""
      if selected == id {
        error = p.queued == true ? "已排队" : "已发送"
        read()
      }
    case "request":
      if !notices.contains(where: { $0.id == id }) {
        tip = nil
        notices.append(p)
        if rows[selected]?.waiting == true && !inlineIDs.contains(id) { refreshCards(selected) }
        redraw()
      }
    case "answered":
      for key in Array(cards.keys) where cards[key]?.contains(where: { $0.id == id }) == true {
        cards[key]?.removeAll { $0.id == id }
      }
      pending.remove(id)
      sync()
      notices.removeAll { $0.id == id }
      redraw()
    case "error":
      if p.operation == "history" {
        guard id == selected, p.token == (p.before == nil ? latestToken : olderToken) else {
          return
        }
        if p.before != nil {
          fetchingOlder = false
        } else {
          awaitingHistory = false
          recent.remove(id)
        }
        error = "暂时无法读取会话记录"
        return
      }
      if p.operation == "answer" {
        pending.remove(id)
        if let i = notices.firstIndex(where: { $0.id == id }) {
          notices[i].detail = "请求可能已处理，请回 Kettu 确认。"
        }
        return
      }
      busy.remove(id)
      loading = false
      if selected == id || id.isEmpty { error = p.detail ?? "操作失败" }
    default: break
    }
  }
}
let app = NSApplication.shared
let dock = Dock()
app.delegate = dock
app.run()
