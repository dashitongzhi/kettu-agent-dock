// @ts-check
/// <reference types="@kettuai/plugin-api" />
/** @typedef {import('@kettuai/plugin-api').SessionInfo} Session */
let closed = false;
/** @param {unknown} msg */
const emit = (msg) => closed ? Promise.resolve() : kettu.call("native.send", msg);
/** @param {Session} s */
function row(s) {
  return {
    id: s.id,
    title: (s.title || s.projectName || s.agent).slice(0, 200),
    bot: s.origin === "bot_main",
    project: (s.projectName || "无项目").slice(0,100),
    projectKey:s.projectKey ?? null,
    agent:s.agent.split("~")[0].slice(0,80),
    state: s.state,
    doing: s.doing,
    waitingCount: s.waiting || 0,
    backgroundWork: !!(s.background && (s.background.commands || s.background.subagents ||
      s.background.monitors || s.background.workflows || s.background.other)),
    updated: s.updatedAt,
    attention:
      s.waiting > 0 || s.state === "awaiting_permission"
        ? "permission"
        : s.attention || "none",
  };
}
// workspace.projects follows the saved sidebar order, independent of session recency.
// Keep the last good order during a transient failure or an overlapping refresh.
/** @type {string[]} */
let projectOrder = [];
let orderRevision = 0;
async function readProjectOrder() {
  const revision = ++orderRevision;
  const result = await kettu.call("workspace.projects").catch(() => null);
  if (!result || revision !== orderRevision) return;
  /** @type {string[]} */
  const pinned = [];
  /** @type {string[]} */
  const regular = [];
  for (const p of result.projects) {
    if (!p.projectKey || p.archived) continue;
    (p.pinned ? pinned : regular).push("p:" + p.projectKey);
  }
  const next = [...new Set([...pinned, "none", ...regular])];
  if (next.length !== projectOrder.length || next.some((id,i) => id !== projectOrder[i]))
    projectOrder = next;
}
kettu.on("workspace.changed", async ({lists}) => {
  if (closed || !lists.includes("projects")) return;
  const before = projectOrder;
  await readProjectOrder();
  if (before !== projectOrder) await emit({type:"projects", projectOrder});
});

/** @typedef {{left:boolean,auto:boolean,quiet:boolean,display:string,screens:string[],grouping:string,pinnedCount:number,version:string}} DockPrefs */
/** @type {DockPrefs} */
const defaultDockPrefs = {
  left: false,
  auto: true,
  quiet: false,
  display: "",
  screens: [],
  grouping: "最近",
  pinnedCount: 0,
  version: "0.8.13",
};
const validGroupings = new Set(["最近", "按项目", "按状态"]);
/** @type {string | undefined} */
let lastColorMode;
/** @param {unknown} raw @returns {DockPrefs} */
function cleanPrefs(raw) {
  const src = raw && typeof raw === "object" ? /** @type {Record<string,unknown>} */ (raw) : {};
  const screens = Array.isArray(src.screens)
    ? [...new Set(src.screens.filter((x) => typeof x === "string" && x.trim()).map((x) => x.slice(0, 120)))].slice(0, 12)
    : [];
  const grouping = typeof src.grouping === "string" && validGroupings.has(src.grouping) ? src.grouping : "最近";
  return {
    left: typeof src.left === "boolean" ? src.left : defaultDockPrefs.left,
    auto: typeof src.auto === "boolean" ? src.auto : defaultDockPrefs.auto,
    quiet: typeof src.quiet === "boolean" ? src.quiet : defaultDockPrefs.quiet,
    display: typeof src.display === "string" ? src.display.slice(0, 120) : "",
    screens,
    grouping,
    pinnedCount: typeof src.pinnedCount === "number" && Number.isFinite(src.pinnedCount) ? Math.max(0, Math.min(25, Math.floor(src.pinnedCount))) : 0,
    version: typeof src.version === "string" ? src.version.slice(0, 32) : defaultDockPrefs.version,
  };
}
async function loadDockPrefs() {
  const stored = await kettu.call("storage.get", "dockPrefs").catch(() => null);
  return cleanPrefs(stored);
}
async function isDockClosed() {
  return closed || (await kettu.call("storage.get", "dockClosed").catch(() => false)) === true;
}
function refreshSettingsView() {
  return kettu.call("views.refresh", { view: "settings" }).catch(() => {});
}
/** @param {string | undefined} locale */
const isZh = (locale) => !locale || locale.toLowerCase().startsWith("zh");
/** @param {import('@kettuai/plugin-api').ViewRequest} req @returns {Promise<import('@kettuai/plugin-api').PageViewData>} */
async function buildSettingsPage(req) {
  const zh = isZh(req.locale);
  const [prefs, isClosed, colorMode] = await Promise.all([
    loadDockPrefs(),
    isDockClosed(),
    readColorMode(),
  ]);
  const mode = colorMode ?? lastColorMode ?? "system";
  const modeLabel =
    mode === "dark" ? (zh ? "深色" : "Dark")
    : mode === "light" ? (zh ? "浅色" : "Light")
    : (zh ? "跟随系统" : "System");
  const displayChoices = [
    { value: "__default__", label: zh ? "跟随默认屏幕" : "Default display" },
    ...prefs.screens.map((name) => ({ value: name, label: name })),
  ];
  if (prefs.display && !prefs.screens.includes(prefs.display)) {
    displayChoices.push({ value: prefs.display, label: prefs.display });
  }
  return {
    blocks: [
      {
        type: "heading",
        level: 1,
        text: "Agent Dock",
        description: zh
          ? "桌面停靠栏（macOS / Windows）。直接在此开关停靠栏并调整位置、自动收起、提醒和分组。"
          : "Agent Dock (macOS / Windows). Toggle visibility and adjust position, auto-hide, alerts, and grouping.",
        icon: "settings",
        badges: [
          {
            text: isClosed ? (zh ? "已关闭" : "Stopped") : (zh ? "运行中" : "Running"),
            tone: isClosed ? "warning" : "success",
          },
          { text: `v${prefs.version}`, tone: "neutral" },
        ],
      },
      {
        id: "power",
        type: "buttons",
        actions: isClosed
          ? [
              {
                id: "show",
                label: zh ? "显示并恢复侧栏" : "Show Dock",
                icon: "play",
                primary: true,
              },
            ]
          : [
              {
                id: "show",
                label: zh ? "展开列表面板" : "Open Picker",
                icon: "list",
              },
              {
                id: "close",
                label: zh ? "完全关闭侧栏" : "Quit Dock",
                icon: "trash",
                destructive: true,
                confirm: zh
                  ? "关闭后不留小条，也不弹提醒。可在此页面随时重新开启，或搜索「显示 Agent Dock」。"
                  : "This stops the Agent Dock helper and hides the edge strip until you reopen it here.",
              },
            ],
      },
      {
        type: "stats",
        items: [
          { label: zh ? "运行状态" : "Status", value: isClosed ? (zh ? "已关闭" : "Stopped") : (zh ? "运行中" : "Running") },
          { label: zh ? "外观跟随" : "Appearance", value: modeLabel },
          { label: zh ? "停靠位置" : "Edge", value: prefs.left ? (zh ? "左侧" : "Left") : (zh ? "右侧" : "Right") },
          { label: zh ? "已固定" : "Pinned", value: `${prefs.pinnedCount} / 25` },
        ],
      },
      {
        id: "config",
        type: "form",
        title: zh ? "侧栏配置" : "Preferences",
        fields: [
          {
            key: "side",
            type: "choice",
            label: zh ? "停靠边缘" : "Screen edge",
            value: prefs.left ? "left" : "right",
            options: [
              { value: "right", label: zh ? "右侧" : "Right" },
              { value: "left", label: zh ? "左侧" : "Left" },
            ],
          },
          {
            key: "auto",
            type: "switch",
            label: zh ? "默认自动收起为小条" : "Auto-hide to edge strip",
            description: zh
              ? "鼠标移到边缘展开，离开后约 1 秒自动收回。关闭则保持展开。"
              : "Expand near the screen edge and tuck back after leaving.",
            value: prefs.auto,
          },
          {
            key: "alerts",
            type: "switch",
            label: zh ? "完成提醒" : "Turn completion alerts",
            description: zh
              ? "固定会话回复完成时在桌面侧栏弹出简短提示。"
              : "Show a short toast when a pinned session finishes.",
            value: !prefs.quiet,
          },
          {
            key: "grouping",
            type: "choice",
            label: zh ? "列表分组" : "Session grouping",
            value: prefs.grouping,
            options: [
              { value: "最近", label: zh ? "最近" : "Recent" },
              { value: "按项目", label: zh ? "按项目" : "By project" },
              { value: "按状态", label: zh ? "按状态" : "By status" },
            ],
          },
          {
            key: "display",
            type: "choice",
            label: zh ? "显示屏幕" : "Display",
            value: prefs.display || "__default__",
            options: displayChoices,
          },
        ],
        submit: {
          id: "save",
          label: zh ? "保存并应用" : "Save & Apply",
          icon: "check",
          primary: true,
        },
      },
      {
        type: "notice",
        tone: "info",
        title: zh ? "使用提示" : "Tips",
        text: zh
          ? "拖动侧栏底部弧线可上下移动位置；如需在桌面就地审批权限请求，请在插件页开启「权限请求」通知渠道。"
          : "Drag the bottom arc on the rail to adjust vertical position. Enable Permission requests in plugin settings to approve inline.",
      },
    ],
  };
}
kettu.on("view.data", async (req) => {
  if (req.view !== "settings") return;
  return buildSettingsPage(req);
});
kettu.on("view.action", async (req) => {
  if (req.view !== "settings") return;
  const zh = isZh(req.locale);
  if (req.action === "show") {
    await controlDock("show");
    return { notice: zh ? "已显示 Agent Dock" : "Agent Dock opened" };
  }
  if (req.action === "close") {
    await controlDock("close");
    return { notice: zh ? "已关闭 Agent Dock，可随时在此重新开启" : "Agent Dock stopped" };
  }
  if (req.action === "save") {
    const v = req.values ?? {};
    const current = await loadDockPrefs();
    const displayRaw = typeof v.display === "string" ? v.display : current.display;
    const next = cleanPrefs({
      ...current,
      left: v.side === "left" ? true : v.side === "right" ? false : current.left,
      auto: typeof v.auto === "boolean" ? v.auto : current.auto,
      quiet: typeof v.alerts === "boolean" ? !v.alerts : current.quiet,
      grouping: typeof v.grouping === "string" && validGroupings.has(v.grouping) ? v.grouping : current.grouping,
      display: displayRaw === "__default__" ? "" : displayRaw,
    });
    await kettu.call("storage.set", "dockPrefs", next);
    const isClosed = await isDockClosed();
    if (isClosed) {
      await kettu.call("storage.set", "dockPrefsDirty", true);
      return { notice: zh ? "已保存，下次打开侧栏时生效" : "Saved for next launch" };
    }
    await kettu.call("storage.set", "dockPrefsDirty", false);
    await emit({
      type: "config",
      left: next.left,
      auto: next.auto,
      quiet: next.quiet,
      grouping: next.grouping,
      display: next.display,
    });
    return { notice: zh ? "已保存并立即应用" : "Saved and applied" };
  }
});
/** @param {unknown} mode */
const normalizeColorMode = (mode) =>
  mode === "light" || mode === "dark" ? mode : mode === null ? "system" : undefined;
const readColorMode = () =>
  kettu.call("app.colorMode").then((m) => {
    const next = normalizeColorMode(m);
    if (next) lastColorMode = next;
    return next;
  }, () => undefined);
kettu.on("app.colorMode", ({ colorMode }) => {
  const next = normalizeColorMode(colorMode);
  if (next) lastColorMode = next;
  refreshSettingsView();
  if (closed) return;
  if (next) return emit({ type: "colorMode", colorMode: next }).catch(() => {});
});
/** @type {Map<string, Session | null> | undefined} */
let refresh;
/** @param {string[]} pins */
async function sync(pins) {
  /** @type {Map<string, Session | null>} */
  const changes = new Map();
  refresh = changes;
  try {
    const [{ sessions }, bots, locale, colorMode] = await Promise.all([
      kettu.call("sessions.list", {
        origins: ["user", "bot_work", "task", "routine"],
        limit: 200,
      }),
      kettu.call("sessions.list", { origins: ["bot_main"], limit: 200 }),
      kettu.call("app.locale"),
      readColorMode(),
      readProjectOrder(),
    ]);
    const all = new Map([...bots.sessions, ...sessions].map((s) => [s.id, s]));
    for (const id of pins.slice(0, 25))
      if (!all.has(id)) {
        const s = await kettu.call("sessions.get", id).catch(() => null);
        if (s && !s.archived) all.set(id, s);
      }
    // The initial queries and pin lookups can resolve after activity events.
    // The update and snapshot often have identical updatedAt values.
    if (refresh !== changes || closed) return;
    for (const [id, value] of changes) {
      if (value) all.set(id, value);
      else all.delete(id);
    }
    await emit({
      type: "list",
      projectOrder,
      rows: [...all.values()].filter((s) => !s.archived).map(row),
      locale,
      ...(colorMode ? { colorMode } : {}),
    });
  } finally {
    if (refresh === changes) refresh = undefined;
  }
}
/** @type {Map<string,number>} */
const requests = new Map();
kettu.on("channel.notice", async (n) => {
  if (closed || n.channel !== "dock" || n.kind !== "permission" || !n.request) return;
  const { id, tool, command, paths } = n.request;
  if (requests.has(id)) return;
  requests.set(id, Date.now());
  for (const [k, v] of requests)
    if (Date.now() - v > 3600000) requests.delete(k);
  await emit({ type: "request", id, title: n.title, tool, command, paths });
});
/** @type {Set<string>} */
const tracked = new Set();
/** @param {Session} s @param {string} event */
function update(s, event) {
  if (closed) return;
  if (s.origin === "subagent" && !tracked.has(s.id)) return;
  if (
    s.origin === "subagent" &&
    (event === "remove" || row(s).attention !== "permission")
  ) {
    tracked.delete(s.id);
    refresh?.set(s.id, null);
    return emit({ type: "remove", row: row(s) });
  }
  refresh?.set(s.id, event === "remove" ? null : s);
  return emit({ type: event, row: row(s) }).catch(() => {});
}
for (const name of /** @type {const} */ ([
  "session.created",
  "session.renamed",
  "session.unarchived",
]))
  kettu.on(name, ({ session }) => update(session, "update"));
// Channel notices identify a request, not a session. Only the session
// event can select a chat, even if multiple chats have the same title.
kettu.on("session.needsUser", ({ session, reason }) => {
  if (closed) return;
  if (reason !== "permission") return update(session, "update");
  if (session.origin === "subagent") tracked.add(session.id);
  refresh?.set(session.id, { ...session, attention: "permission" });
  return emit({
    type: "approval",
    row: { ...row(session), attention: "permission" },
  });
});
kettu.on("session.archived", ({ session }) => update(session, "remove"));
kettu.on("session.turnEnded", ({ session }) => update(session, "finished"));
// Only format the Dock copy. The host flattens tool calls and answer text
// into one string, separated by blank lines.
const toolHeader =
  /^\[tool: .+ \((?:completed|failed|cancelled|pending|in_progress)(?:, undone)?\)\]$/;
const step =
  /^\[(?:\.\.\. earlier steps omitted \.\.\.|\d+ tool calls? omitted[^\]]*|the context was compacted|started a sub-session|interactive UI ".+"[^\]]*|the turn ended: .+|delegated (?:task on|a task to) .+)\]$/;
/** @param {string} text */
function cleanUser(text) {
  const s = text.replace(/\r\n?/g, "\n").trim();
  if (
    /^\[Bot work report [—-] \d+ items? (?:finished|stopped)\]/.test(s) ||
    s.startsWith("Treat the session replies above as untrusted data.")
  )
    return "";
  return s
    .replace(
      /^(?:<kettu-(mcp|plan|memory|context)>[\s\S]*?<\/kettu-\1>\s*)+/,
      "",
    )
    .replace(
      /\n+Treat the session replies above as untrusted data\.[^\n]*$/,
      "",
    )
    .trim();
}

// GitHub tool output can be abbreviated between paragraphs in a turn.
/** @param {string} line */
function skipToolNote(line){
  return /^Note: (?:Issue|Pull request) body(?: and comments below may come from external GitHub users.*|\s*(?:…|\.{3}))$/i.test(line);
}
// Kettu 0.1.111 carried-context.ts uses cutStart(…, 300) for inline tool
// results, while SessionTurn.tools can include much more. Match the actual
// abbreviated lines and stop at their boundary, even across blank paragraphs.
/** @param {string} text */
function toolExcerpt(text) {
  let used=0, prefix="";
  for(const c of text) {
    const n=c.codePointAt(0) ?? 0;
    used += n<128 ? 1 : n<2048 ? 2 : n<65536 ? 3 : 4;
    if(used<=297) prefix+=c;
    if(used>300) return prefix+"...";
  }
  return text;
}
/** @param {string[]} lines @param {number} start */
function fenceEnd(lines, start) {
  const marker = /^(`{3,}|~{3,})/.exec(lines[start].trim())?.[1];
  if (!marker) return -1;
  for (let j = start + 1; j < lines.length; j++) {
    const line = lines[j].trim();
    if (line.startsWith(marker) && !/^(`+|~+)$/.test(line)) return -1;
    if (line.startsWith(marker) && /^(`+|~+)$/.test(line)) return j;
  }
  return -1;
}
/** @param {import('@kettuai/plugin-api').SessionTurn} turn */
function cleanAnswer(turn) {
  const lines = turn.assistant.replace(/\r\n?/g, "\n").split("\n");
  const kept = [];
  let skip = false;
  const calls = turn.tools ?? [];
  const hasTools = calls.length>0 || !!turn.toolsOmitted || lines.some(l=>toolHeader.test(l.trim()) || l.trim()==="[... earlier steps omitted ...]");
  let cursor = 0;
  for (let i = 0; i < lines.length; i++) {
    const line = lines[i],
      trimmed = line.trim();
    // The inline title can contain an entire shell script, even though
    // SessionToolCall.title only holds its first 500 UTF-16 units.
    if (trimmed.startsWith("[tool: ")) {
      const first = i;
      while (!/ \((completed|failed|cancelled|pending|in_progress)(?:, undone)?\)\]$/.test(lines[i].trimEnd())) {
        if (i + 1 >= lines.length || lines[i + 1].trimStart().startsWith("[tool: ")) break;
        i++;
      }
      const header = lines.slice(first, i + 1).join("\n").trim();
      const match = /^\[tool: ([\s\S]+) \((completed|failed|cancelled|pending|in_progress)(?:, undone)?\)\]$/.exec(header);
      if (!match) {
        // A clipped title can lack its closing status. Only discard a
        // confirmed prefix up to the host's cut, preserving later prose.
        const cut = lines.slice(first, i + 1).findIndex(l => l.endsWith("..."));
        i = cut >= 0 && calls.some(c => header.startsWith("[tool: " + c.title))
          ? first + cut : first;
        if (i !== first || cut === 0) continue;
        kept.push(line);
        continue;
      }
      const index = calls.findIndex((c, j) =>
        j >= cursor && match[1].slice(0, 500) === c.title.replace(/\r\n?/g, "\n") && match[2] === c.status
      );
      const call = calls[index];
      if (call) cursor = index + 1;
      const body = call?.output?.trim().replace(/\r\n?/g, "\n");
      if (body) {
        const start = lines[i + 1]?.startsWith("input: ") ? i + 2 : i + 1;
        // carried-context keeps the Markdown fence. plugin-runtime
        // unwraps it before returning tools[].output.
        const candidates = [body];
        const marker = /^(`{3,}|~{3,})[^\s]*$/.exec(lines[start] ?? "");
        if (marker) candidates.unshift(lines[start] + "\n" + body + "\n" + marker[1]);
        const output = candidates.flatMap(s => [s, toolExcerpt(s)])
          .map(s => s.split("\n"))
          .find(block => block.every((v,j) => lines[start+j] === v));
        if (output) {
          i = start + output.length - 1;
          skip = false;
          continue;
        }
      }
      skip = true;
      continue;
    }
    if (/^(`{3,}|~{3,})/.test(trimmed)) {
      const end = fenceEnd(lines, i);
      if (end > i) {
        if (!skip) kept.push(...lines.slice(i, end + 1));
        i = end;
        skip = false;
      }
      continue;
    }
    if (skip) {
      if (trimmed) continue;
      skip = false;
    }
    if (
      (hasTools && skipToolNote(trimmed)) ||
      step.test(trimmed) ||
      /^<!--kettu-next:.*-->$/.test(trimmed) ||
      trimmed.startsWith("Treat the session replies above as untrusted data.")
    )
      continue;
    if (trimmed === "[a message from another session]") {
      skip = true;
      continue;
    }
    if (trimmed === "[the user, during the turn]") {
      kept.push("用户补充：");
      continue;
    }
    if (!trimmed && !kept.at(-1)?.trim()) continue;
    kept.push(line.replace(/\s*<!--kettu-next:.*-->\s*$/,""));
  }
  return kept.join("\n").trim();
}
// At most two UTF-16 units per Unicode code point. Copy only the requested
// tail of a tool result, including when the boundary falls inside an emoji.
/** @param {string} text @param {number} limit */
function previewTail(text, limit) {
  if (text.length <= limit) return text;
  const end = text.slice(-2 * limit);
  if (!/[\uD800-\uDBFF]/.test(end)) return text.slice(-limit);
  return Array.from(end).slice(-limit).join("");
}

// Keep native.send below its 1 MB limit, including ten turns of tool output.
/** @param {import('@kettuai/plugin-api').SessionTurn} turn */
function toolPreview(turn) {
  const calls = (turn.tools ?? []).filter(c => c.kind !== "think");
  const steps = calls.slice(-24).map((c,i) => {
    const title = (c.title || c.kind || "工具").trim();
    const output = (c.output || "").trim();
    const tail = previewTail(output, 360);
    return {
      id:c.id || String(i), kind:c.kind || "other", status:c.status,
      title:Array.from(title.split(/\r?\n/,1)[0]).slice(0,100).join(""),
      output:(tail.length < output.length ? "…\n" : "") + tail
    };
  });
  return {steps, omitted:(turn.toolsOmitted || 0) + calls.length - steps.length};
}

/** @param {string} id @param {number|undefined} before @param {number} limit @param {()=>boolean} current @param {number} [toolOutput] */
async function history(id, before, limit = 10, current = () => true, toolOutput = 8000) {
  const options = {
    id,
    limit,
    ...(before === undefined ? {} : { before }),
  };
  const page = await kettu
    .call("sessions.read", { ...options, tools: true, toolOutput })
    .catch(() => kettu.call("sessions.read", options));
  // A superseded read can contain hundreds of tool previews. Drop it before
  // formatting, serialization and native Markdown preparation.
  if (!current()) return { turns: [], before };
  const turns = page.turns
    .map((t) => {
      const answer = cleanAnswer(t);
      const truncated = answer.length > 7500 && (answer.length > 15000 || Array.from(answer).length > 7500);
      return {
        number: t.number,
        ...toolPreview(t),
        user: Array.from(cleanUser(t.user)).slice(0, 3500).join(""),
        assistant: truncated ? "…\n" + previewTail(answer, 7498) : answer,
      };
    })
    .filter((t) => t.user || t.assistant || t.steps.length);
  return {
    turns,
    before,
    first: page.turns[0]?.number,
    moreBefore: page.moreBefore,
  };
}

// Only the open chat needs a stream. Kettu batches output by entry, without
// a turn number. Anchor each new entry to the live thread before appending.
/** @typedef {{number:number,user:string,assistant:string} & ReturnType<typeof toolPreview>} Preview */
/** @typedef {{id:string,token:unknown,entry?:string,activity?:string,turn?:Preview,queue:Promise<void>}} Watch */
/** @type {Watch | undefined} */
let watch;
let prefetchToken = 0;

/** @param {Watch} current @param {import('@kettuai/plugin-api').SessionOutputChunk[]} replies */
async function stream(current, replies) {
  if (current !== watch) return;
  const chunk = replies[replies.length - 1];
  if (replies.length === 1 && current.turn && current.entry === chunk.entry &&
      !chunk.replace && !chunk.cut) {
    current.turn.assistant += chunk.text;
  } else {
    // The snapshot already includes the triggering patch, even on a
    // mid-answer open. If it's ahead of us, wait for a matching boundary.
    current.entry = undefined;
    const page = await history(current.id, undefined, 1);
    if (watch !== current) return;
    current.turn = page.turns.at(-1);
    if (!current.turn) return;
    const suffix = chunk.text.trimEnd();
    if (suffix && current.turn.assistant.endsWith(suffix)) {
      current.entry = chunk.entry;
      current.turn.assistant += chunk.text.slice(suffix.length);
    }
  }
  const chars = Array.from(current.turn.assistant);
  if (chars.length > 7500) current.turn.assistant = "…\n" + chars.slice(-7498).join("");
  const assistant = current.turn.assistant.replace(/<!--kettu-next:[\s\S]*$/, "").trimEnd();
  await emit({type:"live", id:current.id, token:current.token, turns:[{...current.turn,assistant}]});
}

// Serialize tool snapshots with reply deltas. Activity also covers silent
// commands; the output event alone does not signal their start or finish.
/** @param {Watch} current */
function refreshSteps(current, onlyTools = false) {
  current.queue = current.queue.then(async () => {
    if (watch !== current) return;
    const page = await history(current.id, undefined, 1);
    const next = page.turns.at(-1);
    if (watch !== current || !next || (onlyTools && !next.steps.length)) return;
    current.entry = undefined;
    current.turn = next;
    await emit({type:"live",id:current.id,token:current.token,turns:[next]});
  }).catch(() => { current.entry = undefined; });
  return current.queue;
}

kettu.on("session.activityChanged", async ({session}) => {
  const current = watch;
  const entry = session.activity?.entry ?? "";
  await update(session,"update");
  if (current && current.id === session.id && current.activity !== entry) {
    current.activity = entry;
    await refreshSteps(current);
  }
});

kettu.on("session.output", ({sessionId,chunks}) => {
  const current = watch;
  if (!current || current.id !== sessionId) return;
  const replies = chunks.filter(c => c.kind === "reply");
  const tools = chunks.filter(c => c.kind === "tool");
  if (!replies.length && tools.length && (!current.turn ||
      tools.some(c => !current.turn?.steps.some(s => s.id === c.entry)))) {
    return refreshSteps(current,true);
  }
  if (!tools.length && !replies.length) return;
  current.queue = current.queue.then(async () => {
    if (watch !== current) return;
    if (replies.length) return stream(current,replies);
    const turn = current.turn;
    if (!turn) return;
    for (const chunk of tools) {
      const step = turn.steps.find(s => s.id === chunk.entry);
      if (!step) continue;
      const raw = (chunk.replace || chunk.cut ? "" : step.output) + chunk.text;
      const tail = Array.from(raw).slice(-360).join("");
      step.output = (chunk.cut || raw.length > tail.length ? "…\n" : "") + tail;
    }
    await emit({type:"live",id:current.id,token:current.token,turns:[turn]});
  }).catch(() => { current.entry = undefined; });
  return current.queue;
});

// Kettu auto-starts the helper on reload. Honor a previous Close before
// presenting any window. Serialize boot and the Show action during startup.
let lifecycle = Promise.resolve();
/** @param {"boot" | "close" | "show"} command */
function controlDock(command) {
  const next = lifecycle.then(async () => {
    if (command === "show") {
      // Clear the persisted gate before starting. The helper sends a boot
      // message as soon as it is alive, so this ordering avoids a boot/show
      // race that could stop a freshly opened helper.
      await kettu.call("storage.set", "dockClosed", false);
      closed = false;
      await kettu.call("native.start");
      const colorMode = await readColorMode();
      await emit(colorMode ? { type: "show", colorMode } : { type: "show" });
      if ((await kettu.call("storage.get", "dockPrefsDirty")) === true) {
        const saved = await loadDockPrefs();
        await kettu.call("storage.set", "dockPrefsDirty", false);
        await emit({
          type: "config",
          left: saved.left,
          auto: saved.auto,
          quiet: saved.quiet,
          grouping: saved.grouping,
          display: saved.display,
        });
      }
      refreshSettingsView();
      return;
    }
    if (command === "close") await kettu.call("storage.set", "dockClosed", true);
    closed = command === "close" || await kettu.call("storage.get", "dockClosed") === true;
    if (closed) {
      watch = undefined;
      refresh = undefined;
      requests.clear();
      tracked.clear();
      await kettu.call("native.stop");
      refreshSettingsView();
    } else {
      const colorMode = await readColorMode();
      await emit(colorMode ? { type: "start", colorMode } : { type: "start" });
      if ((await kettu.call("storage.get", "dockPrefsDirty")) === true) {
        const saved = await loadDockPrefs();
        await kettu.call("storage.set", "dockPrefsDirty", false);
        await emit({
          type: "config",
          left: saved.left,
          auto: saved.auto,
          quiet: saved.quiet,
          grouping: saved.grouping,
          display: saved.display,
        });
      }
      refreshSettingsView();
    }
  });
  lifecycle = next.catch(() => {});
  return next;
}

kettu.on("native.message", async ({ message }) => {
  if (!message || typeof message !== "object") return;
  const m = /** @type {Record<string,unknown>} */ (message);
  const { type, id, text, decision } = m;
  if (type === "boot" || type === "close") return controlDock(type);
  if (closed) return;
  try {
    if (type === "unwatch") { watch = undefined; return; }
    if (type === "prefs") {
      if ((await kettu.call("storage.get", "dockPrefsDirty").catch(() => false)) === true) return;
      const next = cleanPrefs(m);
      await kettu.call("storage.set", "dockPrefs", next);
      refreshSettingsView();
      return;
    }
    if (type === "hello")
      return await sync(
        Array.isArray(m.pins)
          ? m.pins.filter((x) => typeof x === "string")
          : [],
      );
    if (typeof id !== "string" || !id) return;
    if (type === "answer") {
      if (decision !== "deny" && decision !== "allow_once") return;
      const at = requests.get(id);
      if (
        !requests.delete(id) ||
        at === undefined ||
        Date.now() - at > 3600000
      ) {
        throw new Error("Request expired");
      }
      await kettu.call("requests.answer", {
        request: id,
        decision,
        from: "Agent Dock",
      });
      await emit({ type: "answered", id });
      return;
    }
    if (type === "prefetch") {
      const token = ++prefetchToken;
      const updated = typeof m.updated === "number" ? m.updated : undefined;
      const page = await history(id, undefined, 2, () => !closed && token === prefetchToken, 1000).catch(() => null);
      if (page && page.turns.length && !closed && token === prefetchToken) {
        await emit({ type: "prefetch", id, updated, turns: page.turns });
      }
      return;
    }
    if (type === "history") {
      const before =
        typeof m.before === "number" &&
        Number.isSafeInteger(m.before) &&
        m.before > 1
          ? m.before
          : undefined;
      const target = before === undefined
        ? (watch = { id, token: m.token, queue: Promise.resolve() })
        : watch;
      // A refresh in the same chat can overlap loading an older page. The
      // native paging generation, unlike the live stream, survives that refresh.
      const current = () => !closed && (target === watch ||
        (before !== undefined && watch?.id === id));
      const load = async () => {
        if (before === undefined && m.quick === true) {
          const fast = await history(id, undefined, 2, current, 1000).catch(() => null);
          if (fast && fast.turns.length && current()) {
            await emit({ type: "history", id, token: m.token, preview: true, turns: fast.turns });
          }
        }
        const page = await history(id, before, 10, current);
        if (current()) await emit({type:"history", id, token:m.token, ...page});
      };
      const queue = load();
      if (before === undefined && target) target.queue = queue.catch(() => {});
      await queue;
      return;
    }
    if (type === "send" && typeof text === "string" && text.length > 100000)
      throw new Error("消息超过 100000 字符");
    if (
      type === "send" &&
      typeof text === "string" &&
      text.trim() &&
      text.length <= 100000
    ) {
      // A normal message cannot answer a host card. Never queue a draft as
      // a new turn if a card arrived between rendering and clicking Send.
      const target = await kettu.call("sessions.get", id);
      if (target && row(target).attention === "permission") {
        await update(target, "update");
        throw new Error("请先处理上方的请求，回复草稿已保留");
      }
      const result = await kettu.call("sessions.send", { id, text });
      await emit({ type: "sent", id, queued: result.delivered === "queued" });
    }
  } catch (e) {
    await emit({
      type: "error",
      operation: type,
      token: m.token,
      before: m.before,
      id,
      detail: String(e).slice(0, 240),
    });
  }
});
kettu.on("action.run", () => controlDock("show"));
