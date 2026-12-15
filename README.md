# SwarmQueen Multiplayer

《SwarmQueen_Mutation Beta 2.0.0》的外部联机插件原型。通过 BepInEx 5 + HarmonyX 在运行时注入，不替换游戏程序集。

当前版本：**插件 0.2.0 / 协议 2**。这是仍在持续验证的技术预览版，不是官方 DLC，也不代表已经覆盖全部玩法。

## 当前功能

- 主菜单新增 `DLC：对战`，使用原游戏原生按钮样式；
- 独立大厅：创建、加入、退出，版本握手、心跳与 RTT；
- 房主统一开始，两端自动进入固定遭遇战；
- Host 权威、Client 网络副本，双方不镜像视角；
- 双方统一生产队列、独立花蜜、单位上限和采蜜归属；
- 权威虫卵进度、数量、生成、伤害与死亡同步；
- Client 移动、攻击和死亡动画；
- 双方神经毒素选点与权威释放；
- 女王死亡和胜负结束演出同步；
- 暂停/倍速投票接口与联机存档禁写；
- Offline 不创建 UDP 监听，不启用联机玩法 Patch。

## 已验证范围

同机双实例已实际验证大厅连接、自动开局、双方生产与扣费、Client Puppet、采蜜归属和基本结束同步。详细证据与尚未验收项目见 [验收状态](docs/acceptance-status.md)。

编译成功不等于全部联机功能已经验收。多类型单位、特殊攻击、长期对象池复用、网络边界和完整 Offline 回归仍在持续测试。

## 环境要求

- Windows x64；
- 用户自行准备《SwarmQueen_Mutation Beta 2.0.0》；
- BepInEx 5.4.23.5 Windows x64；
- 本游戏的裁剪 Mono 环境需要额外部署修正，见 [BepInEx 启动修复记录](docs/bepinex-bootstrap-fix.md)；
- 构建使用 .NET 8 SDK，插件目标框架为 `net48`。

本项目不打包游戏、BepInEx、HarmonyX、Doorstop、Unity/Mono BCL 或其他第三方二进制。使用者需自行准备并遵守其许可证。

## 使用

1. 在两份游戏目录中完成 BepInEx 环境准备。
2. 将插件 DLL 放入：

   ```text
   BepInEx/plugins/SwarmQueenMultiplayer/SwarmQueenMultiplayer.dll
   ```

3. Host 打开 `DLC：对战`，默认端口 `27015`，点击“创建对战”。
4. Client 输入 Host IPv4；同机使用 `127.0.0.1`，点击“加入对战”。
5. Host 在连接成功后点击“开始对战”，两端自动进入战场。
6. F8 为调试面板，正常连接不需要使用启动参数。

完整步骤见 [操作手册](docs/操作手册.md)。

## 构建

在仓库根目录执行，并将 `GameDir` 替换为本机游戏目录：

```bash
dotnet build src/SwarmQueenMultiplayer/SwarmQueenMultiplayer.csproj \
  --configuration Release \
  /p:GameDir="D:\Games\SwarmQueen_MutationBeta2.0.0-PC端"
```

所有游戏与第三方引用均不复制到发布输出。正常发布只需原创 `SwarmQueenMultiplayer.dll`、许可证和说明文件。

## 架构摘要

```text
Host / Client 输入
  → Host 校验身份、资源、上限和冷却
  → Host 运行生产、AI、战斗、伤害、死亡和胜负
  → 可靠事件 + 不可靠状态快照
  → Client 网络副本插值与纯表现
```

- 所有对局包携带 MatchId，旧对局包会被丢弃；
- 关键事件使用可靠、按序、去重通道；
- 网络收包通过主线程调度，不在网络线程调用 Unity API；
- 原静态资源字段仅作为 UI 镜像，不作为 Client 权威依据；
- 从进入联机会话到完全返回 Offline，禁止写原单机存档。

## 网络边界

首版面向同机或可信局域网中的两名玩家。没有账号认证、加密、匹配、观战、中途加入或房主迁移。不要把服务直接暴露给不可信公网；异地联机应由用户自行准备可信虚拟局域网。

## 文档

- [操作手册](docs/操作手册.md)
- [验收状态](docs/acceptance-status.md)
- [0.2.0 重构执行记录](docs/refactor-plan-0.2.0.md)
- [BepInEx 启动修复记录](docs/bepinex-bootstrap-fix.md)
- [第三方依赖与许可边界](THIRD-PARTY-NOTICES.md)

## 开源许可

原创插件代码与文档使用 [MIT License](LICENSE)。游戏本体、其名称、美术、音频以及第三方运行环境不属于本项目的 MIT 授权范围。本项目与游戏作者或发行方无隶属关系，也不是官方产品。
