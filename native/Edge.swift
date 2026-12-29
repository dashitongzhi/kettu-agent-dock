import AppKit

// The two windows have different input regions. Slide their contents together
// without moving the windows, laying out SwiftUI, or repainting the shadow.
final class EdgeBackdrop: NSView {
  private let slide = NSView()
  private let strip = CALayer()
  private var proximity: CGFloat = 0
  private var band = CGRect.zero
  private var left = false

  func install(_ surface: Surface, rail: NSView) {
    wantsLayer = true
    layer?.masksToBounds = true
    strip.opacity = 0
    strip.shadowColor = NSColor.black.cgColor
    strip.shadowOpacity = 0.14
    strip.shadowRadius = 7
    strip.shadowOffset = .zero
    layer?.addSublayer(strip)
    addSubview(slide)
    slide.wantsLayer = true
    slide.addSubview(surface)
    surface.wantsLayer = true
    rail.wantsLayer = true
    rail.layer?.masksToBounds = true
    for view in [slide, surface] {
      view.autoresizingMask = [.width, .height]
      view.frame = bounds
    }
    updateColor()
  }

  override func viewDidChangeEffectiveAppearance() {
    super.viewDidChangeEffectiveAppearance()
    updateColor()
  }

  func updateColor() {
    CATransaction.begin()
    CATransaction.setDisableActions(true)
    effectiveAppearance.performAsCurrentDrawingAppearance {
      let dark = effectiveAppearance.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
      strip.backgroundColor = dockInk.cgColor
      strip.shadowOpacity = dark ? 0.34 : 0.14
    }
    CATransaction.commit()
  }

  func place(_ surface: Surface, rail: NSView, tucked: Bool) {
    let changedSide = left != surface.left
    left = surface.left
    band = surface.band
    CATransaction.begin()
    CATransaction.setDisableActions(true)
    strip.position = CGPoint(x: left ? 0 : bounds.width, y: bounds.height - band.midY)
    sizeStrip()
    CATransaction.commit()
    if changedSide { setTucked(tucked, rail: rail, animated: false) }
  }

  // Same 6 pt resting strip and 28 pt reveal as OpenBot's AgentDockEdgeStrip.
  private func sizeStrip() {
    let radius = 6 + 22 * proximity
    let height = band.height * (0.35 + 0.65 * proximity)
    strip.bounds = CGRect(x: 0, y: 0, width: radius * 2, height: height)
    strip.cornerRadius = radius
  }

  func approach(_ fraction: CGFloat, animated: @autoclosure () -> Bool) {
    let amount = (fraction * 100).rounded() / 100
    guard amount != proximity else { return }
    proximity = amount
    CATransaction.begin()
    CATransaction.setDisableActions(!animated())
    CATransaction.setAnimationDuration(0.12)
    CATransaction.setAnimationTimingFunction(CAMediaTimingFunction(name: .easeOut))
    sizeStrip()
    CATransaction.commit()
  }

  func setTucked(_ tucked: Bool, rail: NSView, animated: Bool) {
    let target: CGFloat = tucked ? (left ? -82 : 82) : 0
    let transform = CATransform3DMakeTranslation(target, 0, 0)
    CATransaction.begin()
    CATransaction.setDisableActions(true)
    // Cross-window commits can land a refresh apart. Use the same clock and
    // presentation position for both layers, including mid-slide reversals.
    let now = CACurrentMediaTime()
    let from = slide.layer?.presentation()?.sublayerTransform
      ?? slide.layer?.sublayerTransform ?? CATransform3DIdentity
    for host in [slide, rail] {
      guard let layer = host.layer else { continue }
      layer.removeAnimation(forKey: "edge")
      layer.sublayerTransform = transform
      if animated && from.m41 != target {
        let spring = CASpringAnimation(keyPath: "sublayerTransform")
        spring.beginTime = layer.convertTime(now, from: nil)
        spring.stiffness = 320
        spring.damping = 28
        spring.fromValue = NSValue(caTransform3D: from)
        spring.toValue = NSValue(caTransform3D: transform)
        spring.duration = spring.settlingDuration
        layer.add(spring, forKey: "edge")
      }
    }
    let alpha = strip.presentation()?.opacity ?? strip.opacity
    strip.opacity = tucked ? 1 : 0
    strip.removeAnimation(forKey: "fade")
    if animated {
      let fade = CABasicAnimation(keyPath: "opacity")
      fade.fromValue = alpha
      fade.toValue = strip.opacity
      fade.duration = 0.13
      strip.add(fade, forKey: "fade")
    }
    CATransaction.commit()
  }
}
