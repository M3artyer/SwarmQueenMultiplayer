$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$installer = Join-Path $root 'tools\Install.ps1'
$sandbox = Join-Path $PSScriptRoot ('.simulation-'+[guid]::NewGuid().ToString('N'))

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) {
        throw "测试失败：$Message"
    }
}

try {
    $game = Join-Path $sandbox 'Fake Game'
    $source = Join-Path $sandbox 'BepInEx-Source'
    $bcl = Join-Path $sandbox 'Unity-BCL'
    $pkg = Join-Path $sandbox 'Plugin'
    New-Item -ItemType Directory -Force -Path $game,$source,$bcl,$pkg | Out-Null
    Set-Content -LiteralPath (Join-Path $game 'SwarmQueen_Mutation.exe') -Value 'test executable' -Encoding ASCII
    $sourceBe = Join-Path $source 'BepInEx'
    New-Item -ItemType Directory -Force -Path (Join-Path $sourceBe 'core') | Out-Null
    foreach ($name in @('BepInEx.dll','0Harmony.dll')) {
        Set-Content -LiteralPath (Join-Path $sourceBe "core\$name") -Value 'fixture' -Encoding ASCII
    }
    Set-Content -LiteralPath (Join-Path $sourceBe 'core\BepInEx.Preloader.dll') -Value 'fake preloader' -Encoding ASCII
    New-Item -ItemType Directory -Force -Path (Join-Path $sourceBe 'config') | Out-Null
    Set-Content -LiteralPath (Join-Path $sourceBe 'config\BepInEx.cfg') -Value "[Logging]`r`nKeepThis = true`r`n" -Encoding UTF8
    Set-Content -LiteralPath (Join-Path $source 'winhttp.dll') -Value 'fake bootstrap' -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $source 'doorstop_config.ini') -Value "[General]`r`ncustom_setting = preserve-me`r`nenabled = false`r`n[UnityMono]`r`ndll_search_path_override = old`r`n" -Encoding UTF8
    foreach ($n in @('mscorlib.dll','System.dll','System.Core.dll','System.Configuration.dll')) { Set-Content -LiteralPath (Join-Path $bcl $n) -Value "fake $n" -Encoding ASCII }
    $plugin = Join-Path $pkg 'SwarmQueenMultiplayer.dll'
    Set-Content -LiteralPath $plugin -Value 'fake plugin v1' -Encoding ASCII
    Set-Content -LiteralPath (Join-Path $game 'doorstop_config.ini') -Value "custom_key = keep-me`r`ncustom_setting = preserve-me`r`nenabled = false`r`n" -Encoding UTF8
    & $installer -Action Install -GamePath $game -BepInExSource $source -BclSource $bcl -PluginSource $plugin -NoPause
    Assert-True (Test-Path -LiteralPath (Join-Path $game 'BepInEx\plugins\SwarmQueenMultiplayer\SwarmQueenMultiplayer.dll')) '插件已安装'
    Assert-True ((Get-Content -Raw -LiteralPath (Join-Path $game 'doorstop_config.ini')) -match 'target_assembly\s*=\s*BepInEx\\core') 'Doorstop General 字段写入'
    Assert-True ((Get-Content -Raw -LiteralPath (Join-Path $game 'doorstop_config.ini')) -match 'dll_search_path_override\s*=\s*BepInEx\\bcl') 'Doorstop UnityMono 字段写入'
    Assert-True ((Get-Content -Raw -LiteralPath (Join-Path $game 'doorstop_config.ini')) -match 'custom_setting\s*=\s*preserve-me') 'Doorstop 其他字段保留'
    Assert-True ((Get-Content -Raw -LiteralPath (Join-Path $game 'BepInEx\config\BepInEx.cfg')) -match 'KeepThis\s*=\s*true') 'BepInEx 其他字段保留'
    Assert-True ((Get-Content -Raw -LiteralPath (Join-Path $game 'BepInEx\config\BepInEx.cfg')) -match 'Internal_ApplicationInit') '入口点字段写入'
    $backups = Get-ChildItem -LiteralPath (Join-Path $game '.swarmqueen-installer-backups') -Directory
    Assert-True ($backups.Count -eq 1) '安装备份已创建'
    & $installer -Action Check -GamePath $game -NoPause
    $extra = Join-Path $game 'BepInEx\plugins\SwarmQueenMultiplayer.dll'
    Copy-Item -LiteralPath $plugin -Destination $extra
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $installer -Action Install -GamePath $game -PluginSource $plugin -NoPause
    Assert-True ($LASTEXITCODE -ne 0) '重复安装会被阻止'
    Remove-Item -LiteralPath $extra
    Set-Content -LiteralPath $plugin -Value 'fake plugin v2' -Encoding ASCII
    & $installer -Action Install -GamePath $game -PluginSource $plugin -NoPause
    $latestBackup = Get-ChildItem -LiteralPath (Join-Path $game '.swarmqueen-installer-backups') -Directory | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
    $manifest = Get-Content -LiteralPath (Join-Path $latestBackup.FullName 'rollback.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    Assert-True (@($manifest.Records).Count -eq 1) '更新时仅插件产生改动'
    $installedPlugin = Join-Path $game 'BepInEx\plugins\SwarmQueenMultiplayer\SwarmQueenMultiplayer.dll'
    Set-Content -LiteralPath $installedPlugin -Value 'local user change' -Encoding ASCII
    & (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe') -NoLogo -NoProfile -ExecutionPolicy Bypass -File $installer -Action Rollback -GamePath $game -BackupPath $latestBackup.FullName -NoPause
    Assert-True ($LASTEXITCODE -ne 0) '回滚拒绝覆盖安装后修改的文件'
    Assert-True ((Get-Content -Raw -LiteralPath $installedPlugin).Trim() -eq 'local user change') '冲突回滚未改动用户文件'
    Copy-Item -LiteralPath $plugin -Destination $installedPlugin -Force
    $backupPlugin = Join-Path $latestBackup.FullName 'BepInEx\plugins\SwarmQueenMultiplayer\SwarmQueenMultiplayer.dll'
    $original = [IO.File]::ReadAllBytes($backupPlugin)
    Set-Content -LiteralPath $backupPlugin -Value 'damaged backup' -Encoding ASCII
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $installer -Action Rollback -GamePath $game -BackupPath $latestBackup.FullName -NoPause
    Assert-True ($LASTEXITCODE -ne 0) '回滚拦截损坏的备份'
    Assert-True ((Get-FileHash $installedPlugin).Hash -eq (Get-FileHash $plugin).Hash) '备份损坏时保留现有文件'
    [IO.File]::WriteAllBytes($backupPlugin, $original)
    & $installer -Action Rollback -GamePath $game -BackupPath $latestBackup.FullName -NoPause
    Assert-True ((Get-Content -Raw -LiteralPath $installedPlugin).Trim() -eq 'fake plugin v1') '回滚恢复更新前的插件版本'
    & $installer -Action Uninstall -GamePath $game -NoPause
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $game 'BepInEx\plugins\SwarmQueenMultiplayer\SwarmQueenMultiplayer.dll'))) '卸载只删除插件 DLL'
    Assert-True (Test-Path -LiteralPath (Join-Path $game 'BepInEx\core\BepInEx.Preloader.dll')) '卸载保留 BepInEx'
    $packRoot = Join-Path $sandbox 'PackageRepo'
    New-Item -ItemType Directory -Force -Path (Join-Path $packRoot 'src\SwarmQueenMultiplayer\artifacts\build'),(Join-Path $packRoot 'docs'),(Join-Path $packRoot 'tools') | Out-Null
    foreach ($name in @('LICENSE','README.md','CHANGELOG.md')) { Copy-Item -LiteralPath (Join-Path $root $name) -Destination (Join-Path $packRoot $name) }
    foreach ($doc in @('guide.md', 'development.md', 'third-party.md')) {
        Copy-Item -LiteralPath (Join-Path $root "docs\$doc") -Destination (Join-Path $packRoot 'docs')
    }
    Copy-Item -LiteralPath (Join-Path $root 'tools\Install.ps1') -Destination (Join-Path $packRoot 'tools\Install.ps1')
    Copy-Item -LiteralPath (Join-Path $root 'tools\Setup.cmd') -Destination (Join-Path $packRoot 'tools\Setup.cmd')
    Copy-Item -LiteralPath (Join-Path $root 'tools\Package.ps1') -Destination (Join-Path $packRoot 'tools\Package.ps1')
    $dll = 'src\SwarmQueenMultiplayer\artifacts\build\SwarmQueenMultiplayer.dll'
    Copy-Item -LiteralPath (Join-Path $root $dll) -Destination (Join-Path $packRoot $dll)
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $packRoot 'tools\Package.ps1')
    Assert-True ($LASTEXITCODE -eq 0) '默认仓库路径可打包'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    foreach ($archiveName in @('SwarmQueenMultiplayer-0.3.1-Plugin.zip','SwarmQueenMultiplayer-0.3.1-Setup.zip')) {
        $archivePath = Join-Path $packRoot ('artifacts\'+$archiveName)
        Assert-True (Test-Path -LiteralPath $archivePath) "生成 $archiveName"
        $actual = (Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash.ToLowerInvariant()
        $declared = (Get-Content -Raw -LiteralPath ($archivePath+'.sha256')).Split(' ')[0]
        Assert-True ($actual -eq $declared) "$archiveName SHA256"
        $zip = [IO.Compression.ZipFile]::OpenRead($archivePath)
        try {
            $entryNames = @($zip.Entries | ForEach-Object { $_.FullName.Replace('\','/') })
            $kind = if ($archiveName -like '*Plugin.zip') { 'Plugin' } else { 'Setup' }
            $expected = @('LICENSE', 'README.md', 'CHANGELOG.md',
                'docs/guide.md', 'docs/development.md', 'docs/third-party.md')
            if ($kind -eq 'Setup') {
                $expected += @('Setup.cmd', 'Install.ps1', 'Payload/Plugin/SwarmQueenMultiplayer.dll')
            } else {
                $expected += 'SwarmQueenMultiplayer.dll'
            }
            $paths = @($expected | ForEach-Object { "$kind/$_" })
            $files = @($entryNames | Where-Object { -not $_.EndsWith('/') })
            $difference = Compare-Object -ReferenceObject $paths -DifferenceObject $files -CaseSensitive
            Assert-True (-not $difference) "$archiveName 文件清单异常：$($difference.InputObject)"
        } finally { $zip.Dispose() }
    }
    $setupDir = Join-Path $sandbox 'ExtractedSetup'
    New-Item -ItemType Directory -Force -Path $setupDir | Out-Null
    [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $packRoot 'artifacts\SwarmQueenMultiplayer-0.3.1-Setup.zip'),$setupDir)
    $setupCmd = Join-Path $setupDir 'Setup\Setup.cmd'
    function Invoke-SetupMenu([string]$Selection, [bool]$ShouldSucceed) {
        $process = New-Object Diagnostics.Process
        try {
            $start = $process.StartInfo
            $start.FileName = Join-Path $env:SystemRoot 'System32\cmd.exe'
            $start.Arguments = '/d /c call "' + $setupCmd + '"'
            $start.UseShellExecute = $false
            $start.RedirectStandardInput = $true
            $start.RedirectStandardOutput = $true
            $start.RedirectStandardError = $true
            $start.CreateNoWindow = $true
            [void]$process.Start()
            $output = $process.StandardOutput.ReadToEndAsync()
            $errors = $process.StandardError.ReadToEndAsync()
            $process.StandardInput.WriteLine($Selection)
            $process.StandardInput.WriteLine($game)
            $process.StandardInput.WriteLine('')
            $process.StandardInput.Close()
            $process.WaitForExit()
            Assert-True (($process.ExitCode -eq 0) -eq $ShouldSucceed) "菜单 $Selection $($output.Result) $($errors.Result)"
            if ($Selection -eq '2') {
                Assert-True ($output.Result -match 'doorstop_config.ini') 'Setup.cmd 显示检查结果'
            }
        } finally {
            $process.Dispose()
        }
    }

    Invoke-SetupMenu '2' $false
    Invoke-SetupMenu '1' $true
    $releaseHash = (Get-FileHash -LiteralPath (Join-Path $root $dll)).Hash
    Assert-True ((Get-FileHash -LiteralPath $installedPlugin).Hash -eq $releaseHash) '解压后安装实际构建的插件'
    Invoke-SetupMenu '2' $true
    Invoke-SetupMenu '4' $true
    Assert-True (-not (Test-Path -LiteralPath $installedPlugin)) '菜单回滚至安装前无插件的状态'
    Write-Host '模拟安装、检查、更新覆盖、卸载和回滚全部通过。' -ForegroundColor Green
} finally {
    if (Test-Path -LiteralPath $sandbox) {
        Remove-Item -LiteralPath $sandbox -Recurse -Force
    }
}
