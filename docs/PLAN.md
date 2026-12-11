# 开发方案（重写 + 完善）— 本机兼容版

> 目标机器：**Windows 10 19045（22H2）**，.NET Framework **4.8**，`csc.exe` 可用，`C:\Windows\System32\WinMetadata` 可用；DSH **desktop** profile。
> 原则：**只做这台机器能跑的东西**；每个阶段都能独立编译/验证；保留现有自研 helper 作**回退**。

---

## 0. 本机兼容性约束（决定哪些能做/不能做）

| 能力 | 本机可行性 | 说明 |
|---|---|---|
| .NET Framework 4.8 + `csc.exe` 编译 | ✅ | `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` |
| 编译 WinRT `Windows.UI.Composition` | ✅ | 需引用 `System.Runtime.WindowsRuntime.dll`、`System.Numerics.Vectors.dll`、`WinMetadata\Windows.Foundation.winmd`、`Windows.UI.winmd`（session-board 的 `build-window.ps1` 就是这套） |
| **液态玻璃 / 亚克力** | ❌ Win10 无 | `DwmSetWindowAttribute(SYSTEMBACKDROP_TYPE)`、`DWMWA_USE_HOST_BACKDROP_BRUSH` 都是 **Win11 22H2(build 22621)+**；Win10 19045 没有 → 玻璃一律降级为不透明/半透明纯色 |
| WPF 圆角分层窗口 + `SetWindowCompositionAttribute` 亚克力 | ⚠️ 不稳 | 分层窗口忽略 `SetWindowRgn` → 圆角+亚克力不可兼得（已验证“变矩形”）→ **不采用** |
| 多屏 / 混合 DPI | ✅ | 用 `PerMonitorV2`（session-board 的 `app.manifest` 已声明） |
| DSH 插件 Host/Client（Node/JS） | ✅ | 现成 |

**排除**：Win11 系统玻璃、WinUI3/WinAppSDK、`dotnet` SDK 构建、任何需要 Win11 的 API。

---

## 1. 目标

1. **窗口层重写**：用 session-board 的 `window/`（WPF + Composition，MIT）替换自研 helper，获得成熟 UI/动效（卡片栈/磁吸/落卡/微光/多屏 DPI），**Win10 上去掉玻璃、保留动效**。
2. **完善**：设置页、已读未读、关注/停止、审批/回答（v2）等增量能力。
3. 全程**本机可编译、可验证、可回退**。

---

## 2. 需要重写（R）— 详细项

> R 系列是“换成它的窗口引擎”所需。

### R1 · Vendor 窗口源码（MIT）
- 内容：`App.cs / Board.cs / Composition.cs / Glass.cs / IslandWindow.cs / MainWindow.cs / Native.cs / Theme.cs / Ui.cs` + `app.manifest` + `LICENSE`/`THIRD_PARTY_NOTICES`。
- 放置：`helper/window/`（随插件 `files` 打包）。
- 兼容：纯 C#，无外部依赖。
- 验证：文件齐全、保留 MIT 版权。
- 回退：不影响现有 helper。

### R2 · 编译链（csc + WinMetadata）
- Host `ensureHelper()` 改：用 `csc.exe` 编译 `helper/window/*.cs` → `%LOCALAPPDATA%\dsh-session-board\helper.exe`，引用：
  ```
  WPF\PresentationFramework.dll, PresentationCore.dll, WindowsBase.dll, System.Xaml.dll,
  System.Runtime.dll, System.Runtime.WindowsRuntime.dll, System.Numerics.Vectors.dll,
  System.dll, System.Core.dll, System.Xml.dll, System.Numerics.dll,
  WinMetadata\Windows.Foundation.winmd, Windows.UI.winmd
  ```
  `/target:winexe /win32manifest:app.manifest`
- 缓存：按源码 hash 命名/标记，变更才重编；编译失败**自动回退**到自研 helper（`helper.cs`）。
- 兼容：本机已验证 refs 都在（`WinMetadata` 目录存在）。
- 验证：编译产物存在、能启动、`window.log` 无异常。
- 风险：WinRT 类型加载失败 → 回退。

### R3 · 数据适配（Host 写它的文件协议）
- 目录：`%LOCALAPPDATA%\dsh-session-board\data\`：
  - `snapshots/dsh.json`（**WriterSnapshot v2**）
  - `peers/<identityKey>.json`（**PeerSnapshot v2**）
  - 保留现有 `state.json`（供回退 helper）
- 映射：
  - `id, title` ← 会话；`project` ← workspace 名；
  - `isRunning` ← status==='running'；`lastActivityAt` ← lastActivity；
  - `mark` ← attention→`needs_input` / error→`failed` / done→`unread` / running→`working` / idle,stopped→`idle`；
  - `link` ← null；`starred` ← 关注集合；
  - peer：`{version:2,id,at:now,running,turnId:null,activity:detail,answer:""}`
- 写：原子 `tmp+rename`；清理过期 snapshot（>1 天）。
- 兼容：纯文件 I/O。
- 验证：用它的窗口直接读这些文件能显示。

### R4 · 窗口启动
- Host spawn：`helper.exe --data "<dataDir>"`（默认 `--mode full`；`--island open` 可切浮窗，做成设置）。
- 单实例由窗口自身（Mutex/Event）处理；宿主退出时结束。
- 兼容：普通进程启动。
- 验证：进程存活、窗口出现、`window.log` 正常。

### R5 · 打开会话（patch OpenSession）
- 它 `App.cs OpenSession` 仅认 `claude://`。改为：向 `http://127.0.0.1:<port>/dsh-session-board/activate` POST `{id}`（loopback），并复用 `focus-window.ps1` 抬窗。
- 端口：Host 把 `DSH_PORT`/实际端口通过启动参数或 `window.json` 旁路文件传给它，或窗口直接读 `--data` 下 Host 写的 `endpoint.json`。
- 兼容：纯 HTTP loopback。
- 验证：点条目 → DSH 到前台并切到该会话。

### R6 · 排序（patch 成时间倒序）
- 它按 `mark` 分组。按需求改成**按 `lastActivityAt` 倒序**（或加设置项“按时间/按状态”）。
- 验证：卡片顺序=最近在前。

### R7 · 无玻璃适配（Win10）
- 保证 `Native.UseAcrylic` 在 Win10 返回 false 时窗口用不透明/半透明纯色，不黑屏；主题走 `Theme` 浅色。
- 验证：Win10 上正常显示、非黑。

### R8 · 停止 / 关注（可选）
- 关注：窗口写 `stars/<id>.json`；Host 读用于 `starred`。
- 停止：Host 给 peer `turnId`，监听 `requests-v2/<sid>/<turn>.stop` → 调 DSH 停止该轮。
- 兼容：文件 I/O + 会话 API。
- 验证：点停止能停指定轮次。

### R9 · 打包 / 分发
- `files` 加 `helper/window`、`app.manifest`、`LICENSE`；README 注明 MIT 与上游链接。
- 升级 = 重编（hash 触发）。git tag / topic。
- 兼容：无构建脚本依赖（源码随包，宿主首次编译）。

---

## 3. 可以完善（I）— 详细项

> 若采用 R（整合它的窗口），很多动效/多屏/主题**由上游直接提供**，I 里标 ★ 的可省。

| 编号 | 项 | 做法 | 依赖 | 兼容 | 估时 |
|---|---|---|---|---|---|
| I1 | 设置页 | `设置›会话浮窗`：`maxAgeHours / maxRows / 位置 / 大小 / 提示音 / 仅看关注`；字段 `volatile` 热更；或写进它 `window.json` | Host Config + client | ✅ | 1–2 轮 |
| I2 | 已读/未读 | client 上报“当前打开/已打开会话”→ Host 清 `unread`/把 done→idle | client `sessions` | ✅ | 1 轮 |
| I3★ | 完成微光 / 精致胶囊 / 磁吸动画 | 若 R 已用它的窗口 → 直接自带；否则在自研 helper 补 | — | ✅ | 0（R）/1–2 轮（自研） |
| I4 | 卡片上审批/回答 | `ApprovalDesk` 模式（参考 dsh-island），把 pending 审批/提问映射到 peer/新字段，窗口按钮回写 Host | Host 事件+回写 | ✅ | 2–3 轮 |
| I5 | 关注星标 / 停止 | 见 R8 | — | ✅ | 1–2 轮 |
| I6★ | 多屏混合 DPI / 明暗主题 | 它的 `Native/Theme` 已实现 | — | ✅ | 0（R） |
| I7 | 调试开关 / 回退 | helper 编译失败自动回退自研；日志开关 config | — | ✅ | 1 轮 |
| I8 | 声音（等你+完成可配） | 已在 Config；接入 | — | ✅ | 0.5 轮 |

---

## 4. 依赖与开发顺序（必须按此排序，逐阶段可验证）

```
阶段0 兼容性闸门（不改 DSH）
  └ 0.1 vendor window/*.cs
  └ 0.2 本机 csc+WinMetadata 编译出 exe
  └ 0.3 手工造一份 snapshots/peers 测试数据，启动 exe 验证：Win10 能显示·不黑·动效在
   ↑ 闸门：编不过或起不来 → 停止 R 路线，转“继续完善自研 helper”（I3 自研版等）

阶段1 数据适配（一次重启验证）
  └ R3 Host 写 snapshots/peers（并行保留 state.json）
  └ R4 启动窗口
  └ 验收：它的窗口显示真实会话，状态/标题/时间正确

阶段2 交互 patch（一次重启验证）
  └ R5 打开会话 → /activate
  └ R6 时间倒序
  └ 验收：点击跳转、顺序=最近在前

阶段3 完善（按需，逐项小重启/热更）
  └ I1 设置页 → I2 已读未读 → I5 关注/停止 → I4 审批/回答 → I7 回退/日志 → I8 声音

阶段4 打包分发
  └ R9 files/license/README/tag/market
```

**排序理由**：先过“本机能不能编译/显示它窗口”的闸门（否则其余白做）；再补数据、再补交互、最后补体验与分发。每阶段独立可回退：窗口编不出 → 自动用自研 helper；交互不对 → 只改 patch。

---

## 5. 兼容性检查清单（阶段0 必过）
- [ ] `C:\Windows\System32\WinMetadata\Windows.Foundation.winmd`、`Windows.UI.winmd` 存在
- [ ] `Framework64\v4.0.30319\System.Runtime.WindowsRuntime.dll`、`System.Numerics.Vectors.dll` 存在
- [ ] `window/*.cs` 全量 vendor（含 `Ui/Theme/Native/app.manifest`）
- [ ] csc 编译 exit=0，产出 `helper.exe`
- [ ] Win10 启动：窗口出现、非黑、浅色、动效（转圈/落卡）正常、`window.log` 无致命异常
- [ ] 玻璃：`UseAcrylic` 返回 false 时自动降级，不崩

## 6. 冒烟测试（每阶段）
- 数据：新增/归档/完成/出错 是否会更新卡片；顺序是否最近在前；
- 交互：点击卡片是否跳会话；折叠/磁吸（若用它的窗口则其自带）；
- 稳定性：DSH 最小化/长时间运行无泄漏；helper 崩溃能否回退/重拉。

## 7. 回退与灰度
- 保留自研 `helper.cs` 与 `state.json`；Host 优先尝试 R（编译成功才用它的窗口），失败即回退。
- 插件卸载：删 `%LOCALAPPDATA%\dsh-session-board\` 与 `%USERPROFILE%\.dsh\dsh-session-board\`。

## 8. 风险登记
| 风险 | 影响 | 对策 |
|---|---|---|
| Win10 上它窗口起不来/黑屏 | R 路线受阻 | 阶段0 闸门先验；不行则回退自研 |
| WinRT 编译缺引用 | 编不出 | 按 build-window.ps1 引用；缺则回退 |
| 协议版本不一致 | 窗口不显示 | 严格 WriterSnapshot v2 / Peer v2 / mark 枚举 |
| 体积/编译耗时 | 首次慢 | hash 缓存、只在源码变更时编 |
| OpenSession/排序 patch 冲突上游 | 升级难 | 记录 patch 点，升级时重放 |
| Win10 无玻璃 | 观感 | 已知限制，浅色卡替代 |

---

## 9. 推荐
先做**阶段0（兼容性闸门）**：在本机把它的 `window/` 编出来、用测试数据跑起来。这步只动工作区，能立刻证明“本机兼容”，也决定后续走 R 还是回退自研完善。

---

## 10. 阶段 0 结果（2026-12-11）✅ 通过- vendor `window/` 全套（9 个 .cs + `app.manifest`）到 `helper/window/`；
- 本机 `csc` + `WinMetadata` 引用**编译成功**（`sb-window-test.exe` 160KB，exit 0）；
- 用手工 `snapshots/peers` 测试数据启动 → 窗口标题「会话看板」正常显示；
- 截图确认：**Win10 上浅色、不黑、按 mark 正确分组**（等你处理/出错/完成未读/运行中），玻璃自动降级为不透明（符合预期）。
- 结论：**R 路线在本机完全可行**，可进入阶段 1（Host 写 snapshots/peers）。

---

## 11. 实施进度（2026-12-11，阶段 1–3 已在本机落地）

- **阶段 1 ✅**：Host 写 `snapshots/dsh.json`(WriterSnapshot v2)+`peers/<id>.json`(PeerSnapshot v2)；Host 用 `csc+WinMetadata` 编译并 `--data` 拉起它的窗口；失败回退自研 helper。窗口显示真实会话（7 行）。
- **阶段 2 ✅**：`OpenSession` 补丁为写 `activate-request.json`，Host 轮询→抬窗→client `openSession`（端到端已验证）；窗口切到 **island 浮窗**（右上角 1528,49–1904,194）；排序为“组内按 lastActivityAt 倒序”。
- **阶段 3 ✅（Host 侧）**：点开完成会话清 unread；读取窗口 `stars/*.json` 回显⭐；首次默认 island。
- **Win10 限制**：无亚克力玻璃（Win11-only），浮窗为不透明/半透明纯色；动效（Composition）正常。
- **待办（可选）**：设置页（maxAgeHours/位置/声音/仅关注，需 Client JS+重启）；停止会话（需 turnId+watch requests）；浮窗“默认展开”样式；Win11 上可开玻璃。
