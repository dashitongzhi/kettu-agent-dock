import CoreGraphics

// Screen coordinates in AppKit increase upwards. Keep a gap beside the panel
// when possible, otherwise put the card above the composer in the same lane.
func noticeFrame(_ initial: CGRect, panel: CGRect?, lane: CGRect, left: Bool) -> CGRect {
  guard let panel else { return initial }
  var frame = initial
  let x = left ? panel.maxX + 12 : panel.minX - 12 - frame.width
  if x >= lane.minX && x + frame.width <= lane.maxX {
    frame.origin.x = x
  } else {
    frame.origin.y = lane.maxY - frame.height
  }
  return frame
}
