[CmdletBinding()]
param([string]$RepositoryRoot)

$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($RepositoryRoot)) {
    $RepositoryRoot = Split-Path -Parent $PSScriptRoot
}
$root = (Resolve-Path -LiteralPath $RepositoryRoot).Path
$dll = Join-Path $root 'src\SwarmQueenMultiplayer\artifacts\build\SwarmQueenMultiplayer.dll'
$version = '0.3.1'
if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) {
    throw '请先完成插件 Release 构建。'
}
$assembly = [Reflection.AssemblyName]::GetAssemblyName($dll)
if ($assembly.Name -ne 'SwarmQueenMultiplayer' -or $assembly.Version.ToString(3) -ne $version) {
    throw "插件名称或版本不匹配，预期 SwarmQueenMultiplayer $version。"
}
$out = Join-Path $root 'artifacts'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$stage = Join-Path $out ('package-' + [guid]::NewGuid().ToString('N'))
$common = @('LICENSE', 'README.md', 'CHANGELOG.md',
    'docs\guide.md', 'docs\development.md', 'docs\third-party.md')

try {
    foreach ($kind in @('Plugin', 'Setup')) {
        $folder = Join-Path $stage $kind
        $payload = $folder
        if ($kind -eq 'Setup') {
            $payload = Join-Path $folder 'Payload\Plugin'
        }
        New-Item -ItemType Directory -Force -Path $payload | Out-Null
        New-Item -ItemType Directory -Force -Path (Join-Path $folder 'docs') | Out-Null
        Copy-Item -LiteralPath $dll -Destination $payload
        foreach ($relative in $common) {
            Copy-Item -LiteralPath (Join-Path $root $relative) -Destination (Join-Path $folder $relative)
        }
        if ($kind -eq 'Setup') {
            foreach ($script in @('Install.ps1', 'Setup.cmd')) {
                Copy-Item -LiteralPath (Join-Path $root "tools\$script") -Destination $folder
            }
        }
        $name = "SwarmQueenMultiplayer-$version-$kind.zip"
        $zip = Join-Path $stage $name
        Compress-Archive -LiteralPath $folder -DestinationPath $zip -CompressionLevel Optimal
        $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
        Set-Content -LiteralPath ($zip + '.sha256') -Value "$hash  $name" -Encoding ASCII
    }
    # Publish only after both archives are complete.
    foreach ($file in Get-ChildItem -LiteralPath $stage -File) {
        Copy-Item -LiteralPath $file.FullName -Destination $out -Force
        Write-Host "已生成 $($file.Name)"
    }
} finally {
    if (Test-Path -LiteralPath $stage) {
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
}
