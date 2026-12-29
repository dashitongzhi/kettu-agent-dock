import Foundation
import SQLite3
import zlib

// The plugin's session event has the chat ID. Its channel notice has only a
// request ID. Join them by the pending record, never by title or arrival time.
struct PendingCard: Equatable, Identifiable {
  struct Choice: Decodable, Equatable {
    let label: String
    var description: String?
    var accessibleName: String {
      label + (description.flatMap { $0.isEmpty ? nil : ", " + $0 } ?? "")
    }
  }
  struct Question: Decodable, Equatable {
    let question: String
    let options: [Choice]
    let multiSelect, allowsText, secret: Bool
    var title: String {
      question.split(whereSeparator: \.isNewline).map { $0.trimmingCharacters(in: .whitespaces) }
        .first(where: { !$0.isEmpty }) ?? question
    }
    var acceptsText: Bool { allowsText || options.isEmpty }
  }
  enum Kind: Equatable {
    case permission
    case question(Question)
    case original(String)
  }
  let session: String
  let entry: String
  let id: String
  let kind: Kind
  var question: Question? {
    if case .question(let q) = kind { return q }
    return nil
  }
  struct Reply: Equatable {
    var selected: Set<Int> = []
    var text = ""
    var hasInput: Bool {
      !selected.isEmpty || !text.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
    }
    func valid(for q: Question) -> Bool {
      hasInput && !q.secret && selected.allSatisfy(q.options.indices.contains)
        && (q.acceptsText || text.isEmpty) && text.utf8.count <= 32_000
        && (q.multiSelect || selected.count + (text.isEmpty ? 0 : 1) == 1)
    }
    mutating func pick(_ index: Int, for q: Question) {
      guard q.options.indices.contains(index) else { return }
      if q.multiSelect {
        if !selected.insert(index).inserted { selected.remove(index) }
      } else {
        selected = [index]
        text = ""
      }
    }
    mutating func write(_ value: String, for q: Question) {
      guard q.acceptsText else { return }
      text = value
      if !q.multiSelect && !value.isEmpty { selected.removeAll() }
    }
  }
}

enum PendingStore {
  static let file = FileManager.default.homeDirectoryForCurrentUser
    .appendingPathComponent("Library/Application Support/Kettu/state/threads.db")
  private static let limit = 512 * 1024

  // Only decode bounded tool records for one waiting session. No SQL writes,
  // migrations, attachments, raw tool input or history go through this path.
  static func load(_ session: String, at file: URL = file) -> [PendingCard]? {
    guard !session.isEmpty, !session.utf8.contains(0) else { return nil }
    var db: OpaquePointer?
    defer { sqlite3_close(db) }
    guard
      sqlite3_open_v2(file.path, &db, SQLITE_OPEN_READONLY | SQLITE_OPEN_NOMUTEX, nil) == SQLITE_OK
    else { return nil }
    sqlite3_busy_timeout(db, 80)
    let sql = """
      SELECT entry_id, json FROM entries
      WHERE session_id = ? AND kind = 'tool'
      ORDER BY pos DESC LIMIT 96
      """
    var stmt: OpaquePointer?
    defer { sqlite3_finalize(stmt) }
    guard sqlite3_prepare_v2(db, sql, -1, &stmt, nil) == SQLITE_OK,
      sqlite3_bind_text(stmt, 1, session, -1, unsafeBitCast(-1, to: sqlite3_destructor_type.self))
        == SQLITE_OK
    else { return nil }
    var result = [PendingCard]()
    while true {
      switch sqlite3_step(stmt) {
      case SQLITE_DONE: return Array(result.reversed())
      case SQLITE_ROW:
        guard sqlite3_column_bytes(stmt, 1) < limit,
          let key = sqlite3_column_text(stmt, 0), let raw = sqlite3_column_text(stmt, 1),
          let data = unpack(String(cString: raw)),
          let card = parse(data, session: session, entry: String(cString: key))
        else { continue }
        result.append(card)
      default: return nil
      }
    }
  }

  static func unpack(_ value: String) -> Data? {
    guard value.utf8.count < limit else { return nil }
    guard value.hasPrefix("KTGZ:") else {
      return value.contains("\"requestId\"") ? Data(value.utf8) : nil
    }
    guard let compressed = Data(base64Encoded: String(value.dropFirst(5))) else { return nil }
    var stream = z_stream()
    guard inflateInit2_(&stream, 31, ZLIB_VERSION, Int32(MemoryLayout<z_stream>.size)) == Z_OK
    else { return nil }
    defer { inflateEnd(&stream) }
    return compressed.withUnsafeBytes { (input: UnsafeRawBufferPointer) -> Data? in
      stream.next_in = UnsafeMutablePointer(mutating: input.bindMemory(to: Bytef.self).baseAddress)
      stream.avail_in = uInt(input.count)
      var out = Data()
      var chunk = [UInt8](repeating: 0, count: 8192)
      while out.count < limit {
        let status = chunk.withUnsafeMutableBytes { buffer -> Int32 in
          stream.next_out = buffer.bindMemory(to: Bytef.self).baseAddress
          stream.avail_out = uInt(buffer.count)
          return inflate(&stream, Z_NO_FLUSH)
        }
        out.append(contentsOf: chunk.prefix(chunk.count - Int(stream.avail_out)))
        if status == Z_STREAM_END {
          return out.range(of: Data("\"requestId\"".utf8)) == nil ? nil : out
        }
        guard status == Z_OK else { return nil }
      }
      return nil
    }
  }

  private struct Record: Decodable {
    struct Permission: Decodable {
      let requestId: String
      let questions: [PendingCard.Question]?
      let plan, elicitation: Marker?
      struct Marker: Decodable {}
    }
    let id, kind: String
    let permission: Permission
    let question: String?
    let permissionResult: MarkerResult?
    struct MarkerResult: Decodable {}
  }

  static func parse(_ data: Data, session: String, entry: String) -> PendingCard? {
    guard let record = try? JSONDecoder().decode(Record.self, from: data),
      record.kind == "tool", record.id == entry, record.permissionResult == nil,
      !record.permission.requestId.isEmpty
    else { return nil }
    let p = record.permission
    let kind: PendingCard.Kind
    if p.plan != nil || p.elicitation != nil {
      kind = .original("请在原会话确认这张卡片")
    } else if let questions = p.questions {
      if questions.contains(where: \.secret) {
        kind = .original("敏感问题仅在原会话回答")
      } else if questions.count == 1, let q = questions.first, !q.title.isEmpty,
        q.options.count <= 48, Set(q.options.map(\.accessibleName)).count == q.options.count
      {
        kind = .question(q)
      } else {
        kind = .original("请在原会话回答整组问题")
      }
    } else if record.question != nil {
      kind = .original("请在原会话选择答案")
    } else {
      kind = .permission
    }
    return PendingCard(session: session, entry: entry, id: p.requestId, kind: kind)
  }
}
