import Foundation

// In-memory recent page preview for a handful of chats. Never persist
// these previews, drafts, permissions or the state of a pending request.
struct RecentPages<Element> {
  private struct Entry {
    let id: String
    let updated: Double
    let time: TimeInterval
    let rows: [Element]
  }
  private var entries: [Entry] = []
  let maxEntries: Int
  let maxAge: TimeInterval

  init(maxEntries: Int = 4, maxAge: TimeInterval = 45) {
    self.maxEntries = maxEntries
    self.maxAge = maxAge
  }

  mutating func store(_ rows: [Element], for id: String, updated: Double,
                      now: TimeInterval = ProcessInfo.processInfo.systemUptime) {
    remove(id)
    guard !rows.isEmpty else { return }
    if entries.count >= maxEntries { entries.removeFirst() }
    entries.append(Entry(id: id, updated: updated, time: now, rows: Array(rows.suffix(10))))
  }

  func preview(_ id: String, updated: Double,
               now: TimeInterval = ProcessInfo.processInfo.systemUptime) -> [Element]? {
    entries.first { $0.id == id && $0.updated == updated && now - $0.time < maxAge }?.rows
  }

  mutating func remove(_ id: String) { entries.removeAll { $0.id == id } }
  mutating func clear() { entries.removeAll() }
}
