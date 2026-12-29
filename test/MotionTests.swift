import CoreGraphics
import Foundation

@main struct MotionTests {
  static func main() {
    for fps: CGFloat in [60, 90, 120] {
      for (k, c): (CGFloat, CGFloat) in [
        (190, 19), (280, 33), (210, 13), (320, 24), (260, 22), (520, 40),
      ] {
        var spring = Oscillator(0)
        spring.target = 1
        for _ in 0..<Int(fps * 2) { spring.step(1 / fps, k, c) }
        precondition(!spring.active && spring.value == 1)
        spring.target = 0
        for _ in 0..<Int(fps / 10) { spring.step(1 / fps, k, c) }
        let before = spring.value
        spring.target = 1
        precondition(spring.value == before)
        for _ in 0..<Int(fps * 2) { spring.step(1 / fps, k, c) }
        precondition(!spring.active && spring.value == 1)
      }
    }
    // Use the real transitions at both refresh rates, including the spring's
    // overshoot. Once visible, the new page must not fade out a second time.
    for fps: CGFloat in [60, 90, 120] {
      let dt = 1 / fps
      for target: CGFloat in [0, 1] {
        var page = Oscillator(1 - target)
        page.target = target
        var last: CGFloat = 0
        for i in 1...Int(fps) {
          page.stepPage(dt)
          let opacity = page.pageReveal
          precondition(opacity >= last && opacity - last <= 18 * dt)
          if CGFloat(i) * dt >= 0.05 { precondition(opacity > 0) }
          if CGFloat(i) * dt >= 0.22 { precondition(opacity == 1) }
          last = opacity
        }
        precondition(!page.active)
      }
      for h: CGFloat in [64, 280, 518] {
        let band = CGRect(x: 0, y: 280 - h / 2, width: 64, height: h)
        var spring = Oscillator(0)
        spring.target = 1
        var last: CGFloat = 0
        for i in 1...Int(fps) {
          spring.stepPanel(dt)
          let m = Morph(progress: spring.value, closing: 0, seat: band.minY + 32,
                        band: band, size: CGSize(width: 380, height: 560))
          precondition(m.reveal >= last && m.reveal - last <= 18 * dt)
          if CGFloat(i) * dt >= 0.14 { precondition(m.reveal > 0) }
          if CGFloat(i) * dt >= 0.275 { precondition(m.reveal >= 0.99) }
          last = m.reveal
        }
        precondition(!spring.active)
      }
    }
    // The shape layer uses AppKit's bottom-left origin. Sample through the
    // seams as well as the silhouette so reversed subpaths cannot cut holes.
    let frame = CGRect(x: 0, y: 0, width: 490, height: 624)
    let band = CGRect(x: 0, y: 58, width: 64, height: 404)
    for left in [false, true] {
      for page in [CGRect(x: 0, y: 32, width: 380, height: 560),
                   CGRect(x: 0, y: 45, width: 320, height: 468)] {
        for y in [band.minY + 32, band.midY, band.maxY - 32] {
          let m = Morph(progress: 1, closing: 0, seat: y - page.minY,
                        band: band.offsetBy(dx: 0, dy: -page.minY), size: page.size)
          func path(_ panel: Morph?) -> CGPath {
            SurfacePath.make(bounds: frame, left: left, band: band, stretch: 0,
                             page: page, panel: panel, neck: y)
          }
          func point(_ fromEdge: CGFloat, _ top: CGFloat) -> CGPoint {
            CGPoint(x: left ? fromEdge : frame.width - fromEdge, y: frame.height - top)
          }
          let shape = path(m), closed = path(nil)
          precondition(closed.contains(point(30, y)) && !closed.contains(point(110, y)))
          precondition(!closed.contains(point(30, band.maxY + 58)))
          for distance in 25...120 {
            precondition(shape.contains(point(CGFloat(distance), y)))
          }
          precondition(!shape.contains(point(73, y + 42)))
          precondition(shape.contains(point(120, page.minY + 4)))
          precondition(!shape.contains(point(120, page.minY - 4)))
        }
      }
    }
    // A 75 ms main-thread stall must not slow the connector or force a
    // reversal to start from the previous destination.
    var seat = Oscillator(82), menu = Oscillator(1)
    seat.target = 470
    menu.target = 0
    let flight = SwitchTrack(page: menu, seat: seat)
    var actual = seat
    for _ in 0..<12 { actual.followSeat(1.0 / 120) }
    let mid = flight.frame(at: 0.1)
    precondition(abs(mid.seat.value - actual.value) < 0.01 && mid.page.value < 0.5)
    precondition(flight.frame(at: 1).seat.value == 470 && flight.duration < 0.75)
    var reverse = mid
    reverse.page.target = 1
    reverse.seat.target = 82
    let returning = SwitchTrack(page: reverse.page, seat: reverse.seat)
    precondition(returning.frame(at: 0).seat.value == mid.seat.value)
    precondition(returning.frame(at: 1).seat.value == 82 && returning.frame(at: 1).page.value == 1)
    precondition(SwitchTrack(page: Oscillator(1), seat: Oscillator(0)).duration == 0)
    precondition(SwitchTrack(page: Oscillator(1), seat: Oscillator(0)).duration == 0)
    // Open/close tracks run on Core Animation and must sample cleanly mid-flight.
    var opening = Oscillator(0); opening.target = 1
    let openTrack = PanelTrack(open: opening, mode: Oscillator(0), page: Oscillator(0), seat: Oscillator(150))
    precondition(openTrack.duration > 0.1 && openTrack.duration < 0.75)
    precondition(openTrack.frame(at: openTrack.duration).open.value == 1)
    var midOpen = openTrack.frame(at: 0.08)
    precondition(midOpen.open.value > 0 && midOpen.open.value < 1)
    midOpen.open.target = 0
    midOpen.mode = Oscillator(1); midOpen.mode.target = 1
    let closingTrack = PanelTrack(open: midOpen.open, mode: midOpen.mode, page: midOpen.page, seat: midOpen.seat)
    precondition(closingTrack.frame(at: 0).open.value == midOpen.open.value)
    precondition(closingTrack.frame(at: closingTrack.duration).open.value == 0)
    print("Switch and panel tracks, stalled main loop and interrupted pages passed")
    // Replay rapid reversals without displaying a window. Both sides must
    // cover the previous and next connector, including positions past the rail.
    for fps: CGFloat in [60, 90, 120] {
      let bounds = CGRect(x: 0, y: 0, width: 490, height: 624)
      let band = CGRect(x: 0, y: 50, width: 64, height: 510)
      var spring = Oscillator(82)
      var elapsed: CGFloat = 0
      var damage: CGFloat = 0
      var ticks = 0
      for target: CGFloat in [411, 88, 452, 126, 328] {
        spring.target = target
        elapsed = 0
        while spring.active && elapsed < (target == 328 ? 1.0 : 0.09) {
          let old = spring.value
          spring.followSeat(1 / fps)
          elapsed += 1 / fps
          for left in [false, true] {
            let rect = ConnectorFrame.damage(
              from: old, to: spring.value, band: band, bounds: bounds, left: left)
            if rect.isNull { continue }
            for center in [old, spring.value] {
              let y = min(band.maxY - 30, max(band.minY + 30, center))
              let x: CGFloat = left ? 64 : bounds.width - 64
              precondition(rect.contains(CGRect(x: x - 20, y: y - 30, width: 40, height: 60)))
            }
            damage += rect.width * rect.height / (bounds.width * bounds.height)
            ticks += 1
          }
        }
      }
      precondition(!spring.active && spring.value == 328 && elapsed < 0.75)
      precondition(ticks > 0 && damage / CGFloat(ticks) < 0.10)
      precondition(ConnectorFrame.damage(from: 0, to: 30, band: band, bounds: bounds, left: false).isNull)
      print("Switch simulation", Int(fps), "Hz, mean dirty area %", damage * 100 / CGFloat(ticks),
            "final settle ms", Int(elapsed * 1000))
    }
    var checks = 0
    for size in [CGSize(width: 380, height: 560), CGSize(width: 320, height: 448)] {
      for count in [0, 1, 3, 7, 25] {
        let h = min(size.height, 64 + min(454, 54 * CGFloat(count)))
        let band = CGRect(x: 0, y: (size.height - h) / 2, width: 64, height: h)
        for y in [band.minY + 32, band.midY, band.maxY - 32] {
          for mode: CGFloat in [0, 0.5, 1] {
            for i in 0...106 {
              let m = Morph(
                progress: CGFloat(i) / 100, closing: mode, seat: y, band: band, size: size)
              precondition(
                m.box.width >= 44 && m.box.height >= 43.99 && (0...1).contains(m.reveal)
                  && (0...1).contains(m.connection))
              if i == 0 {
                precondition(
                  m.box.midY == y && m.box.width == 44 && m.connection == 0 && m.reveal == 0)
              }
              if i == 100 {
                precondition(
                  abs(m.box.height - size.height) < 0.01 && m.box.width == size.width
                    && m.connection == 1 && m.reveal > 0.999)
              }
              checks += 1
            }
          }
        }
      }
    }
    print("Motion checks passed", checks)
  }
}
