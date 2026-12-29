import Foundation
import SQLite3

@main struct CardTests {
  typealias Node = QuestionRelay.Control<Int>
  typealias Reply = PendingCard.Reply
  static func main() throws {
    let json =
      #"{"id":"row","kind":"tool","permission":{"requestId":"a","questions":[{"question":"Which?","multiSelect":false,"allowsText":true,"secret":false,"options":[{"label":"A"},{"label":"B"}]}]}}"#
    let url = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
    defer { try? FileManager.default.removeItem(at: url) }
    var db: OpaquePointer?
    precondition(sqlite3_open(url.path, &db) == SQLITE_OK)
    defer { sqlite3_close(db) }
    func run(_ sql: String) { precondition(sqlite3_exec(db, sql, nil, nil, nil) == SQLITE_OK) }
    run("CREATE TABLE entries(session_id TEXT, kind TEXT, entry_id TEXT, pos INTEGER, json TEXT)")
    run("INSERT INTO entries VALUES ('main','tool','row',1,'\(json)')")
    run(
      "INSERT INTO entries VALUES ('other','tool','row',1,'\(json.replacingOccurrences(of: "\"a\"",with:"\"b\""))')"
    )
    let cards = PendingStore.load("main", at: url)!
    precondition(cards.count == 1 && cards[0].id == "a")
    precondition(PendingStore.load("other", at: url)?.first?.id == "b")
    precondition(PendingStore.load("unknown", at: url)?.isEmpty == true)
    precondition(PendingStore.parse(Data(json.utf8), session: "main", entry: "different") == nil)
    let sensitive = json.replacingOccurrences(of: "\"secret\":false", with: "\"secret\":true")
    precondition(
      PendingStore.parse(Data(sensitive.utf8), session: "main", entry: "row")?.question == nil)
    run("UPDATE entries SET json = '{}' WHERE session_id = 'main'")
    precondition(PendingStore.load("main", at: url)?.isEmpty == true)
    let single = cards[0].question!
    let multi = PendingCard.Question(
      question: single.question, options: single.options,
      multiSelect: true, allowsText: true, secret: false)
    func controls(_ draft: Reply, _ q: PendingCard.Question) -> [Node] {
      [
        Node(node: 0, role: "AXButton", name: "Which?, 等你回答"),
        Node(node: 1, role: q.multiSelect ? "AXGroup" : "AXRadioGroup", name: "Which?"),
        Node(
          node: 2, role: q.multiSelect ? "AXCheckBox" : "AXRadioButton", name: "A",
          checked: draft.selected.contains(0)),
        Node(
          node: 3, role: q.multiSelect ? "AXCheckBox" : "AXRadioButton", name: "B",
          checked: draft.selected.contains(1)),
        Node(node: 4, role: "AXTextArea", name: "", value: draft.text),
        Node(node: 5, role: "AXButton", name: "跳过"),
        Node(node: 6, role: "AXButton", name: "提交 ↵"),
      ]
    }
    let buttons = controls(.init(), single)
    precondition(QuestionRelay.match(buttons + buttons, single) == nil)
    precondition(QuestionRelay.match(Array(buttons.dropLast()), single)?.submit == nil)
    var submissions = 0
    func submit(
      _ reply: Reply, _ q: PendingCard.Question, initial: Reply = .init(),
      live: Bool = true, writes: Bool = true
    ) throws {
      var state = initial
      try QuestionRelay.deliver(
        reply, question: q, current: { live },
        read: { QuestionRelay.match(controls(state, q), q) },
        press: { n in
          switch n {
          case 2, 3: state.pick(n - 2, for: q)
          case 6:
            precondition(state == reply)
            submissions += 1
          default: preconditionFailure("Unexpected action")
          }
          return true
        },
        write: { n, t in
          if writes { state.write(t, for: q) }
          return n == 4
        }, pause: {})
    }
    try submit(.init(selected: [1]), single)
    try submit(.init(text: "answer"), single)
    try submit(.init(selected: [0, 1], text: "note"), multi)
    do {
      try submit(.init(text: "answer"), single, initial: .init(text: "other"))
      fatalError()
    } catch QuestionRelay.Failure.draft {}
    do {
      try submit(.init(text: "answer"), single, live: false)
      fatalError()
    } catch QuestionRelay.Failure.changed {}
    do {
      try submit(.init(text: "answer"), single, writes: false)
      fatalError()
    } catch QuestionRelay.Failure.rejected {}
    precondition(submissions == 3)
    print("Card isolation, choice, free text, expiry and no-submit safeguards passed")
  }
}
