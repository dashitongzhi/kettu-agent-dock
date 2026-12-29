import AppKit
import SwiftUI

extension Dock {
  var inlineIDs: Set<String> {
    guard !selected.isEmpty, !closing else { return [] }
    return Set((cards[selected] ?? []).compactMap { $0.kind == .permission ? $0.id : nil })
  }
  var floatingNotices: [Packet] {
    let inline = inlineIDs
    return notices.filter { !inline.contains($0.id ?? "") }
  }
  func clearCards(_ session: String) {
    loads[session] = nil
    guard let old = cards.removeValue(forKey: session) else { return }
    discard(old)
  }
  private func discard(_ old: [PendingCard]) {
    let ids = Set(old.map(\.id))
    for id in ids {
      replies[id] = nil
      cardErrors[id] = nil
      pending.remove(id)
    }
    notices.removeAll { ids.contains($0.id ?? "") }
    if running { redraw() }
  }
  func refreshCards(_ session: String, retry: Bool = true) {
    guard running, rows[session]?.waiting == true else { return }
    let revision = UUID()
    loads[session] = revision
    let read = readCards
    cardQueue.async {
      let result = read(session)
      DispatchQueue.main.async {
        guard self.running, self.loads[session] == revision, self.rows[session]?.waiting == true
        else { return }
        self.loads[session] = nil
        // A session event can reach the plugin just before Kettu flushes its
        // thread. Keep drafts across a busy database and retry after the flush.
        let desired = max(1, self.rows[session]?.waitingCount ?? 1)
        if (result?.count ?? 0) < desired && retry {
          self.loads[session] = revision
          DispatchQueue.main.asyncAfter(deadline: .now() + 0.45) {
            if self.loads[session] == revision { self.refreshCards(session, retry: false) }
          }
          return
        }
        guard let next = result else { return }
        // Check silently on a card refresh, outside SwiftUI's render loop.
        // A grant may have changed even if the card itself is unchanged.
        if next.contains(where: { $0.question != nil }) {
          let trusted = self.questionAccess()
          if trusted != self.canRelayQuestions { self.canRelayQuestions = trusted }
        }
        guard next != self.cards[session] else { return }
        let old = self.cards[session] ?? []
        self.cards[session] = next
        let gone = old.filter { !next.contains($0) }
        if !gone.isEmpty { self.discard(gone) } else { self.redraw() }
      }
    }
  }

  func submitQuestion(_ card: PendingCard) {
    guard running, questionInFlight == nil, let q = card.question,
      let reply = replies[card.id], reply.valid(for: q), selected == card.session,
      let row = rows[card.session], row.waiting, cards[card.session]?.contains(card) == true
    else { return }
    guard canRelayQuestions, questionAccess() else {
      canRelayQuestions = false
      cardErrors[card.id] = QuestionRelay.Failure.access.rawValue
      return
    }
    guard rows.values.filter({ $0.title == row.title && $0.waiting }).count == 1 else {
      cardErrors[card.id] = "存在同名待处理会话，请在原会话确认"
      return
    }
    questionInFlight = card.id
    cardErrors[card.id] = nil
    let live = { [weak self] in
      guard let self else { return false }
      return self.running && self.selected == card.session && !self.closing
        && self.questionInFlight == card.id && self.cards[card.session]?.contains(card) == true
    }
    cardQueue.async {
      var failure: QuestionRelay.Failure?
      do {
        try QuestionRelay.run(
          card: card, title: row.title, reply: reply,
          active: { DispatchQueue.main.sync(execute: live) },
          navigate: {
            guard live(),
              let target = NSRunningApplication.runningApplications(
                withBundleIdentifier: "sh.kettu.app"
              ).first?.bundleURL,
              let escaped = card.session.addingPercentEncoding(
                withAllowedCharacters: .alphanumerics),
              let url = URL(string: "kettu://session/" + escaped)
            else { return }
            let config = NSWorkspace.OpenConfiguration()
            config.activates = false
            NSWorkspace.shared.open([url], withApplicationAt: target, configuration: config)
          })
      } catch let error as QuestionRelay.Failure {
        failure = error
      } catch {
        failure = .uncertain
      }
      let result = failure
      DispatchQueue.main.async {
        self.questionInFlight = nil
        guard self.running else { return }
        if let result {
          if result == .access { self.canRelayQuestions = false }
          if self.cards[card.session]?.contains(card) == true {
            self.cardErrors[card.id] = result.rawValue
          }
        } else {
          self.replies[card.id] = nil
          self.cards[card.session]?.removeAll { $0.id == card.id }
          self.sync()
          if self.selected == card.session { self.read() }
        }
      }
    }
  }
}
