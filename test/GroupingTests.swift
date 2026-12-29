import Foundation
@main struct GroupingTests {
  static func main() {
    func row(_ id:String,_ key:String?,_ state:String="ready",_ attention:String="none")->Row{
      Row(id:id,title:"示例",project:key==nil ? "无项目":"Kettu",state:state,attention:attention,bot:false,updated:1,projectKey:key,agent:"codex")
    }
    let rows=[row("a",nil),row("b","p1","running"),row("c","p2","failed"),row("d","p1","running","permission"),row("e",nil,"ready","unread"),row("f","p2","closed")]
    let bot = Row(id: "bot", title: "示例 Bot", project: "Kettu", state: "running",
                  attention: "none", bot: true, updated: 5)
    func library(_ q: String) -> [Row] {
      Row.library(rows + [bot], pins: ["d", "b"], query: q) { $0 == "bot" ? "Helper" : nil }
    }
    precondition(ListGrouping.allCases == [.recent, .project, .status])
    precondition(library("  ").map(\.id) == ["bot", "a", "c", "e", "f"])
    precondition(library("示例").prefix(3).map(\.id) == ["d", "b", "bot"])
    precondition(library("helper") == [bot])
    precondition(library("待处理") == [rows[3]])
    precondition(library("  kettu ").map(\.id) == ["d", "b", "bot", "c", "f"])
    precondition(library("missing").isEmpty)
    let recent=SessionGroup.make(rows,mode:.recent)
    precondition(recent.count==1 && recent[0].rows.map(\.id)==rows.map(\.id))
    let projects=SessionGroup.make(rows,mode:.project)
    precondition(projects.map(\.title)==["Kettu","Kettu · 2","无项目"])
    precondition(projects.map{$0.rows.map(\.id)}==[["b","d"],["c","f"],["a","e"]])
    let order = ["p:p2","none","p:missing","p:p2","p:p1"]
    let manual = SessionGroup.make(rows,mode:.project,projectOrder:order)
    precondition(manual.map{$0.rows.map(\.id)} == [["c","f"],["a","e"],["b","d"]])
    let filtered = SessionGroup.make([rows[1],rows[2]],mode:.project,projectOrder:order)
    precondition(filtered.map(\.id) == ["p:p2","p:p1"])
    precondition(SessionGroup.make(rows,mode:.project,projectOrder:["p:p2"]).map(\.id) == ["p:p2","p:p1","none"])
    precondition(SessionGroup.make(rows,mode:.recent,projectOrder:order)[0].rows == rows)
    let states=SessionGroup.make(rows,mode:.status)
    precondition(states.compactMap(\.status)==[.waiting,.failed,.active,.unread,.ready])
    precondition(states.flatMap(\.rows).map(\.id)==["d","c","b","e","a","f"])
    precondition(row("g",nil,"auth_required").status == .waiting)
    precondition(row("h",nil,"starting").status == .active)
    precondition(row("i",nil,"ready","error").status == .failed)
    precondition(SessionGroup.make([],mode:.project).isEmpty && SessionGroup.make([],mode:.status).isEmpty)
    precondition(rows[5].status == .ready && rows[5].activityLabel.isEmpty)
    precondition(row("k",nil,"closed","unread").status == .unread)
    var live=rows[1]
    for (phase,label) in [("thinking","思考中"),("waiting_model","等待模型"),("execute","执行中"),("writing","回复中"),("unknown","运行中")] {
      live.doing=phase
      precondition(live.activityLabel==label)
    }
    live.doing="question"
    precondition(live.status == .waiting && !live.waiting)
    var background=rows[5]
    background.backgroundWork=true
    precondition(background.activityLabel == "后台运行")
    precondition(!live.showsActivity && background.showsActivity)
    for isBot in [true,false] {
      func preview(_ state:String, _ phase:String? = nil, _ attention:String = "none") -> Row {
        Row(id:"example",title:"Example",project:"",state:state,attention:attention,bot:isBot,updated:0,doing:phase)
      }
      for phase in ["working","execute","read","search","fetch","edit","writing","compacting","thinking","waiting_model","waiting_background"] {
        let active = preview("running", phase)
        precondition(active.showsActivity && !active.activityLabel.isEmpty)
      }
      precondition(preview("starting").showsActivity && preview("running").showsActivity)
      let asking = preview("running","thinking","permission")
      precondition(asking.status == .waiting && asking.showsActivity)
      for blocked in [preview("running","approval"),preview("running","question"),preview("awaiting_permission"),
        preview("failed"),preview("auth_required"),preview("ready"),preview("closed")] {
        precondition(!blocked.showsActivity)
      }
    }
    print("Session project and status groups passed")
  }
}
