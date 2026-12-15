<#
.SYNOPSIS
  Read-only dependency audit. Resolves every TypeReference / MemberReference of one or
  more assemblies against a set of search directories, using Cecil without its
  version-sensitive resolver and WITH type-forwarder following, so trimmed/copied
  framework DLLs produce no version noise.

  Purpose: prove which types/members are genuinely missing from a trimmed Unity Managed
  folder before attributing a crash to BepInEx / MonoMod behaviour.

  Usage (must run in-session, not via a child pwsh):
    & .\DependencyAudit.ps1 -Assemblies 'a.dll','b.dll' -Dirs 'dir1','dir2' [-Members]
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string[]]$Assemblies,
    [Parameter(Mandatory = $true)][string[]]$Dirs,
    [switch]$Members
)

$ErrorActionPreference = 'Stop'

$cecilPath = $null
foreach ($d in $Dirs) {
    $c = Join-Path $d 'Mono.Cecil.dll'
    if (Test-Path -LiteralPath $c) { $cecilPath = $c; break }
}
if (-not $cecilPath) { throw "Mono.Cecil.dll not found in: $($Dirs -join '; ')" }
Add-Type -Path $cecilPath

$rp = [Mono.Cecil.ReaderParameters]@{ ReadingMode = [Mono.Cecil.ReadingMode]::Deferred }

# ---- index: simple name -> ModuleDefinition ; exported (forwarded) types -------------
$index = @{}
$exports = @{}   # "asmName|fullName" -> targetAsmName
foreach ($d in $Dirs) {
    if (-not (Test-Path -LiteralPath $d)) { continue }
    foreach ($f in Get-ChildItem -LiteralPath $d -Filter *.dll -File) {
        $n = $f.BaseName
        if ($index.ContainsKey($n)) { continue }
        try {
            $a = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($f.FullName, $rp)
            $index[$n] = $a.MainModule
            foreach ($et in $a.MainModule.ExportedTypes) {
                $scope = if ($et.Scope) { $et.Scope.Name } else { '' }
                if ($scope) { $exports["$n|$($et.FullName)"] = $scope }
            }
        } catch { }
    }
}

function Get-ModuleByScope {
    param($scope)
    if ($null -eq $scope) { return $null }
    if ($scope -is [Mono.Cecil.ModuleDefinition]) { return $scope }
    $n = $scope.Name
    if ($index.ContainsKey($n)) { return $index[$n] }
    return $null
}

function Find-TypeInModule {
    param([Mono.Cecil.ModuleDefinition]$mod, [string]$fullName)
    if (-not $mod) { return $null }
    $td = $mod.GetType($fullName)
    if ($td) { return $td }
    foreach ($t in $mod.Types) {
        foreach ($nt in $t.NestedTypes) {
            if ($nt.FullName -eq $fullName) { return $nt }
            foreach ($nnt in $nt.NestedTypes) { if ($nnt.FullName -eq $fullName) { return $nnt } }
        }
    }
    return $null
}

# resolve a type reference, following type forwarders up to 6 hops
function Resolve-TypeRef {
    param([string]$scopeName, [string]$fullName)
    $seen = @{}
    $cur = $scopeName
    for ($hop = 0; $hop -lt 6; $hop++) {
        if (-not $cur -or $seen.ContainsKey($cur)) { break }
        $seen[$cur] = $true
        if (-not $index.ContainsKey($cur)) { return @{ ok = $false; reason = "assembly '$cur' not found" } }
        $mod = $index[$cur]
        $td = Find-TypeInModule $mod $fullName
        if ($td) { return @{ ok = $true; type = $td; module = $cur } }
        $key = "$cur|$fullName"
        if ($exports.ContainsKey($key)) { $cur = $exports[$key]; continue }
        return @{ ok = $false; reason = "type not defined nor forwarded in '$cur'" }
    }
    return @{ ok = $false; reason = 'forwarder loop or too deep' }
}

foreach ($path in $Assemblies) {
    if (-not (Test-Path -LiteralPath $path)) { "MISSING ASSEMBLY FILE: $path"; continue }
    $asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($path, $rp)
    $mod = $asm.MainModule
    "##### $([System.IO.Path]::GetFileName($path))  ($($asm.Name.Name) v$($asm.Name.Version))"

    $typeFail = [ordered]@{}
    foreach ($tr in $mod.GetTypeReferences()) {
        $sn = if ($tr.Scope) { $tr.Scope.Name } else { '<none>' }
        $r = Resolve-TypeRef $sn $tr.FullName
        if (-not $r.ok) { $typeFail["$sn :: $($tr.FullName)  [$($r.reason)]"] = 1 }
    }
    if ($typeFail.Count -eq 0) { "  TYPE REFS: all resolved" }
    else {
        "  TYPE REFS UNRESOLVED: $($typeFail.Count)"
        foreach ($k in $typeFail.Keys) { "    ! $k" }
    }

    if ($Members) {
        $memFail = [ordered]@{}
        foreach ($mr in $mod.GetMemberReferences()) {
            $decl = $mr.DeclaringType
            $sn = if ($decl.Scope) { $decl.Scope.Name } else { '<none>' }
            $r = Resolve-TypeRef $sn $decl.FullName
            if (-not $r.ok) { $memFail["$sn :: $($decl.FullName).$($mr.Name)  [declaring type: $($r.reason)]"] = 1; continue }
            $td = $r.type
            $found = $false
            if ($mr -is [Mono.Cecil.MethodReference]) {
                $nparams = $mr.Parameters.Count
                foreach ($m in $td.Methods) { if ($m.Name -eq $mr.Name -and $m.Parameters.Count -eq $nparams) { $found = $true; break } }
            } else {
                foreach ($f in $td.Fields) { if ($f.Name -eq $mr.Name) { $found = $true; break } }
            }
            if (-not $found) { $memFail["$($r.module) :: $($td.FullName).$($mr.Name)"] = 1 }
        }
        if ($memFail.Count -eq 0) { "  MEMBER REFS: all resolved" }
        else {
            "  MEMBER REFS UNRESOLVED: $($memFail.Count)"
            foreach ($k in $memFail.Keys) { "    ! $k" }
        }
    }
    $asm.Dispose()
}
