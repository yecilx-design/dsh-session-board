# DSH 桌面会话浮窗（session-board 形态）设计方案

- 版本：v0.1（设计稿）
- 日期：2026-12-10
- 目标平台：Windows 10/11（原生浮窗层）；DSH Host/Client 层跨平台
- 主要参考：`ROTl24/session-board`（克劳德之窗，主体形态）、`a961282799-crypto/dsh-island`（Host 状态机/设置/健壮性思路）
- 技术路线：DSH 插件（Host + Client）+ 原生 .NET（WPF）桌面浮窗，**不使用 Electron**

---

## 1. 背景与目标

DSH（DeepSeek Harness）是"一会话一页面"的模型，同时推进多个会话时，容易不知道"哪个在等我、哪个刚跑完、哪个报错"。市面上几个桌面浮层插件（dsh-island 系用 Electron）在部分机器上出现"进程在、窗口空白/不显示"的问题，根因是**复用宿主 Electron 运行时**不稳定。

本方案给 DSH 做一个类似 `session-board` 的**Windows 桌面置顶浮窗 + 会话看板**：
- 跨工作区聚合所有会话；
- 按紧急度排序：**等你处理 → 出错 → 完成未读 → 运行中 → 已停**；
- 卡片显示会话标题、当前动作、计时；点击回到对应会话；
- 完成/等你时角标 + 可选提示音；
- 收起态为贴边小胶囊，展开态为会话列表。

**关键决定**：窗口用 **.NET(WPF) 原生实现**，而不是 Electron——既去掉 Electron 运行时的坑，又能做出接近 session-board 的玻璃质感（见第 4 节）。

---

## 2. 平台范围（回答"是否只在 Windows 生效"）

| 层 | 平台 | 说明 |
|---|---|---|
| Host 插件 `src/host.js` | 跨平台 | 纯 Node/JS，采集状态、写 JSON、拉起 helper |
| Client 插件 `web/client.js` | 跨平台 | 纯 Web/React：设置页、初始清单播种、打开会话 |
| 原生浮窗 `helper` | **仅 Windows 10/11** | C#/WPF + Win32，Mac/Linux 不可用 |

结论：**"桌面浮窗"只在 Windows 生效**；Host/Client 逻辑本身跨平台。若要 Mac/Linux，可另做"页面内看板"（纯 Web，三平台通吃），原生浮窗按平台分别实现。

---

## 3. 总体架构

```
┌───────────────────── DSH 宿主进程（Node，Electron 主进程）─────────────────────┐
│ Host 插件 src/host.js                                                         │
│  • ctx.on('session/event', cb, { global:true })  → 全工作区会话事件            │
│  • ctx.on('agent/status' | 'agent/assistant-stream' | 'agent/error' |          │
│           'agent/disposed', cb)  → 实时状态/流/错误                            │
│  • 维护 store：sessionId → {title,status,detail,since,updatedAt,workspace}     │
│  • 原子写 state.json（tmp + rename）到 %USERPROFILE%\.dsh\dsh-session-board\   │
│  • ensureHelper()：首次 csc.exe 编译 helper.exe；单实例；退出后重拉(退避)       │
│  • 注册同源路由：/seed /state /activate /health（kind:'exact'）                │
│  • 抬窗：focus-window.ps1（Win32 SetForegroundWindow + ALT + 置顶脉冲）        │
└───────────────▲───────────────────────────────────────────┬───────────────────┘
                │ seed / activate / state                    │ spawn(detached)
┌───────────────┴───────────────┐              ┌──────────────▼────────────────────┐
│ Client 插件 web/client.js      │              │ helper.exe（.NET WPF，Win10/11）     │
│  • 设置页（schemastery 字段）  │              │  • 无边框/透明/置顶/圆角玻璃卡片      │
│  • sessions.list 播种全量清单  │              │  • 读 state.json，≤500ms 刷新        │
│  • 轮询 /activate → 打开会话   │              │  • 卡片列表 ↔ 收起胶囊               │
│  • 上报当前会话(清 unread)     │              │  • 点击条目 → POST /activate         │
└────────────────────────────────┘              │  • 拖动/位置记忆/提示音/单实例        │
                                                 └─────────────────────────────────────┘
```

数据源说明：`session/event {global:true}` 能拿到**全工作区所有会话**的事件（这是 dsh-island 已验证的做法），因此 Host 侧就能维护实时状态；前端 `sessions.list` 只用于**启动时播种完整清单/工作区分组**，以及**打开会话**（`uiWorkspace.openSession`）。

---

## 4. .NET 能还原 session-board 的效果吗（重点）

**能，而且 session-board 自己就是 .NET 做的**：README 标注 `WPF + Windows.UI.Composition`、`Windows 10 / 11`、`首次用系统自带 csc.exe 编译 .NET Framework 4`。我们对齐它的技术栈即可。

| 视觉/交互效果 | 实现手段（.NET） | Win10 可行性 |
|---|---|---|
| 无边框透明窗口 | WPF `WindowStyle=None`、`AllowsTransparency=true`、`Background=Transparent` | ✅ |
| 亚克力/毛玻璃（液态玻璃底） | `SetWindowCompositionAttribute(ACCENT_ENABLE_ACRYLICBLURBEHIND / BLURBEHIND)`；Win11 用 `DwmSetWindowAttribute(SYSTEMBACKDROP_TYPE)` | ✅ Win10 1803+（19045 可用），效果接近原生 |
| 圆角 / 细边高光 | WPF `Border` + `CornerRadius` + 渐变描边；或 DWM `DWMWA_WINDOW_CORNER_PREFERENCE`(Win11) | ✅ |
| 置顶浮层、不抢焦点 | `TopMost=true`；必要时 `WS_EX_NOACTIVATE` / `ShowActivated=false` | ✅ |
| 弹性/弹簧动画、淡入淡出 | WPF `Storyboard`/`DoubleAnimation` + `EasingFunction`；追求物理感可用 `Windows.UI.Composition` 弹簧 | ✅ |
| 多屏 / 混合 DPI 不发虚 | `SetProcessDpiAwarenessContext(PER_MONITOR_AWARE_V2)` + 按屏幕 DPI 缩放 | ✅ |
| 贴边磁吸成胶囊 | 监听移动，靠近屏幕边缘时吸附并改变尺寸 | ✅ |
| 点击穿透 / 局部可点 | `WS_EX_TRANSPARENT` 动态切换或命中矩形判断（参考 dsh-island-overlay 的 hitRect 思路） | ✅ |
| 系统托盘 | WinForms `NotifyIcon`（可在 WPF 里用） | ✅ |
| 主题跟随浅色/深色 | 读注册表 `AppsUseLightTheme` | ✅ |

**编译方式**：`csc.exe`（`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`）引用 `PresentationFramework/PresentationCore/WindowsBase/System.Xaml`，`/target:winexe`。UI 用 C# 代码构建（不依赖 XAML 编译/MSBuild），首次运行编译并缓存到 `%LOCALAPPDATA%\dsh-session-board\helper.exe`。

**现实差异（需说明）**：
- Win10 的"液态玻璃"是 `SetWindowCompositionAttribute` 的 Acrylic/BlurBehind，观感接近但不如 Win11 原生 Mica/Acrylic 干净；Win11 上会更漂亮。
- 极致物理动效（惯性甩动、Composition 弹簧）实现成本高，v1 先用 WPF 缓动近似，v2 再上 Composition。

结论：**效果可以做到"很像"，且完全不依赖 Electron。** 若只求稳可先用 WinForms，但既然你要 session-board 的观感，v1 直接上 **WPF** 更合适。

---

## 5. 状态模型与排序

`state.json`
```jsonc
{
  "v": 1,
  "at": 1796896000000,                 // 心跳：helper 超过 5s 未更新显示"数据过期"
  "settings": { "pos":[x,y], "size":"m", "sound":"attention", "maxRows":5, "onlyFollowed":false },
  "sessions": [
    { "id":"session-…", "title":"…", "workspace":"D:\\aiWork",
      "status":"attention|error|done|running|stopped|idle",
      "detail":"工具 Bash · npm test", "since":1796896…, "updatedAt":1796896…,
      "followed":false, "unread":true }
  ]
}
```
排序权重：`attention(0) > error(1) > done&unread(2) > running(3) > stopped(4) > idle(5)`，同权重按 `updatedAt` 倒序。子代理（`session.header.origin==='subagent'`）默认隐藏。

事件→状态映射（落地用 `cordis_inspect` 核对 `SessionEventMap` 字段）：
| 事件 | 状态/动作 |
|---|---|
| `approval/asked`（或 `ask_user_question` 待办） | `attention` |
| `turn/end` + reason ∈ {error, aborted, max-tokens} | `error` |
| `turn/end` 正常 | `done` + `unread=true` |
| `agent/status: running` / `turn/start` | `running` |
| `tool/call` | 更新 `detail` |
| `session/title` | 更新 `title` |
| `agent/disposed` / `session/disposed` | 移除 |

---

## 6. 组件详设

### 6.1 Host 插件 `src/host.js`
- `export function apply(ctx, config = {})`；`export const Config`（见 6.3）；`ctx.effect` 注册订阅与路由并返回清理。
- 订阅（借鉴 dsh-island）：
  - `ctx.on('session/event', (session, event) => { store.event(...); publish() }, { global:true })`
  - `ctx.on('agent/status', cb)`、`ctx.on('agent/assistant-stream', cb)`、`ctx.on('agent/error', cb)`、`ctx.on('agent/disposed', cb)`
- `publish()`：序列化 snapshot → 原子写 `state.json`（`${file}.tmp` + `renameSync`）。
- `ensureHelper()`：检查 `%LOCALAPPDATA%\dsh-session-board\helper.exe`（按源码 hash/版本缓存），无则 `csc.exe` 编译；`spawn(helper, [], {detached, windowsHide:true, stdio:'ignore'})`；pid 文件单实例；退出后 60s 退避重拉。
- 路由（`ctx.inject(['webServer'], w => w.webServer.register({kind:'exact', path, handler}))`）：
  - `POST /dsh-session-board/seed` 播种清单；`GET /dsh-session-board/state` 读状态；
  - `POST /dsh-session-board/activate` helper 请求激活 → 记录并跑 `focus-window.ps1` 抬窗；
  - `GET /dsh-session-board/health` 只读探针。全部只认回环 Host、拒绝跨站。
- 抬窗：复用/改编 `dsh-notify-me/lib/focus-window.ps1`（ALT 授权 + `SetForegroundWindow` + `HWND_TOPMOST` 脉冲兜底）。

### 6.2 Client 插件 `web/client.js`
- `package.json` `dsh.client = { platform:'web', inject:['@deepseek-ai/dsh-client-locale','@deepseek-ai/dsh-client-ui-settings'] }`，`exports['./client']=web/client.js`。
- 运行期 `inject = ['sessions','locale','slots']`。
- 职责：① 加载后 `sessions.list()` 播种到 `/seed`；② 每 ~1s 轮询 `/activate` → `uiWorkspace.openSession(id)`；③ 上报当前打开会话（清 unread）；④ 设置页（读写 `state.json` 的 settings，或走 Config 热更新）。

### 6.3 设置（对齐 dsh-island 的 schemastery 写法）
```js
export const Config = z?.object({
  enabled: z.boolean().default(true).description('显示浮窗').volatile(),
  position: choice(['bottom-right','top-right','custom'], 'bottom-right').description('位置').volatile(),
  size: choice(['small','medium','large'], 'medium').description('大小').volatile(),
  reduceMotion: z.boolean().default(false).description('减少动态效果').volatile(),
  popups: z.boolean().default(true).description('有事时展开提醒').volatile(),
  details: z.boolean().default(true).description('显示任务标题/工具').volatile(),
  sound: choice(['off','attention','all'], 'attention').description('提示音').volatile(),
  maxRows: z.number().default(5).description('最多显示条数').volatile(),
  onlyFollowed: z.boolean().default(false).description('只看关注').volatile(),
  showSubagents: z.boolean().default(false).hidden(),
});
```
`ctx.inject(['settings'], child => child.settings.configure({ auto:false }, ctx.fiber))` 让 Harness 不自绘设置页；`ctx.on('loader/volatile-update', …)` 支持热更。

### 6.4 原生 helper（WPF）
- 单实例（命名 Mutex + pid 文件）；每 300–500ms 读 `state.json`，变更才重绘；`at` 过期 >5s 显示"数据过期"灰态。
- 窗口：`WindowStyle=None / AllowsTransparency / TopMost / ShowActivated=false`；玻璃 `SetWindowCompositionAttribute`；圆角 `Border`；PerMonitorV2 DPI。
- 交互：拖动移动并写回位置；点条目 `POST /activate {id}`；滚轮分页；双击收起胶囊；托盘菜单（刷新/隐藏/退出）。
- 容错：读不到/半截 JSON 不崩；异常写 `helper.log`；host 心跳停→自动隐藏（照 dsh-island 的 stale 处理）。

---

## 7. 目录结构

```
D:\aiWork\dsh-session-board\
  package.json            # @local/dsh-session-board, dsh.bundle.patch + dsh.client
  cordis.patch.yml        # insert: id dsh-session-board / name
  src\host.js             # Host（事件→store→snapshot→helper）
  src\settings.js         # schemastery Config + readPrefs
  web\client.js           # 设置页 + 播种 + 激活轮询 + unread 上报
  helper\helper.cs        # WPF 浮窗源码（csc 编译）
  helper\focus-window.ps1 # 抬窗
  locale\en.json,zh.json  # meta.title/description
  icon.svg                # 插件图标
  docs\DESIGN.md          # 本文档
  docs\DETAIL.md          # 插件详情页
```

---

## 8. 里程碑与验证

- **M1（仅工作区，不装不重启）**：`src/host.js` 骨架 + 假 `state.json` + `helper.cs` 用 csc 编译并单独启动 → 用 Win32 枚举确认窗口可见、位置正确、玻璃/圆角渲染正常。
- **M2**：接全局事件 + 设置热更 + 前端播种/激活；`install_bundle` 装进 desktop profile → **你重启 DSH** → 新会话看真实数据。
- **M3**：点击抬窗+切会话、位置记忆、提示音、收起胶囊。
- **M4**：Composition 动效打磨、多屏 DPI、v2 审批/回答（ApprovalDesk 模式）。

验证限制：M1 可在本会话内完成（编译+起 helper+Win32 枚举）；M2 之后每次"装/改→看效果"都要重启 DSH，而重启会中断本对话，需在重启后的新会话继续验证。

---

## 9. 风险与对策

| 风险 | 对策 |
|---|---|
| 事件字段与 `SessionEventMap` 不符 | 落地前用 `cordis_inspect` 核对 dsh-island 已用字段 |
| Win10 玻璃观感不如 Win11 | `SetWindowCompositionAttribute` 兜底半透明纯色，Win11 自动用 DWM backdrop |
| WPF 无 XAML 用 csc 编译 | UI 全用 C# 代码构建，csc 加 PresentationFramework 等引用；先做 M1 编译验证 |
| 与现有 island 残留抢路由/进程 | 独立前缀 `/dsh-session-board/`；先清 profile 里 `- id: dsh-island` 残留行 |
| 抬窗抢焦点失败 | 复用 focus-window.ps1；失败仅切会话不报错 |
| helper 崩溃刷屏 | pid 单实例 + 退避重拉 + 上限 |
| 安全 | 只读会话、只本机回环路由、不发外网 |

---

## 10. 安装 / 回退

- 安装：`plugin_manager action=install_bundle target=D:\aiWork\dsh-session-board`（需提权）→ 重启 DSH → 新会话验证。
- 回退：插件页卸载 / `remove_bundle`；删 `%USERPROFILE%\.dsh\dsh-session-board\` 与 `%LOCALAPPDATA%\dsh-session-board\`。

---

## 11. 分发与发布（GitHub / npm / 插件市场）

### 11.1 发布前必须满足（否则别人装不上）
- 仓库根即 bundle 包：`package.json` 声明 `dsh.bundle.patch`；`cordis.patch.yml` 有 insert 行。
- **前端半 `web/client.js` 预构建并提交**：必须是打包好的单文件（React 已内联），`exports["./client"]` 指向它。**不要依赖安装时构建**——pnpm ≥10 默认拦 `prepare`/build（allowBuilds），git 安装会失败或要手动授权。session-board、dsh-island、dsh-notify-me 都是提交已构建产物。
- 不写 `prepare`/`postinstall` 构建脚本（改为本地构建后提交产物；`prepublishOnly` 只做校验）。
- helper 不出预编译 exe：随包放 `helper/helper.cs`，首次运行用系统 `csc.exe` 现编译 → 零安装脚本、零额外运行时。
- `package.json` 字段：
  - `name`：npm 唯一名（如 `dsh-session-board` 或 `@you/dsh-session-board`）
  - `version`：语义化版本，与 git tag 对齐
  - `"os": ["win32"]`：原生窗口仅 Windows
  - `engines`: `{ "node": ">=22", "dsh": ">=0.2.2-rc.1 <0.3.0" }`
  - `dsh.bundle.patch`、`dsh.client.{ platform:'web', inject:[...] }`
  - `exports`: `.`→`src/host.js`、`./client`→`web/client.js`、`./locale/*.json`、`./icon`
  - `files`: 列全 `src`、`web`、`helper`、`locale`、`icon.svg`、`cordis.patch.yml`、`docs`、`README`
  - `keywords`: 含 `dsh-plugin`、`dsh`、`deepseek-harness`、`windows`
- 显示元数据：`locale/en.json`、`locale/zh.json` 的 `meta.title`/`meta.description`/`meta.detail`；原创 `icon.svg`（≤256 KiB）。
- README 安装段：Web CLI 一条 + 桌面端「插件 → 添加插件」步骤 + “首次运行会 csc 编译 helper” + Windows 限定 + 卸载方法。

### 11.2 GitHub 发布
- 建 public 仓库，push 源码 + 预构建产物；打 tag（如 `v0.1.0`）与 `package.json` 版本对齐。
- 打 topic：`dsh-plugin`（+ `deepseek-harness`、`session-board`、`windows`）。
- 安装命令（写进 README）：
  - `dsh plugin --profile web add github:<owner>/dsh-session-board`
  - 锁版本：`dsh plugin --profile web add github:<owner>/dsh-session-board#v0.1.0`
  - 或 `git+https://github.com/<owner>/dsh-session-board.git`
- 注意：**仓库根必须就是包根**（别多套一层目录），否则 `add github:` 解析不到 `package.json`。

### 11.3 npm 发布
- `npm publish --access public`（scope 包需 public）。
- 安装：`dsh plugin --profile web add dsh-session-board`。
- 确认 `files`/`.npmignore` 产物齐全；`prepublishOnly` 只校验不重建。

### 11.4 插件市场收录
- 内置市场（dsh-plugin）自动聚合带 `dsh-plugin` topic / 已发 npm 的插件；也可向 `awesome-dsh-plugin`、`dsh-plugin.org` 提交目录条目。
- 收录后：市场里可搜到、一键安装。

### 11.5 兼容与版本策略
- `engines.dsh` 约束兼容范围；README 标注已验证环境（DSH 0.2.2-rc.5 / Windows 10 19045）。
- helper 按源码 hash/版本缓存，升级插件后自动重新编译，避免“旧 helper 占进程”。

### 11.6 安全声明
- 只读会话数据、仅本机回环路由、不发外网；README 与 `meta.description` 明确写出。

### 11.7 发布前 checklist
- [ ] `package.json`：`dsh.bundle`、`dsh.client`、`exports`、`files`、`os`、`engines`、`keywords` 齐全
- [ ] `web/client.js` 已预构建并提交（无构建脚本依赖）
- [ ] `cordis.patch.yml` insert 行正确
- [ ] `locale/en.json` + `zh.json` 的 title/description/detail 到位
- [ ] `icon.svg` 合法（≤256 KiB、能被渲染）
- [ ] README 安装段（Web + 桌面 + 首次编译说明 + 卸载）
- [ ] git tag 与版本对齐；topic `dsh-plugin`
- [ ] 在干净 profile 试装一次（`add github:` 或插件页选目录）验证

---

## 12. 待确认（已定，见 13）
> 已决策：v1 用 **WPF**；卡位 **右上角**；提示音做成**可配置**（默认"等你+完成"都响）；已按 M1→M2 落地。

---

## 13. 实现进展与"可完善 / 需要重写"（2026-12-11 更新）

> 这一节反映**真实现状**，并给出后续"哪缺补哪 / 哪需重写"。整合它窗口的完整方案见 [INTEGRATION.md](./INTEGRATION.md)。

### 13.1 已落地（当前版本 v0.1.0，已装进 desktop profile）

**Host（`src/host.js`）**
- 全局事件 `ctx.on('session/event', cb, { global:true })` + `agent/status|error|disposed` 维护状态；
- 用 `sessionQuery.listSessions()` + `workspaceRegistry.list()/archivedSessionIds` **播种"侧栏现存非归档会话"**（标题用 `readSession` 的 `session/title` 补）；
- **归档实时对账删除**（每 2.5s）；
- **按时间倒序**（`lastActivity` 最近在前）；
- `maxAgeHours` 可配置（默认 24，0=不限）；
- `turn/end` 按 **`reason.kind`** 正确映射（completed→done / aborted,interrupted,forked→stopped / error,max-tokens,blocked→error）；
- `agent/status: idle` **不再覆盖** done/attention/error（done 保持）；
- 同源路由 `/dsh-session-board/{state,activate}`；首次 `csc` 编译并拉起 helper。

**Helper（`helper/helper.cs`，WPF，热替换）**
- 浅色圆角卡片、状态色点/图标、标题+工作区、右侧相对时间；
- 动效：错峰弹簧落卡、运行转圈、等你脉冲、完成打勾弹跳、出错抖动、悬停抬升、双击折叠、顶部磁吸；
- 点击条目 → POST `/activate`（Host 抬窗 + client 轮询 `openSession`）。

**Client（`web/client.js`，headless）**：轮询 `/activate` 打开会话。

**已知已修 Bug**：`row.Child` 丢失导致的空行、`JavaScriptSerializer` 数组类型判定、`Opacity` 卡 0、`SizeToContent` 高度不自适应、归档不删除、`reason.kind` 误判、done 被 idle 覆盖。

### 13.2 需要重写的地方（建议）

| 项 | 现状 | 建议重写为 | 原因 |
|---|---|---|---|
| **窗口渲染层（整体）** | 自研 WPF helper（基础动效、手写布局） | **整合 session-board 的 `window/` 引擎**（见 INTEGRATION.md） | 它已有完整卡片栈/磁吸/落卡/微光/多屏 DPI；自研追不上且易碎 |
| 数据喂给窗口 | 写单一 `state.json` | Host 额外写它认的 **`snapshots/<writer>.json`(WriterSnapshot v2) + `peers/<id>.json`(PeerSnapshot v2)** | 窗口只认这套文件协议 |
| 打开会话 | 我们自己 `/activate` + client | **patch 它 `App.cs OpenSession`**（`claude://` → POST 我们的 `/activate`） | 它默认只认 claude 深链 |
| 排序 | 我们按时间 | patch 它 `Board` 排序为 `lastActivityAt` 倒序（或加开关） | 它默认按 mark 分组 |
| 玻璃 | 无（Win10 无系统 backdrop） | 保持无玻璃；Win11 上可开 `UseAcrylic` | Win10 19045 不支持液态玻璃 |
| 编译/打包 | csc 单文件 | vendor `window/*.cs` + `app.manifest`，按 `build-window.ps1` 的 **csc + WinMetadata** 引用编译 | WinRT Composition 需要 winmd |

### 13.3 可以完善的地方（增量，不需重写）

- **完成"微光/描线"**、**精致胶囊**（收起成真正的小 pill：状态点+N）、**磁吸平滑动画**（当前是瞬吸）；
- **已读/未读**：done 打开后清 unread（需 client 上报“当前/已打开会话”）；
- **审批 / 回答**：在卡片上直接"允许/拒绝""回答提问"（`ApprovalDesk` 模式，参考 dsh-island）；
- **设置页**（`设置 › 会话浮窗`）：`maxAgeHours / maxRows / 位置 / 大小 / 提示音 / 仅看关注`，字段 `volatile` 改完即时生效；
- **关注星标 / 停止会话**、**多屏混合 DPI**、**跟随系统明暗主题**；
- **调试日志开关**：helper 的 `row0` 等调试输出已移除，建议做成 config 开关而非常开。

### 13.4 待重启验证（Host 侧改动尚未在这台机生效）
以下已在代码里修改、但**需要重启 DSH 才加载**：`reason.kind` 映射、done 不被 idle 覆盖、归档实时删除、时间倒序、`maxAgeHours`。重启后应用一次真实"跑完一轮/归档"复验。

### 13.5 结论 / 推荐
- **短期**：现有自研 helper 可用，作为保底；
- **推荐**：按 [INTEGRATION.md](./INTEGRATION.md) **整合 session-board 的窗口引擎**——复用其成熟 UI/动效，只补"DSH 数据写入 + OpenSession/排序小 patch + 打包"，优于继续从零补动效。
