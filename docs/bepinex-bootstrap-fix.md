# BepInEx 启动失败的根因与修复（历史排障记录）

本文保留早期 0.1.x 环境的根因分析，供部署和后续排障使用。示例日志中的 `0.1.0` 是历史版本；当前版本和最新验收范围以 `acceptance-status.md` 为准。

目标游戏：`SwarmQueen_Mutation.exe`，Unity `2022.3.30f1c1`，Mono（`CLR 4.0.30319.42000`），
Managed 目录内 `mscorlib/System/System.Core` 均为裁剪版，`UnityEngine.CoreModule` 亦被裁剪。

结论：BepInEx 5.4.23.5 可以在这个游戏上正常工作，但需要三处环境修正。全部为**游戏目录内的部署配置**，
不改动任何游戏程序集，不涉及反编译产物。

## 1. mono 断言崩溃（Doorstop 阶段即退出，无 LogOutput.log）

现象：`Doorstop.Entrypoint.Start` 反射调用 `BepInEx.Preloader` 时进程直接消失；
`diag\run1.stdout.log` 等捕获到 mono 原生断言，而不是托管异常。

根因：游戏的 `System.Core.dll` 被裁剪，缺少 `System.Runtime.CompilerServices.ExtensionAttribute`。
完整 BCL 中该类型由 `mscorlib` 转发提供，而裁剪版 `mscorlib` 没有，于是 `mono_class_create_from_typedef`
断言失败。MonoMod/Harmony 的后端选择、BepInEx 版本、目录名、代理 DLL 都与该崩溃无关。

修复：用 Unity 自带的**完整** BCL 覆盖 mono 的 BCL 搜索路径。

```
<UnityEditor>\Data\MonoBleedingEdge\lib\mono\unityjit-win32\
    mscorlib.dll          -> <Game>\BepInEx\bcl\mscorlib.dll
    System.dll            -> <Game>\BepInEx\bcl\System.dll
    System.Core.dll       -> <Game>\BepInEx\bcl\System.Core.dll
    System.Configuration.dll -> <Game>\BepInEx\bcl\System.Configuration.dll
```

`doorstop_config.ini`：

```ini
enabled = true
target_assembly = BepInEx\core\BepInEx.Preloader.dll
redirect_output_log = true
dll_search_path_override = BepInEx\bcl
```

说明：
- 只放 `System.Core.dll` 不够（4.0 的 `ExtensionAttribute` 已转发到 mscorlib），必须同时覆盖 `mscorlib` 与 `System`；
- 有了 `mscorlib`+`System`+`System.Core` 之后，预加载会走到 `TraceLogSource`，
  进而因裁剪版 `System.Configuration.dll` 缺少 `System.Configuration.ExeConfigurationHost` 的默认构造函数而失败
  （`Default constructor not found for type System.Configuration.ExeConfigurationHost`），因此必须补第四个文件；
- `redirect_output_log = true` 会把 Unity 日志写到游戏目录的 `output_log.txt`，`Player.log` 不再更新。

## 2. Chainloader 不启动（Logged `Preloader finished` 后无 `Chainloader started`）

现象 A：入口点保持默认 `Application::.cctor` 时，`output_log.txt` 出现上万条无堆栈的
`NullReferenceException`，且始终没有 `Begin MonoManager ReloadAssembly`，游戏卡死。
现象 B：入口点改成 `Internal_ApplicationInit` 后游戏能正常进主菜单，但只有一条 NRE，Chainloader 仍未启动。

根因：`BepInEx.Bootstrap.Chainloader.Initialize` 会在非 headless 场景创建 `UnityLogListener`，
它订阅 `UnityEngine.Application.logMessageReceived`；该事件在裁剪版 `UnityEngine.CoreModule` 中已被移除
（`Application` 只剩 `HasLogCallback`/`CallLogCallback`），于是初始化静默失败。

修复（`BepInEx\config\BepInEx.cfg`）：

```ini
[Logging]
UnityLogListening = false

[Preloader.Entrypoint]
Assembly = UnityEngine.CoreModule.dll
Type = Application
Method = Internal_ApplicationInit
```

- `UnityLogListening = false` 跳过 `UnityLogSource`，是让 Chainloader 真正起来的关键；
- 入口点不能停留在 `.cctor`：这个游戏的 `Application` 静态构造在注入点被调用时环境尚未就绪，
  失败后会被 mono 反复重试，表现就是每帧一条 NRE 且游戏不启动；
- 代价：Unity 自身的日志不会进入 `LogOutput.log`；Unity 日志仍可通过 `output_log.txt` 查看。

## 3. 修复后的实测结果

```
[Message: BepInEx] BepInEx 5.4.23.5 - SwarmQueen_Mutation
[Info   : BepInEx] Running under Unity v2022.3.30.10935296
[Message: BepInEx] Preloader started
[Info   : BepInEx] Patching [UnityEngine.CoreModule] with [BepInEx.Chainloader]
[Message: BepInEx] Preloader finished
[Message: BepInEx] Chainloader ready
[Message: BepInEx] Chainloader started
[Info   : BepInEx] Loading [SwarmQueen Multiplayer 0.1.0]
[Message: BepInEx] Chainloader startup complete
```

- 插件加载无 Harmony 异常（此前 `EggController::AddNewUnitInQueue` 的 Prefix 参数名写成 `unitType`，
  实际签名为 `AddNewUnitInQueue(CustomUnit unit, EggData eggData)`，已修正为 `unit`）；
- Offline 模式下 `Get-NetUDPEndpoint -LocalPort 27015` 为空，未启动监听；
- 游戏正常进入主菜单，F8 可呼出 uGUI 调试面板。

## 4. 后续验证入口

本文中的早期“尚未验证”状态已经过时。双实例握手、SceneReady、生产、采蜜归属和基本结束同步已有后续实测；最新通过项与仍未验收项目统一记录在 `acceptance-status.md`。

若之后发现其他被裁剪的 Unity API 被插件或 Harmony 依赖，仍按本文方式定位，不应把早期日志版本当作当前插件版本。
