# Unity → Godot 迁移说明

源项目：`https://github.com/3297207993/tank.git`（Unity 2022.3.34f1c1，Netcode for GameObjects 1.15 + UnityTransport，UI Toolkit + UGUI，2D 物理）。
目标：本目录（Godot 4.7.2 Mono，C# / .NET 8，ENetMultiplayerPeer，原生场景 + Theme UI，CharacterBody2D + 自研子弹弹道）。

迁移原则：**玩法规则、数值、界面文案、局域网发现协议和“服务器权威 + 客户端预测”的基本思路保持不变**；只替换引擎绑定层，并修正两处照搬会出问题的实现细节（见“有意的改动”）。

## 文件对照

| Unity 原文件 | Godot 目标文件 | 说明 |
| --- | --- | --- |
| `Assets/Scenes/start.unity` | `scenes/MainMenu.tscn` + `scenes/ui/SettingsOverlay.tscn` + `ui/theme/tank_theme.tres` | 主菜单；原生节点树 + Theme，脚本只做绑定与交互 |
| `Assets/Scenes/Client.unity` | `scenes/JoinRoom.tscn` + `scenes/ui/RoomRow.tscn` | 加入房间 |
| `Assets/Scenes/Host.unity` | `scenes/HostGame.tscn` + `scenes/ui/`（TopBar/Lobby/Scoreboard） | 房主 / 客户端共用对局场景 |
| `Assets/control/StartScene/StartViewManager.cs` + `StartSceneControler.cs` + UXML/USS | `scripts/UI/MainMenuController.cs`、`SettingsOverlay.cs`、`scenes/ui/SettingsOverlay.tscn`、`ui/theme/tank_theme.tres` | 视觉与文案照原 USS/UXML 还原 |
| `ClientViewManager.cs` + `ClientView.uxml/uss` | `scripts/UI/JoinRoomView.cs`、`RoomRow.cs`、`scenes/JoinRoom.tscn` | 表单校验、DNS、连接流程一致 |
| `HostConnectionView/ConnectionViewManager.cs` + `ClientItemManager.cs` | `scripts/UI/LobbyView.cs`、`PlayerRow.cs`、`scenes/ui/Lobby.tscn` + `GameController` 的列表/踢人/加电脑逻辑 | 大厅行不再复用 ListView，改为每次实例化 `PlayerRow.tscn`（人数少） |
| `ScoreTable/ScoreViewManager.cs` + `ScoreItemManager.cs` | `scripts/UI/ScoreboardView.cs`、`ScoreRow.cs`、`scenes/ui/Scoreboard.tscn` | 排序规则一致 |
| `HostViewManager/HostTopCanvasManager.cs` | `scripts/UI/TopBarView.cs`、`scenes/ui/TopBar.tscn` | UGUI 两个图标按钮 → `TextureButton` |
| `Network/HostController.cs` | `scripts/Autoload/NetworkSession.cs` | 0.1 秒延迟开房、退出时关闭连接、启动房间公告 |
| `Network/ServerAddress.cs` | `scripts/Network/ServerAddress.cs` | 纯 C#，逻辑原样保留 |
| `Network/LanDiscovery/DiscoveryProtocol.cs` | `scripts/Network/DiscoveryProtocol.cs` | 报文格式逐字节一致 |
| `Network/LanDiscovery/DiscoveryChannel.cs` | `scripts/Network/DiscoveryChannel.cs` | `UdpClient` 每网卡 socket / 组播 / 广播 / 后台收包，逻辑保留 |
| `Network/LanDiscovery/RoomBeacon.cs` / `RoomBrowser.cs` | `scripts/Network/RoomBeacon.cs` / `RoomBrowser.cs` | 改为 Godot `Node`，UI 解耦为事件 |
| `Settings/InputBindings.cs` | `scripts/UI/InputBindings.cs` | Unity `KeyCode` → `BindKey`（Godot `Key` + `MouseButton`） |
| `Settings/SoundSettings.cs` | `scripts/UI/SoundSettings.cs` | `AudioListener.volume` → Master 总线 dB / 静音 |
| `Settings/DisplaySettings.cs` | `scripts/UI/DisplaySettings.cs` | `Screen.SetResolution` → `DisplayServer.WindowSetSize/Mode` |
| `Localization/Localization.cs` | `scripts/UI/Localization.cs` | 文案表原样迁移，补了“开房失败”一条 |
| `PlayerPrefs` | `scripts/Core/SettingsStore.cs` → `user://settings.cfg` | 键名沿用 `tank.*` |
| `game_obj/tank/tank.prefab` + `TankController.cs` | `scenes/gameplay/Tank.tscn` + `scripts/Gameplay/TankController.cs` | 机身、炮塔、碰撞体与名字标签在场景中配置；脚本负责驾驶、炮塔、开火、命中、同步 |
| `game_obj/tank/TankNameTag.cs` | `Tank.tscn` 的 `NameTag` Label + `TankController.ComputeNameTagPosition` | 标签保持水平贴在坦克下方，字号随名字长度自动调整 |
| `game_obj/CustomComponents/FixedNetworkTransform.cs` | `TankController` 内的 `AddIncrement / ApplyIncrement / ApplyTankSnapshot` | 增量预测 + 快照校准 |
| `game_obj/bullet/common/CommonBullet.prefab` + `BulletController.cs` / `CommonBulletController.cs` | `scenes/gameplay/CommonBullet.tscn` + `scripts/Gameplay/BulletController.cs` / `CommonBulletController.cs` / `BulletBallistics.cs` | 子弹外观在场景的 `Visual` 节点；普通子弹速度 6、寿命 30 秒 |
| `game_obj/map/roadblock.prefab` + `MapGenerator.cs`（含 `MapDataContainer`） | `scenes/gameplay/Roadblock.tscn` + `scripts/Gameplay/MapGenerator.cs`、`MapDataContainer.cs`、`MapCodec.cs`、`WallGeometry.cs` | 路障碰撞体与贴图在场景中配置；生成算法一致，坐标改为 Godot y 向下 |
| `game_obj/ai/AiTankController.cs` / `AiNavigation.cs` | `scripts/Gameplay/AiTankController.cs` / `AiNavigation.cs` | 决策与常量一致；寻路改用 Godot 内置 `AStar2D`；物理查询换成 `DirectSpaceState` |
| `game_obj/common/Timers.cs` | `scripts/Core/TimeGate.cs` | 语义一致 |
| `game_obj/common/SelfDestroy.cs` | `scripts/Gameplay/SelfDestroy.cs` | 到点 `QueueFree` |
| `game_obj/tank/Explore.prefab` + 4 张粒子贴图 + mp3 | `scenes/gameplay/Explosion.tscn` + `scripts/Gameplay/ExplosionEffect.cs` | 6 层 `CPUParticles2D` + `AudioStreamPlayer` + `SelfDestroy`，1.6 秒销毁 |
| `Assets/Tests/EditMode` + `PlayMode` | `tests/TestRunner.cs` | 无头运行，用例逐项移植并补充 |
| （新增） | `tests/E2EAgent.cs` | 端到端自动化驱动 |

## 引擎概念对照

| Unity | Godot | 备注 |
| --- | --- | --- |
| `GameObject` / `Transform` | `Node` / `Node2D` | 场景树路径即 RPC 路径 |
| `MonoBehaviour.Start/Update/FixedUpdate` | `_Ready()/_Process/_PhysicsProcess` | 物理默认 60Hz（Unity 默认 50Hz），速度按 `delta` 计算，手感数值不变 |
| `Rigidbody2D` + `BoxCollider2D` | `CharacterBody2D` + `RectangleShape2D(1.3, 1.5)` | 坦克移动用 `MoveAndCollide` + 滑动；碰撞层：墙 1、坦克 2 |
| `StaticBody2D` / 路障 | `StaticBody2D` + `CollisionShape2D(0.2×3)` + `Sprite2D(wall.png ×0.005)` | 视觉 0.84×3.84，与原 PPU 200 一致 |
| `Camera.main` 正交 | `Camera2D.Zoom = min(视口宽/地图宽, 视口高/地图高)` | 取景逻辑等价 |
| SpriteRenderer | `Sprite2D` | 坦克机身 `scale=0.002, rotation=180°`；炮塔 `scale=(0.0025,0.002), rotation=+90°` |
| TextMeshPro 世界文字 | `Label` + `LabelSettings`（`TopLevel=true`、缩放 0.01） | 自动字号：`clamp(2.6/名字长度, 0.30, 0.72)` 世界单位 |
| `PhysicsMaterial2D(bounciness=1)` | `BulletBallistics` 完全弹性反射 | 见“子弹”一节 |
| `Physics2D.RaycastAll / CircleCastAll` | `PhysicsDirectSpaceState2D.IntersectRay / CastMotion / IntersectShape` | AI 与开火射线 |
| `NetworkManager` / `UnityTransport` | `ENetMultiplayerPeer` + `Multiplayer` | UDP 7777，最多 15 个客户端 + 房主 |
| `NetworkObject` / `NetworkBehaviour` / `NetworkVariable` / `NetworkList` | 显式 RPC + 二进制载荷 + `GameController` 中的权威字典 | 不再自动同步生成 / 销毁，全部由 `GameController` 显式管理 |
| `[ServerRpc]` / `[ClientRpc]` | `[Rpc(MultiplayerApi.RpcMode.AnyPeer / Authority)]` | 客户端请求按连接 id 解析到自己的坦克 |
| `NetworkTransform`（子弹 / 路障 / 炮塔） | 子弹 20Hz 快照、路障随 `RoundStartRpc` 地图数据构建、炮塔 `TurretAngleRpc` | 路障无需逐个网络对象，客户端本地按同一地图数据建墙 |
| `ListView` + `makeItem/bindItem` | `ScrollContainer` + `VBoxContainer` 每次重建行 | 避免复用样式残留；数据量很小 |
| UXML / USS | 原生 `.tscn` 节点树 + `ui/theme/tank_theme.tres`（Theme 变体） | 配色、间距、字号取自原样式表；动态列表按行实例化子场景 |
| Prefab（坦克 / 子弹 / 路障 / 爆炸） | 原生 `.tscn` 场景（`scenes/gameplay/`） | 节点树、碰撞体、贴图、粒子与音效在场景中配置，脚本只绑定节点与同步 |
| `PlayerPrefs` | `ConfigFile`（`user://settings.cfg`） | 键名保持一致 |
| `UnityEngine.Random` | `RandomNumberGenerator` | 测试可固定种子 |
| `Debug.Log` | `GD.Print` / `GD.PushWarning` / `GD.PushError` | |
| Unity Test Framework (NUnit) | `tests/TestRunner.cs` 自带断言与汇总 | 见开发文档 |

## 主要流程对照

### 1. 场景同步 → 显式握手 + 快照

Unity 依赖 NGO 的 `EnableSceneManagement`：客户端连上后自动加载服务器的 `Host` 场景并同步 `NetworkObject`。Godot 版改为：

1. 客户端 `RequestJoinRpc` → 房主登记玩家、分配逻辑 id，广播玩家列表给已就绪客户端；
2. 房主 `EnterGameRpc` 通知该客户端加载 `HostGame.tscn`；
3. 客户端加载完成后 `ClientReadyRpc`；
4. 房主 `FullStateRpc` 发送完整状态：
   - 玩家列表；
   - `GameStarted / RoundId / InRound`；
   - 若正在对局：地图编码 + 每辆存活坦克（身份、名字、位置、朝向、炮塔角、弹药）+ 每颗子弹（编号、射手、位置、速度）。
5. 中途加入的玩家没有自己的坦克，先观战；下一局 `RoundStartRpc` 时和其他人一起生成。这与原版“中途加入者不在旧 `NetworkList` / 已生成列表里，下一局 `ResetMap` 才按玩家列表补生成”的效果一致，且客户端界面会正确隐藏大厅而不是停在旧状态。

### 2. 开局 / 重开

- `StartRound`（服务器）：清战绩（仅点“开始”）→ `roundId++` → 生成地图和出生格 → 编码 `RoundStart`（`roundId` + 地图边数据 + 每辆坦克的 `playerId/name/isBot/cell`）→ 本地 `ApplyRoundPayload` → `RoundStartRpc` 发给所有就绪客户端 → `StartBotBrains` 给电脑坦克挂 `AiTankController`。
- `ApplyRoundPayload`（两端）：清墙 / 坦克 / 子弹 → 按地图建墙 → 在格子中心生成坦克（初始弹药 5、炮塔朝车头方向）→ 隐藏大厅、显示顶部栏 → 调整相机。
- 结算：`OnBulletHitTank` 修改战绩并广播列表；如果移除前场上坦克数 ≤ 2，预约 2 秒后 `AwardSurvivals + StartRound`。等待期间再有坦克被击毁会重新计时；房主中途点“开始”会取消旧预约。

### 3. 坦克移动（FixedNetworkTransform 的 Godot 版本）

Unity 用 4×4 矩阵做增量；Godot 只需二维平移 + 旋转，因此增量简化为 `(Vector2 worldDelta, float rotDelta, ulong tick)`：

- `ApplyDrive(throttle, steer)` 仍生成两个独立增量：沿车头 `-Y` 平移 `throttle * 5 * dt`，绕车身旋转 `-steer * 180° * dt`（Godot y 向下，左转为负角度）。
- 服务器本地玩家（房主）和电脑玩家直接应用并把 `tick` 当权威序号；远程真人把增量可靠上报 `RequestMoveRpc`，服务器 `ServerReceiveIncrement` 叠加重放并记下该客户端的 `tick`。
- 服务器每 0.05 秒检查 `_shouldUpdate`，有变化就广播 `(位置, 旋转, tick)`；客户端 Owner 用快照覆盖车身，丢弃 `pending.Tick <= tick`，再把剩余增量通过 `MoveAndCollide` 重放；非 Owner 直接覆盖。
- 平移碰墙仍沿墙滑动（`MoveAndCollide` 余量 `Slide` 最多 3 次）。
- **有意的改动**：增量 RPC 使用可靠传输（原实现 Unreliable）。原实现若一次增量包丢失，服务器 `tick` 永远追不上客户端 pending 队列，会导致持续偏移（原文档“已知边界”里写到）；改用可靠有序后彻底消除该问题，代价是极小（每帧几十字节），LAN 下手感不变。

### 4. 炮塔与弹药

- 本地炮塔立即旋转并发 `RequestTurretRpc(±1)`（每个物理帧一次）；服务器收到后对发送者的坦克转 3°（`ServerApplyTurretDirection(±1, dt)`，等效于原版 `ApplyTurret` 的 `180°/秒 × fixedDeltaTime`）。
- 服务器端炮塔变化时 20Hz 广播，并保留每 0.25 秒兜底；本机玩家忽略自己的回声，其余客户端 `ApplyTurretAngleFromServer`。
- 开火：本机 `Ammo > 0` 且按下开火键 → 房主直接 `TryFire`，客户端 `RequestFireRpc`。服务器检查 `Ammo > 0` → `GetMuzzleSpawnPosition`（从炮塔中心沿炮管射线最多 1.2，排除自己 RID）→ `SpawnBullet` → `Ammo--`、广播 `AmmoRpc`、在坦克的 `_ammoRefundTimes` 队列里记下 `now + 30s`；服务器 `_PhysicsProcess` 到点 `Ammo++` 并广播。坦克被毁时队列随对象消失，等价于原版 `Invoke` 随 `TankController` 销毁而取消。
- 炮塔初始角为 0（原版 `NetworkVariable` 初值 270 是为了抵消预制体 -90° 旋转；Godot 里把视觉补偿放进子精灵的固定 `rotation=+90°`，逻辑角 0 即车头方向，不再需要这个兜底）。

### 5. 子弹

- 原版：子弹是 `NetworkObject` + 动态 `Rigidbody2D`（线性阻尼 0、重力 0、弹力材质 1.0），每端本地物理模拟 + `NetworkTransform` 同步位置，命中由服务器 `OnCollisionEnter2D` 判定。
- Godot 版：改为**确定性圆-矩形弹道** `BulletBallistics`：
  - `WallGeometry.BuildWallRects(CurrentMap)` 生成全部 0.2×3 墙矩形（和视觉墙、碰撞体一一对应）；
  - 每步推进后 `ResolveCircleWalls` 做圆与轴对齐矩形最近点检测，推出重叠并 `v' = v - 2(v·n)n` 反射；弹力 1、无摩擦（与原材质组合下子弹撞墙完全弹性反射等价）；
  - 服务器和客户端都本地推进（客户端由 20Hz 快照校正位置 / 速度），命中、寿命只在服务器：`CircleIntersectsOrientedRect(圆心, 0.15, 坦克 GlobalTransform, (0.65, 0.75))`；
  - 服务器 `OnBulletHitTank` 统计、移除子弹、移除坦克、广播 `TankDestroyedRpc`（所有端生成 `ExplosionEffect`）；
  - 子弹 30 秒寿命到 `DespawnBullet` → `BulletRemoveRpc`。
- 保留的原版行为：在墙边开火时生成点最多 1.2，可能贴墙反弹立刻命中自己（AI 用 `MuzzleSafe` 规避）；子弹可以命中射手自己 / 队友；自己打中自己不计击杀但计死亡；坦克被毁后残留子弹继续飞行 30 秒，可能在 2 秒结算等待中击毁幸存者。
- **有意的改动**：旋转不再做“下一小步是否重叠墙体”的阻挡检测，直接改 `Rotation`。原版是动态刚体，直接写 transform 后由物理引擎去解穿插；照搬到 `CharacterBody2D` 若每 3° 检查一次重叠，电脑玩家贴墙原地掉头时会永远转不动（实测卡死）。现在转向立即生效，少量角部穿插由下一次 `MoveAndCollide(..., recoveryAsCollision: true)` 推出，客户端预测与服务器执行相同逻辑。

### 6. 坦克命中与销毁的时序

- 子弹的 `_PhysicsProcess` 在物理回调里运行，`OnBulletHitTank` 只做：改字典 / `IsAlive=false`、隐藏节点、`QueueFree()`（延迟到帧末真正离开树），不在物理回调中同步 `RemoveChild` 物理体。
- 回合重置、被踢、断线、收到 RPC 等非物理上下文使用 `DetachAndFree`（`QueueFree` + 立即 `RemoveChild`），保证新一局的墙和坦克在旧碰撞体还存在时不会重建出错；`ClearRoundWorld` 额外扫描 `_World` 下残留的 `TankController` / `BulletController`。
- 断线 / 踢出：`OnPeerDisconnectedNotify` 移除玩家列表条目与坦克（`TankRemovedRpc`），不记死亡、不记存活、不触发自动重开。真实玩家被踢由 `ENetMultiplayerPeer.DisconnectPeer` 断开，客户端收到 `ServerDisconnected` 自动回主菜单。

### 7. 地图坐标系

Unity 是 y 轴向上，`BlockDirection.Up` 对应 `y+1`；Godot 2D 标准是 y 轴向下，因此：

- 格子 `(x, y)` 中心 `((x+0.5)*3, (y+0.5)*3)`；
- `Up` 边索引 `data[2x+1][y]`（与 `(x, y-1)` 的 `Down` 共享），`Down` 是 `data[2x+1][y+1]`，`Left/Right` 不变；
- `AiNavigation` 用边墙数据把 `(x, y)` 格子连成 `AStar2D` 图（连接右/下相邻格，高度方向 y 向下），对应 Up `(0,-1)`、Down `(0,1)`；
- 建墙：遍历所有竖边 `vx=0..XCount`、`y=0..YCount-1` 和横边 `hy=0..YCount`、`x=0..XCount-1`，共享边只生成一次；
- 炮塔标签在坦克下方 = y 增大方向（`+1.05`）。

### 8. 网络报文

| RPC | 方向 / 可靠性 | 内容 |
| --- | --- | --- |
| `NetworkSession.RequestJoinRpc(string)` | C→S 可靠 | 加入请求（名字） |
| `NetworkSession.EnterGameRpc(long logicalId)` | S→C 可靠 | 批准加入并告知逻辑玩家 id |
| `GameController.ClientReadyRpc()` | C→S 可靠 | 客户端已加载 HostGame，请求完整状态 |
| `GameController.FullStateRpc(byte[])` | S→C 可靠（单个） | 完整状态快照 |
| `GameController.RosterRpc(byte[])` | S→所有就绪客户端 可靠 | 玩家列表全量 |
| `GameController.RoundStartRpc(byte[])` | S→所有就绪客户端 可靠 | `roundId` + 地图 + 出生信息 |
| `GameController.RequestMoveRpc(long tick, Vector2 delta, float rot)` | C→S 可靠 | 一次位移 / 旋转增量 |
| `GameController.RequestTurretRpc(float dir)` | C→S 可靠 | 炮塔转向方向 ±1 |
| `GameController.RequestFireRpc()` | C→S 可靠 | 开火请求 |
| `GameController.TankSnapshotRpc(int roundId, long playerId, Vector2 pos, float rot, long tick)` | S→客户端 不可靠，20Hz | 坦克权威快照 |
| `GameController.TankDestroyedRpc(int roundId, long playerId, Vector2 pos)` | S→客户端 可靠 | 爆炸并移除坦克 |
| `GameController.TankRemovedRpc(int roundId, long playerId)` | S→客户端 可靠 | 无特效移除（踢人 / 断线） |
| `GameController.BulletSpawnRpc(int roundId, int netId, long shooterId, Vector2 pos, Vector2 vel)` | S→客户端 可靠 | 生成子弹 |
| `GameController.BulletRemoveRpc(int roundId, int netId)` | S→客户端 可靠 | 移除子弹 |
| `GameController.BulletSnapshotsRpc(int roundId, byte[])` | S→客户端 不可靠，20Hz | 每颗 20 字节（netId, x, y, vx, vy） |
| `GameController.TurretAngleRpc(int roundId, long playerId, float angle)` | S→客户端 可靠 | 炮塔角度（变化 20Hz + 0.25 秒兜底） |
| `GameController.AmmoRpc(int roundId, long playerId, int ammo)` | S→客户端 可靠 | 弹药变化 |

`roundId` 过滤旧局残留的不可靠包；`_notReadyPeers` 避免向还没切到 `HostGame.tscn` 的连接发送 RPC 导致报错或丢失。

### 9. 音频与爆炸

- `Explore.prefab` 的 6 层粒子（Flash 0.18s、Shockwave 0.35s、Smoke 0.65~1.05s、Fireball 0.32~0.58s、Debris 0.45~0.8s、Sparks 0.22~0.55s）按原参数（粒子数、速度、尺寸、寿命、颜色、层级、叠加混合）近似重建为 `scenes/gameplay/Explosion.tscn` 里的 6 个 `CPUParticles2D`；贴图沿用原 4 张粒子 PNG。
- 贴图在 Unity 里按世界单位 `startSize` 控制大小；Godot `CPUParticles2D.ScaleAmount*` 以贴图像素为 1，所以场景里的缩放量按贴图边长（glow 128 / puff 256 / ring 256 / shard 64）换算成世界尺寸。
- 根节点下配置 `ExplosionAudio`（`AudioStreamPlayer` 播放 `explosion-in-the-cave.mp3`）与 `SelfDestroy(1.6s)`，对应原 `Explore.prefab` 的 `AudioSource` + `SelfDestroy`；`ExplosionEffect.Spawn` 只负责实例化场景、设置位置并播放。
- 主音量用 Master 总线；启动时 `NetworkSession._Ready` 调用 `SoundSettings.ApplyOnStartup()` 与 `DisplaySettings.ApplyOnStartup()`，对应原 `RuntimeInitializeOnLoadMethod`。

### 10. 界面

- 原 UI Toolkit 的 UXML/USS 不能直接导入 Godot，因此改写成 Godot 原生场景与 Theme：`MainMenu.tscn`、`JoinRoom.tscn`、`HostGame.tscn` 直接包含完整节点树，通用外观整理到 `ui/theme/tank_theme.tres` 的样式变体（`PrimaryButton`、`GhostButton`、`RowPanelLocal`、`KeyButton` 等），行控件拆为 `scenes/ui/PlayerRow.tscn`、`ScoreRow.tscn`、`RoomRow.tscn`、`ResolutionOption.tscn`。C# 脚本通过 `%UniqueName` 绑定节点，只负责文案刷新、数据绑定和交互逻辑；最终截图见 `docs/images/`。
- 文字表（中文 / 英文）全部保留，新增一条 `lobby.hostFailed`（开房失败提示，原版开房失败只会停在空大厅）。
- 计分板 / 大厅行不再依赖列表复用，改为每次实例化行场景，样式不会残留，行为与原版一致。
- 顶部栏的 `用户.png` 在原版白色战场背景上几乎不可见（浅灰图标）；Godot 版给两个图标加了深蓝 / 琥珀色调色，位置、大小不变。
- 语言与设置面板：Esc 优先级、改绑中 Esc 取消、下拉展开时 Esc / 点外部先收起、恢复默认同步恢复三项设置，均与原版一致，并有端到端测试覆盖。

### 11. 局域网发现

- 报文编解码逐字节兼容；组播地址、端口、周期（1 秒）、过期时间（4 秒）、UTF-8 64 字节截断、去重键、排序规则、回包来源地址策略全部保留。
- 与原版唯一不同是 `RoomBrowser` 不再直接持有 UI 控件，而是通过 `RoomsChanged` 事件通知 `JoinRoomView`；点击房间行由 `JoinRoomView` 直接接收 `RoomRow.Selected`。

## 有意的改动与原因汇总

1. **移动增量改可靠传输**：避免原 `FixedNetworkTransform` 丢失一次不可靠增量后 tick 永远落后、pending 无限叠加的持续偏移。
2. **坦克转向不做重叠阻挡**：`CharacterBody2D` 下逐步检测会让贴墙坦克（尤其 AI 原地掉头时）永久卡死；改为直接转向 + 移动时物理恢复。
3. **子弹从“每端 Rigidbody2D + NetworkTransform”改为服务器权威弹道 + 快照**：Godot 2D 物理材质没有 Unity 那样的组合规则可精确复刻，且各端独立物理模拟容易漂移；确定性弹道在 LAN 下更一致，也保留了“各端本地推进 + 服务器校正”的观感。
4. **玩家列表 / 生成销毁全部显式化**：Godot 没有 NGO 的 `NetworkObject` 生命周期，统一由 `GameController` 管理并增加中途加入完整快照；解决了原版中途加入时没有坦克且客户端界面状态未同步的问题（现在明确先观战、下一局拿坦克）。
5. **开房失败提示**：端口被占用时在大厅提示，而不是静默无反应。
6. **半自动大厅提示**：初始人数不足文案沿用 `lobby.waitingOrBot`（原版进入时先显示 `hintWaiting`，第一次刷新后变为 `waitingOrBot`）。
7. **AI 开火冷却取源码值 1.0s**（原 `docs/ai.md` 写的 0.18s 与代码不一致）。
8. **未移植**：ParrelSync、Unity MCP 插件、TextMeshPro 字体资产（SDF 图集）及原始 `.meta` / `.prefab` / `.unity` 文件（Unity 预制体内容已改写为 `scenes/ui/` 与 `scenes/gameplay/` 下的原生 `.tscn` 场景）；编辑器构建脚本 `Assets/Editor/BuildScript.cs` 没有对应迁移（改用 Godot 导出）。

## 已知差异 / 限制

- **导出包未验证**：本机没有安装 Godot 4.7.2 Mono 导出模板，只验证了工程内运行与无头测试。
- **跨机器局域网未实测**：本机多进程下验证了 LAN 搜房（多网卡时可能命中不同网卡地址，均可连接）、回环发现、手动地址；真实跨机与防火墙放行仍需人工回归。
- **显示分辨率列表**：Godot 不能枚举显示器全部模式，改为常见分辨率集合（按屏幕大小过滤）+ 当前窗口分辨率；原版是 `Screen.resolutions` 全量列表。4K 屏幕上 1280×720 / 1440×900 等仍在列表中，只是滚动查看。
- **窗口模式细节**：全屏使用 Godot 的 `ExclusiveFullscreen`，窗口模式切分辨率后会尽量收进屏幕可用区域；多显示器下的位置恢复未做（原版也没有）。
- **AI 调试**：Gizmos 折线未移植，使用 `--e2e=ai_sim --ai-debug`。
- **AI 体感**：算法与常量未改，在大图（如 12×17）上首次接近敌人仍可能花十几到二十几秒（与原项目在大图上的寻路 / 转向开销一致），小图（7×8、9×9）通常 2 秒内就会交火。`ai_sim` 中观察到电脑玩家偶尔会被自己反弹的子弹击中——这是原规则允许的行为，不是判定错误。
- **命中日志**：`GameController.OnBulletHitTank` 会打印 `[Game] 子弹 N（射手 X）命中坦克 Y` 便于排查，属于新增诊断日志。
- **游戏目录名**：`project.godot` 的 `config/name` 为“坦克动荡”，`TankTrouble.csproj` 程序集名为 `TankTrouble`；用户数据目录由 Godot 按项目名生成。
