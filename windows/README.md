# Agent Dock for Windows

C# / .NET 8 WPF companion app matching [docs/protocol.md](../docs/protocol.md) and macOS `native/*.swift` feature parity.

## Implemented Features

- **Stdio NDJSON transport** (`Protocol/StdioClient.cs`, `Protocol/Messages.cs`): UTF-8 no-BOM, LF-delimited, 1 MB guard, zero logs on `stdout`, immediate clean exit on `stdin` EOF.
- **Full protocol & state machine** (`Core/DockState.cs`, `Core/RecentPages.cs`): `boot`, `hello`, `prefs`, `history` (`quick: true` 2-stage preview + `before` pagination + `token` guard), `prefetch`, `unwatch`, `send` (`<= 100,000` chars, blocked while waiting), `answer` (`allow_once` / `deny`), `close`, and all 17 inbound events; 12-session / 10-turn / 3-minute in-memory preview cache cleared on close.
- **Bot avatars, agent marks, grouping & rail** (`Core/BotIconStore.cs`, `Core/Grouping.cs`, `UI/AvatarFactory.cs`, `MainWindow.xaml.cs`): read-only `%APPDATA%\Kettu\bots\<id>\bot.json` + `avatar.{png,jpg,webp}` + embedded origami presets & `marks/*-{dark,light}.png`; 9-dot animated `ActivityIndicator` (including `backgroundWork`); drag-to-reorder; right-click menu; adaptive height with fade-masked hidden-scrollbar scroll; `+` picker with search, `最近` / `按项目` (following `projectOrder`) / `按状态` grouping.
- **Chat preview, live stream, tool runs & question outline** (`Core/ReplyParser.cs`, `Core/OutlineScale.cs`, `UI/ReplyRenderer.cs`, `PanelWindow.xaml.cs`): Markdown headings/bold/italic/code/safe `http(s)` links + `ui` table/link cards; collapsible `ToolRun` (up to 24 steps, 360-char tail output, below reply while running and above when finished); left short-line question outline with hover list & jump highlight; reply composer preserving drafts per session.
- **Approvals, read-only `threads.db` question preview & alerts** (`Core/PendingStore.cs`, `Core/NoticeLayout.cs`, `NoticeWindow.xaml.cs`): focus-safe `approval` auto-open queue (`WS_EX_NOACTIVATE`), inline/floating `request` permission actions matched strictly by `request.id`, strict `Mode=ReadOnly` `%APPDATA%\Kettu\state\threads.db` inspection (`KTGZ:` gzip supported, 96-row / 512 KB cap) with `kettu://session/<id>` jump (no UI Automation), and toggleable completion toasts.
- **Auto-hide edge strip, mixed-DPI & themes** (`Core/EdgeController.cs`, `Core/Motion.cs`, `Platform/Win32.cs`, `Platform/ThemeHelper.cs`): `PerMonitorV2` + `GetDpiForMonitor` monitor layout by `DeviceName`, 0.9s leave delay edge strip (`显示小条` / `保持展开`), bidirectional Kettu `config` / `prefs` sync, `dark` / `light` / `system` (`AppsUseLightTheme`) theme sync, respecting `SystemParameters.ClientAreaAnimation`.

## Build, Test & Publish (Windows, .NET 8 SDK)

```powershell
dotnet test windows.Tests/AgentDock.Tests.csproj -c Release
dotnet publish windows/AgentDock.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o windows/out
```
