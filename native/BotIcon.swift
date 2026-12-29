import AppKit
import ImageIO
import SwiftUI

// SessionInfo doesn't include Bot avatars. Match local Bot chats by ID only.
// No config data or images go to the plugin's JS bridge.
struct BotIcon {
  struct Config: Decodable {
    struct Chat: Decodable { var sessionId: String? }
    var mainSessionId: String?
    var chats: [Chat]?
    var avatar: Avatar?
    var name: String?
  }
  struct Avatar: Decodable {
    struct Crop: Decodable { let scale, x, y: CGFloat }
    var kind: String
    var preset, palette, file, text: String?
    var crop: Crop?
  }
  var botKey: String = ""
  var mainID: String?
  var name: String
  var palette: String
  var monogram: String?
  var picture: NSImage?
  var crop: Avatar.Crop?

  static let base = FileManager.default.homeDirectoryForCurrentUser
    .appendingPathComponent("Library/Application Support/Kettu/bots", isDirectory: true)
  static let colors: [String: [String: [Int]]] = {
    guard let u = Bundle.main.url(forResource: "colors", withExtension: "json"),
      let bytes = try? Data(contentsOf: u)
    else { return [:] }
    return (try? JSONDecoder().decode([String: [String: [Int]]].self, from: bytes)) ?? [:]
  }()
  static func color(_ palette: String, _ part: String, _ dark: Bool) -> Color {
    guard let pair = colors[palette]?[part], pair.count >= 2 else {
      return part == "bg" ? .secondary.opacity(0.12) : .primary
    }
    let c = pair[dark ? 1 : 0]
    return Color(
      red: Double(c >> 16) / 255, green: Double((c >> 8) & 255) / 255, blue: Double(c & 255) / 255)
  }
  static func fileData(_ url: URL, limit: Int) -> Data? {
    guard
      let v = try? url.resourceValues(forKeys: [
        .isRegularFileKey, .isSymbolicLinkKey, .fileSizeKey,
      ]),
      v.isRegularFile == true, v.isSymbolicLink != true, (v.fileSize ?? Int.max) <= limit
    else { return nil }
    return try? Data(contentsOf: url)
  }
  static func read(sessions: Set<String>, root: URL = base) -> [String: BotIcon] {
    guard !sessions.isEmpty,
      let dirs = try? FileManager.default.contentsOfDirectory(
        at: root, includingPropertiesForKeys: [.isDirectoryKey, .isSymbolicLinkKey],
        options: .skipsHiddenFiles)
    else { return [:] }
    var result = [String: BotIcon]()
    let legacy = [
      "architect": "fox", "sentinel": "penguin", "scribe": "bear", "courier": "rabbit",
      "compass": "lion", "anvil": "elephant", "spark": "whale",
    ]
    for dir in dirs {
      guard let flags = try? dir.resourceValues(forKeys: [.isDirectoryKey, .isSymbolicLinkKey]),
        flags.isDirectory == true, flags.isSymbolicLink != true,
        let data = fileData(dir.appendingPathComponent("bot.json"), limit: 2_000_000),
        let bot = try? JSONDecoder().decode(Config.self, from: data)
      else { continue }
      let ids = sessions.intersection(
        ([bot.mainSessionId] + (bot.chats ?? []).map(\.sessionId)).compactMap { $0 })
      if ids.isEmpty { continue }
      let a = bot.avatar ?? Avatar(kind: "preset")
      let palette = colors[a.palette ?? ""] != nil ? (a.palette ?? "fox") : "fox"
      var icon = BotIcon(
        botKey: dir.lastPathComponent, mainID: bot.mainSessionId, name: bot.name ?? "",
        palette: palette)
      switch a.kind {
      case "image":
        if let file = a.file, ["avatar.png", "avatar.jpg", "avatar.webp"].contains(file),
          let bytes = fileData(dir.appendingPathComponent(file), limit: 12_000_000),
          let src = CGImageSourceCreateWithData(bytes as CFData, nil),
          let img = CGImageSourceCreateThumbnailAtIndex(
            src, 0,
            [
              kCGImageSourceCreateThumbnailFromImageAlways: true,
              kCGImageSourceCreateThumbnailWithTransform: true,
              kCGImageSourceThumbnailMaxPixelSize: 512,
            ] as CFDictionary)
        {
          icon.picture = NSImage(cgImage: img, size: .zero)
          icon.crop = a.crop
        }
      case "monogram":
        icon.monogram = String(
          (a.text ?? "").trimmingCharacters(in: .whitespacesAndNewlines).prefix(2)
        ).uppercased()
      default:
        let raw = a.preset ?? "fox"
        let preset = legacy[raw] ?? raw
        if preset.allSatisfy({ $0.isASCII && $0.isLetter }),
          let u = Bundle.main.url(forResource: preset + "-" + palette, withExtension: "png")
        {
          icon.picture = NSImage(contentsOf: u)
        }
      }
      for id in ids { result[id] = icon }
    }
    return result
  }
}
