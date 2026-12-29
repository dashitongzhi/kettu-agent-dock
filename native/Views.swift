import AppKit
import SwiftUI

let slate = Color(
  nsColor: NSColor(name: nil) { a in
    a.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
      ? .init(white: 0.95, alpha: 1) : .init(srgbRed: 0.115, green: 0.14, blue: 0.19, alpha: 1)
  })
let wash = Color(
  nsColor: NSColor(name: nil) { a in
    a.bestMatch(from: [.darkAqua, .aqua]) == .darkAqua
      ? .init(white: 1, alpha: 0.08) : .init(srgbRed: 0.945, green: 0.953, blue: 0.967, alpha: 1)
  })
// Only the transform observes the spring, so each tick does not publish
// a change to every session row, transcript and avatar.
final class PanelPresentation: ObservableObject {
  @Published var amount: CGFloat = 0
}
private struct PanelScale: ViewModifier {
  @ObservedObject var presentation: PanelPresentation
  let left: Bool
  @Environment(\.accessibilityReduceMotion) var reduced
  func body(content: Content) -> some View {
    content.scaleEffect(reduced ? 1 : 0.96 + 0.04 * presentation.amount,
                        anchor: left ? .leading : .trailing)
  }
}
struct Details: View {
  @ObservedObject var d: Dock
  var body: some View {
    VStack(spacing: 10) {
      if let next = d.approvalQueue.first, let row = d.rows[next] {
        Button {
          d.show(next)
        } label: {
          HStack {
            Image(systemName: "hand.raised.fill")
            Text("另有待处理会话 · " + row.title).lineLimit(1)
            Spacer()
            if d.approvalQueue.count > 1 { Text(String(d.approvalQueue.count)) }
            Image(systemName: "chevron.right")
          }.font(.caption).padding(8).background(
            .orange.opacity(0.10), in: RoundedRectangle(cornerRadius: 9))
        }.buttonStyle(.plain)
      }
      if !d.error.isEmpty {
        Text(d.error).font(.caption).foregroundStyle(.secondary).lineLimit(3).textSelection(
          .enabled)
      }
      if d.selected == "+" {
        Library(d: d)
      } else if let row = d.rows[d.selected] {
        Conversation(d: d, r: row).id(row.id)
      } else if !d.selected.isEmpty {
        Text("此对话暂不可用")
        Button("关闭") { d.close() }
      }
    }.padding(14).frame(maxWidth: .infinity, maxHeight: .infinity)
      .background(Color(nsColor: dockInk).opacity(0.01), in: RoundedRectangle(cornerRadius: 24))
      .modifier(PanelScale(presentation:d.presentation,left:d.left))
  }
}
struct Conversation: View {
  @ObservedObject var d: Dock
  let r: Row
  var body: some View {
    VStack(spacing: 10) {
      HStack(spacing: 9) {
        Badge(d: d, r: r, size: 34)
        VStack(alignment: .leading, spacing: 2) {
          let name = d.avatars[r.id]?.name ?? r.title
          let subtitle = r.bot ? (name == r.title ? "" : r.title) : r.project
          HStack(spacing: 7) {
            Text(name).font(.headline).lineLimit(1)
            if r.showsActivity { ActivityIndicator(row: r).fixedSize() }
          }
          if !subtitle.isEmpty || !r.activityLabel.isEmpty {
            HStack(spacing:6) {
              if !subtitle.isEmpty { Text(subtitle).lineLimit(1) }
              if !r.activityLabel.isEmpty { Text(r.activityLabel).fixedSize() }
            }.foregroundStyle(.secondary).font(.caption)
          }
        }
        Spacer()
        Button {
          d.open(r.id)
        } label: {
          Image(systemName: "arrow.up.right.square").frame(width: 24, height: 26)
        }.help("在 Kettu 打开")
        Button {
          d.close()
        } label: {
          Image(systemName: "xmark").frame(width: 24, height: 26)
        }.help("关闭")
      }.buttonStyle(.plain)
      Chat(d: d, r: r)
    }
  }
}
struct Library: View {
  @ObservedObject var d: Dock
  @State var query = ""
  @AppStorage("dockListGrouping") var mode:ListGrouping = .recent
  @State var folded=Set<String>()

  @FocusState var searching: Bool
  var body: some View {
    if d.showSettings {
      HStack {
        Button {
          d.showSettings = false
        } label: {
          Label("返回", systemImage: "chevron.left")
        }
        Spacer()
        Text("侧栏设置").font(.headline)
        Spacer()
        Button {
          d.sync()
        } label: {
          Image(systemName: "arrow.clockwise").frame(width: 36, height: 32)
        }.help("同步")
      }.buttonStyle(.plain)
      SettingsBody(d: d)
      Spacer()
    } else {
      HStack(spacing: 8) {
        HStack(spacing: 6) {
          Image(systemName: "magnifyingglass").foregroundStyle(.secondary)
          TextField("搜索 Bot、对话或项目", text: $query).textFieldStyle(.plain).focused($searching)
          if query.isEmpty {
            Button("⌘K") { searching = true }.keyboardShortcut("k", modifiers: .command)
              .buttonStyle(.plain).font(.system(size: 10, weight: .medium)).foregroundStyle(
                .secondary
              )
              .padding(.horizontal, 5).padding(.vertical, 2).background(
                .background, in: RoundedRectangle(cornerRadius: 4))
          } else {
            Button {
              query = ""
            } label: {
              Image(systemName: "xmark.circle.fill").foregroundStyle(.secondary)
            }.buttonStyle(.plain)
          }
        }.padding(.horizontal, 9).frame(height: 34).background(
          wash, in: RoundedRectangle(cornerRadius: 10))
        Button {
          d.showSettings = true
        } label: {
          Image(systemName: "gearshape").font(.system(size: 15)).frame(width: 34, height: 34)
            .background(wash, in: RoundedRectangle(cornerRadius: 10))
        }.buttonStyle(.plain).help("侧栏设置")
      }.onAppear { searching = true }
        .onChange(of: query) { value in d.searchingLibrary = !value.isEmpty }
      GroupingBar(mode:$mode)
      let results = Row.library(d.rows.values, pins: d.pins, query: query) { d.avatars[$0]?.name }
      let groups=SessionGroup.make(results,mode:mode,projectOrder:d.projectOrder)
      ScrollView(showsIndicators: false) {
        LazyVStack(alignment: .leading, spacing: 0) {
          if results.isEmpty {
            Text(d.loading ? "同步中…" : "暂无匹配的对话")
              .foregroundStyle(.secondary).padding()
          }
          ForEach(groups) { group in
            let closed=folded.contains(group.id) && query.isEmpty
            if mode != .recent {
              Button {
                if !query.isEmpty {return}
                if closed {folded.remove(group.id)} else {folded.insert(group.id)}
              } label:{
                HStack(spacing:6) {
                  if query.isEmpty {
                    Image(systemName:"chevron.right").font(.system(size:9,weight:.semibold))
                      .rotationEffect(.degrees(closed ? 0:90)).frame(width:10)
                  }
                  if let status=group.status {Circle().fill(status.tint).frame(width:6,height:6)}
                  else if group.id=="none" {
                    Path { path in
                      path.move(to:CGPoint(x:2,y:2))
                      path.addLine(to:CGPoint(x:5,y:2))
                      path.addLine(to:CGPoint(x:7,y:4))
                      path.addLine(to:CGPoint(x:12,y:4))
                      path.addQuadCurve(to:CGPoint(x:14,y:6),control:CGPoint(x:14,y:4))
                      path.addLine(to:CGPoint(x:14,y:11))
                      path.addQuadCurve(to:CGPoint(x:12,y:13),control:CGPoint(x:14,y:13))
                      path.addLine(to:CGPoint(x:2,y:13))
                      path.addQuadCurve(to:CGPoint(x:0,y:11),control:CGPoint(x:0,y:13))
                      path.addLine(to:CGPoint(x:0,y:4))
                      path.addQuadCurve(to:CGPoint(x:2,y:2),control:CGPoint(x:0,y:2))
                    }.stroke(style:StrokeStyle(lineWidth:1.2,lineCap:.round,dash:[1.1,2.5])).frame(width:14,height:14)
                  }else {Image(systemName:"folder").font(.system(size:13))}
                  Text(group.title).font(.system(size:13,weight:.medium)).foregroundStyle(.primary).lineLimit(1).truncationMode(.middle)
                  Spacer()
                  Text(String(group.rows.count)).monospacedDigit()
                }.font(.system(size:11,weight:.medium)).foregroundStyle(.secondary)
                .padding(.horizontal,6).frame(height:32).contentShape(Rectangle())
              }.buttonStyle(.plain)
            }
            if !closed {
              ForEach(group.rows){r in
                ChoiceRow(d: d, r: r, indented: mode != .recent)
              }
            }
          }
        }
      }.id(mode.rawValue + ":" + query).scrollIndicators(.never)
        .onChange(of: mode) { _ in
          folded.removeAll()
          d.sendPrefs()
        }
        .mask(
          LinearGradient(
            stops: [
              .init(color: .black, location: 0), .init(color: .black, location: 0.975),
              .init(color: .clear, location: 1),
            ], startPoint: .top, endPoint: .bottom))
      HStack {
        Text("已固定 \(d.pins.count) / 25")
        Spacer()
        Text("点名称打开   Esc 收起")
      }.font(.caption).foregroundStyle(.secondary)
    }
  }
}
private func heading(_ label: String) -> some View {
  Text(label).font(.system(size: 11, weight: .medium)).foregroundStyle(.secondary)
    .padding(.leading, 4).frame(height: 21)
}
struct ChoiceRow:View{
  @ObservedObject var d:Dock
  let r:Row
  let indented:Bool
  @State var hover=false
  var body:some View{
    let pinned=d.pins.contains(r.id)
    let detail=[r.title,r.project,r.agent ?? "",r.activityLabel].filter{!$0.isEmpty}.joined(separator:"  ·  ")
    HStack(spacing:4){
      Button{d.show(r.id)} label:{
        HStack(spacing:10){
          Badge(d:d,r:r,size:14)
          Text(verbatim:r.title).font(.system(size:13.5)).lineLimit(1).truncationMode(.tail)
            .foregroundStyle(.primary.opacity(0.84))
          Spacer(minLength:0)
          if r.showsActivity {
            ActivityIndicator(row: r).fixedSize()
          }
        }.frame(height:32).contentShape(Rectangle())
      }.help(detail).accessibilityValue(r.activityLabel)
      Button{d.toggle(r.id)} label:{
        Image(systemName:pinned ? (hover ? "pin.slash":"pin.fill"):"plus")
          .font(.system(size:11,weight:.medium))
          .foregroundStyle(hover ? Color.primary:.secondary)
          .frame(width:24,height:24).contentShape(Rectangle())
      }.accessibilityLabel(pinned ? "取消固定":"固定到桌面")
        .help(pinned ? "取消固定":"固定到桌面").disabled(!pinned && d.pins.count >= 25)
    }.buttonStyle(.plain).padding(.leading,indented ? 32:8).padding(.trailing,4)
      .background(.primary.opacity(hover ? 0.07 : 0),in:RoundedRectangle(cornerRadius:7))
      .onHover {hover=$0}
  }
}
struct SettingsBody: View {
  @ObservedObject var d: Dock
  @State private var confirmClose = false
  var body: some View {
    ScrollView(showsIndicators: false) {
      VStack(alignment: .leading, spacing: 12) {
        heading("显示位置")
        HStack(spacing: 4) {
          ForEach([true, false], id: \.self) { side in
            Button {
              d.left = side
              d.save()
            } label: {
              Label(side ? "左侧" : "右侧", systemImage: side ? "sidebar.left" : "sidebar.right")
                .frame(maxWidth: .infinity).frame(height: 32)
                .background {
                  if side == d.left { RoundedRectangle(cornerRadius: 8).fill(.background) }
                }
                .contentShape(Rectangle())
            }.buttonStyle(.plain)
          }
        }.padding(3).background(wash, in: RoundedRectangle(cornerRadius: 10))
        Menu {
          ForEach(NSScreen.screens, id: \.self) { screen in
            Button(screen.localizedName) {
              prefs.set(screen.localizedName, forKey: "display")
              d.layout()
              d.objectWillChange.send()
              d.sendPrefs()
            }
          }
        } label: {
          Label(d.screens.localizedName, systemImage: "display").lineLimit(1)
        }
        .frame(maxWidth: .infinity)
        Divider()
        heading("显示方式")
        Picker("显示方式", selection: Binding(get: { d.hide }, set: d.setAutoHide)) {
          Text("自动收起").tag(true)
          Text("保持展开").tag(false)
        }.labelsHidden().pickerStyle(.segmented).controlSize(.regular)
        Text(d.hide ? "移到屏幕边缘展开，离开约 1 秒后收回小条。" : "侧栏始终展开，移开鼠标也不会收起。")
          .font(.caption).foregroundStyle(.secondary)
        Toggle(
          "完成提醒",
          isOn: Binding(
            get: { !d.quiet },
            set: {
              d.quiet = !$0
              d.save()
            }))
        Divider()
        Button {
          if d.drafts.values.contains(where: { !$0.isEmpty }) || !d.busy.isEmpty || d.replies.values.contains(where: { $0.hasInput }) || d.questionInFlight != nil {
            confirmClose = true
          } else {
            d.stopDock()
          }
        } label: {
          Label("完全关闭侧栏", systemImage: "power").frame(maxWidth: .infinity)
            .frame(height: 32).background(wash, in: RoundedRectangle(cornerRadius: 9))
            .contentShape(Rectangle())
        }.buttonStyle(.plain)
          .alert("仍有未发送的回复", isPresented: $confirmClose) {
            Button("取消", role: .cancel) {}
            Button("完全关闭", role: .destructive) { d.stopDock() }
          } message: {
            Text("关闭后未发送的草稿会丢失。")
          }
        Text("关闭后不留小条，也不弹提醒。可在 Kettu 左侧栏「更多 → Agent Dock」重新开启，或搜索「显示 Agent Dock」。")
          .font(.caption).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
        Text("拖动底部弧线可上下移动。可在「更多 → Agent Dock」同步调整设置；就地审批需在插件页开启「权限请求」通知。")
          .font(.caption).foregroundStyle(.secondary).fixedSize(horizontal: false, vertical: true)
      }.toggleStyle(.switch).controlSize(.small).tint(slate).padding(6)
    }.scrollIndicators(.never)
  }
}
struct Chat: View {
  @ObservedObject var d: Dock
  let r: Row
  @FocusState var editing: Bool
  var body: some View {
    Divider()
    if d.awaitingHistory && d.turns.isEmpty {
      ProgressView().controlSize(.small).frame(maxWidth: .infinity, maxHeight: .infinity)
    } else {
      ChatTimeline(d: d)
    }
    if r.waiting {
      WaitingPanel(d: d, row: r).disabled(d.questionInFlight != nil)
    } else {
      HStack(alignment: .bottom) {
        TextField(
          "回复…", text: Binding(get: { d.drafts[r.id] ?? "" }, set: { d.drafts[r.id] = $0 }),
          axis: .vertical
        ).focused($editing).onAppear {
          guard d.automaticID != r.id else { return }
          let id = r.id
          // Let the panel expansion start before IMK acquires text focus.
          DispatchQueue.main.asyncAfter(deadline: .now() + 0.16) {
            if d.selected == id && d.automaticID != id && !d.closing { editing = true }
          }
        }.lineLimit(1...5)
          .textFieldStyle(.plain)
          .padding(4).disabled(d.busy.contains(r.id)).onSubmit { d.submit(r.id) }
        Button {
          d.submit(r.id)
        } label: {
          Image(systemName: "arrow.up.circle.fill").font(.system(size: 24)).foregroundStyle(
            slate)
        }.buttonStyle(.plain).disabled(d.busy.contains(r.id) || (d.drafts[r.id] ?? "").isEmpty)
      }.padding(8).background(wash, in: RoundedRectangle(cornerRadius: 15))
    }
  }
}
struct Notice: View {
  @ObservedObject var d: Dock
  var body: some View {
    VStack(alignment: .leading, spacing: 9) {
      if let p = d.floatingNotices.first, let id = p.id {
        HStack {
          Label("权限请求", systemImage: "hand.raised.fill").font(.headline).foregroundStyle(.orange)
          if d.floatingNotices.count > 1 { Text("共 \(d.floatingNotices.count) 项").font(.caption) }
          Spacer()
          Button {
            d.notices.removeAll { $0.id == id }
            d.redraw()
          } label: {
            Image(systemName: "xmark")
          }.buttonStyle(.plain).help("关闭提醒，保留原请求")
        }
        Text(p.title ?? "Kettu").lineLimit(2).fontWeight(.medium)
        PermissionPanel(d: d, packet: p, id: id)
      } else if let r = d.tip {
        HStack {
          Button {
            d.show(r.id)
          } label: {
            HStack {
              Badge(d: d, r: r, size: 34)
              VStack(alignment: .leading, spacing: 5) {
                Text(r.waiting ? "等你处理" : r.attention == "error" ? "任务失败" : "有新回复").font(.caption)
                  .foregroundStyle(.secondary)
                Text(r.title).font(.headline).lineLimit(1)
              }
              Spacer()
            }.contentShape(Rectangle())
          }
          Button {
            d.dismissTip()
          } label: {
            Image(systemName: "xmark")
          }
        }.buttonStyle(.plain)
      }
    }.padding(d.notices.isEmpty ? 9 : 15).frame(maxWidth: .infinity, maxHeight: .infinity)
      .background(
        Color(nsColor: dockInk),
        in: RoundedRectangle(cornerRadius: d.notices.isEmpty ? 18 : 22, style: .continuous)
      )
      .shadow(color: .black.opacity(0.14), radius: 4, y: 1).padding(5)
  }
}

// Only the 12-point grid ticks. The list, label and agent mark remain static.
struct ActivityIndicator: View {
  let row: Row
  @Environment(\.accessibilityReduceMotion) private var reduced
  @Environment(\.colorScheme) private var scheme
  private static let ring = [0,1,2,7,-1,3,6,5,4]
  private static let twinkle = [0.0,0.53,0.21,0.78,0.37,0.91,0.12,0.66,0.45]

  var body: some View {
    let tint = scheme == .dark ? Color(red:0.36,green:0.86,blue:0.63) : Color(red:0.03,green:0.46,blue:0.29)
    let thinking = row.doing == "thinking" || row.doing?.hasPrefix("waiting_") == true
    TimelineView(.animation(minimumInterval: 1.0 / 30, paused: reduced)) { frame in
      let time = reduced ? 0 : frame.date.timeIntervalSinceReferenceDate
      Canvas { context,_ in
        for i in 0..<9 {
          let offset = thinking ? Self.twinkle[i] : -Double(Self.ring[i])/8
          let phase = (time / (thinking ? 2.0 : 0.96) + 1 + offset).truncatingRemainder(dividingBy:1)
          let glow = thinking ? 1 - abs(phase - 0.15)/0.15 : (i == 4 ? 0 : 1 - phase/0.4)
          context.opacity = reduced ? 0.85 : 0.25 + 0.75 * max(0,glow)
          let rect = CGRect(x:CGFloat(i%3)*4+0.5,y:CGFloat(i/3)*4+0.5,width:3,height:3)
          context.fill(Path(ellipseIn:rect),with:.color(tint))
        }
      }
    }.frame(width:12,height:12).accessibilityHidden(true)
  }
}
