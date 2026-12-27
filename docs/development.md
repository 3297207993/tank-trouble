# 开发与调试

## 环境

| 项 | 要求 |
| --- | --- |
| 引擎 | Godot 4.7.2 Mono（`Godot_v4.7.2-stable_mono_win64`） |
| SDK | .NET SDK 9（工程目标框架 `net8.0`，`Godot.NET.Sdk/4.7.2`） |
| 平台 | Windows（工程按 D3D12 / Forward+ 配置；其他平台未验证） |

首次用编辑器打开工程时 Godot 会自动：

1. 生成 `.godot/` 导入缓存（纹理、音频、字体）；
2. 解析 `scenes/*.tscn` 里引用的 C# 脚本并构建 `TankTrouble.csproj`。

也可以命令行完成构建和导入：

```powershell
dotnet build TankTrouble.csproj
& 'D:\soft\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe' --headless --path . --import
```

## 运行

1. 打开 `scenes/MainMenu.tscn`，按 **F5**（或直接运行工程，主场景已配置）。
2. 房主：点 **开房间** → 进入 `HostGame.tscn`，0.1 秒后 ENet 服务器开始监听 `0.0.0.0:7777`，并启动 `RoomBeacon`。
3. 客户端：另开一个进程 → **加入房间** → 在“附近的房间”点房主的房间（也可以手填 `127.0.0.1`，端口留空 = 7777），填名字 → **确定**。

命令行直接运行：

```powershell
& 'D:\soft\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' --path .
```

### 一机多开

Godot 没有 ParrelSync 这类克隆工具，但可以直接启动多个进程连同一个工程目录（各自独立进程、独立 ENet 连接）：

```powershell
Start-Process 'D:\soft\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' -ArgumentList '--path','D:\develop\godot\tank-trouble'
Start-Process 'D:\soft\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe' -ArgumentList '--path','D:\develop\godot\tank-trouble'
```

同一台机器上的发现通道多个进程共享 `47777`（`ReuseAddress` + 组播回环），一般能互相搜到；搜不到就用 `127.0.0.1` 直接加入。客户端和房主也可以是同一份导出包开两个进程。

### 局域网联机

- 房主监听 `0.0.0.0:7777`，客户端直连房主 `7777`（ENet 基于 UDP）。
- 房间发现走独立 UDP `47777`（组播 `239.255.42.99` + 各网段定向广播）。
- Windows 防火墙首次运行会询问入站放行，需允许 **专用网络** 的 UDP `7777` 和 `47777`；或手动添加入站规则。
- 公共 Wi-Fi 开启客户端隔离（AP isolation）时发现和直连都会失败，用手机热点或关闭隔离。
- 域名地址会在后台线程 `Dns.GetHostAddresses` 解析，优先 IPv4；地址栏支持 `example.com:7788`、`http://host:port/path`、`[::1]:7788` 等写法。

## 自动化测试

### 1. 单元测试（无头）

```powershell
& 'D:\soft\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe' --headless --path . res://tests/TestRunner.tscn
```

`tests/TestRunner.cs` 使用独立设置文件 `user://settings.test.cfg`，跑完自动清理，不会改动玩家的 `user://settings.cfg`。退出码 0 表示全部通过。

覆盖范围（对应原项目 `Assets/Tests`，并补充了迁移新增的模块）：

- `TimeGate` / `Timed<T>` 计时语义；`MathUtil.SignedAngle` 角度符号（左/右/斜向）；
- `MapDataContainer` 尺寸、四方向读写、共享墙、边界墙、`ForEach`、连通性（含绕墙、封死格子、整面隔断）；
- `MapCodec` 编解码往返；`WallGeometry` 墙矩形生成、子弹撞墙反射与速度守恒、圆与旋转矩形相交；
- `MapGenerator` 坐标换算、`GenerateMap` 多随机种子下尺寸 5..19、出生格唯一且互通、四周封闭；
- `AiNavigation`（内置 `AStar2D` 格子图；直线走廊、绕墙不穿墙、目标不可达停在最近格、拉直回调、路点消费、清空）；
- `AiTankController.SolveIntercept` 提前量解算（静止 / 移动目标 / 无解）；
- `DiscoveryProtocol` 报文往返、长中文名字 64 字节截断、错误 magic/版本/类型、截断包拒绝；`ServerAddress` 地址与端口解析；`TextUtil.ClampName`；
- `GamePayloadCodec`：玩家列表、开局载荷、完整状态、子弹快照的二进制往返（含高位电脑 id）；
- `InputBindings` 默认键、改绑、冲突交换、拒绝 Esc / None、鼠标键绑定与持久化、`BindKey` 序列化；
- `SoundSettings` 默认音量、夹取、Master 总线 dB、持久化；`DisplaySettings` 去重排序、最接近分辨率、可选列表、全屏切换、非法值拒绝、恢复默认与持久化（无头模式只有一个可选分辨率时有一项按原测试逻辑跳过）；
- `TankController` 初始弹药、子弹速度 / 寿命、生成前写入名字与 64 字节截断；名字标签偏移；
- 子弹初速度与朝向、无墙匀速、撞墙反射；`SelfDestroy` 到点销毁（异步）。

最近一次本机运行结果：**20 passed, 0 failed, 1 skipped**（跳过项为无头模式只有一个可选分辨率，无法测试“切换到另一个分辨率”）。

### 2. 端到端场景（窗口模式，`tests/E2EAgent.cs`）

`E2EAgent` 注册为自动加载节点，只有命令行 `--` 之后带 `--e2e=<mode>` 才会运行；正常情况下对游戏零影响。截图保存在 `tests/screenshots/`（已被 `.gitignore` 忽略）。

| 模式 | 启动方式 | 验证内容 |
| --- | --- | --- |
| `ui_shots` | 单进程 `--e2e=ui_shots` | 主菜单、设置、加入房间、房主大厅、加电脑、开局、战斗、计分板、对局中大厅截图；房主加 2 个电脑并开局 |
| `ui_actions` | 单进程 `--e2e=ui_actions` | 使用独立设置文件；真实按下按钮与注入键鼠事件：打开设置、改绑为 Q、冲突交换、Esc 取消改绑、恢复默认、音量滑块、全屏切换、分辨率下拉展开 / 选中 / 收起、关闭设置、中英文切换、开房间、Esc 开关大厅、加电脑、踢电脑、开始游戏、按住 A 键真实驾驶转向、顶部栏 / 大厅 / 计分板互斥、退出回主菜单 |
| `net_host` + `net_client` | 先启动 host，约 2 秒后启动 client | 客户端通过 LAN 发现搜到房主并点选房间 → 填表 → 加入 → 完整状态 → 开局；客户端开火、转向炮塔、驾驶，房主端确认收到移动 tick、炮塔角度、弹药扣减、服务器生成子弹；服务器合成命中淘汰客户端并验证击杀 / 死亡 / 爆炸 / 2 秒后重开 / 存活 +1；客户端同步进入下一局并重生；房主离开后客户端自动回主菜单 |
| `net_host_late` + `net_late` | 先启动 host_late，约 3 秒后启动 late | 房主与电脑先开局；新客户端中途加入拿到完整状态（3 名玩家、2 辆坦克、无自己坦克）先观战；下一局获得自己的坦克；房主 `KickPlayer` 真实踢人后客户端回主菜单，房主端列表与坦克移除 |
| `net_host_leave` + `net_client_leave` | 先启动 host_leave，约 2 秒后启动 client_leave | 手动填 `127.0.0.1`、端口留空（默认 7777）加入；客户端在大厅点“退出”回主菜单，房主端玩家列表移除该玩家 |
| `ai_sim` | 单进程 `--e2e=ai_sim --bots=2 --seconds=30`（可加 `--seed=`、`--ai-debug`） | 电脑玩家对战模拟；每秒打印各坦克位置、炮塔、弹药、列表战绩，`--ai-debug` 额外打印每台电脑的决策依据 |

PowerShell 示例（联机两个进程）：

```powershell
$godot = 'D:\soft\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe'
$host = Start-Process $godot -ArgumentList '--path','D:\develop\godot\tank-trouble','--resolution','1280x720','--','--e2e=net_host' -PassThru -RedirectStandardOutput tests\net_host.log -RedirectStandardError tests\net_host.err
Start-Sleep -Seconds 2
$client = Start-Process $godot -ArgumentList '--path','D:\develop\godot\tank-trouble','--resolution','1280x720','--','--e2e=net_client' -PassThru -RedirectStandardOutput tests\net_client.log -RedirectStandardError tests\net_client.err
$host.WaitForExit(); $client.WaitForExit()
Get-Content tests\net_host.log, tests\net_client.log | Select-String '\[E2E\]'
```

最近一次本机回归结果（2026-12-27）：`TestRunner` 19 通过 / 1 跳过；`ui_shots`、`ui_actions`、`net_host` + `net_client`、`net_host_late` + `net_late`、`net_host_leave` + `net_client_leave` 全部 PASS（两个进程退出码均为 0）。

`ui_actions` 会把设置切到 `user://settings.e2e.cfg` 并在结束时删除；其余场景不改设置。联机场景的截图（`net_*.png`）也会保存在 `tests/screenshots/`。

### 3. 手动回归清单（自动化覆盖不到的部分）

- [ ] 两台真实机器在同一局域网内互相发现并加入；防火墙放行 UDP `7777` / `47777`。
- [ ] 主菜单、设置面板、加入房间、大厅、计分板在 16:10 / 21:9 窗口比例下排版正常（`canvas_items` + `expand` 拉伸）。
- [ ] 鼠标悬停主菜单文字链接显示渐变底图、按钮悬停 / 按下颜色与原版一致。
- [ ] 键盘各操作改绑后实际驾驶生效（自动化只覆盖了默认键 A 的转向与改绑数据）。
- [ ] 爆炸音效音量随主音量滑块变化；0% 时静音。
- [ ] 发布构建：从 `v*` 标签触发的 Release 下载 Windows 包，开两个进程联机。

## 构建与导出

- 导出预设写在 `export_presets.cfg`：`Windows Desktop`（x86_64，输出 `build/windows/TankTrouble.exe`）与 `Linux`（x86_64，输出 `build/linux/TankTrouble.x86_64`）；不需要区分服务器包和客户端包。
- **`TankTrouble.sln` 是 C# 导出必需的**：Godot 的 .NET 导出插件只在检测到解决方案文件时才执行 `dotnet publish`，把程序集和 .NET 运行时输出到 `data_TankTrouble_<平台>_x86_64/`（Linux 平台名是 `linuxbsd`）。缺少 `.sln` 时 `--export-release` 仍返回 0，但导出包只有 `.exe`/`.pck`，启动即崩溃。CI 的「校验导出产物」步骤会检查 `data_*/TankTrouble.dll` 是否存在。
- 本机未把导出模板安装到标准目录，需要时可安装 **Godot 4.7.2 Mono 导出模板**（编辑器 `Editor > Manage Export Templates`，或把 `Godot_v4.7.2-stable_mono_export_templates.tpz` 里的 `templates` 目录解压到 `%APPDATA%\Godot\export_templates\4.7.2.stable.mono\`）。
- 命令行导出示例（模板安装后；先构建 Debug 供编辑器侧加载脚本，`--export-release` 时 Godot 会自己以 `ExportRelease` 配置执行 `dotnet publish`）：

```powershell
dotnet build TankTrouble.csproj -c Debug
& 'D:\soft\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe' --headless --path . --import
& 'D:\soft\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe' --headless --path . --export-release 'Windows Desktop' build/windows/TankTrouble.exe
& 'D:\soft\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe' --headless --path . --export-release 'Linux' build/linux/TankTrouble.x86_64
```

- CI/CD：`.github/workflows/ci.yml` 在 push 到 `main` / PR 时构建并运行无头单元测试，非 PR 触发时额外导出 Windows 与 Linux 压缩包上传为 Artifact；`.github/workflows/release.yml` 在推送 `v*` 标签时调用 CI，并把两个压缩包附到 GitHub Release（详见 README「GitHub Actions 流水线」）。

- 任何端都通过同一份 `HostGame.tscn` 进入对局；没有“专用服务器”场景。
- `application/run` 未限制后台行为，窗口失焦后 ENet 仍继续联网（Godot 默认不暂停）。

## 调试

### 日志

- 网络：`[Net]`（连接、加入请求、断开、超时）、`[Game]`（玩家加入、开局、局号、命中、状态快照）、`[AI]`（电脑玩家开始行动）。
- 电脑玩家决策：`--e2e=ai_sim --ai-debug` 输出 `[AI-DBG]` 与 `[AI-FIRE]`。
- 联机测试可加 `--verbose` 查看引擎底层日志，或在 `GameController` 的 RPC 中打断点。

### 常用排查位置

| 现象 | 先看 |
| --- | --- |
| 客户端点确定没反应 / 连接失败 | `JoinRoomView.RefreshInputState / Connect`、`NetworkSession.BeginClientJoin / OnConnectionFailed`（8 秒超时） |
| 客户端卡在“正在连接” | 房主是否已 `StartHost`（端口被占用时大厅会提示开房失败）、防火墙 UDP 7777；`NetworkSession` 的 `RequestJoinRpc / EnterGameRpc` 日志 |
| 进游戏后大厅为空 | `GameController.ClientReadyRpc / BuildFullStatePayload / ApplyFullState`、`_notReadyPeers` 是否仍包含该连接 |
| 开局没地图 / 客户端看不到墙 | `GameController.StartRound / ApplyRoundPayload`、`MapGenerator.BuildWallsFromMap`、`MapCodec` |
| 坦克不动 | 本机输入看 `TankController._PhysicsProcess` / `ApplyDrive`；远程看 `RequestMoveRpc → ServerReceiveIncrement → TankSnapshotRpc → ApplyTankSnapshot` |
| 炮塔朝向不同步 | `TankController.ApplyTurret / ServerApplyTurretDirection / ApplyTurretAngleFromServer`、`BroadcastTurretAngle` 的 20Hz + 0.25 秒兜底 |
| 子弹不反弹 / 穿墙 | `WallGeometry.BuildWallRects / ResolveCircleWalls`、`MapGenerator.WallRects` 是否与 `CurrentMap` 同步 |
| 电脑不动 / 不开火 | `--e2e=ai_sim --ai-debug`；确认 `AiTankController.Initialize` 拿到 `TurretPivot`、在服务器运行；`IsShotPathClear / MuzzleSafe / CanMove` |
| 击杀 / 死亡不对 | `GameController.OnBulletHitTank`、`ChangeStats`、`[Game] 子弹 ... 命中坦克 ...` 日志 |
| 最终存活不对 | `GameController._Process` 的 `_endRoundScheduled`、`AwardSurvivals`、`ScheduleEndRound` |
| 改键不生效 / 设置没保存 | `InputBindings`、`SettingsOverlay.TryHandleCaptureInput`、`user://settings.cfg` |

`user://` 在 Windows 上通常位于 `%APPDATA%\Godot\app_userdata\<项目名>\`，设置文件为 `settings.cfg`。

## 代码约定

- 编码 UTF-8；注释用中文；命名空间统一 `TankTrouble`。
- 有符号夹角统一用 `MathUtil.SignedAngle`（内部 `atan2(cross, dot)`），不要假设 `Vector2.AngleTo` 是无符号角；Godot 4.7 里 `AngleTo` 返回有符号角，角度容差比较要取 `Mathf.Abs`。
- 服务器专属逻辑显式 `IsServer` 判断；客户端请求一律走 `GameController` 上的 `[Rpc(AnyPeer)]` 并由服务器用 `Multiplayer.GetRemoteSenderId()` 解析到发送者自己的坦克，不信任客户端传入的玩家 id。
- 服务器 → 客户端的状态 RPC 标记 `RpcMode.Authority` 且 `CallLocal = false`：服务器先改本地状态，再用 `SendToReady` 逐个 `RpcId(peer, ...)` 发给“已进入 HostGame 且就绪”的客户端；`_notReadyPeers` 里的连接不会收到。
- 高频、可丢的状态（坦克快照、子弹快照）用 `Unreliable`；其余用 `Reliable`。所有与局相关的 RPC 都带 `roundId`，客户端丢弃旧局残留包。
- 物理回调（子弹 `_PhysicsProcess` 里命中 / 销毁）中不要立刻 `RemoveChild` 物理体：先改字典与 `IsAlive`、隐藏并 `QueueFree()`；回合重置等非物理上下文再同步移除旧节点。
- 新增网络状态时同步修改 `GamePayloadCodec` 并在 `TestRunner.TestGamePayloadCodec` 补往返测试。
- UI 布局与视觉在 `.tscn` 和 `ui/theme/tank_theme.tres` 中维护：静态节点直接放在原生场景里，脚本用 `%UniqueName` 绑定（场景节点的 “Access as Unique Name”）；颜色 / 字体 / StyleBox 优先做成 Theme 变体并用 `theme_type_variation` 切换。动态列表（房间、玩家、计分行、分辨率选项）分别实例化 `scenes/ui/RoomRow.tscn`、`PlayerRow.tscn`、`ScoreRow.tscn`、`ResolutionOption.tscn`，行脚本只负责绑定数据。需要自动化测试的控件仍沿用原唯一名（`Key_<Action>`、`VolumeSlider`、`ResolutionDropdown`、`RoomList`、`Kick` 等），改名时同步更新 `tests/E2EAgent.cs`。
- 新增操作项时：`GameAction` 枚举末尾追加、`InputBindings.DefaultKeys` 补默认键、`Localization` 补 `settings.action.*`、`SettingsOverlay.ActionTextKeys` 补映射。
- 玩法对象使用 `scenes/gameplay/` 下的原生场景：`Tank.tscn`、`CommonBullet.tscn`、`Roadblock.tscn`、`Explosion.tscn`。脚本按固定子节点名绑定（`Body` / `Hull` / `TurretPivot` / `TurretVisual` / `NameTagAnchor/NameTag` / `Visual` / 各粒子节点），改名时同步修改对应脚本；贴图缩放、碰撞体尺寸、粒子参数、音效等外观配置直接改场景。名字标签用 `RemoteTransform2D` 原生跟随坦克位置，脚本只在生成时计算一次字号与居中偏移，不在每帧移动标签。
- 移动 / 重置相关的关键约束：`TankController.Configure` / `BulletController.Configure` 必须在 `AddChild` 之前调用；`MapGenerator` 在 `GameController._Ready` 中先 `AddChild` 再使用；`ShowLobby` / `ShowScoreboard` 统一走 `GameController` 保持顶部栏互斥。
