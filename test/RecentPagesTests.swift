import Foundation

@main struct RecentPagesTests {
  static func main() {
    var pages = RecentPages<Int>()
    pages.store(Array(1...20), for: "a", updated: 1, now: 0)
    pages.store([22], for: "b", updated: 2, now: 1)
    precondition(pages.preview("a", updated: 1, now: 2) == Array(11...20))
    precondition(pages.preview("a", updated: 2, now: 2) == nil)
    precondition(pages.preview("a", updated: 1, now: 45) == nil)
    pages.store([], for: "a", updated: 1, now: 3)
    precondition(pages.preview("a", updated: 1, now: 4) == nil)
    for i in 1...4 { pages.store([i], for: String(i), updated: 1, now: 6) }
    precondition(pages.preview("b", updated: 2, now: 7) == nil)
    pages.remove("1")
    precondition(pages.preview("1", updated: 1, now: 7) == nil)
    pages.clear()
    precondition(pages.preview("4", updated: 1, now: 7) == nil)
    print("Recent pages, bounds, freshness, removal and close passed")
  }
}
