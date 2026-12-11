# DSH 会话浮窗 · 灵动岛（dsh-session-board）

跨工作区聚合 DeepSeek Harness 会话状态的 **Windows 桌面浮窗/灵动岛**。形态参考 session-board（克劳德之窗），窗口用原生 .NET/WPF + Windows.UI.Composition 实现，**不依赖 Electron**、不下载额外运行时（首次运行用系统自带 `csc.exe` 编译原生窗口）。

## 收录声明

本项目授权 [DSH Plugin](https://dsh-plugin.org/) 收录本仓库，并在该站展示插件信息。

## 截图

![灵动岛（右上角常驻，悬浮展开）](docs/images/island.png)

![会话列表 / 整窗看板（等你处理 / 出错 / 完成未读 / 运行中）](docs/images/board.png)

> 截图为演示数据（示例任务 A/B/C/D），非真实会话。

## 功能

- **浮窗胶囊（灵动岛）/ 整窗看板** 两种形态，可切换；
- 跨工作区聚合会话，按 **等你处理 / 出错 / 完成未读 / 运行中 / 已停** 分组，组内按最近活动时间排序；
- 鼠标停在铃铛（会话图标）**0.5s 临时预览**、移开收起；**点击固定**；
- 点击卡片 → 回到对应会话；支持关注（星标）、“只看关注”、已读清理；
- **识别审批请求**：需要批准时该会话进入“等你处理”并显示「需要批准：原因/工具名」，批准/拒绝后自动恢复；
- 相对时间、状态图标、落卡/转圈/打勾/脉冲/抖动等动效；
- DSH `设置 › 灵动岛设置`：**启用/停用**、隐藏时长、显示条数、提示音、只看关注、窗口形态、停靠位置。

## 安装

### DSH Desktop（推荐）
侧栏「插件 → 添加插件」，选择本目录或输入 GitHub 仓库地址，启用后**完全退出并重开 Harness**。

### 命令行（Web profile）
```sh
dsh plugin --profile web add github:yecilx-design/dsh-session-board
dsh plugin --profile web add github:yecilx-design/dsh-session-board#v0.1.2   # 锁定版本
```
npm 已发布：`dsh plugin --profile web add @yecilx-design/dsh-session-board`

## 环境要求

- **Windows 10/11**（原生浮窗仅 Windows；`package.json` 已声明 `os: win32`）
- **.NET Framework 4.8** + 系统 `csc.exe`（Win10/11 自带）
- DSH 0.2.2 系列；Node ≥ 22
- 首次启动会用 `csc + WinMetadata` 编译 `helper/window/` 到 `%LOCALAPPDATA%\dsh-session-board\sessionboard.exe`（几秒）。编译失败会自动回退到内置的简易 WPF helper。

> Win10 无系统亚克力玻璃（`DWM backdrop` 为 Win11 22H2+ 能力），浮窗为近不透明纯色；动效正常。

## 卸载

插件页卸载 → 重启；删除 `%USERPROFILE%\.dsh\dsh-session-board\` 与 `%LOCALAPPDATA%\dsh-session-board\`。

## 许可证与第三方

- 本项目：MIT（见 [LICENSE](./LICENSE)）。
- `helper/window/` 派生自 session-board（克劳德之窗，MIT，Copyright (c) 2026 ROTl24），详见 [THIRD_PARTY_NOTICES.md](./THIRD_PARTY_NOTICES.md)。
