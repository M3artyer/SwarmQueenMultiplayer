# SwarmQueen Multiplayer 0.2.0

《SwarmQueen_Mutation Beta 2.0.0》的双人联机原型，通过 BepInEx 5 + HarmonyX 外部注入。当前插件版本 `0.2.0`，二进制协议版本 `2`。

主菜单提供独立 `DLC：对战` 入口。普通 START 和原关卡保持单机；联机首版固定使用 `Global.level == 24` 的遭遇战地图，实际战斗场景为 `Level`。

## 项目边界

- 仅交付原创插件源码、构建配置和说明。
- 不包含反编译游戏源码、大段游戏 IL、游戏 DLL、Unity/BepInEx/HarmonyX DLL、prefab、贴图、音频或配置资产。
- 不替换游戏程序集，使用 MIT 许可证。

## 构建环境

- Windows x64，.NET 8 SDK；
- Unity 2022.3.30f1c1，Mono 后端；
- BepInEx 5.4.23.5 Windows x64；
- 插件目标框架 `net48`。

```bash
dotnet build SwarmQueenMultiplayer.csproj --configuration Release /p:GameDir="D:\Games\SwarmQueen_MutationBeta2.0.0-PC端"
```

构建输出位于 `artifacts/build/`。发布时只复制原创 `SwarmQueenMultiplayer.dll` 和说明文件，不复制引用 DLL。

## 安装

将 DLL 放到：

```text
BepInEx/plugins/SwarmQueenMultiplayer/SwarmQueenMultiplayer.dll
```

两个实例必须使用相同游戏版本、插件版本和协议版本。旧 `0.1.x` 客户端不能连接 `0.2.0`。

## 同机双实例

使用两个不同的游戏目录，避免争用日志和存档。

1. 两端正常启动游戏，不使用联机启动参数。
2. Host 点击主菜单 `DLC：对战` → `创建对战`，默认端口 `27015`。
3. Client 点击 `DLC：对战`，地址填 `127.0.0.1`、端口 `27015`，点击 `加入对战`。
4. Host 确认 Client 已连接且 RTT 正常，点击 `开始对战`。
5. 两端自动加载 `Level`，不需要分别选关。
6. 按 F8 可确认 MatchId、MapId、连接状态、SceneReady、权威经济和实体数量。
7. Host 控制左侧，Client 使用原虫卵面板控制右侧；双方不镜像视角。

局域网时将 Client 地址改为 Host 的局域网 IPv4，并在 Host 防火墙允许 UDP 27015。首版不提供公网穿透。

## 当前架构

- `SessionContext` 区分 Offline、Lobby、Loading、Playing、Ended；玩法 Patch 仅在 `IsMatchActive` 时生效。
- 所有对局网络包的包头携带 MatchId，旧对局包直接丢弃。
- 原生 `UdpClient` 提供握手、版本检查、会话 ID、心跳、RTT、可靠 ACK/重传、按序去重和不可靠快照。
- Host 为双方运行相同的权威生产队列；Client 点击只发送 RequestSpawn，不执行原扣费或本地孵化。
- ProductionAccepted、EconomyState、SpawnEntity 通过 RequestId 关联；实际生成时才从待生产转为存活。
- 原虫卵面板只显示权威状态；静态花蜜和采蜜虫字段是 UI 镜像，不参与权威判断。
- 联机停用原版共享钱包的定时被动加钱，采蜜存入由 Host 按单位阵营归属。
- Host 运行 AI、战斗、伤害、死亡和胜负；Client 只显示网络副本。
- 从进入联机会话到完全返回 Offline，拦截 `SaveCurrentSlotData` 和 `SaveEndlessData`。
- 对局中断线或退出会清理会话并返回主菜单；该路径已实现，但仍需进一步验收。
- 调试 UI 使用 uGUI，因为原版 IMGUI 程序集已裁剪。

## 已完成的运行验证

- 两端以 Offline 启动，DLC 菜单入口创建成功，未自动建立联机。
- Host/Client 大厅创建、加入、版本握手、心跳和 RTT 正常。
- 房主开始后，两端使用相同 MatchId 自动进入 `Level`，双方场景就绪。
- 双方各连续生产 4 只采蜜虫，余额均按 `100→75→50→25→0`。
- 8 个生产请求均完成实际生成，Client 收到对应 Puppet，没有旧预测领养路径。
- 采蜜收入按 Host/Client 阵营分别入账。
- Client 副本 Animator 恢复正常，移动、攻击与死亡表现已做基本验证。
- Client 红方神经毒素经 Host 使用原 AI 底层接口执行，左右起点和扣费已做基本验证。
- 一方女王死亡后，两端已能进入结束演出；Client 按本地阵营显示胜败。
- DLC 使用原生 `SettingButton` 样式，退出大厅已验证。
- Release 构建 0 错误、0 警告，发布目录不包含引用 DLL。

## 尚未充分验证

- 余额不足、单位上限、网络重传和连续多类型生产的完整边界；
- 五分钟无操作经济稳定性、全部单位类型、突变和特殊攻击；
- 战斗伤害、死亡计数、女王胜负和对象池长期复用；
- 暂停/倍速投票、存档禁写的完整生命周期、断线清理和 Offline 普通关卡回归；
- 公网、账号、匹配、观战、中途加入、房主迁移和多地图选择不在首版范围内。

编译或一次冒烟通过不等于全部联机功能已经验收。完整验收状态见项目 `docs/acceptance-status.md`。

`Tools/audit_il.py` 是可选只读开发工具，需要 Python 包 `dnfile` 和 `dncil`；运行插件不需要 Python。
