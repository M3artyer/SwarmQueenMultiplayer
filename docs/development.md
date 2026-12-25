# 构建与测试

## 构建插件

使用 Windows x64、.NET 8 SDK 和 .NET Framework 4.8 目标包。准备好本地游戏与 BepInEx 5.4.23.5 x64。项目直接引用游戏的 `Managed` 和 `BepInEx\core` 目录。

在仓库根目录打开 PowerShell。下面的命令会询问游戏目录，设置只在当前终端中生效。

```powershell
$env:GameDir = (Resolve-Path -LiteralPath (Read-Host '游戏目录')).Path
dotnet build src/SwarmQueenMultiplayer -c Release
.\tools\Package.ps1
```

也可在构建命令中用 `-p:GameDir="..."` 指定绝对路径。输出的 `SwarmQueenMultiplayer.dll` 位于 `src\SwarmQueenMultiplayer\artifacts\build`。打包脚本在根目录的 `artifacts` 中生成手动安装包、安装助手包及各自的 SHA256 文件。

## 加载器配置

游戏自带的 Mono 类库经过裁剪。首次安装时，安装助手从本机 Unity Editor 的 `Data\MonoBleedingEdge\lib\mono\unityjit-win32` 复制 `mscorlib.dll`、`System.dll`、`System.Core.dll` 和 `System.Configuration.dll` 到游戏的 `BepInEx\bcl`。保留游戏原有的 `Managed` 文件。

手动配置时，将以下项目合并到相应文件的已有节中。保留其他配置。

**doorstop_config.ini**

```ini
[General]
enabled = true
target_assembly = BepInEx\core\BepInEx.Preloader.dll
redirect_output_log = true

[UnityMono]
dll_search_path_override = BepInEx\bcl
```

**BepInEx\config\BepInEx.cfg**

```ini
[Logging]
UnityLogListening = false

[Preloader.Entrypoint]
Assembly = UnityEngine.CoreModule.dll
Type = Application
Method = Internal_ApplicationInit
```

该游戏缺少部分 Unity 日志回调。关闭日志监听后，插件日志仍在 `BepInEx\LogOutput.log`，Unity 运行日志见 `output_log.txt`。

## 代码结构

- `Core` 管理会话、玩家账本、生产队列和时间投票。房主校验输入并结算战斗，客机只展示已确认的结果。
- `Network` 处理协议 2 的 UDP 握手、重传和心跳。生成、伤害、死亡与胜负按序送达，位置快照允许丢包。接收线程把消息排入主线程队列。
- `Sync` 按实体编号管理副本和表现。每局使用独立的 `MatchId`，迟到的旧局消息会被丢弃。
- `Patches` 对接原游戏。普通单机流程放行，存档保护从进入联机大厅持续到返回单机。
- `UI` 提供大厅、战斗控件和 F8 状态面板。

## 测试

以下两组测试只需要 .NET 8 SDK。

```powershell
dotnet run --project tests/Network -c Release
dotnet run --project tests/Simulation -c Release
```

构建插件后，可运行安装、更新与回滚测试。脚本只操作独立的模拟目录。

```powershell
.\tests\Installer\Invoke-SimulatedInstaller.ps1
```

游戏内测试需要两份独立安装。保持 `GameDir` 已设置，执行 `dotnet build tests/Runtime -c Release`，将 `tests\Runtime\bin\Release\net48\SqmpSmoke.dll` 临时放到两端的插件旁。先启动带 `-sqmp-smoke-host` 参数的房主，再启动带 `-sqmp-smoke-client` 的客机。

| 双方追加的参数 | 覆盖内容 |
| --- | --- |
| 无 | 建房、开局、生产、投票与退出 |
| `-ten-rounds` | 重复开局、技能扣费、投票超时与胜负回调 |
| `-idle-five` | 首局等待五分钟再生产 |
| `-egg-menu` | 使用 39182 端口检查虫卵菜单，追加 `-guest-menu-only` 可只让客机操作 |

驱动会触发游戏按钮和测试回调，完成后自动退出。测试结束后移除驱动。十局模式的两份 `output_log.txt` 可用 `python tests/Runtime/verify_smoke.py 主机日志路径 客机日志路径` 比对。自动测试没有覆盖所有突变组合、长时间实战及不同分辨率下的鼠标操作。
