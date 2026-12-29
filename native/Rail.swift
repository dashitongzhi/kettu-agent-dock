import AppKit
import SwiftUI

let quick = Animation.timingCurve(0.23, 1, 0.32, 1, duration: 0.16)
// Kettu uses the part of the agent ID before "~" for its shared brand artwork.
struct AgentMark: View {
  let agent: String
  let size: CGFloat
  @Environment(\.colorScheme) var scheme
  static let cache=NSCache<NSString,NSImage>()
  static func image(_ agent:String, dark:Bool)->NSImage? {
    let key = agent.prefix(while: {$0 != "~"}).lowercased()
    guard !key.isEmpty, key.utf8.allSatisfy({(97...122).contains($0) || (48...57).contains($0) || $0==45}) else {return nil}
    let name=key+(dark ? "-dark":"-light")
    if let cached=cache.object(forKey:name as NSString) {return cached}
    guard let url=Bundle.main.url(forResource:name,withExtension:"png",subdirectory:"marks"),
      let image=NSImage(contentsOf:url) else{return nil}
    cache.setObject(image,forKey:name as NSString)
    return image
  }
  var body:some View {
    Group{
      if let image=Self.image(agent,dark:scheme == .dark){
        Image(nsImage:image).resizable().interpolation(.high).scaledToFit()
      } else {
        Image(systemName:"cube").resizable().scaledToFit().foregroundStyle(.secondary)
      }
    }.frame(width:size,height:size)
  }
}
struct Badge: View {
  @Environment(\.colorScheme) var scheme
  @ObservedObject var d: Dock
  let r: Row
  var size: CGFloat = 40
  var icon: BotIcon? { d.avatars[r.id] }
  var body: some View {
    Group {
      if r.bot || icon != nil { botTile }
      else { AgentMark(agent:r.agent ?? "",size:size) }
    }
    .overlay(alignment: .bottomTrailing) {
      if r.status != .active && r.color != .clear {
        let diameter=max(4,(size * 0.25).rounded())
        let ring=min(2,diameter/4)
        Circle().fill(r.color).frame(width:diameter,height:diameter)
           .overlay(Circle().strokeBorder(Color(nsColor:dockInk),lineWidth:ring).padding(-ring))
           .offset(x:1,y:1)
      }
    }.accessibilityLabel(r.bot ? icon?.name ?? r.title : r.agent ?? "智能体")
  }
  @ViewBuilder var botTile: some View {
    let dark = scheme == .dark
    let palettes = ["slate", "sage", "rose", "amber", "cyan", "plum", "indigo"]
    let palette =
      icon?.palette ?? palettes[r.id.utf8.reduce(0) { ($0 * 31 + Int($1)) % palettes.count }]
    let tile = RoundedRectangle(cornerRadius: size * 0.26, style: .continuous)
    let crop = icon?.crop
    ZStack {
      tile.fill(BotIcon.color(palette, "bg", dark))
      if let img = icon?.picture {
        Image(nsImage: img).resizable().interpolation(.high).scaledToFill()
          .frame(width: size, height: size).scaleEffect(max(1, min(10, crop?.scale ?? 1)))
          .offset(x: (crop?.x ?? 0) * size / 100, y: (crop?.y ?? 0) * size / 100)
      } else {
        let initial = String((icon?.name.isEmpty == false ? icon?.name ?? "" : r.title).prefix(1))
        Text(icon?.monogram?.isEmpty == false ? icon?.monogram ?? "" : initial)
          .font(.system(size: size * 0.44, weight: .semibold)).lineLimit(1).minimumScaleFactor(0.6)
          .foregroundStyle(BotIcon.color(palette, "fg", dark))
      }
    }.frame(width:size,height:size).clipShape(tile)
      .overlay(tile.strokeBorder(.primary.opacity(0.06),lineWidth:0.7))
  }
}

struct SeatStyle: ButtonStyle {
  @Environment(\.accessibilityReduceMotion) var reduced
  let hover: Bool, active: Bool
  func makeBody(configuration: Configuration) -> some View {
    let scale: CGFloat = configuration.isPressed ? 0.92 : active ? 1.12 : hover ? 1.06 : 1
    configuration.label.scaleEffect(reduced ? 1 : scale).opacity(
      reduced && configuration.isPressed ? 0.65 : 1
    )
    .animation(reduced ? nil : quick, value: scale)
  }
}
struct Centers: PreferenceKey {
  static let defaultValue: [String: CGFloat] = [:]
  static func reduce(value: inout [String: CGFloat], nextValue: () -> [String: CGFloat]) {
    value.merge(nextValue(), uniquingKeysWith: { $1 })
  }
}
struct Seat: View {
  @ObservedObject var d: Dock
  let r: Row
  @State var hover = false
  var body: some View {
    Button {
      d.show(r.id)
    } label: {
      Badge(d: d, r: r).frame(width: 44, height: 44)
        .overlay(alignment: r.waiting ? .topTrailing : .bottomTrailing) {
          if r.showsActivity && !d.tucked {
            ActivityIndicator(row: r).padding(3)
              .background(Color(nsColor: dockInk), in: RoundedRectangle(cornerRadius: 6))
              .allowsHitTesting(false)
          }
        }.accessibilityValue(r.activityLabel).contentShape(Rectangle())
    }.buttonStyle(SeatStyle(hover: hover, active: d.selected == r.id)).onHover {
      hover = $0
      d.hint(r.id, $0)
      if $0 { d.prefetch(r.id) }
    }
    .background(
      GeometryReader { geo in
        Color.clear.preference(
          key: Centers.self, value: [r.id: geo.frame(in: .named("band")).midY])
      }
    )
    .onDisappear { d.hint(r.id, false) }.accessibilityLabel(r.title)
    .contextMenu {
      Button("在 Kettu 打开") { d.open(r.id) }
      Button(r.bot ? "移到首位" : "移到会话首位") {
        d.pins.removeAll { $0 == r.id }
        d.pins.insert(r.id, at: 0)
        d.save()
      }
      Button("取消固定") { d.toggle(r.id) }
    }
  }
}
struct Rail: View {
  @ObservedObject var d: Dock
  @State var hover = false
  @Environment(\.accessibilityReduceMotion) var reduced
  var body: some View {
    GeometryReader { geo in
      let height = max(0, geo.size.height - 88)
      VStack(spacing: 0) {
        if !d.visible.isEmpty || height > 64 {
          let listHeight = max(0, height - 60)
          let overflows = CGFloat(d.visible.count) * 54 > listHeight
          ScrollView(showsIndicators: false) {
            VStack(spacing: 10) {
              ForEach(d.visible) { r in Seat(d: d, r: r) }
            }.padding(.top, 4).padding(.bottom, 10).frame(maxWidth: .infinity)
          }.scrollIndicators(.never).frame(height: listHeight)
            .mask(
              Group {
                if overflows {
                  LinearGradient(
                    stops: [
                      .init(color: .clear, location: 0),
                      .init(color: .black, location: 0.045),
                      .init(color: .black, location: 0.955),
                      .init(color: .clear, location: 1),
                    ], startPoint: .top, endPoint: .bottom)
                } else {
                  Color.black
                }
              }
            ).padding(.top, 6)
        } else {
          Spacer().frame(height: 10)
        }
        Button {
          d.show("+")
        } label: {
          Image(systemName: "plus").font(.system(size: 17, weight: .medium))
            .rotationEffect(.degrees(d.selected == "+" ? 45 : 0))
            .frame(width: 36, height: 36).foregroundStyle(
              d.selected == "+" ? Color(nsColor: dockInk) : slate
            )
            .background(d.selected == "+" ? slate : wash, in: Circle())
            .overlay(Circle().strokeBorder(.primary.opacity(0.05)))
            .frame(width: 44, height: 44)
            .overlay(alignment: .top) {
              if !d.visible.isEmpty {
                Capsule().fill(.secondary.opacity(0.18)).frame(width: 26, height: 1).offset(y: -5)
              }
            }
            .contentShape(Rectangle()).animation(reduced ? nil : quick, value: d.selected == "+")
        }.buttonStyle(SeatStyle(hover: hover, active: false)).onHover { hover = $0 }
          .help("固定 Bot 或对话 · 设置").accessibilityLabel("添加和设置")
        Spacer().frame(height: 10)
      }.frame(width: 64, height: height).coordinateSpace(name: "band")
        .onPreferenceChange(Centers.self) { d.follow($0) }
        .offset(y: 44)
      Path { p in
        p.move(to: CGPoint(x: 24.5, y: 11.3))
        p.addCurve(
          to: CGPoint(x: 48.4, y: 35.2), control1: CGPoint(x: 37.7, y: 11.3),
          control2: CGPoint(x: 48.4, y: 22))
      }.stroke(
        Color(nsColor: dockInk),
        style: StrokeStyle(lineWidth: d.dragging ? 6 : d.handleHover ? 5.5 : 4, lineCap: .round)
      )
      .frame(width: 64, height: 44).scaleEffect(x: d.left ? -1 : 1, y: 1)
      .shadow(color: .black.opacity(0.18), radius: 2)
      .offset(y: d.dragging ? -3 : d.handleHover ? -2 : 0)
      .animation(reduced ? nil : quick, value: d.handleHover)
      .contentShape(Rectangle()).onHover { d.handleHover = $0 }
      .gesture(
        DragGesture(minimumDistance: 1, coordinateSpace: .global).onChanged { _ in d.move(false) }
          .onEnded { _ in d.move(true) }
      )
      .help("上下拖动").offset(y: height + 44)
    }
  }
}
struct HintView: View {
  let title, text: String
  var body: some View {
    HStack(spacing: 6) {
      Text(title).font(.system(size: 12, weight: .semibold)).foregroundStyle(slate).lineLimit(1)
        .layoutPriority(1)
      if !text.isEmpty {
        Text(text).lineLimit(1).font(.system(size: 11)).foregroundStyle(.secondary)
      }
    }.fixedSize(horizontal: false, vertical: true).frame(maxWidth: 222)
      .padding(.horizontal, 12).frame(height: 34).background(
        Color(nsColor: dockInk), in: RoundedRectangle(cornerRadius: 11)
      )
      .shadow(color: .black.opacity(0.15), radius: 5, y: 2).padding(8)
  }
}
