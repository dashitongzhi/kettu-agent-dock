import Foundation

@main struct ReplyTests {
  static func main() {
    let text = ReplyText.format(
      "## 任务\n**已完成** `PyMuPDF` 和 [仓库](https://example.org)\n- 结果 ✅\n```sh\ncat *.*\n```")
    precondition(String(text.characters) == "任务\n已完成 PyMuPDF 和 仓库\n• 结果 ✅\ncat *.*")
    precondition(text.runs.contains { $0.link?.host == "example.org" })
    let disabled = ReplyText.format("[示例](file:///tmp/abc)")
    precondition(disabled.runs.allSatisfy { $0.link == nil })
    let sample =
      "```\nvolumeStoreDownloadProduct...\n\n打开 **Asspp** 后按这 4 步就能直接用了：\n\n### 1. 添加各区 Apple ID（小号）\n- 切到 **账户（Accounts）** 页面，点右上角 **`+`**"
    let parsed = ReplyText.format(sample)
    precondition(
      String(parsed.characters).contains(
        "打开 Asspp 后按这 4 步就能直接用了：\n\n1. 添加各区 Apple ID（小号）\n• 切到 账户（Accounts） 页面，点右上角 +"))
    precondition(
      parsed.runs.contains { $0.inlinePresentationIntent?.contains(.stronglyEmphasized) == true })
    let link = """
    已提交并核对成功。

    ```ui links
    title: 视频播放器 Issue 已提交
    | Name | URL | State | Note |
    |---|---|---|---|
    | #12499 视频失败 | https://github.com/KettuAI/Kettu/issues/12499 | Open | Range 响应和复现步骤 |
    ```

    结论
    """
    let parts=ReplyPart.parse(link)
    guard parts.count==3,case .prose("已提交并核对成功。")=parts[0], case .card(let card)=parts[1], case .prose("结论")=parts[2] else{fatalError("missing link card")}
    precondition(card.title=="视频播放器 Issue 已提交" && card.linkIndex==1)
    precondition(card.rows[0][2]=="Open" && ReplyCard.url(card.rows[0][1])?.lastPathComponent=="12499")
    precondition(ReplyCard.url("file:///tmp/demo")==nil && ReplyCard.url("javascript:alert(1)")==nil)
    precondition(ReplyCard.cells("| a \\| b | c |")==["a | b","c"])
    for code in [link.replacingOccurrences(of:"ui links",with:"swift"), "```ui links\ntitle: incomplete", "``````text\n"+link+"\n``````"] {
      guard case .prose(let retained)=ReplyPart.parse(code).first, retained==code else{ fatalError("lost original code") }
    }
    let first = PreparedReply.load(link)
    precondition(first === PreparedReply.load(link))
    precondition(first !== PreparedReply.load(link + "新内容"))
    guard first.parts.count == 3, case .card(let prepared) = first.parts[1],
          case .prose(let answer) = first.parts[2] else { fatalError("Missing prepared parts") }
    precondition(prepared.title == card.title && String(answer.characters) == "结论")
    let work = DispatchGroup()
    work.enter()
    DispatchQueue.global().async {
      ReplyText.prepare("新回答 **完成**")
      work.leave()
    }
    precondition(work.wait(timeout: .now() + 3) == .success)
    guard case .prose(let reply) = PreparedReply.load("新回答 **完成**").parts.first else {
      fatalError("Missing preprocessed prose")
    }
    precondition(String(reply.characters) == "新回答 完成")
    print("Reply rendering, background preparation and reuse passed")
  }
}
