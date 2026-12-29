import SwiftUI

// Read the table form of Kettu cards. Never execute embedded HTML or scripts.
struct ReplyCard {
  var title: String
  let columns: [String]
  let rows: [[String]]
  // Follow Kettu's reply-cards/{parse,fences}.ts and the session Links renderer.
  var linkIndex: Int? {
    if let column=columns.firstIndex(where:{["链接","地址","网址","url","link","href"].contains($0.lowercased())}) {return column}
    return columns.indices.first{ i in i>0 && rows.allSatisfy{Self.url($0[i]) != nil} }
  }
  static func url(_ cell:String)->URL? {
    var address=cell.trimmingCharacters(in:.whitespaces)
    if let mark=address.range(of:"]("),address.hasSuffix(")") { address=String(address[mark.upperBound...].dropLast()) }
    if address.hasPrefix("<") && address.hasSuffix(">"){address=String(address.dropFirst().dropLast())}
    if address.range(of:#"^(?:[a-zA-Z0-9-]+\.)+[a-zA-Z]{2,}(/|$)"#,options:.regularExpression) != nil{
      address="https://"+address
    }
    guard let u=URL(string:address),let scheme=u.scheme?.lowercased(),["https","http"].contains(scheme),
          let host=u.host,!host.isEmpty,u.user==nil,u.password==nil else{return nil}
    return u
  }
  static func cells(_ line:String)->[String] {
    var s=line.trimmingCharacters(in:.whitespaces)
    guard s.hasPrefix("|") || s.contains(" | ") else{return []}
    if s.hasPrefix("- ") || s.hasPrefix("* ") {s.removeFirst(2)}
    if s.hasPrefix("|"){s.removeFirst()}
    var result=[String](),field=""
    for c in s {
      if c=="|" && field.last=="\\" {field.removeLast();field.append(c)}
      else if c=="|" {result.append(field.trimmingCharacters(in:.whitespaces));field=""}
      else {field.append(c)}
    }
    if !field.isEmpty{result.append(field.trimmingCharacters(in:.whitespaces))}
    return result
  }
  init?(_ lines:ArraySlice<String>) {
    var headings=[String](),data=[[String]]()
    title=""
    for raw in lines {
      let line=raw.trimmingCharacters(in:.whitespaces)
      if line.isEmpty {continue}
      if line.lowercased().hasPrefix("title:"){
        title=String(line.dropFirst(6)).trimmingCharacters(in:.whitespaces)
        if title.count>1 && title.first=="\"" && title.last=="\"" {title=String(title.dropFirst().dropLast())}
        continue
      }
      let cells=Self.cells(line)
      if cells.isEmpty {
        if line.range(of:"^[a-zA-Z]+:",options:.regularExpression) != nil {continue}
        return nil
      }
      if cells.allSatisfy({$0.contains("-") && $0.allSatisfy{$0=="-" || $0==":"}}) {continue}
      if headings.isEmpty {headings=cells;continue}
      guard cells.count<=headings.count else{return nil}
      data.append(cells+Array(repeating:"",count:headings.count-cells.count))
    }
    guard !data.isEmpty else{return nil}
    columns=headings
    rows=data
  }
}
enum ReplyPart {
  case prose(String)
  case card(ReplyCard)
  static func parse(_ text:String)->[ReplyPart] {
    let lines=text.components(separatedBy:"\n")
    var parts=[ReplyPart](), start=0, i=0
    func flush(_ end:Int){
      let value=lines[start..<end].joined(separator:"\n").trimmingCharacters(in:.newlines)
      if !value.isEmpty {parts.append(.prose(value))}
    }
    while i<lines.count {
      let line=lines[i].trimmingCharacters(in:.whitespaces)
      guard line.hasPrefix("```") || line.hasPrefix("~~~") else{i+=1;continue}
      let fence=String(line.prefix{$0==line.first})
      guard let end=lines[(i+1)...].firstIndex(where:{raw in
        let closing=raw.trimmingCharacters(in:.whitespaces)
        return closing.hasPrefix(fence) && closing.allSatisfy{$0==fence.first}
      }) else{i+=1;continue}
      let info=line.dropFirst(fence.count).lowercased().split(whereSeparator:{$0.isWhitespace})
      if info.first=="ui", !["app","code","draft"].contains(info.dropFirst().first ?? ""),let card=ReplyCard(lines[(i+1)..<end]) {
        flush(i)
        parts.append(.card(card))
        start=end+1
      }
      i=end+1
    }
    flush(lines.count)
    return parts
  }
}
struct ReplyCardView:View {
  let card:ReplyCard
  var body:some View {
    VStack(alignment:.leading,spacing:9){
      if !card.title.isEmpty { Text(ReplyText.format(card.title)).font(.system(size:13,weight:.semibold)) }
      ForEach(card.rows.indices,id:\.self){ i in
        if i>0 || !card.title.isEmpty {Divider().opacity(0.55)}
        let row=card.rows[i]
        if let index=card.linkIndex,let url=ReplyCard.url(row[index]){
          let name=card.columns.firstIndex{$0.lowercased()=="name"} ?? 0
          let state=card.columns.firstIndex{["state","status","状态"].contains($0.lowercased())}
          let detail=row.indices.filter{$0 != name && $0 != index && $0 != state && !row[$0].isEmpty}.map{row[$0]}.joined(separator:" · ")
          CardLink(url:url,title:row[name],state:state.map{row[$0]} ?? "",detail:detail)
        } else {
          ForEach(row.indices,id:\.self){j in
            if !row[j].isEmpty {
              HStack(alignment:.firstTextBaseline,spacing:8){
                Text(verbatim:card.columns[j]).font(.caption).foregroundStyle(.secondary).frame(width:66,alignment:.leading)
                Text(ReplyText.format(row[j])).font(.callout)
              }
            }
          }
        }
      }
    }.frame(maxWidth:.infinity,alignment:.leading).padding(12)
      .background(Color.secondary.opacity(0.07),in:RoundedRectangle(cornerRadius:13))
      .overlay(RoundedRectangle(cornerRadius:13).strokeBorder(.primary.opacity(0.065)))
  }
}

private struct CardLink:View {
  let url:URL,title:String,state:String,detail:String
  var tint:Color{
    switch state.lowercased() {
      case "open","ready","待审","打开":return Color(nsColor:.systemGreen)
      case "merged","done","fixed","已合并","已修复":return .purple
      case "closed","declined","已关闭":return .red
      default:return .secondary
    }
  }
  var body:some View{
    let path=url.pathComponents
    let github=url.host?.lowercased()=="github.com" && path.count>=5
    let issue=github && path[3]=="issues"
    let pull=github && path[3]=="pull"
    let place=(issue || pull) ? path[2]+" #"+path[4] : url.host ?? ""
    let description=detail.isEmpty ? place : place+" · "+detail
    let name=title.replacingOccurrences(of:#"\[([^\]]+)\]\([^)]+\)"#,with:"$1",options:.regularExpression)
    HStack(alignment:.top,spacing:9){
      Image(systemName:issue ? "record.circle" : pull ? "arrow.triangle.branch" : "link")
        .font(.system(size:15,weight:.medium)).foregroundStyle(tint)
        .frame(width:30,height:30).background(tint.opacity(0.12),in:RoundedRectangle(cornerRadius:9))
      VStack(alignment:.leading,spacing:4) {
        Link(destination:url){
          Text("\(name.isEmpty ? place:name) \(Image(systemName:"arrow.up.right"))")
            .font(.system(size:12.5,weight:.medium)).multilineTextAlignment(.leading).fixedSize(horizontal:false,vertical:true)
        }.buttonStyle(.plain).help(url.absoluteString).textSelection(.disabled)
        Text(ReplyText.format(description)).font(.system(size:11.5)).foregroundStyle(.secondary)
          .fixedSize(horizontal:false,vertical:true)
      }.frame(maxWidth:.infinity,alignment:.leading)
      if !state.isEmpty {
        Text(verbatim:state).font(.system(size:11.5,weight:.medium)).foregroundStyle(.secondary).frame(width:state.count<=5 ? 34:60,alignment:.trailing).fixedSize(horizontal:false,vertical:true)
      }
    }
  }
}
