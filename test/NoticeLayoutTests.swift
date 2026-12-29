import CoreGraphics

@main struct NoticeLayoutTests {
  static func main() {
    var count = 0
    for width in [480, 768, 823, 824, 865, 1728] {
      for height in [420, 560, 960] {
        for left in [true, false] {
          for origin in [-1920, 0, 1728] {
            let lane = CGRect(x: origin, y: -105, width: width, height: height)
            let x = left ? lane.minX + 82 : lane.maxX - 462
            let h = min(lane.height, 560)
            for y in [lane.minY, lane.midY - h / 2, lane.maxY - h] {
              let panel = CGRect(x: x, y: y, width: 380, height: h)
              let composer = CGRect(x: x, y: y, width: 380, height: 164)
              for th: CGFloat in [94, 236] {
                let card = CGRect(x: left ? x : x + 30, y: panel.midY - th/2, width: 350, height: th)
                let result = noticeFrame(card, panel: panel, lane: lane, left: left)
                precondition(lane.contains(result) && !composer.intersects(result))
                if width >= 824 { precondition(!panel.intersects(result)) }
                precondition(noticeFrame(card, panel: nil, lane: lane, left: left) == card)
                count += 1
              }
            }
          }
        }
      }
    }
    print("Layout checks passed", count)
  }
}
