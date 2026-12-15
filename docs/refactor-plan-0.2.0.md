# SwarmQueen Multiplayer 0.2.0 重构计划（执行稿）

状态：**阶段 A–C 已实施并完成基本双实例冒烟；完整验收及后续限制见 `docs/acceptance-status.md`**
适用版本：`SwarmQueen_Mutation Beta 2.0.0`
现有插件：`0.1.1`；本计划实施后建议升级为 `0.2.0`，因为网络协议和入口流程将发生不兼容变化。

## 1. 背景与结论

当前“红方花蜜不正确、采蜜虫数量异常、虫卵填装进度异常”不是三个独立的 HUD 小问题，而是生产状态同时存在于插件账本、Client 原版队列和 Host 红方 AI 队列中，三者的扣费、计数、计时和生命周期没有统一权威来源。

本轮不再继续测试旧的“Client 本地孵虫，再由 SpawnEntity 领养”路线，也不再围绕显示字段叠加局部补丁。先重构生产链，再实现独立 DLC 联机入口。

当前事实边界：

- `0.1.1` 已成功构建并能由 BepInEx 加载；这不代表联机玩法已经验收。
- 已看到的双端生产日志来自旧版 `0.1.0`，其中出现 `client spawned puppet`，没有出现本地单位创建或领养记录。
- 没有新的双端 `0.1.1` 对局日志可以证明现有显示修复已经生效。
- 本计划依据当前源码、实际程序集 IL 和已有日志；尚未实机确认的项目必须继续标记为未验证。

## 2. 已确认的产品需求

以下六项已经由用户明确选择，不再在实施时自行更改，实施时也不再逐项确认：

1. 主菜单新增独立 `DLC：对战` 入口。
2. 点击后进入联机大厅，可创建或加入对局；连接成功后由房主点击开始，两端自动进入同一战场。
3. 首版固定使用现有遭遇战地图；运行时日志确认其 `Global.level == 24`。实际场景名和加载调用条件仍需从 IL 调用点核实。
4. 双方采用同一套 Host 权威生产队列，删除 Client 本地孵虫再领养的兼容路线。
5. Host 控制左侧，Client 控制右侧；双方看同一战场，不做 Client 镜头镜像。
6. Client 使用原虫卵操作面板生产红方单位，自己的花蜜数字显示自己的权威余额。

继续保留：

- BepInEx 5 + HarmonyX 外部运行时注入；
- Host 权威、Client 网络副本；
- 同机双实例和局域网；
- 双方初始各 100 花蜜，主要按采蜜存入获得收入；
- 联机禁止覆盖原单机存档；
- 暂停和倍速由 Host 按双方投票结果统一应用；
- MIT 开源边界，不交付游戏 DLL、反编译源码或原版资产。

首版仍不包含：公网穿透、账号、匹配、排行榜、观战、中途加入、房主迁移和多地图选择。

## 3. 已确认的根因

### 3.1 本地孵虫与生成拦截相互冲突

`ProductionRequestPatch` 允许 Client 继续执行原版 `EggController.AddNewUnitInQueue`，但 `EggCreationAuthorityPatch` 又在 Client 上禁止 `HatchedEgg.CreateEgg`。

IL 已确认，`HatchedEgg.CreateEgg` 启动的 `EggLifeCycle` 后续才调用 `UnitController.CreateUnit`。因此本地队列即使完成，也不会产生供 `TrackLocalUnit` 和 `TryAdoptLocalUnit` 使用的单位。现有领养链在结构上不可达。

### 3.2 原版被动收入绕过插件账本

原游戏 `nectar.AddNectar` 会定时直接修改 `nectar.NectarNum`。当前插件未拦截这条写入，而 `ApplyHostDisplay()` 只在部分经济事件后运行。

后果包括：

- 显示余额和 Host 权威账本发生漂移；
- Client 原版生产校验可能使用未经 Host 确认的花蜜；
- 红方玩家在 Client 上看到的自己的余额可能与 Host 记录不同。

### 3.3 数量显示不是权威数量

当前同时存在：

- `UnitController.allharvesters`；
- `EggController._queuedHarvesters`；
- `Queen_E_AI.enemyHarvesters`；
- 插件 `PlayerState.LiveUnits` 和 `PendingUnits`。

Puppet 生成绕过原版孵化计数，Client 又禁止原版死亡结算，因此原 HUD 的静态计数不能保证随权威生成和死亡正确变化。插件虽然已经维护账本数量，却没有将其作为 HUD 的唯一显示来源。

### 3.4 两端各自计算孵化进度

Client 进度来自本地 `EggController.CountdownRoutine`，Host 红方进度来自 `Queen_E_AI.ProcessProductionQueue`。网络时延、本地校验、暂停、倍速和拒绝处理都会使两者分叉。

Host 拒绝时，当前 `DiscardLocalUnit()` 只尝试销毁已经生成的本地单位，不会完整取消原版的 `ListUnitReady`、`_queuedHarvesters` 和正在显示的进度。

### 3.5 请求和实际生成缺少明确关联

`SpawnEntity` 当前没有 `RequestId`，Client 只能按单位类型和本地请求数量猜测匹配关系。连续生产同类型单位时无法建立可靠的请求—生成对应关系。

### 3.6 联机状态和对局状态没有分离

目前启动 Host/Client 后，`IsMultiplayer` 立即为真；场景就绪又主要依据场景对象是否存在。缺少明确的“大厅中”和“联机对局已激活”边界，容易把普通关卡误当成联机战场。

## 4. 目标架构

### 4.1 会话角色与对局阶段分离

保留角色：`Offline / Host / Client`。

新增明确的对局阶段：

- `None`：没有 DLC 对局；
- `Lobby`：已创建或加入大厅，但尚未加载战场；
- `Loading`：房主已开局，两端正在加载指定战场；
- `Playing`：双方场景就绪，联机战斗逻辑生效；
- `Ended`：Host 已确认胜负，只展示结果。

集中提供语义化判断：

- `IsMultiplayer`：是否存在 DLC 联机会话；
- `IsAuthority`：是否 Host；
- `IsMatchActive`：是否应对当前场景应用联机战斗 Patch；
- `LocalPlayerId / RemotePlayerId`；
- `MatchId / MapId`；
- `LocalSceneReady / RemoteSceneReady`。

约束：

- Offline 不监听 UDP，不改变资源、生产、AI、存档或倍速。
- Lobby 可以联网，但不得拦截普通游戏逻辑。
- 战斗 Patch 必须检查 `IsMatchActive`，不能只检查 Host/Client。
- 离开 DLC 大厅或结束会话后清理网络、请求、实体、镜像字段和对局状态。
- 普通 START 不进入 DLC 对局；若当前仍在大厅，必须先明确退出大厅再开始单机，不能带着联机 Patch 进入普通关卡。
- 从进入 Lobby 起直到完全回到 Offline，全程禁止写原单机存档，包括退出对局、返回主菜单和退出游戏时的自动保存。
- Playing 中断线时，提示对方已离开，随后清理会话并返回主菜单 Offline；首版不做重连。

### 4.2 DLC 大厅

新增原创 uGUI 大厅，不复制原游戏资产：

- 创建对战：默认 UDP `27015`；
- 加入对战：IPv4 地址和端口；
- 显示插件/协议版本、连接状态、RTT、双方 PlayerId；
- Host 在对方连接后可点击“开始对战”；
- Client 等待 Host 开局，不自行选关；
- 可退出大厅并返回 Offline；
- F8 继续作为调试面板，不再是主要用户入口。

菜单挂点、原 Canvas 查找方式和场景加载调用点必须先通过 IL/元数据核实。已确认游戏存在 `SceneTransitionManager.ExitSceneAndLoad(string)`，但在确认实际场景名及调用条件前，不编写假定参数的加载代码。

开局流程：

```text
Host 点击开始
→ Host 校验双方连接和版本
→ 生成 MatchId，确定固定 MapId
→ 可靠广播 MatchStart
→ Host 与 Client 使用游戏原场景切换链加载同一战场
→ 双方发送带 MatchId 的 SceneReady
→ Host 注册女王及必要初始实体并广播基线
→ 双方进入 Playing
```

普通 START、普通关卡和原遭遇战不会因为安装插件而自动联机。

### 4.3 统一权威生产队列

Host 为 Player 1 和 Player 2 分别维护生产队列。每个生产条目至少包含：

- `OwnerId`；
- `RequestId`；
- `UnitType`；
- `TotalSeconds`；
- `RemainingSeconds`；
- 当前状态：排队、生产中、世界孵化中、已生成或已拒绝。

请求主键为 `(OwnerId, RequestId)`，不能只按 RequestId 或单位类型识别。

生产流程：

```text
Host 本地点击 ───────────────┐
                             ├→ Host 校验并处理
Client 点击 → RequestSpawn ──┘
                                ↓
                    校验场景、单位、余额和上限
                                ↓
                     Host 扣费并加入对应队列
                                ↓
                     Host 按 Time.deltaTime 计时
                                ↓
                    Host 调用已确认的原生成入口
                                ↓
              实际创建时分配 EntityId，并关联 RequestId
                                ↓
                  广播 SpawnEntity，更新双方数量
```

规则：

- 联机对局中，双方原 `AddNewUnitInQueue` 都只进入联机请求入口，不执行原扣费和原本地队列。
- Host 本地生产与 Client 远端生产使用相同校验和计时逻辑。
- Host 是唯一扣费、排队、进度和生成权威。
- Client 不创建未确认单位，不再执行 `TrackLocalUnit / TryAdoptLocalUnit / DiscardLocalUnit` 的预测领养路线。
- 双方使用同一费用、生产时长和单位上限来源。
- 采蜜虫上限默认以原玩家面板的实际运行时规则为准，双方一致；不直接沿用 `Queen_E_AI` 单独硬编码的红方上限。若审计发现需要改变玩家原有限额，先与用户确认。
- 不额外发明与原版无关的生产队列长度限制；网络层仍需去重和异常请求限制。
- `EconomyScope` 不再用于生产扣费；如没有其他调用者，在重构完成后删除。

### 4.4 实际生成与表现分离

优先保留 Host 原世界孵化表现：Host 在生产完成时可调用已确认的 `HatchedEgg.CreateEgg`，只有原 `EggLifeCycle` 真正调用 `UnitController.CreateUnit` 后才分配 EntityId 并广播生成。

由于该流程跨协程，不能用 `EconomyScope` 或短生命周期作用域包围整个等待过程。若需要关联 RequestId，使用 Host 显式维护的待出生记录，按阵营、单位类型和每方顺序匹配；若审计证明该匹配仍不可靠，则改为直接调用叶级 `UnitController.CreateUnit`，世界虫卵飞行动画另做纯表现，不让它影响权威结果。

Client：

- 收到 `SpawnEntity` 后直接创建对应 Puppet；
- 不在本地运行 `HatchedEgg.CreateEgg`；
- 不等待本地同类型单位；
- 不通过猜测领养来避免重复生成；
- 权威生成前最多显示 HUD 排队/倒计时，不提前生成可战斗单位。

### 4.5 权威 HUD 表现层

新增联机生产显示层，复用原面板的表现资源，但不复用其权威状态：

- 只显示 Host 已接受的生产条目；
- 花蜜显示本地玩家的权威余额；
- 采蜜虫数量显示本地玩家“存活 + 已接受待生产”；
- 填装进度来自 Host 的 `RemainingSeconds / TotalSeconds`；
- Host 拒绝时不创建本地虫卵或进度；
- 收到带 RequestId 的实际生成后，将对应待生产项转为存活；
- 权威死亡后减少存活数量；
- Client 丢失个别进度包时，由后续快照纠正，不自行补算权威结果。

对原 `allharvesters`、`_queuedHarvesters`、`nectar.NectarNum` 和 `Queen_E_AI.Nectar` 的写入只允许作为明确的兼容显示镜像，不再作为联机权威数据。显示镜像应在原 UI 更新后的明确挂点同步，避免原逻辑在插件同步后再次覆盖。联机中任何逻辑不得读取这些镜像字段做判断；余额、上限等校验全部使用 Host 权威账本，镜像字段只写不读。

若原 `EggController` 的私有表现方法与权威逻辑耦合过深，不强行调用整条原方法；只复用已确认无副作用的表现叶级方法，或使用原创 uGUI 在原面板区域呈现相同信息。

### 4.6 经济写入边界

Host：

- 生产扣费直接修改对应 `PlayerState.Nectar`；
- `Unit_Harvester.DepositNectar` 仍由原逻辑计算存入数值、治疗及表现；
- 撤销原共享钱包入账，再按单位阵营归入对应玩家账本；
- 广播带版本的经济状态。

Host 和 Client：

- 联机对局中禁止 `nectar.AddNectar` 直接给共享钱包增加未经权威确认的余额；`PassiveIncomePatch` 只按调用点拦截定时被动收入，不得影响 `Unit_Harvester.DepositNectar` 的采蜜存入链；
- `nectar.NectarNum` 镜像本地玩家余额；
- `Queen_E_AI.Nectar` 仅保留必要的原逻辑兼容镜像，不参与新生产扣费；
- Client 收到经济包后只接受 Host 数据，不在本地生成收入。

首版不增加额外被动收入规则；若后续需要，应由 Host 明确计入双方账本，而不是恢复共享静态字段加钱。

## 5. 协议调整

建议协议与插件版本同时升级为 `0.2.0`，双端必须一致，不为旧预测生产协议做兼容层。

新增或调整：

- `MatchStart`：可靠；包含 MatchId、固定 MapId 和必要场景标识。
- `SceneReady`：可靠；增加 MatchId，拒绝旧对局的迟到就绪包。
- `ProductionAccepted`：可靠；包含 OwnerId、RequestId、UnitType、TotalSeconds。
- `ProductionProgress`：周期性快照；包含 OwnerId、RequestId、RemainingSeconds、TotalSeconds 和状态。
- `SpawnRejected`：可靠；保留 RequestId、UnitType 和明确原因。
- `SpawnEntity`：可靠；增加 RequestId，无生产来源时使用约定空值。
- `EconomyState`：可靠；包含双方余额、存活/待生产数量和状态版本。
- `TimeControlVote / TimeControlState`：可靠；双方暂停与倍速投票，以及 Host 统一应用后的权威时间状态。

可靠性要求：

- 接受、拒绝、生成、死亡、经济和开局必须可靠并去重；
- RequestId 由发起方生成、会话内单调递增，Host 按 `(OwnerId, RequestId)` 去重；同一请求重传不得重复扣费、入队或生成；
- 迟到经济包不得覆盖更新状态；
- 进度可丢失，但后续快照必须能纠正；
- 死亡实体不得被迟到的进度、血量或位置包复活；
- 所有对局相关包统一携带 MatchId，在网络入口直接丢弃旧对局包；场景切换后清理上一 MatchId 的队列和待处理事件。

## 6. 预计代码范围

新增职责，最终文件名可在审计后按项目现有风格调整：

- `Core/MatchCoordinator.cs`：大厅、开局、加载、对局阶段和 MatchId。
- `Core/AuthoritativeProductionQueue.cs`：双方统一生产状态机。
- `Sync/ProductionPresenter.cs`：权威余额、数量、队列和进度显示。
- `UI/MultiplayerLobby.cs`：DLC 大厅。
- `Patches/MenuEntryPatch.cs`：主菜单入口，准确挂点待审计。
- `Patches/PassiveIncomePatch.cs`：隔离共享钱包被动写入。

重点修改：

- `Core/SessionContext.cs`：拆分联机会话与对局激活状态。
- `ProductionCoordinator.cs`：统一本地/远端请求、扣费、队列和协议。
- `Patches/ProductionRequestPatch.cs`：联机对局中不再执行原本地生产。
- `Patches/SkirmishControlPatch.cs`：不再手动运行 `Queen_E_AI` 红方生产队列。
- `Patches/CombatAndAIPatch.cs`：保持 Client 不执行权威世界孵化。
- `Sync/RemoteEntityFactory.cs`：删除预测领养，只保留直接 Puppet 创建和生命周期。
- `Core/EconomyLedger.cs / PlayerState.cs`：统一计数、上限、请求和状态版本。
- `Network/PacketTypes.cs / MultiplayerRuntime.cs`：新包处理、暂停/倍速投票同步和会话清理。
- `UI/DebugOverlay.cs`：保留诊断，增加 MatchId、阶段和权威生产状态。

暂不扩大修改：

- 不重写 UDP 传输；
- 不更换 BepInEx；
- 不重写战斗 AI、伤害和投射物系统；
- 不新增公网、账号或多地图功能；
- 不新增测试工程或脚手架，采用项目现有构建和人工双实例验收。

## 7. 分阶段实施

阶段 A–C 原则上连续执行，不在阶段之间暂停等待审核；唯一例外是阶段 B 后的最简双实例冒烟（见阶段 B）。此外仅在以下情况暂停并与用户沟通：

- 需要部署到游戏目录、启动游戏或由用户进行人工双实例实测；
- 出现本计划未覆盖的设计决策，或审计证据表明必须变更已确认方案。

计划书已明确的事项（含第 2 节需求与第 10 节默认项）直接执行，不再询问。

### 阶段 A：补充必要审计

- 找到主菜单实际可用挂点和 Canvas；
- 确认 `SceneTransitionManager.ExitSceneAndLoad` 的调用者、固定地图场景名和全局状态要求；
- 核对 `EggController` 可复用的纯表现叶级方法；
- 核对双方原生产时长和采蜜虫上限的运行时来源；
- 核对 `HatchedEgg` 跨协程生成与 RequestId 的可靠关联方式。

审计结论直接记录并继续实施；仅当证据表明必须变更本计划已确认的方案、或出现计划未覆盖的设计决策时，才暂停并与用户沟通。

### 阶段 B：统一生产与 HUD

暂时保留 F8 作为测试入口，先不做 DLC 自动开局，以减少变量。

完成：

- 新会话阶段；
- 双方统一 Host 生产队列；
- 删除 Client 预测孵化和领养；
- 新经济、生产、进度和生成协议；
- 权威数量与进度显示；
- 被动收入隔离。

构建通过后，由用户做一次最简双实例冒烟（第 9 节第 1 组：双方各生产一只采蜜虫），确认生产链无阻断性问题后再进入阶段 C；其余针对性双实例人工测试统一在阶段 D 进行。

### 阶段 C：DLC 大厅和自动开局

- 添加主菜单 `DLC：对战`；
- 创建/加入/退出大厅；
- Host 统一点击开始；
- 两端自动加载固定地图；
- MatchId 和 SceneReady 校验；
- 普通 START 回归验证。

### 阶段 D：构建、部署与验收

- Release 构建，要求 0 错误；
- 发布目录只包含原创插件和说明，不包含引用 DLL；
- 部署到两个不同游戏目录前列出所有文件操作，并取得用户确认；
- 启动游戏前列出实例、参数和测试目的，并取得用户确认；
- 更新 `AGENTS.md`、README、操作手册和验收状态，使其与实际 level 24、DLC 流程和验证结果一致；
- 未经实测的功能继续明确标为未验证。

旧版本发布产物保留到新版本验证完成，不做破坏性删除。

## 8. 验收标准

### 8.1 经济与生产

1. 开局双方均为 100 花蜜；没有采蜜存入时，连续观察至少 5 分钟，余额不被原被动收入擅自改变。
2. Host 生产一只 25 花蜜采蜜虫后，仅 Host 变为 75；Client 反向操作时仅 Client 变为 75。
3. 同一请求重传不重复扣费、不重复排队、不重复生成。
4. Client 点击后先显示等待；只有 Host 接受后才出现权威虫卵和进度。
5. 花蜜不足、达到上限或场景未就绪时，Host 明确拒绝，Client 不扣权威余额、不残留虫卵或倒计时。
6. 双方同类型单位使用相同费用、时长和上限。

### 8.2 数量、进度和生成

1. 接受生产后，待生产数量增加一次。
2. 进度与 Host 权威剩余时间一致，误差不超过进度快照周期加 RTT，不出现独立本地倒计时。
3. 实际生成后，待生产转存活一次，不重复增加。
4. Host 只有一个权威单位，Client 只有一个对应 Puppet，EntityId 一致。
5. 连续生产多个同类型单位时，RequestId 与 EntityId 不串单。
6. 权威死亡后双方数量减少，迟到包不复活、不重复扣减。
7. 暂停和倍速经双方确认后，生产进度按同一权威时间变化。

### 8.3 采蜜归属

1. Host 采蜜只增加 Host 账本。
2. Client 红方采蜜只增加 Client 账本。
3. 双方本地花蜜 HUD 均显示自己的权威余额。
4. 原采蜜治疗和表现不被重复执行，Client 不自行产生权威收入。

### 8.4 DLC 与 Offline

1. 主菜单能看到并点击 `DLC：对战`。
2. 大厅可创建、加入、退出，Host 可统一开局。
3. 两端自动进入同一固定战场，不再需要分别手动选关。
4. 普通 START 和原各关卡维持单机行为。
5. Offline 不监听 UDP，不修改资源，不拦截原生产、AI、倍速和存档。
6. 从进入大厅到返回 Offline 全程不写原单机存档，包括退出对局、返回主菜单和退出游戏时的自动保存。
7. 断线、退出大厅和返回 Offline 后，Socket、实体、请求、队列、镜像状态和 Patch 状态得到清理。

## 9. 测试分工

用户主要负责人工双实例操作和现象记录；实现方负责代码、IL 审计、构建、日志诊断和修复。

第一轮只测四组：

1. 双方各生产一只采蜜虫；
2. 余额不足或达到上限时连续点击；
3. 连续生产多个同类型采蜜虫；
4. 采蜜完成后让采蜜虫死亡。

每组记录：

- 点击前、Host 接受后、进度中、实际生成后、死亡后的 HUD；
- 双方 F8 面板；
- 两端 `BepInEx/LogOutput.log`；
- 是否出现重复虫、卡进度、错扣费、数量不减少或拒绝后残留。

除本计划包含的生产重构与 DLC 入口外，不在同一次测试中引入其他新玩法改动；出现问题时按单层隔离定位，再决定是否需要用户补充针对性测试。

## 10. 已确认的默认决策

以下默认项均已确认，实施时直接执行，不再询问：

- 固定 level 24 对应的现有遭遇战地图，不做地图选择；
- 双方生产规则完全对称；
- 采蜜虫上限以原玩家面板规则为基准，不采用红方 AI 独立规则；
- Client 不再提前孵出预测单位；
- 优先保留 Host 原世界孵化表现，Client 只显示权威 HUD 和实际 Puppet；
- 为保持权威一致，联机中停用原版共享钱包的被动加钱；
- 协议升级为 `0.2.0`，双端一起更新。

实施中如需偏离以上默认项，属于计划外设计变更，先与用户沟通再动手，不得直接叠加兼容补丁。
