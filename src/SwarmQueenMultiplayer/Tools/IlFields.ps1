#requires -Version 7.0
<#
    IlFields.ps1 - list the fields a method touches, by scanning its IL for
    ldsfld (0x7E) / stsfld (0x80) / ldfld (0x7D) / stfld (0x7F) tokens.

    Heuristic on purpose: this is a reasoning aid for "which static fields does
    this UI method read?", not a disassembler. Use it to identify the backing
    field of a HUD element instead of guessing.

    Example:
      pwsh -File IlFields.ps1 -Path Managed\Assembly-CSharp.dll -TypeFilter '^EggController$' -MethodFilter 'UpdateHarvesterImageDisplay'
#>
param(
    [Parameter(Mandatory = $true)][string]$Path,
    [string]$TypeFilter = '',
    [string]$MethodFilter = '',
    [switch]$IncludeStrings
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Reflection.Metadata | Out-Null

$stream = [System.IO.File]::Open($Path, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::ReadWrite)
try {
    $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
    $md = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)

    foreach ($th in $md.TypeDefinitions) {
        $td = $md.GetTypeDefinition($th)
        $ns = $md.GetString($td.Namespace)
        $tn = $md.GetString($td.Name)
        $full = if ($ns.Length -gt 0) { $ns + '.' + $tn } else { $tn }
        if ($TypeFilter.Length -gt 0 -and $full -notmatch $TypeFilter) { continue }

        foreach ($mh in $td.GetMethods()) {
            $m = $md.GetMethodDefinition($mh)
            $mn = $md.GetString($m.Name)
            if ($MethodFilter.Length -gt 0 -and $mn -notmatch $MethodFilter) { continue }
            if ($m.RelativeVirtualAddress -eq 0) { continue }

            try {
                $body = [System.Reflection.Metadata.PEReaderExtensions]::GetMethodBody($pe, $m.RelativeVirtualAddress)
                if ($null -eq $body) { continue }
                $raw = $body.GetILBytes()
                if ($null -eq $raw) { continue }
                if ($raw -is [byte[]]) { $il = $raw } else { $il = $raw.ToArray() }
            }
            catch { continue }
            if ($null -eq $il -or $il.Length -lt 5) { continue }
            $reads = New-Object System.Collections.Generic.List[string]
            $writes = New-Object System.Collections.Generic.List[string]
            $strings = New-Object System.Collections.Generic.List[string]

            for ($i = 0; $i -lt $il.Length - 4; $i++) {
                $op = $il[$i]
                if ($op -ne 0x7E -and $op -ne 0x80 -and $op -ne 0x7D -and $op -ne 0x7F) { continue }
                $token = [System.BitConverter]::ToInt32($il, $i + 1)
                if (($token -band 0xFF000000) -ne 0x04000000) { continue }
                try {
                    $fh = [System.Reflection.Metadata.Ecma335.MetadataTokens]::FieldDefinitionHandle($token -band 0x00FFFFFF)
                    $f = $md.GetFieldDefinition($fh)
                    $owner = $md.GetTypeDefinition($f.GetDeclaringType())
                    $name = $md.GetString($owner.Name) + '.' + $md.GetString($f.Name)
                }
                catch { continue }
                $list = if ($op -eq 0x7E -or $op -eq 0x7D) { $reads } else { $writes }
                if (-not $list.Contains($name)) { $list.Add($name) }
            }

            if ($IncludeStrings) {
                for ($i = 0; $i -lt $il.Length - 4; $i++) {
                    if ($il[$i] -ne 0x72) { continue }
                    $token = [System.BitConverter]::ToInt32($il, $i + 1)
                    if (($token -band 0xFF000000) -ne 0x70000000) { continue }
                    try {
                        $s = $md.GetUserString([System.Reflection.Metadata.Ecma335.MetadataTokens]::UserStringHandle($token -band 0x00FFFFFF))
                        if ($strings.Count -lt 12 -and $s.Length -gt 0) { $strings.Add($s) }
                    }
                    catch { }
                }
            }

            Write-Output ("METHOD {0}.{1}" -f $full, $mn)
            if ($reads.Count -gt 0) { Write-Output ("  reads  : " + ($reads -join ', ')) }
            if ($writes.Count -gt 0) { Write-Output ("  writes : " + ($writes -join ', ')) }
            if ($strings.Count -gt 0) { Write-Output ("  strings: " + (($strings | ForEach-Object { "'" + $_ + "'" }) -join ', ')) }
        }
    }
}
finally {
    $stream.Dispose()
}
