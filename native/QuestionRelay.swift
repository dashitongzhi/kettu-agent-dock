import AppKit
import ApplicationServices

// Only an explicit Submit on a single non-secret question reaches this adapter.
// Kettu's own question form still performs validation and submission. Never use
// simulated keyboard input, the clipboard, or AX for any permission decision.
enum QuestionRelay {
  enum Failure: String, Error {
    case access = "回答未提交，草稿已保留。请在原会话作答。"
    case changed = "原问题已变化，请刷新后确认"
    case missing = "未找到唯一的原提问卡，草稿已保留"
    case draft = "原卡片已有其他输入，请在 Kettu 核对"
    case rejected = "未能核对填写结果，请在原卡片确认"
    case uncertain = "未收到提交确认，请在原会话核对"
  }
  struct Control<Handle> {
    let node: Handle
    let role, name: String
    var checked = false
    var value = ""
    var enabled = true
  }
  struct Form<H> {
    let choices: [Control<H>]
    let input: Control<H>?
    let submit: H?
    var state: PendingCard.Reply {
      .init(selected: Set(choices.indices.filter { choices[$0].checked }), text: input?.value ?? "")
    }
  }

  // Kettu exposes the card as a header button, the named choice group and
  // its footer. Require the entire ordered option list and a local Skip before
  // accepting a Submit. Never search the window for an arbitrary submit button.
  static func match<H>(_ nodes: [Control<H>], _ q: PendingCard.Question) -> Form<H>? {
    let norm = { (s: String) in s.split(whereSeparator: \.isWhitespace).joined(separator: " ") }
    let title = norm(q.title)
    let headers = nodes.indices.filter {
      nodes[$0].role == "AXButton"
        && [title + ", 等你回答", title + ", Waiting for you"].contains(norm(nodes[$0].name))
    }
    guard headers.count == 1, let start = headers.first else { return nil }
    let rest = nodes.dropFirst(start + 1)
    guard let group = rest.first, group.role == (q.multiSelect ? "AXGroup" : "AXRadioGroup"),
      norm(group.name) == title
    else { return nil }
    let fields = rest.dropFirst().prefix { $0.role != "AXButton" }
    let choices = Array(fields.prefix(q.options.count))
    guard choices.count == q.options.count,
      zip(choices, q.options).allSatisfy({ item, option in
        item.enabled && item.role == (q.multiSelect ? "AXCheckBox" : "AXRadioButton")
          && norm(item.name) == norm(option.accessibleName)
      })
    else { return nil }
    let trailing = fields.dropFirst(choices.count)
    guard trailing.count == (q.acceptsText ? 1 : 0) else { return nil }
    if let field = trailing.first, field.role != "AXTextArea" || !field.enabled { return nil }
    let footer = rest.dropFirst(1 + fields.count)
    guard let skip = footer.first, skip.role == "AXButton",
      ["跳过", "Skip"].contains(skip.name), skip.enabled
    else { return nil }
    var submit: H?
    if let button = footer.dropFirst().first, button.role == "AXButton", button.enabled,
      ["提交", "Submit"].contains(norm(button.name.replacingOccurrences(of: "↵", with: "")))
    {
      submit = button.node
    }
    return Form(choices: choices, input: trailing.first, submit: submit)
  }

  // The same transaction is tested against a fake control surface. Validate
  // the pending request again after editing. Never retry an uncertain submit.
  static func deliver<H>(
    _ reply: PendingCard.Reply, question: PendingCard.Question, current: () -> Bool,
    read: () -> Form<H>?, press: (H) -> Bool, write: (H, String) -> Bool,
    pause: () -> Void
  ) throws {
    guard reply.valid(for: question), current() else { throw Failure.changed }
    guard var form = read() else { throw Failure.missing }
    let before = form.state
    guard !before.hasInput || before == reply else { throw Failure.draft }
    if before != reply {
      var expected = PendingCard.Reply()
      for index in reply.selected.sorted() {
        guard current(), form.state == expected, press(form.choices[index].node) else {
          throw Failure.changed
        }
        expected.selected.insert(index)
        pause()
        guard let fresh = read(), fresh.state == expected else { throw Failure.rejected }
        form = fresh
      }
      if !reply.text.isEmpty {
        guard current(), let field = form.input, field.value.isEmpty,
          write(field.node, reply.text)
        else { throw Failure.rejected }
        pause()
      }
    }
    guard let final = read(), final.state == reply, let submit = final.submit,
      current()
    else { throw Failure.rejected }
    guard press(submit) else { throw Failure.uncertain }
  }

  static func attribute(_ node: AXUIElement, _ key: String) -> CFTypeRef? {
    var value: CFTypeRef?
    guard AXUIElementCopyAttributeValue(node, key as CFString, &value) == .success else {
      return nil
    }
    return value
  }

  private static func visible(_ app: AXUIElement, title: String, question q: PendingCard.Question)
    -> Form<AXUIElement>?
  {
    guard let ref = attribute(app, "AXFocusedWindow"), CFGetTypeID(ref) == AXUIElementGetTypeID()
    else { return nil }
    let window = ref as! AXUIElement
    var nodes = [Control<AXUIElement>]()
    var budget = 1900
    var conversations = 0
    func walk(_ node: AXUIElement, _ depth: Int, _ session: Bool, _ chat: Bool) {
      guard depth < 32, budget > 0 else { return }
      budget -= 1
      guard let role = attribute(node, "AXRole") as? String else { return }
      if [
        "AXStaticText", "AXImage", "AXMenu", "AXMenuBar", "AXLink", "AXList", "AXTable",
        "AXOutline",
      ].contains(role) {
        return
      }
      let name =
        (attribute(node, "AXDescription") as? String).flatMap { $0.isEmpty ? nil : $0 }
        ?? (attribute(node, "AXTitle") as? String ?? "")
      let owner = session || (role == "AXGroup" && name == title)
      let area = session && role == "AXGroup" && ["对话", "Conversation", "Thread"].contains(name)
      if area { conversations += 1 }
      if chat
        && ([
          "AXButton", "AXRadioButton", "AXCheckBox", "AXTextArea", "AXTextField", "AXRadioGroup",
        ].contains(role)
          || (role == "AXGroup" && name == q.title))
      {
        let field = role == "AXTextArea"
        let check = role == "AXCheckBox" || role == "AXRadioButton"
        let value = field || check ? attribute(node, "AXValue") : nil
        let checked = (value as? NSNumber)?.boolValue ?? (value as? String == "1")
        let enabled = (attribute(node, "AXEnabled") as? NSNumber)?.boolValue ?? true
        nodes.append(
          .init(
            node: node, role: role, name: name, checked: checked,
            value: value as? String ?? "", enabled: enabled))
      }
      guard
        [
          "AXGroup", "AXWebArea", "AXWindow", "AXScrollArea", "AXSplitGroup", "AXRadioGroup",
          "AXGenericContainer", "AXUnknown",
        ].contains(role),
        let children = attribute(node, "AXChildren") as? [AXUIElement]
      else { return }
      for child in children where budget > 0 { walk(child, depth + 1, owner, chat || area) }
    }
    walk(window, 0, false, false)
    guard conversations == 1, budget > 0 else { return nil }
    return match(nodes, q)
  }

  static func run(
    card: PendingCard, title: String, reply: PendingCard.Reply,
    active: () -> Bool, navigate: @escaping () -> Void
  ) throws {
    guard let q = card.question, reply.valid(for: q), !title.isEmpty else { throw Failure.changed }
    guard AXIsProcessTrusted() else { throw Failure.access }
    let apps = NSRunningApplication.runningApplications(withBundleIdentifier: "sh.kettu.app")
    guard apps.count == 1, let target = apps.first else { throw Failure.missing }
    let app = AXUIElementCreateApplication(target.processIdentifier)
    AXUIElementSetMessagingTimeout(app, 0.45)
    func current() -> Bool {
      guard active(), let cards = PendingStore.load(card.session) else { return false }
      return cards.contains(card) && cards.filter { $0.question?.title == q.title }.count == 1
    }
    func read() -> Form<AXUIElement>? { visible(app, title: title, question: q) }
    guard current() else { throw Failure.changed }
    if read() == nil {
      DispatchQueue.main.async(execute: navigate)
      for _ in 0..<5 {
        Thread.sleep(forTimeInterval: 0.22)
        if read() != nil { break }
      }
    }
    try deliver(
      reply, question: q, current: current, read: read,
      press: { AXUIElementPerformAction($0, kAXPressAction as CFString) == .success },
      write: {
        AXUIElementSetAttributeValue($0, kAXValueAttribute as CFString, $1 as CFString) == .success
      },
      pause: { Thread.sleep(forTimeInterval: 0.16) })
    for _ in 0..<20 {
      Thread.sleep(forTimeInterval: 0.12)
      if let cards = PendingStore.load(card.session), !cards.contains(where: { $0.id == card.id }) {
        return
      }
    }
    throw Failure.uncertain
  }
}
