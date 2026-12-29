using AgentDock.Core;
using Xunit;

namespace AgentDock.Tests;

public class ReplyAndOutlineTests
{
    [Fact]
    public void ReplyParser_FormatsMarkdown_BlocksUnsafeLinks_AndHandlesTruncatedFences()
    {
        var formatted = ReplyParser.FormatLines(
            "## 任务\n**已完成** `PyMuPDF` 和 [仓库](https://example.org)\n- 结果 ✅\n```sh\ncat *.*\n```");
        var plain = string.Join('\n', formatted.Select(l => l.PlainText));
        Assert.Equal("任务\n已完成 PyMuPDF 和 仓库\n• 结果 ✅\ncat *.*", plain);
        Assert.Contains(formatted.SelectMany(l => l.Inlines), i => i.Link?.Host == "example.org");

        var disabled = ReplyParser.FormatLines("[示例](file:///tmp/abc)");
        Assert.All(disabled.SelectMany(l => l.Inlines), i => Assert.Null(i.Link));

        var truncated =
            "```\nvolumeStoreDownloadProduct...\n\n打开 **Asspp** 后按这 4 步就能直接用了：\n\n### 1. 添加各区 Apple ID（小号）\n- 切到 **账户（Accounts）** 页面，点右上角 **`+`**";
        var parsed = ReplyParser.FormatLines(truncated);
        var parsedPlain = string.Join('\n', parsed.Select(l => l.PlainText));
        Assert.Contains("打开 Asspp 后按这 4 步就能直接用了：\n\n1. 添加各区 Apple ID（小号）\n• 切到 账户（Accounts） 页面，点右上角 +", parsedPlain);
        Assert.Contains(parsed.SelectMany(l => l.Inlines), i => i.Bold);
    }

    [Fact]
    public void ReplyCard_ParsesUiLinksCard_AndRejectsUnsafeSchemes()
    {
        var link = """
            已提交并核对成功。

            ```ui links
            title: 视频播放器 Issue 已提交
            | Name | URL | State | Note |
            |---|---|---|---|
            | #12499 视频失败 | https://github.com/KettuAI/Kettu/issues/12499 | Open | Range 响应和复现步骤 |
            ```

            结论
            """;

        var parts = ReplyParser.ParseParts(link);
        Assert.Equal(3, parts.Count);
        var p0 = Assert.IsType<ProsePart>(parts[0]);
        var p1 = Assert.IsType<CardPart>(parts[1]);
        var p2 = Assert.IsType<ProsePart>(parts[2]);

        Assert.Equal("已提交并核对成功。", p0.Text);
        Assert.Equal("视频播放器 Issue 已提交", p1.Card.Title);
        Assert.Equal(1, p1.Card.LinkIndex);
        Assert.Equal("Open", p1.Card.Rows[0][2]);
        Assert.Equal("12499", ReplyCard.ParseSafeUrl(p1.Card.Rows[0][1])?.Segments.Last());
        Assert.Equal("结论", p2.Text);

        Assert.Null(ReplyCard.ParseSafeUrl("file:///tmp/demo"));
        Assert.Null(ReplyCard.ParseSafeUrl("javascript:alert(1)"));
        Assert.Equal(["a | b", "c"], ReplyCard.ParseCells("| a \\| b | c |"));

        var first = PreparedReply.Load(link);
        Assert.Same(first, PreparedReply.Load(link));
        Assert.NotSame(first, PreparedReply.Load(link + "新内容"));
    }

    [Fact]
    public void OutlineScale_MapsQuestionsAndOffsetsCorrectly()
    {
        foreach (var count in new[] { 1, 2, 10, 20, 50, 250 })
        {
            foreach (var height in new[] { 220.0, 420.0, 560.0 })
            {
                var scale = new OutlineScale(count, height);
                Assert.True(scale.Marks > 0 && scale.Marks <= count);
                for (int index = 0; index < scale.Marks; index++)
                {
                    var y = scale.Offset(index, null);
                    Assert.Equal(index, scale.Nearest(y));
                    Assert.Equal(y, scale.Offset(index, index));
                    if (count == scale.Marks)
                    {
                        for (int i = 0; i < count; i++)
                        {
                            Assert.Equal(i, scale.Question(scale.Offset(i, index), index));
                        }
                    }
                    Assert.Equal(0, scale.Question(-height, index));
                    Assert.Equal(count - 1, scale.Question(height, index));
                }
            }
        }
    }
}
