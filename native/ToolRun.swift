import SwiftUI

struct ToolStep: Identifiable, Decodable, Equatable {
  let id, kind, status, title, output: String
  var working: Bool { status == "pending" || status == "in_progress" }
  var icon: String {
    switch kind {
    case "execute": return "terminal"
    case "edit": return "pencil.line"
    case "read": return "doc.text"
    case "search": return "magnifyingglass"
    case "fetch": return "globe"
    default: return "wrench.and.screwdriver"
    }
  }
  var label: String {
    switch status {
    case "failed": return "失败"
    case "cancelled": return "已取消"
    case "pending": return "等待中"
    case "in_progress": return "执行中"
    default: return "完成"
    }
  }
  var tint: Color { working ? .accentColor : status == "failed" ? .red : .secondary }
}

struct ToolRun: View {
  let turn: Turn
  @Environment(\.colorScheme) private var scheme
  @State private var open = false
  @State private var detail: String?
  @Environment(\.accessibilityReduceMotion) private var reduced

  var body: some View {
    if let steps = turn.steps, let last = steps.last {
      let active = steps.last(where: { $0.working })
      let failed = steps.filter { $0.status == "failed" }.count
      let count = steps.count + (turn.omitted ?? 0)
      VStack(alignment: .leading, spacing: 0) {
        Button {
          withAnimation(reduced ? nil : .easeOut(duration: 0.16)) { open.toggle() }
        } label: {
          HStack(spacing: 7) {
            Image(systemName: "chevron.right").font(.system(size: 10, weight: .semibold))
              .rotationEffect(.degrees(open ? 90 : 0))
            if active != nil {
              ProgressView().controlSize(.small)
            } else {
              Image(systemName: last.icon)
            }
            Text("工具步骤 · \(count)").fontWeight(.medium).fixedSize()
            if failed > 0 { Text("\(failed) 失败").foregroundStyle(.red).fixedSize() }
            Text(verbatim: active?.title ?? last.title).foregroundStyle(.secondary)
              .lineLimit(1).truncationMode(.middle)
            Spacer(minLength: 0)
          }.padding(.horizontal, 10).frame(minHeight: 32).contentShape(Rectangle())
        }.buttonStyle(.plain).accessibilityValue(open ? "已展开" : "已折叠")
        if open {
          Divider().padding(.horizontal, 10)
          VStack(alignment:.leading, spacing: 2) {
            if let n = turn.omitted, n > 0 {
              Text("另有 \(n) 步可在原会话查看").foregroundStyle(.secondary).font(.caption)
            }
            ForEach(steps) { step in
              Button {
                detail = detail == step.id ? nil : step.id
              } label: {
                HStack(spacing: 7) {
                  Image(systemName:step.icon).frame(width:16).foregroundStyle(step.tint)
                  Text(verbatim:step.title).lineLimit(1).truncationMode(.middle)
                  Spacer(minLength: 0)
                  Text(step.label).font(.caption).foregroundStyle(step.tint).fixedSize()
                  Image(systemName:"chevron.right").font(.system(size:9))
                    .rotationEffect(.degrees(detail == step.id ? 90 : 0)).foregroundStyle(.secondary)
                }.frame(minHeight: 25).contentShape(Rectangle())
              }.buttonStyle(.plain)
              if detail == step.id {
                Text(verbatim: step.output.isEmpty ? step.title : step.output)
                  .font(.system(.caption, design:.monospaced)).textSelection(.enabled)
                  .fixedSize(horizontal:false,vertical:true).padding(8)
                  .frame(maxWidth:.infinity,alignment:.leading)
                  .background(Color(nsColor:.textBackgroundColor), in: RoundedRectangle(cornerRadius:6))
              }
            }
          }.padding(.horizontal,10).padding(.vertical,6)
        }
      }.font(.callout).textSelection(.disabled)
        .background(scheme == .dark ? Color(white:0.18) : Color(red:0.947,green:0.953,blue:0.965), in: RoundedRectangle(cornerRadius:9))
        
    }
  }
}
