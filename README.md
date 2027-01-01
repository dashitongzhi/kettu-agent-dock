# Agent Dock 0.8.13

> **版本说明**：本次 `0.8.13` 为文档与权限说明更新，不涉及原生程序代码改动；预编译的 `AgentDock.app` 与 `AgentDock.exe` 继续复用经构建来源证明（`attest-build-provenance`）的 `v0.8.12` GitHub Release 发布包（SHA-256 与体积已在 `plugin.json` 中固定）。

Apple Silicon（macOS 13+）与 Windows x64（.NET 8 自包含单文件）。面向本机 Kettu 0.1.112。仓库地址：[dashitongzhi/kettu-agent-dock](https://github.com/dashitongzhi/kettu-agent-dock)。含 Swift、C# / WPF 和 JavaScript 源码、测试及构建脚本。

## 预览

<table>
  <tr>
    <td><img src="https://raw.githubusercontent.com/dashitongzhi/kettu-agent-dock/main/docs/screenshots/01-dark-chat.png" alt="深色模式对话" width="420" /><br/><sub>深色模式 · 跟随 Kettu 外观与工具步骤</sub></td>
    <td><img src="https://raw.githubusercontent.com/dashitongzhi/kettu-agent-dock/main/docs/screenshots/02-light-chat.png" alt="浅色模式对话" width="420" /><br/><sub>浅色模式 · 自动适配浅色主题与阴影</sub></td>
  </tr>
  <tr>
    <td><img src="https://raw.githubusercontent.com/dashitongzhi/kettu-agent-dock/main/docs/screenshots/03-picker-library.png" alt="会话列表与筛选" width="420" /><br/><sub>会话列表 · 最近 / 按项目 / 按状态筛选与固定</sub></td>
    <td><img src="https://raw.githubusercontent.com/dashitongzhi/kettu-agent-dock/main/docs/screenshots/04-settings.png" alt="设置与双向同步" width="420" /><br/><sub>设置面板 · 与 Kettu 侧边栏双向实时同步</sub></td>
  </tr>
</table>

## 权限与系统授权说明

### 1. Kettu 插件权限清单

以下权限与 `plugin.json` 中的 `permissions` 字段严格一致：

- `native`：运行本机原生程序 `AgentDock.app`（macOS arm64）/ `AgentDock.exe`（Windows x64），通过标准输入输出（stdio）与插件脚本通信。
- `sessions.summary`：读取会话摘要与运行状态。
- `workspace.read`：读取工作区与项目顺序。
- `sessions.content`：读取会话预览内容与实时输出。
- `sessions.control`：向会话发送回复。
- `requests.answer`：通过通知渠道转交普通工具权限请求的「允许一次 / 拒绝」。

### 2. macOS 系统权限与安全提示

- **辅助功能（Accessibility）**：默认**不需要**开启。侧栏悬浮、会话预览、实时回复、普通权限就地审批（「允许一次 / 拒绝」）、提问卡预览及「在 Kettu 回答 ↗」跳转均**不申请、也不依赖**辅助功能（程序不会主动弹出系统辅助功能授权框）。**仅**当您希望直接在 Dock 内点「提交回答」操控 Kettu 原提问卡时，才需要手动在「系统设置 → 隐私与安全性 → 辅助功能」中授权 `AgentDock.app`（上游原生提问卡提交接口跟踪：[Kettu #13836](https://github.com/KettuAI/Kettu/issues/13836)）。
- **签名 / 公证 / Gatekeeper（ad-hoc 自签名）**：当前发布的 `AgentDock.app` 使用 ad-hoc 自签名（`TeamIdentifier=not set`），**尚未进行 Apple Developer ID 签名与公证（notarization）**；通过市场下载解压后文件带有 `com.apple.quarantine` 隔离标记，`spctl --assess` 返回 `rejected`。若 macOS 提示拦截或无法打开，需自行在「系统设置 → 隐私与安全性」中点击「仍要打开」放行（或在确认源码后本地运行 `sh build.sh` 构建）。升级版本后若此前开启过辅助功能，因 ad-hoc 签名变更，macOS 可能需要重新勾选辅助功能授权。
- **其他系统权限与本机只读范围**：无需录屏、输入监控、麦克风或 Apple Events 权限。本机仅以只读方式访问 `~/Library/Application Support/Kettu/bots/`（用于 Bot 头像匹配）及 `threads.db`（用于核对最近 96 条工具记录中的待处理提问卡），不修改数据库，不向外部服务上传聊天内容。

### 3. Windows 系统提示

- `AgentDock.exe` 为 .NET 8 自包含单文件，当前无商业代码签名证书。首次运行若遇 Windows SmartScreen 提示，需用户确认来源后手动放行。

## 切换会话

小窗展开后，在头像、列表和聊天间切换时，系统图层播放面板轮廓、连接处和阴影的动画。开启系统「减弱动态效果」可跳过动效。

聊天列表按需排版，长回复在后台预处理并跳过纯文本行的 Markdown 解析。侧栏在内存中缓存最近 12 个会话最多 10 轮预览（3 分钟内且更新时间仍匹配时直接秒开，悬停未缓存头像时仅预取最新 2 轮，不落盘，退出侧栏即清空），每次打开仍用 Kettu 的最新记录校准。

固定栏高度会随 Bot 数量自适应延伸至屏幕可用高度，超出后无滚动条平滑滚动并在上下边缘渐隐。

## 开始使用

- 在 Kettu 搜索「显示 Agent Dock」，或点桌面侧栏的「＋」。默认每个有会话的本机 Bot 显示一个头像，优先主对话，没有主对话时用最近的可用对话。手动固定的其他会话排在 Bot 后。旧版符合两个 Bot 加一条会话的初始布局会迁移，原 pins 偏好保留。
- 运行中的 Bot 和普通会话在固定头像、列表和对话标题处显示九点动效。后台任务执行时也会显示，只有定时计划、没有正在执行的工作时保持静止。悬停或打开对话可查看具体阶段。空闲连接释放后不显示「已关闭」，会话仍可打开。「按项目」使用 Kettu 侧边栏保存的手动顺序，置顶项目在前，「无项目」位于普通项目前。侧边栏调整后自动同步，未匹配项目排在末尾。
- 搜索框下方可选「最近」「按项目」「按状态」。默认列出未固定的会话，搜索时也包含已固定项，可按 Bot 名称、对话、项目或状态查找。用行尾按钮固定或移除。最多固定 25 项。右键头像可移到首位、取消固定或在 Kettu 打开。Bot 头像来自已有的主对话，按会话 ID 显示本机 Kettu 的头像。找不到 Bot 时可以先在 Kettu 打开它的主对话。
- 点头像先显示最近 10 轮对话，长消息会截短。打开的会话通过 Kettu 的 session.output 跟随回复正文，不显示思考内容。工具步骤默认折叠，点开可查看最近 24 步，再点单步查看末尾最多 360 字符的输出。运行中在最新正文下方显示，结束后收在回复上方，完整日志在原会话查看。中途打开、条目替换或截断时读取 Kettu 最新一轮校准，结束时刷新历史。关闭或切换后停止跟随原会话。正文左侧短线标记问题，当前问题加深。悬停展开提问列表，点短线或问题跳转。可在列表或正文顶部加载更早的问题。支持触控板和滚轮。预览过滤 Bot 内部报告、工具日志（包括多行脚本和截短的代码块）和接续提示，支持行内代码、标题和链接。由于历史记录是拼接的纯文本，部分截断日志可能仍会出现，完整内容保留在原会话。点发送箭头回复。Esc 或点击外部应用收起。完整记录和复杂交互在 Kettu 打开。
- 可在 Kettu 左侧栏「更多」打开 **Agent Dock** 页面（如未显示，在「自定义侧边栏...」勾选），直接开关侧栏、调整左右位置、自动收起、完成提醒、屏幕和列表分组；设置与桌面侧栏齿轮菜单双向同步。
- 首次打开会话时优先加载最近 2 轮轻量预览，再补全最近 10 轮；纯文本行跳过 Markdown 解析，对话列表改用完整排版避免首次打开白屏。
- 「显示小条」在鼠标靠近时展开，离开 0.9 秒后收回。打开面板、拖动或有提醒时保持展开。默认「显示小条」，升级沿用原有的自动隐藏偏好；「保持展开」让侧栏一直可见。浅色和深色外观跟随 Kettu 的选择，无窗口时回退系统外观。
- 「完全关闭侧栏」停止 Agent Dock 原生程序，移除小条和边缘触发区，同时停用侧栏提醒。Kettu 中的会话和待审批请求仍然保留。重启后继续保持关闭。可在 Kettu 左侧栏「更多 → Agent Dock」重新开启，或搜索「显示 Agent Dock」。

## 审批和通知

收到等待审批的会话事件时，侧栏用会话 ID 自动打开聊天小窗。重复状态不会重复弹出。多个等待会话按到达顺序排队，输入草稿时显示待处理入口。自动弹窗不抢键盘焦点。

如需直接在桌面操作审批按钮，在 Kettu 的 Marketplace → 已安装 → Agent Dock，找到「桌面侧栏 · 开启权限请求以就地审批」通知渠道，开启权限请求。Kettu 转交的普通工具请求会显示工具、命令或路径，请核对后选择「允许一次」或「拒绝」。插件按请求 ID 将操作显示在对应会话内，没有匹配到时保留独立通知。关闭通知会保留原请求。插件不会自动审批。已处理、过期或未获转交的请求请在 Kettu 确认。

**回答提问**　无需打开 macOS 辅助功能。Dock 显示普通单题与选项，点「在 Kettu 回答 ↗」打开对应会话，在原提问卡上作答。跳转只使用会话 ID，不会发送消息、提交答案或申请系统权限。敏感问题、整组问题、计划和复杂请求只在原会话处理。

已在 macOS 授权辅助功能的用户仍可在 Dock 选择选项或按原卡要求输入文字，点「提交回答」后由 Dock 操作 Kettu 原提问卡。若授权已撤销，刷新卡片即可切回预览。提交时发现授权失效会保留草稿。若原卡已有其他草稿、找不到唯一的卡片或提交结果不明确，请到原会话核对。辅助功能不会用于点击审批按钮。

Kettu 0.1.112 的 [通知渠道接口](https://www.kettu.sh/docs/plugins/slots/#notification-channels) 只支持转交普通权限请求的「允许一次」和「拒绝」。提问卡的插件提交接口已在 [Kettu #13836](https://github.com/KettuAI/Kettu/issues/13836) 提议。

**本机读取范围**　收到等待事件或打开待处理会话时，原生程序以只读方式从 Kettu 的本机 threads.db 核对该会话最近 96 条工具记录中的待处理卡片，限制单条大小，不修改数据库。此功能依赖 Kettu 的本地记录和界面结构。普通聊天回复与卡片答案分开，等待回答时保留回复草稿。

侧栏为顶部预留空间，不读取灵动岛的实际展开范围。灵动岛和侧栏各自接收提醒，开启两者时可能重复提示。完成提醒可在侧栏关闭。面板以弹簧动画从侧栏展开，连接点跟随选中的头像。开启系统「减弱动态效果」可跳过形变。暂不支持多屏同时显示和多张完成卡片堆叠。

## 本地开发

解压后从 Kettu 添加包含 plugin.json 的仓库文件夹。已安装时无需重复添加。使用 Apple 命令行工具运行 sh build.sh 可重新构建。运行 node --test 执行模拟测试，sh test/native.sh --offline 仅验证离线逻辑，sh test/native.sh 还会启动离屏测试窗口验证原生交互和布局，npm run check 需已安装 TypeScript。修改后在原插件页点「重新载入」。

插件权限包括运行本地原生程序、读取工作区列表（workspace.read，仅查询项目顺序）、读取会话摘要和内容、向会话发送回复和转交一次性审批。原生程序通过标准输入输出与插件通信，偏好设置保存在本机。插件自身不向外部服务上传聊天内容。使用 Kettu 发送回复时，沿用会话原来的模型和服务配置。

## 头像和资源

插件使用 assets/icon.png，macOS 应用使用 assets/DockIcon.icns。原创图标的彩色与单色矢量源文件在 artwork/。「卡扣」用米白底、墨黑轮廓和朱红圆点表示面板与侧栏的连接。

插件 API 的会话摘要不提供头像。原生程序只读本机 ~/Library/Application Support/Kettu/bots/ 子目录里的 bot.json，用 mainSessionId 及 chats[].sessionId 匹配 Kettu 已返回的 Bot 会话。匹配后使用对应的折纸预设、字母或本机 avatar.png、avatar.jpg、avatar.webp。不会上传头像。打开「＋」或每分钟同步时刷新。未匹配的 Bot 回退到首字，普通会话优先使用 Kettu 智能体标志（来源 de26a8ed，见 reference-notices/Kettu-AgentMarks-LICENSES.txt）。折纸头像为静态图，工作状态另用角标表达。

仅供本机非商业使用。贴边触发、弹簧、轮廓和几何曲线参考 OpenBot 2211655，见 reference-notices/OpenBot-LICENSE 和 OpenBot-NOTICE。折纸图形及颜色来自 Kettu 3299733，Copyright (C) 2026 Amigoer，见 reference-notices/Kettu-LICENSE 和 Kettu-LICENSE-EXCEPTION。assets 只包含预设资源和颜色，不包含用户配置和自定义头像。

构建直接使用已生成的 assets。若要从 Kettu 源码重新生成预设，使用 Node 24、Python 3.10+、Playwright 和 Chromium，设置 KETTU_SRC 为源码路径后运行 python3 tools/icons.py。可用 CHROME 指定浏览器可执行文件。用 `sh test/native.sh --offline` 离线检查动画曲线、面板轮廓、会话分组、通知布局及头像匹配。
