import CoreGraphics

// Geometry uses a top-left origin. Convert once for the unflipped AppKit layer.
enum SurfacePath {
  static func make(bounds: CGRect, left: Bool, band: CGRect, stretch: CGFloat,
                   page: CGRect, panel: Morph?, neck: CGFloat) -> CGPath {
    var transform = CGAffineTransform(a: left ? -1 : 1, b: 0, c: 0, d: -1,
                                     tx: left ? bounds.width : 0, ty: bounds.height)
    return contour(bounds: bounds, band: band, stretch: stretch, page: page, panel: panel,
                   neck: neck).copy(using: &transform)!
  }

  private static func contour(bounds: CGRect, band: CGRect, stretch: CGFloat, page: CGRect,
                              panel: Morph?, neck: CGFloat) -> CGPath {
    let edge = bounds.width
    let x = edge - 64
    let k: CGFloat = 59 / 84.8
    let t = band.minY - max(0, stretch)
    let b = band.maxY - min(0, stretch)
    func point(_ width: CGFloat, _ distance: CGFloat, _ lower: Bool = false) -> CGPoint {
      CGPoint(x: edge - 5 - width * k, y: lower ? b + (distance - 30) * k : t - (distance - 30) * k)
    }
    let outline = CGMutablePath()
    // Trace all subpaths in the same direction. Overlapping shoulders
    // then stay solid with the nonzero fill rule used by shadowPath.
    outline.move(to: CGPoint(x: edge, y: b + 34 * k + 20))
    outline.addLine(to: point(0, 64 + 20 / k, true))
    outline.addLine(to: point(0, 64, true))
    outline.addCurve(to: point(19, 38, true), control1: point(2, 54, true), control2: point(11, 43.5, true))
    outline.addCurve(
      to: point(54, 30, true), control1: point(24, 34.5, true), control2: point(36, 30, true))
    outline.addCurve(
      to: point(84.8, 0, true), control1: point(70, 30, true), control2: point(84.8, 15, true))
    outline.addLine(to: point(84.8, 0))
    outline.addCurve(
      to: point(54, 30), control1: point(84.8, 15), control2: point(70, 30))
    outline.addCurve(
      to: point(19, 38), control1: point(36, 30), control2: point(24, 34.5))
    outline.addCurve(
      to: point(0, 64), control1: point(11, 43.5), control2: point(2, 54))
    outline.addLine(to: point(0, 64 + 20 / k))
    outline.addLine(to: CGPoint(x: edge, y: t - 34 * k - 20))
    outline.closeSubpath()
    guard let m = panel else { return outline }
    let box = m.box.offsetBy(dx: x - 18 - page.width, dy: page.minY)
    outline.addRoundedRect(in: box, cornerWidth: m.radius, cornerHeight: m.radius)
    let s = m.connection
    if s > 0 {
      let y = min(b - 30 * s, max(t + 30 * s, neck))
      // At either end of the rail the edge is already curving away.
      // Join the shoulder tangentially so the neck never ends in a spike.
      let upper = unit((t + 51 * s - y) / 19)
      let lower = unit((y + 51 * s - b) / 19)
      let a = CGPoint(x: x + 0.5 + 4 * upper, y: y - (30 - 9 * upper) * s)
      let z = CGPoint(x: x + 0.5 + 4 * lower, y: y + (30 - 9 * lower) * s)
      outline.move(to: CGPoint(x: x - 19, y: y - 30 * s))
      outline.addCurve(
        to: CGPoint(x: x - 9, y: y - 10 * s), control1: CGPoint(x: x - 18, y: y - 17 * s),
        control2: CGPoint(x: x - 14.4, y: y - 10 * s))
      outline.addCurve(
        to: a, control1: CGPoint(x: x - 3.6, y: y - 10 * s),
        control2: CGPoint(x: x - 0.6 * upper, y: y - (17 - 3 * upper) * s))
      outline.addLine(to: CGPoint(x: x + 12, y: a.y))
      outline.addLine(to: CGPoint(x: x + 12, y: z.y))
      outline.addLine(to: z)
      outline.addCurve(
        to: CGPoint(x: x - 9, y: y + 10 * s),
        control1: CGPoint(x: x - 0.6 * lower, y: y + (17 - 3 * lower) * s),
        control2: CGPoint(x: x - 3.6, y: y + 10 * s))
      outline.addCurve(
        to: CGPoint(x: x - 19, y: y + 30 * s), control1: CGPoint(x: x - 14.4, y: y + 10 * s),
        control2: CGPoint(x: x - 18, y: y + 17 * s))
      outline.closeSubpath()
    }
    return outline
  }
}
