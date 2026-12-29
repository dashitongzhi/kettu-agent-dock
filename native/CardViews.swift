import SwiftUI

struct WaitingPanel: View {
  @ObservedObject var d: Dock
  let row: Row
  @State private var picked: String?
  var body: some View {
    let cards = d.cards[row.id] ?? []
    let current = cards.first(where: { $0.id == picked }) ?? cards.first
    VStack(alignment: .leading, spacing: 9) {
      HStack(spacing: 6) {
        let asking = current?.question != nil || row.doing == "question"
        Image(systemName: asking ? "questionmark.bubble.fill" : "hand.raised.fill")
          .foregroundStyle(.orange)
        Text(asking ? "等你回答" : "待处理").font(.headline)
        if cards.count > 1, let index = cards.firstIndex(where: { $0.id == current?.id }) {
          Button {
            picked = cards[(index + cards.count - 1) % cards.count].id
          } label: {
            Image(systemName: "chevron.left")
          }.help("上一项")
          Text("\(index + 1) / \(cards.count)").font(.caption.monospacedDigit())
          Button {
            picked = cards[(index + 1) % cards.count].id
          } label: {
            Image(systemName: "chevron.right")
          }.help("下一项")
        }
        Spacer()
        Button {
          d.refreshCards(row.id)
        } label: {
          Image(systemName: "arrow.clockwise")
        }
        .help("刷新待处理项")
        if current?.question == nil || d.canRelayQuestions {
          Button("原会话 ↗") { d.open(row.id) }.font(.caption)
        }
      }.buttonStyle(.plain).disabled(d.questionInFlight != nil)
      if let card = current {
        switch card.kind {
        case .question(let q):
          QuestionPanel(d: d, card: card, q: q).id(card.id)
        case .permission:
          if let notice = d.notices.first(where: { $0.id == card.id }) {
            PermissionPanel(d: d, packet: notice, id: card.id).id(card.id)
          } else {
            Text("尚未收到可审批的通知。请在 Agent Dock 插件页开启「权限请求」。复杂请求需在原会话确认。")
              .font(.callout).foregroundStyle(.secondary).fixedSize(
                horizontal: false, vertical: true)
          }
        case .original(let message):
          Text(message).font(.callout).foregroundStyle(.secondary)
        }
      } else if d.cards[row.id] == nil && d.loads[row.id] != nil {
        HStack {
          ProgressView().controlSize(.small)
          Text("正在读取请求…").font(.callout)
        }
      } else {
        Text("暂未找到可处理的卡片。可以刷新，或在原会话确认。").font(.callout).foregroundStyle(.secondary)
      }
    }
    .padding(12).background(wash, in: RoundedRectangle(cornerRadius: 15, style: .continuous))
    .overlay(RoundedRectangle(cornerRadius: 15).stroke(.primary.opacity(0.065)))
    .layoutPriority(1)
  }
}

struct QuestionPanel: View {
  @ObservedObject var d: Dock
  let card: PendingCard
  let q: PendingCard.Question
  private var draft: PendingCard.Reply { d.replies[card.id] ?? .init() }
  var body: some View {
    ScrollView {
      VStack(alignment: .leading, spacing: 6) {
        Text(verbatim: q.question).font(.body.weight(.medium)).fixedSize(
          horizontal: false, vertical: true
        )
        .textSelection(.enabled).padding(.bottom, 3)
        if q.multiSelect { Text("可多选").font(.caption).foregroundStyle(.secondary) }
        ForEach(q.options.indices, id: \.self) { index in
          let option = q.options[index]
          let on = draft.selected.contains(index)
          let label = VStack(alignment: .leading, spacing: 3) {
            Text(verbatim: option.label).fontWeight(on ? .medium : .regular)
            if let detail = option.description, !detail.isEmpty {
              Text(verbatim: detail).font(.caption).foregroundStyle(.secondary)
            }
          }.fixedSize(horizontal: false, vertical: true).multilineTextAlignment(.leading)
          if d.canRelayQuestions {
            Button {
              d.replies[card.id, default: .init()].pick(index, for: q)
              d.cardErrors[card.id] = nil
            } label: {
              HStack(alignment: .top, spacing: 8) {
                Image(
                  systemName: q.multiSelect
                    ? (on ? "checkmark.square.fill" : "square")
                    : (on ? "checkmark.circle.fill" : "circle")
                ).foregroundStyle(on ? Color.accentColor : .secondary)
                label
                Spacer(minLength: 0)
              }.padding(8).background(
                on ? Color.accentColor.opacity(0.1) : Color(nsColor: .controlBackgroundColor),
                in: RoundedRectangle(cornerRadius: 9)
              ).contentShape(Rectangle())
            }.buttonStyle(.plain).accessibilityAddTraits(on ? .isSelected : [])
          } else {
            HStack(alignment: .firstTextBaseline, spacing: 8) {
              Text(on ? "✓" : "•").foregroundStyle(.secondary)
              label
            }.textSelection(.enabled)
          }
        }
        if !d.canRelayQuestions && !draft.text.isEmpty {
          Text(verbatim: draft.text).textSelection(.enabled).fixedSize(
            horizontal: false, vertical: true)
        }
      }.frame(maxWidth: .infinity, alignment: .leading)
    }.frame(minHeight: 40, idealHeight: 150, maxHeight: q.options.isEmpty ? 94 : 170)
    if d.canRelayQuestions && q.acceptsText {
      TextField(
        q.options.isEmpty ? "写下你的回答" : "其他回答…",
        text: Binding(
          get: { draft.text },
          set: {
            d.replies[card.id, default: .init()].write($0, for: q)
            d.cardErrors[card.id] = nil
          }), axis: .vertical
      ).textFieldStyle(.plain).lineLimit(1...3).padding(9)
        .background(Color(nsColor: .controlBackgroundColor), in: RoundedRectangle(cornerRadius: 9))
    }
    if let message = d.cardErrors[card.id] {
      Text(message).font(.caption).foregroundStyle(.orange).fixedSize(
        horizontal: false, vertical: true)
    }
    HStack {
      Spacer()
      if d.canRelayQuestions {
        if d.questionInFlight == card.id { ProgressView().controlSize(.small) }
        Button("提交回答") { d.submitQuestion(card) }
          .buttonStyle(.borderedProminent).disabled(!draft.valid(for: q))
          .help("使用已授权的辅助功能填写并提交 Kettu 原提问卡")
      } else {
        Button("在 Kettu 回答 ↗") { d.open(card.session) }
          .buttonStyle(.borderedProminent)
          .help("打开原会话，在 Kettu 里作答")
      }
    }
  }
}

struct PermissionPanel: View {
  @ObservedObject var d: Dock
  let packet: Packet
  let id: String
  var body: some View {
    ScrollView {
      Text(
        verbatim: ([packet.tool, packet.command].compactMap { $0 } + (packet.paths ?? [])).joined(
          separator: "\n")
      )
      .font(.system(.callout, design: .monospaced)).textSelection(.enabled)
      .frame(maxWidth: .infinity, alignment: .leading).fixedSize(horizontal: false, vertical: true)
    }.frame(minHeight: 34, idealHeight: 82, maxHeight: 146).padding(8)
      .background(Color.secondary.opacity(0.09), in: RoundedRectangle(cornerRadius: 10))
    if let detail = packet.detail {
      Text(detail).foregroundStyle(.orange).font(.callout)
    } else {
      HStack {
        if d.pending.contains(id) { ProgressView().controlSize(.small) }
        Spacer()
        Button("拒绝") { d.answer(id, "deny") }
        Button("允许一次") { d.answer(id, "allow_once") }.buttonStyle(.borderedProminent)
      }.disabled(d.pending.contains(id))
    }
  }
}
