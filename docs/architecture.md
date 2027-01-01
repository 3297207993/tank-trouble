# 架构与玩法

## 一句话

三个场景（主菜单 / 加入房间 / 对局）、一套 ENet 客户端-服务器模型、两类参与者（真人玩家和服务器端电脑玩家）。所有战斗判定都在服务器上完成，客户端负责输入、本地预测和表现。

```mermaid
flowchart LR
    M["MainMenu.tscn<br/>主菜单"] -->|开房间| H["HostGame.tscn<br/>房主 = 服务器"]
    M -->|加入房间| J["JoinRoom.tscn<br/>附近的房间 + 表单"]
    J -->|加入请求被批准| H
    H -->|房主点“开始”| G["同一场景内的战斗"]
    G -->|只剩 1 辆坦克，2 秒后| G
```

## 场景与启动流程

| 场景 | 根脚本 | 作用 |
| --- | --- | --- |
| `scenes/MainMenu.tscn` | `MainMenuController` | 主菜单、语言切换、设置面板（按键 / 音量 / 分辨率 / 全屏） |
| `scenes/JoinRoom.tscn` | `JoinRoomView` + 子节点 `RoomBrowser` | 搜索局域网房间、校验名字 / 地址 / 端口、发起连接 |
| `scenes/HostGame.tscn` | `GameController` | 房主 / 客户端共用：实例化顶部栏、大厅、计分板，负责联机与对局 |

`HostGame.tscn` 包含 `World`、`Camera2D` 与 `UI(CanvasLayer)`；`UI` 下直接实例化 `scenes/ui/TopBar.tscn`、`Lobby.tscn`、`Scoreboard.tscn`（分别由 `TopBarView` / `LobbyView` / `ScoreboardView` 绑定），`GameController` 负责调度。`MainMenu.tscn` 与 `JoinRoom.tscn` 同样直接包含完整的原生节点树，不依赖脚本临时拼装控件。

对局中反复生成的玩法对象也都是原生场景，放在 `scenes/gameplay/`：

| 场景 | 根脚本 | 场景内节点 |
| --- | --- | --- |
| `scenes/gameplay/Tank.tscn` | `TankController` | `Body`（1.3×1.5 矩形碰撞体）、`Hull` / `TurretVisual` 贴图、`TurretPivot`、`NameTagAnchor/NameTag`（`RemoteTransform2D` 原生跟随坦克位置） |
| `scenes/gameplay/CommonBullet.tscn` | `CommonBulletController` | `Visual`（半径 0.15 的圆形 `Polygon2D`） |
| `scenes/gameplay/Roadblock.tscn` | — | `Collision`（0.2×3 碰撞体，层 1）、`Sprite`（`wall.png`） |
| `scenes/gameplay/Explosion.tscn` | `ExplosionEffect` | 6 层 `CPUParticles2D`、`ExplosionAudio`、`SelfDestroy` |

`GameController` 在回合开始时创建 `MapGenerator` 并实例化 `Tank.tscn` / `CommonBullet.tscn` / `Explosion.tscn`，`MapGenerator` 按墙边实例化 `Roadblock.tscn`；脚本只负责设置位置、身份与同步参数，不再在代码里拼节点。

### 加入握手

```mermaid
sequenceDiagram
    participant C as 客户端
    participant J as JoinRoom.tscn
    participant S as 房主 NetworkSession
    participant H as 房主 GameController
    C->>J: 填名字/地址/端口，点“确定”（或点附近的房间回填）
    J->>S: ENet CreateClient → ConnectedToServer
    C->>S: RequestJoinRpc(name)（/root/NetworkSession）
    S->>H: ClientJoinRequested(peerId, name)
    H->>H: 分配逻辑玩家 id（2、3…），加入玩家列表，广播给已就绪客户端
    H->>C: EnterGameRpc(逻辑 id)
    C->>C: 切换到 HostGame.tscn
    C->>H: ClientReadyRpc()
    H->>C: FullStateRpc(玩家列表 + 是否开局 + 当前局地图 / 坦克 / 子弹)
    Note over C: 对局中途加入：先观战，下一局获得自己的坦克
```

- 每个 ENet 连接（peer id）映射到一个逻辑玩家 id：房主固定 `1`，真人从 `2` 递增，电脑玩家从 `1UL << 63` 递增，与原项目一致。
- 房主用 `_notReadyPeers` 记录“已连接但还没进入 HostGame”的客户端，避免在它们尚未加载场景时发送 RPC 导致丢失。
- 逻辑玩家 id 在 RPC 参数里以 `long` 传输（保留 64 位位模式），大批量数据统一走 `byte[]`（PackedByteArray）二进制报文，避免 Variant 对 64 位整数 / 结构的限制。

## 全局自动加载

| 名称 | 脚本 | 职责 |
| --- | --- | --- |
| `NetworkSession` | `scripts/Autoload/NetworkSession.cs` | ENet 传输、开房 / 连接 / 8 秒连接超时、断开事件分发、加入握手 RPC（`RequestJoinRpc` / `EnterGameRpc`）；启动时应用音量与显示设置 |
| `E2EAgent` | `tests/E2EAgent.cs` | 仅当命令行 `--e2e=...` 时激活的端到端测试驱动；平时 `_Ready` 直接返回，不参与游戏 |

## 房主（服务器）职责

- **玩家列表与战绩**（`GameController` 内的 `_roster`）：名字、击杀、死亡、存活、是否电脑；任何改动通过 `RosterRpc(byte[])` 全量同步，本地立刻触发 `RosterChanged` 刷新大厅 / 计分板。
- **开局 / 结算**：`RequestStartGame` → 清战绩（若点“开始”）→ 生成地图与出生格 → `RoundStartRpc(roundId, mapCodec, spawns)`；只剩 1 辆时预约 2 秒后的 `AwardSurvivals` + 下一局，中途点“开始”会取消预约。
- **开火**：`RequestFireRpc` → `TankController.TryFire` 检查弹药、从炮塔中心沿炮口射线（最多 1.2）确定生成点 → 生成子弹 → 扣弹药并预约 30 秒后 +1。
- **命中**：子弹在服务器 `_PhysicsProcess` 中按弹道推进并检测坦克 OBB；命中后更新战绩、移除子弹和坦克、广播 `TankDestroyedRpc`（客户端播放爆炸）、必要时预约重开。
- **状态广播**：20Hz 的坦克位置 / 朝向快照（Unreliable）、20Hz 的子弹位置 / 速度快照（Unreliable）、炮塔角度（变化时 20Hz + 0.25 秒兜底）、弹药变化、玩家列表。
- **房间公告**：`RoomBeacon` 子节点在 `StartHost` 成功后启动，每秒向组播地址和每个网段的定向广播发公告，并单播回应探测包。

## 客户端职责

- 本地真人坦克：直接读 `InputBindings.IsHeld` 驾驶 / 转炮塔 / 开火。
  - 驾驶每一步生成 `(worldDelta, rotDelta)` 增量：先本地应用（预测），再通过 `RequestMoveRpc` 上报服务器；服务器叠加后 20Hz 广播权威快照；客户端用快照覆盖车身，去掉 `tick <= 快照 tick` 的增量，再把未确认增量重新叠回去。
  - 炮塔转向本地立即应用，同时每个物理帧发 `RequestTurretRpc(±1)`；自己的炮塔忽略服务器回声，其他玩家炮塔按服务器广播角度显示。
  - 开火只发 `RequestFireRpc`，弹药数由服务器 `AmmoRpc` 同步。
- 其他坦克：直接用快照覆盖位置 / 朝向，炮塔按广播角度设置。
- 子弹：与服务器共用 `BulletBallistics` 本地推进和墙面反弹，每 0.05 秒用服务器快照校正位置 / 速度；命中、销毁、寿命只由服务器判定。
- 中途加入：`FullStateRpc` 一次性拿到玩家列表、地图、所有坦克（位置 / 朝向 / 炮塔 / 弹药）和所有子弹的当前状态；没有自己坦克，下一局开始时随 `RoundStartRpc` 获得。

## 玩法规则与数值

| 项 | 数值 / 规则 |
| --- | --- |
| 车身前进 / 后退速度 | 5 单位/秒 |
| 车身转向 / 炮塔转向 | 180°/秒 |
| 初始弹药 | 5 发 |
| 弹药恢复 | 开火 30 秒后 +1（坦克存活期间；坦克被毁则随对象取消） |
| 子弹速度 / 寿命 | 6 单位/秒 / 30 秒 |
| 子弹生成距离 | 炮口前最多 1.2 单位，途中先碰到墙或其他坦克则就近生成 |
| 子弹碰撞 | 半径 0.15；撞墙完全弹性反射；撞任意坦克（含射手自己）销毁并结算 |
| 地图格边长 | 3 单位，随机 5..19 × 5..19，至少容纳全部参与者出生格 |
| 坦克碰撞体 | 1.3 × 1.5 矩形（旋转跟随车身） |
| 一局结束延迟 | 只剩 1 辆后 2 秒；先结算最终存活，再重开地图 |
| 击杀 / 死亡 / 存活 | 击毁别人记击杀（自己打中自己不算）；被击毁的一律记死亡；切图前仍在场记最终存活 |
| 断线 / 被踢 | 移除列表与坦克，不计死亡、不计存活，不触发“只剩 1 辆”自动重开 |
| 电脑玩家 | 仅房主在大厅添加 / 踢出；默认名字“电脑 N”；与真人共用一套战绩与列表 |

Esc 键统一由 `GameController._Input` 处理：计分板打开时先关计分板；否则切换大厅显示。大厅打开时顶部栏隐藏，打开计分板也会隐藏顶部栏。开局前大厅为不透明蓝底；开局后打开大厅为半透明压暗，能继续看到战局。

## 地图生成

- 坐标：Godot 标准 2D 坐标，y 轴向下；格子 `(x,y)` 中心 `((x+0.5)*3, (y+0.5)*3)`，`BlockDirection.Up` 是 `y-1` 方向。
- `MapDataContainer` 按“边”存墙：`data[2x]` 为竖边、`data[2x+1]` 为横边，相邻格共享一堵墙。
- 生成算法与原项目一致：随机尺寸 → 为每辆坦克挑选不重复出生格 → 全部边先设为墙 → BFS 检查出生格是否与第一个出生格互通 → 否则把所有墙按 10% 概率随机删掉再检查 → 连通后封闭四边。
- 路障：每条墙边实例化一个 `Roadblock.tscn`（`StaticBody2D` 碰撞体 0.2 × 3、层 1，`wall.png` 168×768 缩放 0.005 → 0.84×3.84；横向墙旋转 90°），是服务器开火射线和坦克碰撞的物理依据。
- `WallGeometry` 从地图数据算出 `WallRect` 列表，供子弹反射和后端逻辑使用，不依赖物理引擎。
- 相机：每局按地图世界尺寸 `(x*3, y*3)` 居中，`zoom = min(视口宽/地图宽, 视口高/地图高)`。

## 子弹物理

- `BulletBallistics.Step`：推进位置 → `WallGeometry.ResolveCircleWalls` 计算圆与墙矩形的最近点，推出重叠并沿法线反射（`v' = v - 2(v·n)n`），多步处理角落和重叠；大 dt 自动拆子步。
- 服务器 `BulletController._PhysicsProcess`：累计寿命到 30 秒 → `GameController.DespawnBullet`；之后逐个坦克做 `CircleIntersectsOrientedRect`（把子弹圆心变到坦克局部坐标后与半尺寸 `(0.65, 0.75)` 矩形比较），命中回调 `OnBulletHitTank`。
- 客户端不做寿命和命中判定，只等 `BulletRemoveRpc`。

## 电脑玩家 AI

`AiTankController` 完全跑在服务器上，移植自原项目，逻辑与常量保持一致：

- 每 0.08 秒感知：选最近且 `IsShotPathClear` 的敌人，全被挡时选最近的；目标不变时用两次采样差估算目标速度（Lerp 0.65，上限 6）。
- 每 0.06 秒判断直线子弹威胁（22 单位内、速度 > 0.5、未飞过自己、最近点 ≤ 0.9、到达时间 ≤ 1.15 秒），向垂直方向闪避 0.3 秒。
- 决策优先级：无弹药 → 远离；弹道被挡 → 绕行；距离 > 8.5 → 靠近；< 3.5 → 后撤；否则每 0.7~1.4 秒换向侧移绕圈。
- 寻路使用 Godot 内置 `AStar2D`（`AiNavigation`）：按当前地图的边墙数据把可通行格子连成图并缓存，地图切换时重建；目标不可达时取最近可达格；每 0.35 秒或目标偏移 > 1.22 时重算，用半径 0.95 的圆形投射把折线拉直；每 0.5 秒检测卡住并随机方向脱困 0.45 秒。
- 瞄准：从炮口前 1.2 的子弹实际生成点解二次方程求提前量（`AiTankController.SolveIntercept`），飞行时间 > 2.6 秒不开火；角度误差 ≤ 0.7°、弹道无遮挡、炮口 1.45 内无墙、冷却到期且弹药 > 0 时 `TryFire`。
- 物理查询改用 `PhysicsDirectSpaceState2D`：弹道 `IntersectRay`、移动 / 拉直 `CastMotion`（`CircleShape2D`）、炮口安全墙检测 `IntersectRay(mask=1)`。
- 开火冷却沿用原项目**源码里的 `FireCooldown = 1.0f`**（原 `docs/ai.md` 写的是 0.18 秒，与实际代码不一致，迁移以源码为准）。
- 原 Gizmos 调试线未移植；排查时可运行 `--e2e=ai_sim --ai-debug`，每个电脑玩家每秒打印目标、遮挡、提前量、角度误差、开火条件与路径点数。

## 界面与设置

- UI 使用 Godot 原生资源：根场景 `scenes/MainMenu.tscn`、`JoinRoom.tscn`、`HostGame.tscn` 与 `scenes/ui/` 下的子场景（`SettingsOverlay`、`TopBar`、`Lobby`、`Scoreboard`、`PlayerRow`、`ScoreRow`、`RoomRow`、`ResolutionOption`）直接描述节点树；配色、字体、StyleBox 与按钮 / 标签 / 面板样式变体集中在 `ui/theme/tank_theme.tres`。配色取自原 `TankTheme.uss`：深蓝卡片 `rgb(13,23,39)`、暖白文字 `rgb(244,239,228)`、琥珀强调 `rgb(242,181,68)`、危险色 `rgb(240,138,118)`。
- 脚本通过 `%UniqueName` 绑定需要刷新的控件（如 `%NewRoom`、`%Key_Forward`、`%RoomList`），运行时状态通过 `theme_type_variation` 切换（如按键按钮的 `KeyButton` / `KeyButtonCapturing`、大厅行的 `LobbyRowPanel` / `LobbyRowLocalPanel`、输入框的 `LineEditError`）。
- 中文字体使用 `STKAITI.ttf`（大厅 / 计分板标题通过 `FontVariation` 增加字距与微加粗）；计分数字、键帽与纯英文遥测码使用 `SystemFont`（优先 `Bahnschrift` / `Consolas`，回退 `Segoe UI` / `Arial`）。
- 主菜单：封面 `start_bg.png` 铺满裁切，左下竖排文字链接，悬停显示 `start_hover_bg.png` 横向渐变；语言子菜单（中文 / English）定义在主场景中，切换后立即刷新文案；设置浮层含按键改绑、音量滑块、分辨率下拉、窗口 / 全屏切换、恢复默认，分辨率选项按 `ResolutionOption.tscn` 动态实例化。
- 加入房间：附近的房间最多露两行并内部滚动；每个房间行由 `RoomRow.tscn` 实例化；房间按“大厅优先 → 人数多优先 → 房间名”排序；超过 4 秒没收到公告自动消失；点行回填地址端口。表单实时校验，地址自带端口时同步到端口栏；端口优先级：端口栏 > 地址里的端口 > 默认 7777。
- 大厅 / 计分板：采用“战术指挥舱”视觉（`TacticalFrame` 切角双层描边外框、`TacticalBackdrop` 网格雷达底纹、琥珀金主强调 + 青色本机状态色、语义图标 SVG）。每次玩家列表变化按 `PlayerRow.tscn` / `ScoreRow.tscn` 实例化新行（人数很少，无需虚拟列表复用），由行脚本填充数据，避免样式残留；`SyncHeaderAlignment` 让表头随 `ScrollContainer` 的内边距与滚动条占位自动对齐；对局中大厅主按钮变为“返回战局”，不会误触发重开清分。计分板排序仍为击杀降序 → 存活降序 → 死亡升序 → 玩家 id 升序。
- 设置存储：`user://settings.cfg`，键名沿用 `tank.input.<Action>`、`tank.sound.volume`、`tank.display.width/height/fullscreen`、`tank.language`。
- 显示设置：Godot 没有枚举显示器全部模式的 API，因此分辨率列表使用常见 16:9 / 16:10 分辨率按当前显示器尺寸过滤，并保证包含当前窗口分辨率；其余逻辑（去重排序、最接近 1920×1080、恢复默认、窗口 / 独占全屏）与原项目一致。

## 局域网发现

报文格式与常量完全沿用原项目 `DiscoveryProtocol`：

| 字段 | 长度 | 说明 |
| --- | --- | --- |
| magic | 4 | `"TANK"` |
| version | 1 | 1 |
| type | 1 | 1 探测 / 2 公告 |
| roomId | 8 | 房主启动时随机生成，客户端去重 |
| gamePort | 2 | 游戏端口（默认 7777） |
| players | 1 | 当前人数（含电脑） |
| flags | 1 | bit0 是否已开局 |
| roomName / hostName | 2 + ≤64 字节 ×2 | UTF-8，按字符边界截断到 64 字节 |

`DiscoveryChannel` 每块在线 IPv4 网卡各建一个 `UdpClient`（`ReuseAddress`、加入组播组、开启组播回环与广播、关闭 Windows ICMP 端口不可达行为），接收放在后台线程并用并发队列交回主线程；没有真实网卡时退回回环地址。客户端用收到公告的来源地址去连接；搜不到不影响手动填地址。
