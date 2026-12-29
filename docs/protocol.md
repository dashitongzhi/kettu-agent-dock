# Agent Dock Stdio Protocol (v1)

The cross-platform plugin script (`sh.kettu/main.js`) communicates with each platform's native companion binary (`KettuDock.app` on macOS, `AgentDock.exe` on Windows) over **stdin / stdout** using UTF-8, **newline-delimited JSON (NDJSON)**.

## Transport Rules

- One JSON object per line, terminated by `\n` (LF).
- Maximum message size: **1 MB** in either direction. Longer lines are dropped by Kettu.
- **Never** write logs or diagnostics to `stdout`; use `stderr` exclusively.
- When `stdin` reaches EOF, the native binary must exit promptly (do not linger as an orphan process).
- The native binary has **no** Kettu API token and makes **no** network requests. All Kettu interactions go through `sh.kettu/main.js`.
- On exit with code `0` while Kettu expects it running, Kettu treats it as an unexpected stop and may restart it; send `{ "type": "close" }` first when the user explicitly closes the dock.

---

## Native → Host (`stdout`)

### `boot`
Sent immediately after launch once the native stdio loop is ready.
```json
{ "type": "boot" }
```
Host checks persisted `dockClosed`: if `true`, calls `native.stop()`; otherwise sends `start` (and pending `config` if `dockPrefsDirty` was set while closed).

### `hello`
Requests a full session list sync and supplies currently pinned session IDs (up to 25).
```json
{ "type": "hello", "pins": ["session-id-1", "session-id-2"] }
```

### `prefs`
Reports current local dock preferences to keep the Kettu sidebar settings page (`view: "settings"`) synchronized. Ignored if `dockPrefsDirty` is `true` on the host.
```json
{
  "type": "prefs",
  "left": false,
  "auto": true,
  "quiet": false,
  "display": "",
  "screens": ["Built-in Retina Display"],
  "grouping": "最近",
  "pinnedCount": 3,
  "version": "0.8.11"
}
```
- `grouping`: one of `"最近"`, `"按项目"`, `"按状态"`.
- `display`: empty string `""` for default display, or a screen name/ID present in `screens`.
- `screens`: deduplicated list, up to 12 entries (each max 120 chars).
- `pinnedCount`: clamped integer `0..25`.

### `history`
Loads the latest turns or an older page of turns for a session.
```json
{ "type": "history", "id": "session-id", "token": 12, "quick": true }
```
Older page request:
```json
{ "type": "history", "id": "session-id", "before": 42, "token": 13 }
```
- When `before` is omitted, the host starts watching this session for `live` updates (`watch = { id, token }`).
- When `quick: true` and `before` is omitted, the host emits a lightweight preview (`preview: true`, latest 2 turns, `toolOutput: 1000`) before the full 10-turn page (`toolOutput: 8000`).
- `token` is echoed back so rapid A/B/A switches can discard stale responses.

### `prefetch`
Lightweight hover prefetch (2 turns, `toolOutput: 1000`). Does not alter `watch`.
```json
{ "type": "prefetch", "id": "session-id", "updated": 1735470000000 }
```

### `unwatch`
Stops live streaming (`session.output` / `session.activityChanged` refreshes) when switching to the picker or closing the panel.
```json
{ "type": "unwatch" }
```

### `send`
Sends a user reply to a session. Max `100000` characters.
```json
{ "type": "send", "id": "session-id", "text": "Reply text" }
```
The host rejects `send` if the target session currently has `attention === "permission"`.

### `answer`
Submits a one-time decision for a forwarded permission request from the `dock` notification channel.
```json
{ "type": "answer", "id": "request-id", "decision": "allow_once" }
```
- `decision`: `"allow_once"` or `"deny"`.
- Requests expire on the host after 1 hour (`3600000` ms).

### `close`
User explicitly chose **完全关闭侧栏 / Quit Dock**. Persists `dockClosed = true` and stops the helper.
```json
{ "type": "close" }
```

---

## Host → Native (`stdin`)

### `start` / `show`
Sent on boot (when not closed) or when the user invokes **Show Agent Dock** / sidebar button.
```json
{ "type": "start", "colorMode": "dark" }
{ "type": "show", "colorMode": "light" }
```
`colorMode` (`"dark"`, `"light"`, or `"system"`) is omitted if unavailable.

### `colorMode`
Live theme update when Kettu's appearance setting changes.
```json
{ "type": "colorMode", "colorMode": "dark" }
```

### `config`
Pushed from the Kettu sidebar settings page (`view.action: "save"`), or flushed on next launch if saved while closed.
```json
{
  "type": "config",
  "left": false,
  "auto": true,
  "quiet": false,
  "grouping": "按项目",
  "display": ""
}
```

### `list`
Full session snapshot responding to `hello`.
```json
{
  "type": "list",
  "projectOrder": ["p:proj-key-1", "none", "p:proj-key-2"],
  "rows": [ { "id": "...", "title": "...", "...": "..." } ],
  "locale": "zh-CN",
  "colorMode": "dark"
}
```

### `projects`
Updated sidebar project order after `workspace.changed`.
```json
{ "type": "projects", "projectOrder": ["p:proj-key-1", "none"] }
```

### Session Row Object (`row`)
Used in `list.rows`, `update`, `remove`, `finished`, and `approval`:
```json
{
  "id": "session-id",
  "title": "Display title (max 200)",
  "bot": true,
  "project": "Project name or 无项目 (max 100)",
  "projectKey": "project-key-or-null",
  "agent": "agent-brand (suffix after ~ stripped, max 80)",
  "state": "ready",
  "doing": "Optional activity summary",
  "waitingCount": 0,
  "backgroundWork": false,
  "updated": 1735470000000,
  "attention": "none"
}
```
- `attention`: `"permission"` when `waitingCount > 0` or `state === "awaiting_permission"`, otherwise Kettu's `session.attention` or `"none"`.

### `update` / `remove` / `finished` / `approval`
```json
{ "type": "update", "row": { "...": "..." } }
{ "type": "remove", "row": { "...": "..." } }
{ "type": "finished", "row": { "...": "..." } }
{ "type": "approval", "row": { "...": "..." } }
```
- Only `approval` (from `session.needsUser` with `reason === "permission"`) should auto-open a session chat window — **never** infer a session ID from `request.title`.
- Auto-opening must **not** steal keyboard focus.

### `request` / `answered`
Forwarded permission notification from channel `dock`:
```json
{
  "type": "request",
  "id": "request-id",
  "title": "Permission title",
  "tool": "run_command",
  "command": "optional command",
  "paths": ["optional/path"]
}
{ "type": "answered", "id": "request-id" }
```

### `history` / `prefetch` / `live`
Turn list payload (truncated to keep frames under 1 MB):
```json
{
  "type": "history",
  "id": "session-id",
  "token": 12,
  "preview": true,
  "before": 42,
  "first": 33,
  "moreBefore": true,
  "turns": [
    {
      "number": 33,
      "user": "Cleaned prompt (max 3500 chars)",
      "assistant": "Cleaned reply (max 7500 chars, tail-truncated with …\\n)",
      "steps": [
        {
          "id": "tool-id",
          "kind": "command",
          "status": "completed",
          "title": "First line (max 100 chars)",
          "output": "Tail excerpt (max 360 chars)"
        }
      ],
      "omitted": 0
    }
  ]
}
```
- `turns` contains up to 10 turns (`preview: true` and `prefetch` contain up to 2).
- `steps` contains up to the latest 24 non-`think` tool calls.
- `live` uses the same turn shape without `before`/`first`/`moreBefore`, updating only the watched session.

### `sent`
Confirmation after `send` succeeds.
```json
{ "type": "sent", "id": "session-id", "queued": false }
```

### `error`
Error response for an operation (`history`, `send`, `answer`, `prefetch`, etc.).
```json
{
  "type": "error",
  "operation": "send",
  "token": 12,
  "before": 42,
  "id": "session-id",
  "detail": "Error text (max 240 chars)"
}
```

---

## Platform-Specific Local Files (Read-Only)

These are **not** sent over stdio; each native helper reads them read-only when present:

| Purpose | macOS | Windows (verified on host) |
| --- | --- | --- |
| Kettu data root | `~/Library/Application Support/Kettu/` | `%APPDATA%\Kettu\` |
| Bot metadata & avatars | `<root>/bots/<id>/bot.json`, `avatar.{png,jpg,webp}` | Same relative structure (`%APPDATA%\Kettu\bots\<id>\` when bots exist; `state\bots.db` also present) |
| Pending card inspection | `<root>/state/threads.db` (SQLite, read-only) | `%APPDATA%\Kettu\state\threads.db` (SQLite `Mode=ReadOnly`; same `entries` schema with `json` / `KTGZ:` payloads) |
| Preset colors & artwork | `KettuDock.app/Contents/Resources/` | Embedded in `AgentDock.exe` (`colors.json` + origami presets + `marks/*.png`, single-file safe) |
| Dock preferences | `NSUserDefaults` (`local.kettu.edge-dock`) | `%LOCALAPPDATA%\AgentDock\prefs.json` |
| Deep link to Kettu | `kettu://session/<id>` via `NSWorkspace` | `kettu://session/<id>` via `HKCU\Software\Classes\kettu\shell\open\command` |
| Theme fallback | `NSApp.effectiveAppearance` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme` |

### Windows Behavioral Notes

- Use `PerMonitorV2` DPI awareness and persist display choice by monitor device name/ID rather than transient index.
- Apply `WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE` so auto-opened alerts never steal focus and the dock stays out of Alt-Tab.
- Prefer read-only preview + `kettu://session/<id>` jump for question cards rather than UI Automation clicking.
