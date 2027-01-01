# 坦克动荡（Godot 4 C# 版）

> 开一间房，叫上朋友，在随机生成的迷宫里打一场会反弹的坦克大战。

**坦克动荡**是从 Unity 2022.3 项目迁移到 **Godot 4.7.2（.NET / C#）** 的 2D 多人坦克对战游戏。房主开房间，同一局域网里的朋友在“附近的房间”里点一下就能加入，也可以手动填入地址和端口；人不够，房主还能一键添加服务器控制的电脑玩家。每局开始，游戏会随机生成一张封闭的回廊迷宫，坦克在其中行驶、转动炮塔、发射会在墙壁之间反弹的炮弹；没有血量，一发命中即淘汰，最后活下来的那辆坦克就是赢家。

迁移自 `https://github.com/3297207993/tank.git`，玩法、数值、界面文案、局域网发现协议和基本同步思路都保留了下来，Unity 专属组件换成了 Godot 的等价实现。详细对照见 [迁移说明](docs/migration-from-unity.md)。

## 画面

| 主菜单 | 设置 |
| :---: | :---: |
| ![主菜单](docs/images/main_menu.png) | ![设置](docs/images/settings.png) |

| 加入房间 | 房间大厅 |
| :---: | :---: |
| ![加入房间](docs/images/join_room.png) | ![房间大厅](docs/images/lobby.png) |

| 战斗 | 计分板 |
| :---: | :---: |
| ![战斗](docs/images/gameplay.png) | ![计分板](docs/images/scoreboard.png) |

## 亮点

- **会反弹的炮弹**：子弹碰到墙完全弹性反射，不会消失；命中任意坦克（包括自己）即淘汰，30 秒后消失并返还 1 发弹药。
- **每局一张新地图**：5×5 到 19×19 的随机回廊迷宫，四周封闭、出生点保证互通。
- **局域网直连**：房主即服务器；ENet/UDP `7777` 联机，独立 UDP `47777` 组播 / 广播发现房间，报文格式与原项目一致。
- **电脑玩家随时凑局**：房主在大厅一键添加；AI 跑在服务器上，会用 Godot 内置 `AStar2D` 寻路、解算射击提前量、躲子弹。
- **三种战绩**：击杀、死亡、最终存活分开统计。
- **客户端预测 + 服务器校准**：移动采用“客户端本地立即响应 + 服务器 20Hz 快照校准”，操作跟手；炮塔、弹药、子弹位置由服务器同步。
- **完整设置**：按键改绑（键盘 + 鼠标左/中/右键，冲突自动交换）、主音量、窗口分辨率与全屏、中英文切换，自动保存。

## 一局怎么玩

1. 房主点 **开房间**，朋友点 **加入房间**：在“附近的房间”选房，或手动填地址和端口（默认 `7777`）。
2. 房主在大厅里可以 **添加电脑**、**踢出** 玩家；至少 2 名玩家后点 **开始**。
3. 战斗中：`W` / `S` 前进后退，`A` / `D` 转车身，`,` / `.` 转炮塔，`空格` 开火，`Esc` 开关大厅或在计分板打开时先关计分板。
4. 坦克被命中一次即淘汰；场上只剩 1 辆时本局结束，2 秒后自动重开新地图。
5. 计分板记录击杀、死亡和“最终存活”；只有房主点 **开始** 才会清零。

数值与边界规则（射速、弹药恢复、命中结算、断线处理等）保持与原版一致，详见 [架构与玩法](docs/architecture.md)。

## 快速开始

环境：**Godot 4.7.2 Mono**（.NET 8 SDK；本机路径示例：`D:\soft\Godot_v4.7.2-stable_mono_win64\`）。

1. 用 Godot 4.7.2 Mono 打开本目录，首次打开会自动导入资源并构建 C#。
2. 打开 `scenes/MainMenu.tscn`，按 **F5** 运行（主场景已设为它）。
3. 点 **开房间** 进入 `HostGame.tscn`，自动成为房主；点 **添加电脑** 或等朋友加入后点 **开始**。

一机多开测试：把项目目录复制一份（或直接运行两个进程：`Godot --path .`），一个点“开房间”，另一个点“加入房间”，在“附近的房间”点房主的房间，或手填 `127.0.0.1`、端口留空。联机需放行本机/局域网防火墙的 **UDP 7777**（游戏）和 **UDP 47777**（房间发现）。

命令行运行（PowerShell）：

```powershell
& 'D:\soft\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --path 'D:\develop\godot\tank-trouble'
```

## 自动化测试

所有测试都在本仓库内，不依赖额外的测试框架。

**单元测试（无头，20 项通过 / 1 项按条件跳过：计时、角度工具、地图数据/生成/编码、AStar2D 寻路、AI 提前量、发现协议、地址解析、网络报文、按键/音量/显示设置、坦克基础、子弹弹道等）**

```powershell
dotnet build TankTrouble.csproj
& 'D:\soft\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe' --headless --path . res://tests/TestRunner.tscn
```

**端到端场景（窗口模式，`tests/E2EAgent.cs`，由命令行参数 `--e2e=` 启用；平时不参与游戏）**

```powershell
# 截取各界面截图并走一遍开房 / 加电脑 / 开局
Godot --path . --resolution 1280x720 -- --e2e=ui_shots

# 真实按钮与键鼠事件：改键、冲突交换、Esc、音量、全屏、分辨率下拉、语言、大厅/计分板互斥、踢电脑、真实按键驾驶
Godot --path . --resolution 1280x720 -- --e2e=ui_actions

# 联机（两个进程）：LAN 搜房 → 加入 → 开局 → 移动/炮塔/开火同步 → 命中/战绩/2 秒重开 → 房主离开回菜单
Godot --path . --resolution 1280x720 -- --e2e=net_host
Godot --path . --resolution 1280x720 -- --e2e=net_client

# 中途加入：客户端在对局中加入先观战，下一局获得自己的坦克；房主真实踢人
Godot --path . --resolution 1280x720 -- --e2e=net_host_late
Godot --path . --resolution 1280x720 -- --e2e=net_late

# 手动地址加入（端口留空用默认 7777）+ 客户端主动退出大厅
Godot --path . --resolution 1280x720 -- --e2e=net_host_leave
Godot --path . --resolution 1280x720 -- --e2e=net_client_leave

# 电脑玩家对战模拟（可加 --ai-debug 打印决策依据）
Godot --headless --path . -- --e2e=ai_sim --bots=2 --seconds=30
```

详细说明见 [开发与调试](docs/development.md)。

## GitHub Actions 流水线

`.github/workflows/` 下有两条工作流，`.github/actions/setup-godot/` 是共用的 Godot 安装 Action（下载 Godot 4.7.2 Mono Linux 编辑器与 Mono 导出模板，并按版本缓存）：

- **CI**（`ci.yml`：push 到 `main`、PR、手动触发）：在 `ubuntu-latest` 上安装 .NET 8 与 Godot 4.7.2 Mono，构建 C#、无头导入资源、运行 `tests/TestRunner.tscn` 单元测试；非 PR 触发时还会按 `export_presets.cfg` 导出 **Windows x86_64** 与 **Linux x86_64** 压缩包并作为 Artifact 上传（保留 7 天）。
- **Release**（`release.yml`：推送 `v*` 标签，或手动触发）：先调用 CI 跑完测试与导出，全部通过后用 `gh release` 创建 GitHub Release 并附上两个平台的压缩包。手动触发不会创建 Release，只上传 Artifact。

发布一个版本：

```powershell
git tag v1.0.0
git push origin v1.0.0
```

导出预设见 `export_presets.cfg`（`Windows Desktop` 与 `Linux`）。CI 在 Linux 上导出 Windows 包，所以关闭了 `application/modify_resources`（不向 exe 写入图标 / 版本资源，也不需要 rcedit）；如需自定义 exe 图标，可在 Windows 本机安装 4.7.2 Mono 导出模板后从编辑器导出。

## 目录结构

```text
project.godot             Godot 工程配置（主场景、自动加载、输入无关的物理/显示参数）
TankTrouble.csproj        C# 工程（Godot.NET.Sdk 4.7.2，net8.0）
TankTrouble.sln           C# 解决方案（Godot .NET 导出必需；缺少它导出时会跳过 dotnet publish，导出包启动即崩溃）
export_presets.cfg        导出预设：Windows Desktop（x86_64）与 Linux（x86_64）
.github/
  actions/setup-godot/    安装并缓存 Godot Mono 编辑器与导出模板的复合 Action
  workflows/ci.yml        构建 + 无头单元测试 + 导出（push 到 main / PR / 手动）
  workflows/release.yml   推送 v* 标签时调用 CI 并发布 GitHub Release
addons/godot_ai/          Godot AI MCP 插件（开发辅助，MIT 许可；随项目加载，对局和导出包中不参与游戏）
scenes/
  MainMenu.tscn           主菜单（原生节点树 + 实例化 SettingsOverlay）
  JoinRoom.tscn           加入房间（附近的房间 + 表单 + RoomBrowser）
  HostGame.tscn           房主 / 客户端共用场景（实例化顶部栏 / 大厅 / 计分板）
  ui/                     原生 UI 子场景：SettingsOverlay、TopBar、Lobby、Scoreboard、
                          PlayerRow、ScoreRow、RoomRow、ResolutionOption
  gameplay/               原生玩法场景：Tank、CommonBullet、Roadblock、Explosion
ui/
  theme/tank_theme.tres   原生 Theme：颜色、字体、StyleBox 与控件样式变体
scripts/
  Autoload/NetworkSession.cs   ENet 传输、连接生命周期、加入握手
  Core/                       TimeGate/Timed、设置存储、文本/数学工具
  Network/                    ServerAddress、DiscoveryProtocol/Channel、RoomBeacon、RoomBrowser
  Gameplay/                   MapDataContainer/MapGenerator/MapCodec/WallGeometry、TankController、
                              BulletController/CommonBulletController/BulletBallistics、AiTankController/AiNavigation、
                              ExplosionEffect、SelfDestroy
  Game/                       GameController（服务器权威对局/同步）、GameData、GamePayloadCodec
  UI/                         Localization、InputBindings/SoundSettings/DisplaySettings、
                              MainMenuController、SettingsOverlay、JoinRoomView、LobbyView、
                              ScoreboardView、TopBarView，以及行脚本 RoomRow/PlayerRow/ScoreRow
assets/
  art/                        坦克机身/炮塔、墙、爆炸粒子贴图（来自原 Unity 项目）
  audio/explosion.mp3         爆炸音效
  fonts/STKAITI.ttf           界面与名字标签字体
  ui/                         主菜单封面、悬停底图、顶部栏图标、滑块拖动手柄图标
tests/
  TestRunner.cs/.tscn         无头单元测试
  E2EAgent.cs                 端到端自动化驱动（仅带 --e2e= 参数时激活）
docs/                         架构、开发调试、Unity→Godot 迁移对照
```

## 技术栈

| 项 | 版本 / 说明 |
| --- | --- |
| 引擎 | Godot 4.7.2 Mono（Forward+，Windows D3D12） |
| 语言 | C# / .NET 8 |
| 场景 | 根场景 MainMenu / JoinRoom / HostGame + `scenes/ui/` 下 8 个 UI 子场景 + `scenes/gameplay/` 下 4 个玩法场景 |
| 网络 | ENetMultiplayerPeer + `[Rpc]`；逻辑玩家 id（房主 1、真人 2..N、电脑 `2^63+`） |
| 物理 | Godot 2D 物理（CharacterBody2D 碰撞移动、StaticBody2D 墙、DirectSpaceState 查询）+ 自研子弹弹道 |
| UI | 原生 `.tscn` 节点树 + `ui/theme/tank_theme.tres` Theme；C# 只做文案 / 数据绑定与交互 |
| 设置存储 | `user://settings.cfg`（ConfigFile，`tank.*` 键） |
| 局域网发现 | UDP 47777 + 组播 239.255.42.99 + 每网卡定向广播（协议与原项目一致） |

## 文档

- [架构与玩法](docs/architecture.md)
- [开发与调试](docs/development.md)
- [Unity → Godot 迁移说明](docs/migration-from-unity.md)

## 迁移状态与已知限制

- 游戏本体、联机、UI、设置、AI、局域网发现和自动化测试均已在本机验证通过（测试记录见 [开发与调试](docs/development.md)）。
- 导出包由 GitHub Actions（`ci.yml` / `release.yml`）在 Linux 上使用 4.7.2 Mono 导出模板构建。C# 导出必须带 `TankTrouble.sln`（Godot 据此执行 `dotnet publish` 生成 `data_TankTrouble_<平台>_x86_64/` 程序集目录），CI 的「校验导出产物」步骤会检查该目录；缺少它时 Godot 仍返回 0 但导出包启动即崩溃。
- 没有在真正跨机器的局域网 / 防火墙环境下实测（本机多进程下走通了多网卡组播发现、回环发现和手动地址两条路径）。
- 电脑玩家的调试用 Gizmos 未移植，改为 `--ai-debug` 日志（每秒打印目标、遮挡、提前量、开火条件）。
- 迁移过程中修正的两处原实现问题：① 移动增量改为可靠传输，避免原 `FixedNetworkTransform` 丢包后 tick 永远追不上导致的持续偏移；② 坦克原地转向不再被“下一小步是否会碰墙”的检测卡死（原实现搬到 CharacterBody2D 后会让电脑玩家贴墙转不了身）。
