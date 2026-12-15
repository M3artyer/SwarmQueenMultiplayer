# 第三方依赖与许可边界

本仓库的公开源码和正常插件发布不包含第三方二进制。以下组件由使用者自行准备，不由本项目重新分发。

## BepInEx 5

- 用途：Unity 插件加载与运行时注入。
- 项目：https://github.com/BepInEx/BepInEx
- 本项目构建时引用 BepInEx，但引用设置为不复制到输出。
- BepInEx 及其发行包中的组件适用各自许可证；本项目不将其纳入 MIT。

## HarmonyX

- 用途：运行时 Harmony Patch。
- 项目：https://github.com/BepInEx/HarmonyX
- 构建时仅引用，不随插件复制。

## Unity / Mono 与 Doorstop

- Unity、Mono 运行时及 Doorstop 由其各自权利人和许可证约束。
- 本游戏的裁剪 Mono 环境需要使用者从自己的 Unity 安装中准备相应完整 BCL 文件。
- 本项目不提供或公开再分发 `mscorlib.dll`、`System.dll`、`System.Core.dll`、`System.Configuration.dll`，也不提供 `winhttp.dll`。
- 部署背景见 `docs/bepinex-bootstrap-fix.md`。

## 可选开发分析工具

`Tools/` 下的原创脚本可使用 Python `dnfile`、`dncil` 或 .NET 元数据 API 做只读程序集审计。这些工具不是插件运行依赖，本项目不打包其依赖。

## 游戏本体与原游戏资产

《SwarmQueen_Mutation》及其名称、程序集、美术、音频和其他内容属于原权利人。本项目：

- 不包含游戏本体、游戏 DLL、反编译源码或独立资产文件；
- 在运行时调用游戏接口并复用当前进程中的 UI 样式；
- 不声称这些游戏内容适用 MIT；
- 与游戏作者或发行方无隶属关系，未暗示官方认可。

本项目的 MIT 许可证只覆盖原创插件代码与原创文档。
