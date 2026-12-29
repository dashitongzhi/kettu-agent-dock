// Appended to the isolated AppKit test host. Exercise the actual SwiftUI
// surfaces and observe pixels after the entry transition has settled.
func checkActivityViews() {
  guard !NSWorkspace.shared.accessibilityDisplayShouldReduceMotion else {
    print("Motion disabled by macOS. Animation sampling skipped.")
    return
  }
  let panel = FloatWindow()
  panel.level = .normal
  let rect = NSRect(x: -30000, y: -30000, width: 380, height: 560)
  panel.setFrame(rect, display: false)
  panel.orderBack(nil)
  defer { panel.orderOut(nil) }
  func moves<V: View>(_ view: V) -> Bool {
    let host = NSHostingView(rootView: view)
    host.sizingOptions = []
    panel.contentView = host
    panel.setFrame(rect, display: true)
    func frame() -> Data {
      let image = host.bitmapImageRepForCachingDisplay(in: host.bounds)!
      host.cacheDisplay(in: host.bounds, to: image)
      return Data(bytes: image.bitmapData!, count: image.bytesPerRow * image.pixelsHigh)
    }
    wait(0.52)
    let before = frame()
    wait(0.29)
    if before != frame() { return true }
    wait(0.23)
    return before != frame()
  }
  let d = Dock()
  let live = Row(
    id: "bot", title: "Example", project: "", state: "running",
    attention: "none", bot: true, updated: 1, doing: "thinking")
  let chat = Row(
    id: "chat", title: "Example", project: "", state: "running",
    attention: "none", bot: false, updated: 1, doing: "writing")
  var idle = Row(
    id: "idle", title: "Example", project: "", state: "ready",
    attention: "none", bot: true, updated: 1)
  d.rows = [live.id: live, chat.id: chat, idle.id: idle]
  d.pins = [live.id, chat.id]
  d.selected = live.id
  precondition(moves(Seat(d: d, r: live)), "Bot rail indicator is static")
  precondition(moves(Seat(d: d, r: chat)), "Chat rail indicator is static")
  precondition(moves(Conversation(d: d, r: live)), "Chat header is static")
  precondition(moves(ChoiceRow(d: d, r: live, indented: false)))
  precondition(!moves(Seat(d: d, r: idle)), "Idle avatars should be still")
  idle.backgroundWork = true
  d.rows[idle.id] = idle
  d.selected = idle.id
  precondition(moves(Conversation(d: d, r: idle)), "Background work is not visible")
  print("Bot, chat, header, picker and background animation pixel checks passed")
}
checkActivityViews()
