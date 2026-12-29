import Foundation

@main struct AvatarTests {
  static func main() throws {
    let fm = FileManager.default
    let root = fm.temporaryDirectory.appendingPathComponent(UUID().uuidString)
    defer { try? fm.removeItem(at: root) }
    func fixture(_ dir: String, _ json: String) throws {
      let url = root.appendingPathComponent(dir)
      try fm.createDirectory(at: url, withIntermediateDirectories: true)
      try Data(json.utf8).write(to: url.appendingPathComponent("bot.json"))
    }
    try fixture(
      "first",
      #"{"name":"Bot","mainSessionId":"a","chats":[{"sessionId":"secondary"}],"avatar":{"kind":"monogram","text":"ab"}} "#
    )
    try fixture(
      "other",
      #"{"name":"Bot","mainSessionId":null,"chats":[{"sessionId":"b"}],"avatar":{"kind":"image","file":"avatar.png"}}"#
    )
    try fixture(
      "outside", #"{"mainSessionId":"c","avatar":{"kind":"image","file":"../avatar.png"}}"#)
    try fixture("broken", "{")
    try fm.copyItem(
      at: URL(fileURLWithPath: "assets/icon.png"), to: root.appendingPathComponent("avatar.png"))
    let dest = root.appendingPathComponent("other/avatar.png")
    try fm.createSymbolicLink(
      at: dest, withDestinationURL: root.appendingPathComponent("avatar.png"))
    let icons = BotIcon.read(sessions: ["a", "b", "c", "secondary", "unrelated"], root: root)
    precondition(
      icons.count == 4 && icons["a"]?.monogram == "AB" && icons["secondary"]?.monogram == "AB")
    precondition(icons["b"]?.picture == nil && icons["c"]?.picture == nil)
    try fm.removeItem(at: dest)
    try fm.copyItem(at: root.appendingPathComponent("avatar.png"), to: dest)
    let uploaded = BotIcon.read(sessions: ["b"], root: root)
    precondition(uploaded.count == 1 && uploaded["b"]?.picture != nil)
    print("Avatar lookup and file checks passed")
  }
}
