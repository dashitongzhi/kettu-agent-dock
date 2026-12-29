import CoreGraphics
// Geometry and spring behavior adapted from OpenBot 2211655 (see reference-notices).
import Foundation

struct Oscillator {
  var value: CGFloat
  var velocity: CGFloat = 0
  var target: CGFloat
  init(_ start: CGFloat) {
    value = start
    target = start
  }
  var active: Bool { value != target || velocity != 0 }
  mutating func step(_ seconds: CGFloat, _ stiffness: CGFloat, _ damping: CGFloat) {
    if !active { return }
    let h = min(seconds, 1 / 30) / 4
    for _ in 0..<4 {
      velocity += ((target - value) * stiffness - velocity * damping) * h
      value += velocity * h
    }
    if abs(velocity) < 0.01 && abs(value - target) < 0.005 { self = Oscillator(target) }
  }
}
func unit(_ x: CGFloat) -> CGFloat { max(0, min(1, x)) }
struct Morph {
  let box: CGRect
  let reveal, connection, radius: CGFloat
  static func edge(_ t: CGFloat, _ a: CGFloat, _ b: CGFloat, _ c: CGFloat) -> CGFloat {
    let tail = (c - b) / 0.58
    if t >= 1 { return c + tail * (t - 1) }
    let span: CGFloat = t < 0.42 ? 0.42 : 0.58
    let v = t < 0.42 ? t / span : (t - 0.42) / span
    let slope = (c < a ? -1.0 : 1.0) * min(abs(c - a), 3 * abs(tail), 3 * abs(b - a) / 0.42)
    let from = t < 0.42 ? a : b
    let to = t < 0.42 ? b : c
    let u = 1 - v
    return from + (to - from) * v * v * (3 - 2 * v) + span * v * u
      * (u * (t < 0.42 ? 0 : slope) - v * (t < 0.42 ? slope : tail))
  }
  // Coordinates from the inner side of the sheet, with the rail on the right.
  init(progress: CGFloat, closing: CGFloat, seat: CGFloat, band: CGRect, size: CGSize) {
    let t = max(0, progress)
    let c = unit(closing)
    let y = seat
    let a = band.minY + 10
    let b = band.maxY - 10
    let upper = Self.edge(t, y - 22, a + c * max(0, y - 48.4 - a), 0)
    let lower = Self.edge(t, y + 22, b - c * max(0, b - y - 48.4), size.height)
    let width = 44 + (size.width - 44) * pow(t, 1 + 0.7 * c)
    let slide = 1 - unit(t / 0.42)
    let right = size.width + 72 * slide * slide
    box = CGRect(x: right - width, y: upper, width: width, height: max(1, lower - upper))
    let vertical = (box.height - 44) / max(1, size.height - 44)
    // Ease in as the panel approaches its final bounds. The leading edge
    // should already cover the text before it becomes legible.
    let content = unit(1 - (1 - min(t, vertical)) * 5)
    reveal = content * content
    connection = unit((1 - c) * (t - 0.336) / 0.3 + c * (t - 0.16) / 0.2)
    radius = 22 + 2 * unit(vertical)
  }
}

// The connector is 60 pt high. Include the path's shoulders, the 15 pt blur
// and antialiasing on both sides of the old and new positions.
struct ConnectorFrame {
  static func damage(from previous: CGFloat, to current: CGFloat, band: CGRect,
                     bounds: CGRect, left: Bool) -> CGRect {
    func center(_ y: CGFloat) -> CGFloat { min(band.maxY - 30, max(band.minY + 30, y)) }
    let a = center(previous), b = center(current)
    guard a != b else { return .null }
    let x = left ? bounds.minX + 64 : bounds.maxX - 64
    return CGRect(x: x - 60, y: min(a, b) - 70, width: 120, height: abs(a - b) + 140)
      .integral.intersection(bounds)
  }
}

extension Oscillator {
  mutating func stepPanel(_ dt: CGFloat) {
    if target == 1 { step(dt, 550, 40) } else { step(dt, 280, 33) }
  }

  mutating func stepPage(_ dt: CGFloat) { step(dt, 520, 40) }

  // Finish fading before the last few percent of the spring. A slight
  // overshoot must not dim a page that was already fully visible.
  var pageReveal: CGFloat { unit((0.80 - abs(value - target)) / 0.76) }

  mutating func followSeat(_ dt: CGFloat) {
    // Settle within a fraction of a pixel. Do not spend another second
    // animating a displacement smaller than the screen can represent.
    step(dt, 340, 31)
    if abs(value - target) < 0.15 && abs(velocity) < 3 { self = Oscillator(target) }
  }
}

// Precompute one uninterrupted switch or open/close flight. Core Animation and
// interrupted transitions use the same clock, even if SwiftUI layout or IMK
// focus setup occupies the main run loop.
struct SwitchTrack {
  struct Frame {
    var page, seat: Oscillator
  }
  static let rate: CGFloat = 120
  let frames: [Frame]
  var duration: TimeInterval { Double(frames.count - 1) / Self.rate }

  init(page: Oscillator, seat: Oscillator) {
    var f = Frame(page: page, seat: seat)
    var samples = [f]
    while (f.page.active || f.seat.active) && samples.count <= Int(Self.rate) {
      f.page.stepPage(1 / Self.rate)
      f.seat.followSeat(1 / Self.rate)
      samples.append(f)
    }
    frames = samples
  }

  func frame(at elapsed: TimeInterval) -> Frame {
    let offset = max(0, min(duration, elapsed)) * Self.rate
    let index = min(frames.count - 1, Int(offset))
    var frame = frames[index]
    guard index + 1 < frames.count else { return frame }
    let next = frames[index + 1], part = offset - CGFloat(index)
    frame.page.value += (next.page.value - frame.page.value) * part
    frame.seat.value += (next.seat.value - frame.seat.value) * part
    return frame
  }
}

struct PanelTrack {
  struct Frame {
    var open, mode, page, seat: Oscillator
  }
  static let rate: CGFloat = 120
  let frames: [Frame]
  var duration: TimeInterval { Double(frames.count - 1) / Self.rate }

  init(open: Oscillator, mode: Oscillator, page: Oscillator, seat: Oscillator) {
    var f = Frame(open: open, mode: mode, page: page, seat: seat)
    var samples = [f]
    while (f.open.active || f.mode.active || f.page.active || f.seat.active)
      && samples.count <= Int(Self.rate * 1.2)
    {
      f.open.stepPanel(1 / Self.rate)
      f.mode.step(1 / Self.rate, 170, 19)
      f.page.stepPage(1 / Self.rate)
      f.seat.followSeat(1 / Self.rate)
      samples.append(f)
    }
    frames = samples
  }

  func frame(at elapsed: TimeInterval) -> Frame {
    let offset = max(0, min(duration, elapsed)) * Self.rate
    let index = min(frames.count - 1, Int(offset))
    var frame = frames[index]
    guard index + 1 < frames.count else { return frame }
    let next = frames[index + 1], part = offset - CGFloat(index)
    frame.open.value += (next.open.value - frame.open.value) * part
    frame.mode.value += (next.mode.value - frame.mode.value) * part
    frame.page.value += (next.page.value - frame.page.value) * part
    frame.seat.value += (next.seat.value - frame.seat.value) * part
    return frame
  }
}
