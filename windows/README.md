# Agent Dock for Windows (Skeleton)

This folder is the C# / WPF (.NET 8) companion app skeleton matching [docs/protocol.md](../docs/protocol.md).

## Current Status

- Implemented:
  - UTF-8 NDJSON stdio transport (`Protocol/StdioClient.cs`, `Protocol/Messages.cs`) with 1 MB guard and clean exit on stdin EOF.
  - Win32 dock window styles (`WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`), monitor enumeration by device name, and `PerMonitorV2` DPI manifest (`Platform/Win32.cs`, `app.manifest`).
  - Theme syncing (`dark` / `light` / `system`) with `AppsUseLightTheme` registry fallback (`Platform/ThemeHelper.cs`).
  - `%APPDATA%\Kettu\` read-only path constants, `%LOCALAPPDATA%\AgentDock\prefs.json` storage, and `kettu://session/<id>` deep-link helper (`Platform/Paths.cs`).
  - Minimal edge-dock shell window wired to `boot` / `start` / `show` / `config` / `colorMode` / `list` / `close`.
- Pending (next phase on Windows host):
  - Bot avatar rail & picker (`最近` / `按项目` / `按状态`) reading `bots/<id>/bot.json` and `avatar.{png,jpg,webp}`.
  - Chat preview, streaming `live` updates, Markdown rendering, collapsible tool steps, and reply composer.
  - Inline permission approval actions (`allow_once` / `deny`) and read-only `threads.db` question-card preview.
  - Tucked thin-strip hover animation and smooth geometry transitions.

## Build (Windows, .NET 8 SDK)

```powershell
dotnet build windows/AgentDock.csproj -c Release
dotnet publish windows/AgentDock.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o windows/out
```
