#requires -Version 7.0
<#
    AssemblyProbe.ps1 - read .NET CLI metadata without a decompiler.

    Read-only inspection of managed assemblies: type names, method names and
    attributes, assembly references, target framework. Used to verify Harmony
    hook targets and BepInEx/Doorstop entry points against real metadata
    instead of guessing.

    Examples:
      pwsh -File AssemblyProbe.ps1 -Path BepInEx\core\BepInEx.Preloader.dll -All
      pwsh -File AssemblyProbe.ps1 -Path Managed\Assembly-CSharp.dll -TypeFilter 'UnitControl' -Members
#>
param(
    [Parameter(Mandatory = $true)][string]$Path,
    [string]$TypeFilter = '',
    [switch]$Types,
    [switch]$Members,
    [switch]$Refs,
    [switch]$All
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Reflection.Metadata | Out-Null

$stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
try {
    $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
    $md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)

    $asmDef = $md.GetAssemblyDefinition()
    Write-Output ("ASSEMBLY  {0}  v{1}" -f $md.GetString($asmDef.Name), $asmDef.Version)
    Write-Output ("CORFLAGS  {0}" -f $pe.PEHeaders.CorHeader.Flags)
    Write-Output ("MVID      {0}" -f $md.GetGuid($md.GetModuleDefinition().Mvid))
    Write-Output ''

    foreach ($h in $asmDef.GetCustomAttributes()) {
        $ca = $md.GetCustomAttribute($h)
        try {
            if ($ca.Constructor.Kind -ne 'MemberReference') { continue }
            $ctorRef = $md.GetMemberReference([System.Reflection.Metadata.MemberReferenceHandle]$ca.Constructor)
            $parent = $ctorRef.Parent
            if ($parent.Kind -ne 'TypeReference') { continue }
            $tr = $md.GetTypeReference([System.Reflection.Metadata.TypeReferenceHandle]$parent)
            $attrName = $md.GetString($tr.Name)
            if ($attrName -in @('TargetFrameworkAttribute', 'AssemblyFileVersionAttribute', 'AssemblyInformationalVersionAttribute')) {
                $blob = $md.GetBlobBytes($ca.Value)
                $text = [System.Text.Encoding]::UTF8.GetString($blob)
                Write-Output ("ATTR      {0}: {1}" -f $attrName, ($text -replace '[^\x20-\x7E]', ' ').Trim())
            }
        }
        catch { }
    }
    Write-Output ''

    if ($All -or $Refs) {
        Write-Output '--- ASSEMBLY REFERENCES ---'
        foreach ($rh in $md.AssemblyReferences) {
            $r = $md.GetAssemblyReference($rh)
            $tok = 'null'
            if (-not $r.PublicKeyOrToken.IsNil) {
                $bytes = $md.GetBlobBytes($r.PublicKeyOrToken)
                $tok = ([System.BitConverter]::ToString($bytes)).Replace('-', '').ToLowerInvariant()
            }
            Write-Output ("  {0}, Version={1}, Culture='{2}', PublicKeyToken={3}" -f $md.GetString($r.Name), $r.Version, $md.GetString($r.Culture), $tok)
        }
        Write-Output ''
    }

    $typeCount = 0
    $shown = 0
    $wantListing = $All -or $Types -or $Members -or [bool]$TypeFilter

    foreach ($th in $md.TypeDefinitions) {
        $typeCount++
        $td = $md.GetTypeDefinition($th)
        $ns = $md.GetString($td.Namespace)
        $tn = $md.GetString($td.Name)
        $full = $tn
        if ($ns.Length -gt 0) { $full = $ns + '.' + $tn }
        if ($TypeFilter.Length -gt 0 -and $full -notmatch $TypeFilter) { continue }
        if (-not $wantListing) { continue }
        $shown++
        Write-Output ("TYPE      {0}   [attrs=0x{1:X}]" -f $full, [int]$td.Attributes)
        if ($Members -or $All -or $TypeFilter.Length -gt 0) {
            foreach ($mh in $td.GetMethods()) {
                $m = $md.GetMethodDefinition($mh)
                $mn = $md.GetString($m.Name)
                Write-Output ("  METHOD  {0}   attrs=0x{1:X} rva=0x{2:X}" -f $mn, [int]$m.Attributes, $m.RelativeVirtualAddress)
            }
            foreach ($fh in $td.GetFields()) {
                $f = $md.GetFieldDefinition($fh)
                Write-Output ("  FIELD   {0}   attrs=0x{1:X}" -f $md.GetString($f.Name), [int]$f.Attributes)
            }
        }
    }
    Write-Output ''
    Write-Output ("SUMMARY   types={0} shown={1}" -f $typeCount, $shown)
}
finally {
    $stream.Dispose()
}
