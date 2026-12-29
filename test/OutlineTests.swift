import Foundation

@main struct OutlineTests {
  static func main() {
    for count in [1, 2, 10, 20, 50, 250] {
      for height: CGFloat in [220, 420, 560] {
        let scale = OutlineScale(count, height)
        precondition(scale.marks > 0 && scale.marks <= count)
        for index in 0..<scale.marks {
          let y = scale.offset(index, nil)
          precondition(scale.nearest(y) == index)
          precondition(scale.offset(index, index) == y)
          if count == scale.marks {
            for i in 0..<count { precondition(scale.question(scale.offset(i, index), index) == i) }
          }
          precondition(
            scale.question(-height, index) == 0 && scale.question(height, index) == count - 1)
        }
      }
    }
    print("Question navigation geometry passed")
  }
}
