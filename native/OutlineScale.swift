import Foundation

// Equal pitch for normal threads. Long threads share marks without losing
// any question from the full hover list.
struct OutlineScale {
  let count: Int
  let marks: Int
  init(_ count: Int, _ height: CGFloat) {
    self.count = count
    marks = min(count, max(1, Int((height / 2 + 8) / 10)))
  }
  func mark(_ index: Int) -> Int { min(marks - 1, max(0, index * marks / max(count, 1))) }
  func offset(_ mark: Int, _ anchor: Int?) -> CGFloat {
    let base = (CGFloat(mark) - CGFloat(marks - 1) / 2) * 5
    return base + CGFloat(mark - (anchor ?? mark)) * 5
  }
  func nearest(_ y: CGFloat) -> Int {
    min(marks - 1, max(0, Int((y / 5 + CGFloat(marks - 1) / 2).rounded())))
  }
  func question(_ y: CGFloat, _ anchor: Int) -> Int {
    let progress = (y - offset(0, anchor) + 5) / CGFloat(10 * max(1, marks))
    return min(count - 1, max(0, Int(progress * CGFloat(count))))
  }
}
