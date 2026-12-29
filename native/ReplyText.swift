import SwiftUI

// Immutable, content-keyed values only. No session state survives a switch.
enum RenderedPart {
  case prose(AttributedString)
  case card(ReplyCard)
}
final class PreparedReply {
  let parts: [RenderedPart]
  init(_ text: String) {
    parts = ReplyPart.parse(text).map { part in
      switch part {
      case .prose(let prose): return .prose(ReplyText.format(prose))
      case .card(let card): return .card(card)
      }
    }
  }
  static let cache: NSCache<NSString, PreparedReply> = {
    let cache = NSCache<NSString, PreparedReply>()
    cache.countLimit = 96
    cache.totalCostLimit = 512 * 1024
    return cache
  }()
  static func load(_ text: String) -> PreparedReply {
    let key = text as NSString
    if let hit = cache.object(forKey: key) { return hit }
    let reply = PreparedReply(text)
    cache.setObject(reply, forKey: key, cost: text.utf8.count)
    return reply
  }
}

struct ReplyText: View, Equatable {
  let source: String
  nonisolated static func prepare(_ text: String) { _ = PreparedReply.load(text) }
  var body: some View {
    let parts = PreparedReply.load(source).parts
    VStack(alignment:.leading,spacing:12){
      ForEach(parts.indices,id:\.self){i in
        switch parts[i]{
        case .prose(let text):Text(text)
        case .card(let card):ReplyCardView(card:card)
        }
      }
    }
  }
  nonisolated static func format(_ text: String) -> AttributedString {
    var output = AttributedString()
    let lines = text.components(separatedBy: "\n")
    var closing: Int?
    var first = true
    for (i, raw) in lines.enumerated() {
      var line = raw
      let trimmed = line.trimmingCharacters(in: .whitespaces)
      if i == closing {
        closing = nil
        continue
      }
      // Either end can be truncated by the history API. Never let a lone
      // closing fence turn the rest of the reply into a code block.
      if closing == nil && (trimmed.hasPrefix("```") || trimmed.hasPrefix("~~~")) {
        let marker = String(trimmed.prefix(while: { $0 == trimmed.first }))
        closing = lines.indices.dropFirst(i + 1).first { j in
          let tail = lines[j].trimmingCharacters(in: .whitespaces)
          return tail.hasPrefix(marker) && tail.allSatisfy { $0 == marker.first }
        }
        continue
      }
      if !first { output.append(AttributedString("\n")) }
      first = false
      if closing != nil {
        var code = AttributedString(raw)
        code.font = .system(.callout, design: .monospaced)
        output.append(code)
        continue
      }
      let level = line.prefix(while: { $0 == "#" }).count
      let heading = level > 0 && level <= 6 && line.dropFirst(level).first == " "
      if heading { line = String(line.dropFirst(level + 1)) }
      if line.hasPrefix("- ") || line.hasPrefix("* ") { line = "• " + line.dropFirst(2) }
      let needsMarkdown =
        line.contains(where: {
          $0 == "*" || $0 == "_" || $0 == "`" || $0 == "[" || $0 == "~" || $0 == "\\"
            || $0 == "<" || $0 == ">"
        }) || line.contains("://")
      var rich =
        needsMarkdown
        ? ((try? AttributedString(
          markdown: line, options: .init(interpretedSyntax: .inlineOnlyPreservingWhitespace)))
          ?? AttributedString(line))
        : AttributedString(line)
      if heading { rich.font = .system(size: level <= 2 ? 16 : 14, weight: .semibold) }
      if needsMarkdown {
        for run in rich.runs {
          if let link = run.link, !["http", "https"].contains(link.scheme?.lowercased() ?? "") {
            rich[run.range].link = nil
          }
          if run.inlinePresentationIntent?.contains(.code) == true {
            rich[run.range].font = .system(.callout, design: .monospaced)
            rich[run.range].backgroundColor = Color.secondary.opacity(0.09)
          }
        }
      }
      output.append(rich)
    }
    return output
  }
}
