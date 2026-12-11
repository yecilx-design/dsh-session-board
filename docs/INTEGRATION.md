# 整合 session-board（克劳德之窗）方案分析

> 目标：不从头造窗口，**复用它的 window/ 引擎**，把 DSH 数据喂进去，"哪缺补哪"。
> 结论：**可行，且主要工作量在数据适配，不在 UI。**

---

## 1. 它是什么 / 架构

- **Claude 桌面端插件 + 独立 WPF 窗口**（.NET Framework 4；`csc.exe` + `C:\Windows\System32\WinMetadata\*.winmd` 编译；MIT）。
- 两种窗口形态：`MainWindow`（完整看板）、`IslandWindow`（浮窗/胶囊）；`App.cs` 按 `--mode` 选择。
- 代码分层：
  | 文件 | 作用 |
  |---|---|
  | `App.cs` | 入口/参数解析（`--data --mode --island --view --scale --height`）、`IBoardHost`、单实例互斥、`OpenSession/StopSession` |
  | `Board.cs` | `BoardStore`：合并 `snapshots/ stars/ peers/` + 旧格式；`Row/Peer` 模型；卡片网格/分组 |
  | `MainWindow.cs` | 完整看板窗口 |
  | `IslandWindow.cs` | 浮窗（卡片栈/磁吸/悬停动作），132KB，最重 |
  | `Theme.cs / Ui.cs` | 配色、控件、动效基础 |
  | `Glass.cs / Composition.cs` | 亚克力玻璃（host-backdrop）、`Windows.UI.Composition` 转圈/弹簧 |
  | `Native.cs` | Win32：DPI、多屏、`SetWindowRgn`、host-backdrop 属性等 |

- **数据交换是"文件 IPC"**（不是 socket）。目录：
  ```
  <data>/
    snapshots/<writer>.json   # WriterSnapshot v2：会话列表（多写者取 requestedAt 最新）
    peers/<id>.json           # PeerSnapshot v2：每会话实时动态
    stars/<id>.json           # 关注（单 ID 目标状态）
    requests-v2/<sid>/<turn>.stop  # 停止请求
    window.json               # 窗口位置/形态/筛选（窗口自己写）
  ```

### 关键 schema（来自 types/index.d.ts）
```jsonc
// snapshots/<writer>.json  (version 2)
{ "version":2, "requestedAt":ms, "writtenAt":ms, "checkedAt":ms, "error":null,
  "rows":[ { "id","title","project","isRunning","mark","lastActivityAt","link", "starred" } ] }
// mark ∈ needs_input | failed | working | unread | idle
// peers/<id>.json (version 2)
{ "version":2, "id","at":ms, "running":bool, "turnId":null, "activity":"正在运行命令：…", "answer":"" }
```
窗口按 `mark` + `isRunning` 分 5 组：`waiting / failed / running / done / stopped`。

---

## 2. 结论：整合而非重写（工作量集中在数据适配）

窗口只认上述 JSON 文件 → **让 DSH Host 按该格式写 `snapshots/` 与 `peers/`，窗口几乎原样跑**。
我们现有的 Host 已经能采集"所有会话 + 标题 + 状态 + 最后活动"（`session/event`、`listSessions`、`workspaceRegistry`），比 Claude 侧更全，正好做数据源。

---

## 3. 可直接复用（不用自己写）
- 全部窗口 UI/渲染/布局/主题；
- 动效：错峰落卡、转圈、完成打勾+微光、等你脉冲、卡片栈、拖到顶边吸胶囊、悬停露出动作；
- `BoardStore` 的文件合并与"多写者取最新"；
- 多屏混合 DPI、置顶、不进 Alt+Tab、点击穿透；
- 关注（stars）、停止（requests）。

---

## 4. 需补的缺口（哪缺补哪）

| # | 缺口 | 补法 | 量 |
|---|---|---|---|
| G1 | 数据源是 Claude，不是 DSH | Host 增加 writer：把 sessions 映射成 `WriterSnapshot.rows`，并写每会话 `peers/<id>.json` | 中（纯映射，复用现有采集） |
| G2 | 谁来启动窗口 | Host 首次编译/拉起窗口 exe：`--mode full --data <dataDir>` | 小 |
| G3 | 打开会话是 `claude://` 链接 | Patch `App.cs OpenSession` → POST 我们的 `/dsh-session-board/activate`（或自定义 scheme） | 小（1 处） |
| G4 | 停止会话（可选） | 提供 `turnId` + Host 监听 `requests-v2/*.stop` → 调 DSH 停止；MVP 可 `turnId=null` 先禁用 | 中/可选 |
| G5 | 排序按"分组"而非按时间 | Patch `Board` 排序为 `lastActivityAt` 倒序（或加开关） | 小 |
| G6 | Win10 无亚克力 | `UseAcrylic` 仅 Win11 生效，Win10 自动降级为不透明；Composition 动效 Win10 1803+ 可用 | 无（自动） |
| G7 | 打包/编译 | vendor `window/*.cs`（MIT，留版权）；按 `build-window.ps1` 的 csc+WinMetadata 引用编译；产物缓存到 `%LOCALAPPDATA%` | 中 |
| G8 | 数据目录 | 用 `%LOCALAPPDATA%\dsh-session-board\data`（或 `~/.dsh/...`），Host 与窗口共用 | 小 |

### G1 映射（我们的会话 → 它的 Row）
```
id            = session id
title         = title
project       = workspace 名
isRunning     = status==='running'
mark          = attention→needs_input | error→failed | done→unread | running→working | idle/stopped→idle
lastActivityAt= lastActivity
link          = null（打开会话走 G3 补丁）
starred       = false（关注由 stars/ 文件覆盖）
peer: at=now, running=isRunning, activity=detail, answer="", turnId=null(先)
```
> 我们现有 `state.json` 可直接作为中间层：Host 内部维护 sessions，既写 `state.json`（供旧 helper），也写 `snapshots/dsh.json + peers/`（供它的窗口）。

---

## 5. 推荐落地路线

- **阶段 1（最小跑通）**：vendor `window/` + 编译出 exe + Host 写 `snapshots/peers`（G1/G2）。先用它的窗口看整体效果（OpenSession/排序暂用默认）。
- **阶段 2**：Patch `OpenSession`(G3) + 时间排序(G5) + stars/停止(G4)。
- **阶段 3**：Win10 无玻璃确认、并发多会话、打包与分发；现有自研 helper 可退役或作保底。

## 6. 风险
- Win10 无亚克力（已确认，Win11-only）；动效可用。
- 编译需 WinMetadata 引用（已确认可行，照 build-window.ps1）。
- 协议版本要严格对齐（version 2 / Peer v2 / mark 枚举），否则窗口读不懂就不显示。
- `OpenSession` 与排序是 Claude 专属逻辑，必须小 patch。
- 体积较大（8 个源文件 ~330KB），一次性 vendor，后续维护跟上游。
- 许可 MIT，保留版权声明。

## 7. 自研 helper vs 整合它
| | 自研 helper（现在） | 整合它的窗口 |
|---|---|---|
| 效果/动效 | 基础（我做的） | 完整、精致 |
| 工作量 | 已投入较多、仍要逐项补 | 主要数据适配 + 3 处小 patch |
| 维护 | 自己写 | 跟上游（MIT fork） |
| Win10 玻璃 | 做不了 | 也做不了（Win11-only），其余一致 |
| 风险 | 低 | 中（编译/协议/体积） |

**建议：转向整合**——已有的 Host 采集逻辑保留当数据源，窗口换成它那套。