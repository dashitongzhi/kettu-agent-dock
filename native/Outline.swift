import SwiftUI

struct ReadingPositions: PreferenceKey {
  static let defaultValue: [Int: CGFloat] = [:]
  static func reduce(value: inout [Int: CGFloat], nextValue: () -> [Int: CGFloat]) {
    value.merge(nextValue(), uniquingKeysWith: { $1 })
  }
}
extension View {
  @ViewBuilder fileprivate func startAtLatestReply() -> some View {
    if #available(macOS 14, *) { defaultScrollAnchor(.bottom) } else { self }
  }

  fileprivate func readingPosition(_ number: Int) -> some View {
    background(
      GeometryReader { geo in
        Color.clear.preference(
          key: ReadingPositions.self, value: [number: geo.frame(in: .named("dockTranscript")).minY])
      })
  }
}
struct ChatTimeline: View {
  @ObservedObject var d: Dock
  @State private var active: Int?
  @State private var atBottom = true
  @State private var oldPageStart: Int?
  @State private var highlight: Int?
  @Environment(\.accessibilityReduceMotion) private var reduced
  var body: some View {
    let session = d.selected
    let questions = d.turns.filter { !$0.user.isEmpty }
    GeometryReader { bounds in
      ScrollViewReader { proxy in
        ZStack(alignment: .leading) {
          ScrollView(.vertical, showsIndicators: false) {
            // Use VStack instead of LazyVStack: each page holds ~10 turns, and
            // LazyVStack + defaultScrollAnchor(.bottom) can open blank until scrolled.
            VStack(alignment: .leading, spacing: 15) {
              if d.moreBefore != nil {
                Button(d.fetchingOlder ? "正在加载…" : "加载更早的问题") { d.older() }
                  .buttonStyle(.plain).font(.caption).foregroundStyle(.secondary)
                  .disabled(d.fetchingOlder).frame(maxWidth: .infinity)
              }
              if d.turns.isEmpty && d.rows[d.selected]?.showsActivity != true {
                Text(d.moreBefore == nil ? "暂无对话内容" : "本页没有可显示的消息").foregroundStyle(.secondary)
              }
              ForEach(d.turns) { t in
                VStack(alignment: .leading, spacing: 12) {
                  if !t.user.isEmpty {
                    Text(verbatim: t.user).padding(10)
                      .background(
                        highlight == t.number ? Color.accentColor.opacity(0.14) : wash,
                        in: RoundedRectangle(cornerRadius: 13)
                      )
                      .frame(maxWidth: .infinity, alignment: .trailing).padding(.leading, 18)
                  }
                  let running = t.number == d.turns.last?.number && d.rows[d.selected]?.showsActivity == true
                  if !running { ToolRun(turn:t) }
                  if !t.assistant.isEmpty {
                    ReplyText(source: t.assistant).equatable().lineSpacing(3).fixedSize(
                      horizontal: false, vertical: true)
                  }
                  if running { ToolRun(turn:t) }
                }.frame(maxWidth: .infinity, alignment: .leading)
                  .readingPosition(t.number).id(t.number)
              }
              Color.clear.frame(height: 1).readingPosition(0).id(0)
            }.textSelection(.enabled).frame(maxWidth: .infinity, minHeight: bounds.size.height,
                                            alignment: .topLeading)
              .padding(.leading, questions.isEmpty ? 0 : 22).padding(.trailing, 2)
          }.startAtLatestReply().scrollIndicators(.never).coordinateSpace(name: "dockTranscript")
            .onPreferenceChange(ReadingPositions.self) { positions in
              let bottom = (positions[0] ?? .infinity) <= bounds.size.height + 2
              if atBottom != bottom { atBottom = bottom }
              let current = questions.last(where: { (positions[$0.number] ?? .infinity) <= 22 })?
                .number
              let value = bottom ? questions.last?.number : current ?? questions.first?.number
              if active != value { active = value }
            }
            .onAppear {
              oldPageStart = d.pageStart
              if #unavailable(macOS 14) {
                if !d.turns.isEmpty {
                  DispatchQueue.main.async {
                    if d.selected == session { proxy.scrollTo(0, anchor: .bottom) }
                  }
                }
              }
            }
            .onChange(of: d.turns) { rows in
              let previousStart = oldPageStart
              oldPageStart = d.pageStart
              if let previousStart, let first = rows.first?.number, first < previousStart {
                let older =
                  rows.last(where: { $0.number < previousStart && !$0.user.isEmpty })?.number
                  ?? first
                DispatchQueue.main.async { if d.selected == session { proxy.scrollTo(older, anchor: .top) } }
              } else if previousStart == nil || atBottom {
                DispatchQueue.main.async { if d.selected == session { proxy.scrollTo(0, anchor: .bottom) } }
              }
            }
          if !questions.isEmpty {
            QuestionRail(
              d: d, questions: questions, active: highlight ?? active, height: bounds.size.height
            ) { id in
              highlight = id
              withAnimation(reduced ? nil : .easeOut(duration: 0.22)) {
                proxy.scrollTo(id, anchor: .top)
              }
              DispatchQueue.main.asyncAfter(deadline: .now() + 0.85) {
                if highlight == id { withAnimation(reduced ? nil : quick) { highlight = nil } }
              }
            }
          }
        }
      }
    }
  }
}

struct QuestionRail: View {
  @ObservedObject var d: Dock
  let questions: [Turn]
  let active: Int?
  let height: CGFloat
  let jump: (Int) -> Void
  @State private var anchor: Int?
  @State private var pointed: Int?
  @State private var inList = false
  @State private var overRail = false
  @State private var dismissed = false
  @Environment(\.accessibilityReduceMotion) var reduced
  private func leave() {
    DispatchQueue.main.asyncAfter(deadline: .now() + 0.16) {
      if !inList && !overRail {
        anchor = nil
        pointed = nil
        dismissed = false
      }
    }
  }
  private func choose(_ number: Int) {
    dismissed = overRail
    inList = false
    anchor = nil
    pointed = nil
    jump(number)
  }
  var body: some View {
    let scale = OutlineScale(questions.count, height)
    let current = scale.mark(questions.firstIndex(where: { $0.number == active }) ?? 0)
    let hovered = pointed.map { scale.mark($0) }
    let railHeight = CGFloat(scale.marks) * (anchor == nil ? 5 : 15) + 12
    ZStack(alignment: .leading) {
      ForEach(0..<scale.marks, id: \.self) { i in
        let focused = hovered == i
        Capsule().fill(slate.opacity(focused ? 1 : current == i ? 0.7 : 0.13))
          .frame(width: focused ? 16 : current == i ? 12 : 7, height: 2)
          .offset(x: 2, y: scale.offset(i, anchor))
          .animation(reduced ? nil : quick, value: anchor)
      }
    }.frame(width: 22, height: railHeight, alignment: .leading)
      .animation(reduced ? nil : quick, value: current)
      .contentShape(Rectangle())
      .onContinuousHover { phase in
        switch phase {
        case .active(let pt):
          overRail = true
          guard !dismissed else { return }
          let y = pt.y - railHeight / 2
          let a = anchor ?? scale.nearest(y)
          anchor = a
          pointed = scale.question(y, a)
        case .ended:
          overRail = false
          dismissed = false
          leave()
        }
      }
      .onTapGesture {
        if let i = pointed, questions.indices.contains(i) { choose(questions[i].number) }
      }
      .accessibilityLabel("问题导航")
      .overlay(alignment: .leading) {
        if anchor != nil {
          VStack(spacing: 4) {
            if d.moreBefore != nil {
              Button(d.fetchingOlder ? "正在加载…" : "加载更早的问题") { d.older() }
                .disabled(d.fetchingOlder).buttonStyle(.plain).foregroundStyle(.secondary).font(
                  .caption
                ).frame(height: 24)
            }
            ScrollViewReader { list in
              ScrollView(.vertical, showsIndicators: false) {
                LazyVStack(spacing: 0) {
                  ForEach(Array(questions.enumerated()), id: \.element.number) { index, t in
                    Button {
                      choose(t.number)
                    } label: {
                      HStack(spacing: 8) {
                        Text(String(t.number)).font(.caption.monospacedDigit()).foregroundStyle(
                          .secondary)
                        Text(
                          verbatim: t.user.split(whereSeparator: { $0.isWhitespace }).joined(
                            separator: " ")
                        ).lineLimit(1).font(
                          .system(size: 12, weight: active == t.number ? .semibold : .regular))
                        Spacer(minLength: 0)
                      }.padding(.horizontal, 8).frame(height: 32)
                        .background(
                          pointed == index ? wash : Color.clear,
                          in: RoundedRectangle(cornerRadius: 7)
                        ).contentShape(Rectangle())
                    }.buttonStyle(.plain).id(t.number)
                      .onHover { inside in if inside { pointed = index } }
                  }
                }
              }.scrollIndicators(.never)
                .frame(height: min(max(32, height - 66), CGFloat(questions.count) * 32))
                .onAppear {
                  if let i = pointed, questions.indices.contains(i) {
                    list.scrollTo(questions[i].number, anchor: .center)
                  }
                }
                .onChange(of: pointed) { i in
                  if overRail, let i, questions.indices.contains(i) {
                    list.scrollTo(questions[i].number, anchor: .center)
                  }
                }
            }
          }.padding(5).frame(width: 274)
            .background(Color(nsColor: dockInk), in: RoundedRectangle(cornerRadius: 12))
            .overlay(RoundedRectangle(cornerRadius: 12).strokeBorder(.primary.opacity(0.08)))
            .compositingGroup().shadow(color: .black.opacity(0.14), radius: 8, y: 2)
            .contentShape(Rectangle()).onHover { inside in
              inList = inside
              if !inside { leave() }
            }
            .offset(x: 22)
        }
      }
  }
}
