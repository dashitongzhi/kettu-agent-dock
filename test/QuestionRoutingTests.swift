// Appended to the off-screen test host. No real session, permission or URL handler.
func checkQuestionRouting() {
  let d = Dock()
  d.prepareDock()
  defer { d.stopDock() }
  let row = Row(
    id: "chat/?#1", title: "Example", project: "", state: "awaiting_permission",
    attention: "permission", bot: false, updated: 1, doing: "question")
  let q = PendingCard.Question(
    question: "Which?", options: [.init(label: "A"), .init(label: "B")],
    multiSelect: false, allowsText: true, secret: false)
  let card = PendingCard(session: row.id, entry: "row", id: "question", kind: .question(q))
  d.rows[row.id] = row
  d.selected = row.id
  var trusted = false
  var checks = 0
  d.questionAccess = {
    checks += 1
    return trusted
  }
  var opened = [URL]()
  var succeeds = false
  d.openSessionURL = { url in
    opened.append(url)
    return succeeds
  }
  d.readCards = { id in
    precondition(id == row.id)
    return [card]
  }
  func refresh() {
    d.refreshCards(row.id)
    let limit = Date(timeIntervalSinceNow: 2)
    while d.loads[row.id] != nil && Date() < limit { wait(0.01) }
    precondition(d.loads[row.id] == nil && d.cards[row.id] == [card])
  }

  refresh()
  precondition(!d.canRelayQuestions && checks == 1 && opened.isEmpty)
  d.open(card.session)
  precondition(!d.closing && !d.error.isEmpty && d.replies.isEmpty)
  precondition(opened.count == 1 && opened[0].absoluteString == "kettu://session/chat%2F%3F%231")
  precondition(d.questionInFlight == nil && d.pending.isEmpty && d.busy.isEmpty)

  // The same card must react to a grant or revocation without a content change.
  trusted = true
  refresh()
  precondition(d.canRelayQuestions && checks == 2)
  let draft = PendingCard.Reply(text: "Keep this draft")
  d.replies[card.id] = draft
  trusted = false
  d.submitQuestion(card)
  precondition(!d.canRelayQuestions && checks == 3 && d.questionInFlight == nil)
  precondition(d.cardErrors[card.id] == QuestionRelay.Failure.access.rawValue)
  precondition(d.replies[card.id] == draft && d.cards[row.id] == [card])
  precondition(opened.count == 1)

  succeeds = true
  d.open(card.session)
  precondition(opened.count == 2 && opened[0] == opened[1])
  precondition(d.replies[card.id] == draft && d.questionInFlight == nil)
  precondition(d.cards[row.id] == [card] && d.pending.isEmpty && d.busy.isEmpty)
  print("Question preview, session link, grant changes and draft protection passed")
}
checkQuestionRouting()
