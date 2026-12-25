[CmdletBinding()]
param(
    [ValidateSet('Menu', 'Install', 'Uninstall', 'Check', 'Rollback')]
    [string]$Action = 'Menu',
    [string]$GamePath,
    [string]$BepInExSource,
    [string]$BclSource,
    [string]$PluginSource,
    [string]$BackupPath,
    [switch]$NoPause
)

$ErrorActionPreference = 'Stop'
$BclNames = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'System.Configuration.dll')
$PluginRelative = 'BepInEx\plugins\SwarmQueenMultiplayer\SwarmQueenMultiplayer.dll'

if ($Action -eq 'Menu') {
    Write-Host 'SwarmQueen Multiplayer 安装助手'
    Write-Host '1. 安装或更新插件'
    Write-Host '2. 检查现有安装'
    Write-Host '3. 卸载插件（保留 BepInEx 环境）'
    Write-Host '4. 回滚最近一次安装'
    $selection = Read-Host '请选择 1、2、3 或 4'
    $Action = switch ($selection) {
        '1' { 'Install' }
        '2' { 'Check' }
        '3' { 'Uninstall' }
        '4' { 'Rollback' }
        default { throw '输入无效，请运行安装助手后重新选择。' }
    }
}

function Read-Path([string]$Prompt, [string]$Value) {
    if (-not [string]::IsNullOrWhiteSpace($Value)) {
        return $Value.Trim('"')
    }
    return (Read-Host $Prompt).Trim('"')
}

function Get-FullPath([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path)) {
        throw '路径不能为空。'
    }
    return [IO.Path]::GetFullPath((Resolve-Path -LiteralPath $Path).Path).TrimEnd('\')
}

function Assert-NoReparse([string]$Base, [string]$Target) {
    $baseFull = [IO.Path]::GetFullPath($Base).TrimEnd('\')
    $targetFull = [IO.Path]::GetFullPath($Target)
    if (-not $targetFull.StartsWith($baseFull + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "路径超出允许目录：$Target"
    }

    $cursor = $targetFull
    while ($cursor.Length -ge $baseFull.Length) {
        if (Test-Path -LiteralPath $cursor) {
            $item = Get-Item -Force -LiteralPath $cursor
            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "路径包含重解析点，已停止：$cursor"
            }
        }
        if ($cursor -eq $baseFull) {
            break
        }
        $cursor = Split-Path -Parent $cursor
    }
}

function Set-IniValue([string]$Text, [string]$Section, [string]$Key, [string]$Value) {
    $lines = [Collections.Generic.List[string]]::new()
    foreach ($line in ($Text -split "`r?`n")) {
        $lines.Add($line)
    }

    $sectionIndex = -1
    for ($i = 0; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match ('^\s*\[' + [regex]::Escape($Section) + '\]\s*$')) {
            $sectionIndex = $i
            break
        }
    }
    if ($sectionIndex -lt 0) {
        if ($lines.Count -gt 0 -and $lines[$lines.Count - 1] -ne '') {
            $lines.Add('')
        }
        $lines.Add("[$Section]")
        $sectionIndex = $lines.Count - 1
    }

    $end = $lines.Count
    for ($i = $sectionIndex + 1; $i -lt $lines.Count; $i++) {
        if ($lines[$i] -match '^\s*\[') {
            $end = $i
            break
        }
    }
    for ($i = $sectionIndex + 1; $i -lt $end; $i++) {
        if ($lines[$i] -match ('^\s*' + [regex]::Escape($Key) + '\s*=')) {
            $lines[$i] = "$Key = $Value"
            return ($lines -join "`r`n")
        }
    }
    $lines.Insert($end, "$Key = $Value")
    return ($lines -join "`r`n")
}

function Assert-GamePath([string]$Path) {
    $full = Get-FullPath $Path
    if (-not (Test-Path -LiteralPath (Join-Path $full 'SwarmQueen_Mutation.exe') -PathType Leaf)) {
        throw '所选目录中未找到 SwarmQueen_Mutation.exe。'
    }
    if ($full -eq [IO.Path]::GetPathRoot($full).TrimEnd('\')) {
        throw '不能把磁盘根目录作为游戏目录。'
    }
    Assert-NoReparse $full (Join-Path $full 'SwarmQueen_Mutation.exe')
    return $full
}

function Get-ExistingEnvironment([string]$Game) {
    $paths = @(
        'BepInEx\core\BepInEx.Preloader.dll',
        'BepInEx\core\BepInEx.dll',
        'BepInEx\core\0Harmony.dll',
        'winhttp.dll',
        'doorstop_config.ini'
    )
    foreach ($name in $BclNames) {
        $paths += ('BepInEx\bcl\' + $name)
    }
    foreach ($relative in $paths) {
        if (-not (Test-Path -LiteralPath (Join-Path $Game $relative) -PathType Leaf)) {
            return $false
        }
    }
    return $true
}

function New-WriteRecord([string]$Relative, [string]$Game, [string]$Backup) {
    if ([IO.Path]::IsPathRooted($Relative) -or
        $Relative -match '(^|[\\/])\.\.([\\/]|$)' -or
        $Relative.Contains(':')) {
        throw "拒绝不安全的相对路径：$Relative"
    }
    $target = Join-Path $Game $Relative
    Assert-NoReparse $Game $target
    $exists = Test-Path -LiteralPath $target -PathType Leaf
    if ((Test-Path -LiteralPath $target) -and -not $exists) {
        throw "目标存在但不是普通文件：$Relative"
    }
    $backupHash = $null
    if ($exists) {
        $saved = Join-Path $Backup $Relative
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $saved) | Out-Null
        Copy-Item -LiteralPath $target -Destination $saved -Force
        $backupHash = (Get-FileHash -LiteralPath $saved -Algorithm SHA256).Hash
        if ($backupHash -ne (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash) {
            throw "备份校验失败，请关闭游戏后重试。文件 $Relative"
        }
    }
    return [ordered]@{ Path = $Relative; Existed = $exists; BackupHash = $backupHash; InstalledHash = $null }
}

function Restore-Records($Records, [string]$Backup, [string]$Game, [switch]$AllowNoInstalledHash) {
    $allowedRoot = Join-Path $Game '.swarmqueen-installer-backups'
    $rootFiles = @('winhttp.dll', 'doorstop_config.ini')
    $items = @($Records)
    if ($items.Count -lt 1) {
        throw '回滚清单为空。'
    }

    # Validate every entry and every backup before changing any installed file.
    foreach ($record in $items) {
        $relative = [string]$record.Path
        $safeBepInExFile = $relative -match '^BepInEx\\(core|patchers|config|bcl)\\[^:*?"<>|]+$'
        if ([IO.Path]::IsPathRooted($relative) -or
            $relative -match '(^|[\\/])\.\.([\\/]|$)' -or
            $relative.Contains(':') -or
            (($rootFiles -notcontains $relative) -and ($relative -ne $PluginRelative) -and -not $safeBepInExFile)) {
            throw "回滚路径不在白名单中：$relative"
        }

        $target = Join-Path $Game $relative
        Assert-NoReparse $Game $target
        if ([bool]$record.Existed) {
            $saved = Join-Path $Backup $relative
            Assert-NoReparse $allowedRoot $saved
            if (-not (Test-Path -LiteralPath $saved -PathType Leaf)) {
                throw "备份文件缺失：$relative"
            }
            if ((Get-FileHash -LiteralPath $saved -Algorithm SHA256).Hash -ne $record.BackupHash) {
                throw "备份内容已变化，停止回滚。文件 $relative"
            }
        }
        if ((Test-Path -LiteralPath $target) -and (Test-Path -LiteralPath $target -PathType Container)) {
            throw "目标变成目录，已停止回滚：$relative"
        }
        if (-not [string]::IsNullOrWhiteSpace([string]$record.InstalledHash)) {
            if (-not (Test-Path -LiteralPath $target -PathType Leaf)) {
                throw "安装后文件已被删除，拒绝覆盖回滚：$relative"
            }
            $currentHash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
            if ($currentHash -ne [string]$record.InstalledHash) {
                throw "文件在安装后发生变化，拒绝覆盖回滚：$relative"
            }
        } elseif (-not $AllowNoInstalledHash) {
            throw "备份缺少安装后文件校验值，拒绝执行回滚：$relative"
        }
    }

    [array]::Reverse($items)
    foreach ($record in $items) {
        $target = Join-Path $Game ([string]$record.Path)
        if ([bool]$record.Existed) {
            $saved = Join-Path $Backup ([string]$record.Path)
            New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
            Copy-Item -LiteralPath $saved -Destination $target -Force
        } elseif (Test-Path -LiteralPath $target) {
            Remove-Item -LiteralPath $target -Force
        }
    }
}

function Get-SourceFiles([string]$BeRoot, [string]$BeParent) {
    $list = [Collections.Generic.List[object]]::new()
    foreach ($file in (Get-ChildItem -LiteralPath $BeRoot -File -Recurse -Force)) {
        $relative = $file.FullName.Substring($BeRoot.Length).TrimStart('\')
        if ($relative -notmatch '^core\\' -and $relative -ne 'config\BepInEx.cfg') {
            continue
        }
        Assert-NoReparse $BeRoot $file.FullName
        $list.Add([pscustomobject]@{
            Source = $file.FullName
            Relative = ('BepInEx\' + $relative)
        })
    }
    foreach ($name in @('winhttp.dll', 'doorstop_config.ini')) {
        $source = Join-Path $BeParent $name
        if (Test-Path -LiteralPath $source -PathType Leaf) {
            Assert-NoReparse $BeParent $source
            $list.Add([pscustomobject]@{ Source = $source; Relative = $name })
        }
    }
    return $list
}

try {
    if ($Action -eq 'Install') {
        $game = Assert-GamePath (Read-Path '输入游戏目录（包含 SwarmQueen_Mutation.exe）' $GamePath)
        $plugin = Get-FullPath (Read-Path '插件 DLL 路径' $PluginSource)
        if ((Split-Path $plugin -Leaf) -ne 'SwarmQueenMultiplayer.dll') {
            throw '插件文件名必须是 SwarmQueenMultiplayer.dll。'
        }

        $plugins = Join-Path $game 'BepInEx\plugins'
        Assert-NoReparse $game $plugins
        if (Test-Path -LiteralPath $plugins) {
            $expected = Join-Path $game $PluginRelative
            foreach ($copy in Get-ChildItem -LiteralPath $plugins -Filter 'SwarmQueenMultiplayer.dll' -Recurse -File) {
                if ($copy.FullName -ne $expected) {
                    throw "发现其他安装位置，请先移走旧插件以免重复加载：$($copy.FullName)"
                }
            }
        }
        if ((Join-Path $game $PluginRelative) -eq $plugin) {
            throw '请选择解压后的安装包作为插件来源。'
        }

        $writes = [Collections.Generic.List[object]]::new()
        if (-not (Get-ExistingEnvironment $game)) {
            $be = Get-FullPath (Read-Path '输入本地已解压 BepInEx 5 目录' $BepInExSource)
            if (Test-Path -LiteralPath (Join-Path $be 'BepInEx\core\BepInEx.Preloader.dll')) {
                $beRoot = Join-Path $be 'BepInEx'
            } elseif (Test-Path -LiteralPath (Join-Path $be 'core\BepInEx.Preloader.dll')) {
                $beRoot = $be
            } else {
                throw '所选目录不是可识别的 BepInEx 5 解压目录。'
            }
            foreach ($dependency in @('core\BepInEx.dll', 'core\0Harmony.dll')) {
                if (-not (Test-Path -LiteralPath (Join-Path $beRoot $dependency) -PathType Leaf)) {
                    throw "BepInEx 依赖不完整，缺少 $dependency。"
                }
            }
            $beParent = Split-Path -Parent $beRoot
            $beRootFull = Get-FullPath $beRoot
            if ($beRootFull.StartsWith($game + '\', [StringComparison]::OrdinalIgnoreCase) -or
                $game.StartsWith($beRootFull + '\', [StringComparison]::OrdinalIgnoreCase) -or $beRootFull -eq $game) {
                throw 'BepInEx 来源不能与游戏目录重叠。'
            }

            $bcl = Get-FullPath (Read-Path '输入 Unity Editor 完整 Mono BCL 目录' $BclSource)
            foreach ($name in $BclNames) {
                if (-not (Test-Path -LiteralPath (Join-Path $bcl $name) -PathType Leaf)) {
                    throw "BCL 缺少 $name；未做任何更改。"
                }
            }
            foreach ($name in @('winhttp.dll', 'doorstop_config.ini')) {
                if (-not (Test-Path -LiteralPath (Join-Path $beParent $name) -PathType Leaf) -and
                    -not (Test-Path -LiteralPath (Join-Path $game $name) -PathType Leaf)) {
                    throw "BepInEx 来源目录缺少 $name，且游戏目录也没有现成文件。"
                }
            }

            foreach ($file in (Get-SourceFiles $beRoot $beParent)) {
                $target = Join-Path $game $file.Relative
                $preserveExistingConfig = ($file.Relative -eq 'doorstop_config.ini' -or
                    $file.Relative -eq 'BepInEx\config\BepInEx.cfg') -and
                    (Test-Path -LiteralPath $target -PathType Leaf)
                if (-not $preserveExistingConfig) {
                    $writes.Add($file)
                }
            }
            foreach ($name in $BclNames) {
                $writes.Add([pscustomobject]@{
                    Source = Join-Path $bcl $name
                    Relative = ('BepInEx\bcl\' + $name)
                })
            }
        } else {
            Write-Host '检测到已有运行环境，将检查必要配置并部署插件。'
        }
        $writes.Add([pscustomobject]@{ Source = $plugin; Relative = $PluginRelative })

        $backupRoot = Join-Path $game '.swarmqueen-installer-backups'
        Assert-NoReparse $game $backupRoot
        New-Item -ItemType Directory -Force -Path $backupRoot | Out-Null
        $backup = Join-Path $backupRoot ((Get-Date -Format 'yyyyMMdd-HHmmss') + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
        Assert-NoReparse $game $backup
        New-Item -ItemType Directory -Path $backup | Out-Null

        $recordPaths = [Collections.Generic.List[string]]::new()
        foreach ($write in $writes) {
            if (-not $recordPaths.Contains($write.Relative)) {
                $recordPaths.Add($write.Relative)
            }
        }
        $doorPath = Join-Path $game 'doorstop_config.ini'
        $settings = @{}
        foreach ($relative in @('doorstop_config.ini', 'BepInEx\config\BepInEx.cfg')) {
            $destination = Join-Path $game $relative
            Assert-NoReparse $game $destination
            $inputFile = $destination
            if (-not (Test-Path -LiteralPath $destination -PathType Leaf)) {
                $inputFile = ($writes | Where-Object Relative -eq $relative).Source
            }
            $original = if ($inputFile) { Get-Content -Raw -Encoding UTF8 -LiteralPath $inputFile } else { '' }
            if ($destination -eq $doorPath) {
                $text = Set-IniValue $original 'General' 'enabled' 'true'
                $text = Set-IniValue $text 'General' 'target_assembly' 'BepInEx\core\BepInEx.Preloader.dll'
                $text = Set-IniValue $text 'General' 'redirect_output_log' 'true'
                $text = Set-IniValue $text 'UnityMono' 'dll_search_path_override' 'BepInEx\bcl'
            } else {
                $text = Set-IniValue $original 'Logging' 'UnityLogListening' 'false'
                $text = Set-IniValue $text 'Preloader.Entrypoint' 'Assembly' 'UnityEngine.CoreModule.dll'
                $text = Set-IniValue $text 'Preloader.Entrypoint' 'Type' 'Application'
                $text = Set-IniValue $text 'Preloader.Entrypoint' 'Method' 'Internal_ApplicationInit'
            }
            if ($text -ceq $original) { continue }
            $settings[$destination] = $text
            if (-not $recordPaths.Contains($relative)) {
                $recordPaths.Add($relative)
            }
        }
        $records = @()
        foreach ($relative in $recordPaths) {
            $records += New-WriteRecord $relative $game $backup
        }

        try {
            foreach ($write in $writes) {
                $target = Join-Path $game $write.Relative
                Assert-NoReparse $game $target
                New-Item -ItemType Directory -Force -Path (Split-Path -Parent $target) | Out-Null
                Copy-Item -LiteralPath $write.Source -Destination $target -Force
            }

            foreach ($destination in $settings.Keys) {
                New-Item -ItemType Directory -Force -Path (Split-Path -Parent $destination) | Out-Null
                [IO.File]::WriteAllText($destination, $settings[$destination], [Text.UTF8Encoding]::new($false))
            }

            foreach ($record in $records) {
                $target = Join-Path $game ([string]$record.Path)
                $record.InstalledHash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
            }
            [ordered]@{ GamePath = $game; Records = $records; CreatedUtc = [DateTime]::UtcNow.ToString('o') } |
                ConvertTo-Json -Depth 5 |
                Set-Content -LiteralPath (Join-Path $backup 'rollback.json') -Encoding UTF8
        } catch {
            Restore-Records $records $backup $game -AllowNoInstalledHash
            throw
        }
        Write-Host "安装完成。逐文件备份位于：$backup" -ForegroundColor Green
    } elseif ($Action -eq 'Check') {
        $game = Assert-GamePath (Read-Path '输入游戏目录' $GamePath)
        $paths = @('BepInEx\core\BepInEx.Preloader.dll', 'BepInEx\core\BepInEx.dll', 'BepInEx\core\0Harmony.dll',
            'BepInEx\config\BepInEx.cfg', 'winhttp.dll', 'doorstop_config.ini', $PluginRelative)
        foreach ($name in $BclNames) {
            $paths += ('BepInEx\bcl\' + $name)
        }
        $missing = 0
        foreach ($relative in $paths) {
            $exists = Test-Path -LiteralPath (Join-Path $game $relative) -PathType Leaf
            if (-not $exists) { $missing++ }
            $status = if ($exists) { 'OK' } else { '缺失' }
            Write-Host ('{0,-75} {1}' -f $relative, $status)
        }
        if ($missing) { throw "有 $missing 个文件缺失，请选择 1 安装或修复。" }
        Write-Host '所需文件齐全。请启动游戏，在主菜单确认 DLC 对战入口。'
    } elseif ($Action -eq 'Rollback') {
        $game = Assert-GamePath (Read-Path '输入游戏目录' $GamePath)
        $root = Join-Path $game '.swarmqueen-installer-backups'
        if ([string]::IsNullOrWhiteSpace($BackupPath)) {
            $latest = Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue |
                Where-Object { Test-Path -LiteralPath (Join-Path $_.FullName 'rollback.json') -PathType Leaf } |
                Sort-Object LastWriteTimeUtc -Descending |
                Select-Object -First 1
            if (-not $latest) {
                throw '没有找到可回滚的安装备份。'
            }
            $BackupPath = $latest.FullName
        }
        $backup = Get-FullPath $BackupPath
        if (-not $backup.StartsWith($root + '\', [StringComparison]::OrdinalIgnoreCase)) {
            throw '备份目录必须位于当前游戏目录的备份区。'
        }
        $manifestPath = Join-Path $backup 'rollback.json'
        Assert-NoReparse $root $manifestPath
        if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
            throw '所选备份缺少 rollback.json。'
        }
        $manifest = Get-Content -Raw -Encoding UTF8 -LiteralPath $manifestPath | ConvertFrom-Json
        if ([IO.Path]::GetFullPath($manifest.GamePath).TrimEnd('\') -ne $game) {
            throw '备份对应的游戏目录不一致。'
        }
        Restore-Records $manifest.Records $backup $game
        Write-Host '已逐文件恢复安装前状态。' -ForegroundColor Green
    } else {
        $game = Assert-GamePath (Read-Path '输入游戏目录' $GamePath)
        $plugin = Join-Path $game $PluginRelative
        Assert-NoReparse $game $plugin
        if (Test-Path -LiteralPath $plugin -PathType Leaf) {
            Remove-Item -LiteralPath $plugin -Force
            Write-Host '已卸载插件 DLL。BepInEx 环境和配置保留。' -ForegroundColor Green
        } else {
            Write-Host '插件 DLL 不存在，无需卸载。'
        }
    }
} catch {
    Write-Host "操作失败：$($_.Exception.Message)" -ForegroundColor Red
    exit 1
}

if (-not $NoPause -and $Host.Name -eq 'ConsoleHost') {
    Read-Host '按 Enter 关闭' | Out-Null
}
