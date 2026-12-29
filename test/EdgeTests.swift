// Run against the actual AppKit event monitor with an isolated pointer. No
// mouse movement, window ordering or changes to the user's Dock preferences.
var pointer = CGPoint(x: -100_000, y: -100_000)
dock.pointerLocation = { pointer }
dock.pins = ["one", "two", "three"]
for id in dock.pins {
  dock.rows[id] = Row(id: id, title: "Test", project: "", state: "ready",
                      attention: "none", bot: true, updated: 1)
}
dock.left = false
dock.hide = true
dock.prepareDock()
func movePointer(_ dx: CGFloat, _ dy: CGFloat = 0) {
  let frame = dock.rail.frame
  pointer = CGPoint(x: dock.left ? frame.minX + dx : frame.maxX - dx, y: frame.midY + dy)
  let event = NSEvent.mouseEvent(
    with: .mouseMoved, location: .zero, modifierFlags: [],
    timestamp: ProcessInfo.processInfo.systemUptime, windowNumber: dock.rail.windowNumber,
    context: nil, eventNumber: 0, clickCount: 0, pressure: 0)!
  app.sendEvent(event)
}
func wait(_ seconds: Double) { RunLoop.main.run(until: Date(timeIntervalSinceNow: seconds)) }

func checkPosition(tucked: Bool) {
  precondition(dock.tucked == tucked && dock.rail.ignoresMouseEvents == tucked)
  let icons = dock.railHost.layer!.sublayerTransform.m41
  let background = dock.fluid.superview!.layer!.sublayerTransform.m41
  precondition(icons == background)
  precondition(tucked ? (dock.left ? icons < -64 : icons > 64) : icons == 0)
  precondition(dock.railHost.subviews.first!.frame.minX == 0)
  precondition(dock.fluid.timer == nil)
}
for left in [false, true] {
  dock.left = left
  dock.layout()
  checkPosition(tucked: true)
  movePointer(2, dock.rail.frame.height)
  movePointer(29)
  checkPosition(tucked: true)
  // The event itself must start the slide without waiting for a run-loop tick.
  movePointer(28)
  checkPosition(tucked: false)
  movePointer(240)
  wait(0.15)
  movePointer(53)
  wait(0.82)
  checkPosition(tucked: false)
  movePointer(240)
  wait(0.98)
  checkPosition(tucked: true)
  movePointer(5)
  checkPosition(tucked: false)
  dock.selected = "+"
  movePointer(190)
  dock.tick(afterDelay: true)
  checkPosition(tucked: false)
  dock.selected = ""
  dock.tick(afterDelay: true)
  checkPosition(tucked: true)
}
dock.setAutoHide(false)
checkPosition(tucked: false)
movePointer(220)
dock.tick(afterDelay: true)
checkPosition(tucked: false)
dock.setAutoHide(true)
dock.stopDock()
movePointer(0)
dock.accept(Packet(type: "request", id: "test"))
precondition(dock.notices.isEmpty)
precondition([dock.rail, dock.backing, dock.sheet, dock.toast, dock.bubble].allSatisfy { !$0.isVisible })
print("Dock edge events, layer transforms, reversal, delay and close passed")
