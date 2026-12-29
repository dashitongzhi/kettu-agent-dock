import SwiftUI

struct Row: Decodable, Identifiable, Equatable {
  let id, title, project, state, attention: String
  let bot: Bool
  let updated: Double
  var projectKey:String?
  var agent:String?
  var doing:String?
  var backgroundWork: Bool?
  var waitingCount: Int?
  var activityLabel: String {
    guard showsActivity else { return label }
    if state == "starting" { return "启动中" }
    if !active && backgroundWork == true { return "后台运行" }
    switch doing {
    case "thinking": return "思考中"
    case "execute": return "执行中"
    case "read": return "读取中"
    case "search": return "搜索中"
    case "fetch": return "获取中"
    case "edit": return "编辑中"
    case "writing": return "回复中"
    case "compacting": return "整理中"
    case "waiting_background": return "等待后台"
    case "waiting_model": return "等待模型"
    default: return "运行中"
    }
  }
  var waiting: Bool { attention == "permission" || state == "awaiting_permission" }
  var active: Bool { state == "running" || state == "starting" }
  // A nonblocking question may coexist with work. Keep its attention
  // badge and grouping without suppressing an ongoing turn.
  var showsActivity: Bool {
    if state == "failed" || state == "auth_required" { return false }
    if backgroundWork == true { return true }
    if !active || doing == "approval" || doing == "question" { return false }
    return !waiting || doing != nil
  }
  var color: Color {
    switch status {
      case .ready: return .clear
      default: return status.tint
    }
  }
  var label:String {
    if waiting {return doing == "question" ? "等你回答" : "等你处理"}
    if state=="auth_required" {return "需要登录"}
    return status == .ready ? "" : status.rawValue
  }
}

enum ListGrouping:String,CaseIterable {
  case recent="最近",project="按项目",status="按状态"
  var symbol:String {
    switch self {case .recent:return "clock";case .project:return "folder";case .status:return "circle.dotted"}
  }
}
enum SessionStatus:String,CaseIterable {
  case waiting="待处理",failed="失败",active="运行中",unread="新回复",ready="空闲"
  var tint:Color {
    switch self {
    case .waiting:return .orange
    case .failed:return .red
    case .active:return .green
    case .unread:return .blue
    case .ready:return .secondary
    }
  }
}
extension Row {
  // Pinned rows are already on the rail. Search includes them in rail order.
  static func library(_ rows: some Sequence<Row>, pins: [String], query: String,
                      botName: (String) -> String?) -> [Row] {
    let q = query.trimmingCharacters(in: .whitespacesAndNewlines)
    let pinned = Set(pins)
    return rows.filter { row in
      if q.isEmpty { return !pinned.contains(row.id) }
      return [row.title, row.project, row.agent ?? "", row.status.rawValue, botName(row.id) ?? ""]
        .joined(separator: " ").localizedCaseInsensitiveContains(q)
    }.sorted { a, b in
      if !q.isEmpty {
        let i = pins.firstIndex(of: a.id) ?? pins.count
        let j = pins.firstIndex(of: b.id) ?? pins.count
        if i != j { return i < j }
      }
      return a.updated == b.updated ? a.id < b.id : a.updated > b.updated
    }
  }

  var status:SessionStatus {
    if waiting || state=="auth_required" || (active && (doing == "approval" || doing == "question")) {return .waiting}
    if showsActivity {return .active}
    if attention=="error" || state=="failed" {return .failed}
    if attention=="unread" {return .unread}
    // Kettu also releases idle connections. Archival is a separate flag.
    return .ready
  }
}
struct SessionGroup:Identifiable {
  let id,title:String
  let rows:[Row]
  var status:SessionStatus?
  static func make(_ rows:[Row],mode:ListGrouping, projectOrder:[String] = [])->[Self] {
    switch mode {
    case .recent: return [Self(id:"recent",title:"",rows:rows)]
    case .status:
      let groups=Dictionary(grouping:rows,by:\.status)
      return SessionStatus.allCases.compactMap { state in
        guard let items=groups[state] else{return nil}
        return Self(id:"s:"+state.rawValue,title:state.rawValue,rows:items,status:state)
      }
    case .project:
      let project:(Row)->String = { row in
        if let key=row.projectKey,!key.isEmpty{return "p:"+key}
        return row.project=="无项目" ? "none":"name:"+row.project
      }
      let groups=Dictionary(grouping:rows,by:project)
      var seen=Set<String>()
      var names=[String:Int]()
      // Preserve the sidebar order through filtering. Keep unmatched groups
      // visible after known projects, without reordering sessions within them.
      var keys = projectOrder.filter { groups[$0] != nil && seen.insert($0).inserted }
      for row in rows {
        let key = project(row)
        if key != "none" && seen.insert(key).inserted { keys.append(key) }
      }
      if groups["none"] != nil && !seen.contains("none") { keys.append("none") }
      return keys.compactMap{key in
        guard let items=groups[key],let first=items.first else{return nil}
        names[first.project,default:0]+=1
        let n=names[first.project] ?? 1
        return Self(id:key,title:first.project+(n>1 ? " · "+String(n):""),rows:items)
      }
    }
  }
}
struct GroupingBar:View {
  @Binding var mode:ListGrouping
  var body:some View {
    HStack(spacing:4){
      ForEach(ListGrouping.allCases,id:\.self){ option in
        let selected=option==mode
        Button{mode=option} label:{
          HStack(spacing:4){
            Image(systemName:option.symbol).font(.system(size:11))
            Text(option.rawValue).font(.system(size:11.5,weight:selected ? .semibold:.regular))
          }.frame(maxWidth:.infinity).frame(height:24)
            .foregroundStyle(selected ? Color.primary:.secondary)
            .background(.primary.opacity(selected ? 0.06:0),in:Capsule())
            .contentShape(Rectangle())
        }.buttonStyle(.plain).accessibilityAddTraits(selected ? .isSelected:[])
      }
    }
  }
}
