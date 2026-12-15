#requires -Version 7.0
<#
    MethodSignature.ps1 - print full method signatures (return type + parameter types)
    from CLI metadata, without a decompiler.

    Harmony patches must match the exact parameter list, so guessing here is costly:
    this script decodes the signature blob instead.

    Examples:
      pwsh -File MethodSignature.ps1 -Path Managed\Assembly-CSharp.dll -TypeFilter '^nectar$' -MethodFilter 'AddNectar'
      pwsh -File MethodSignature.ps1 -Path Managed\Assembly-CSharp.dll -TypeFilter 'Unit_Harvester'
#>
param(
    [Parameter(Mandatory = $true)][string]$Path,
    [string]$TypeFilter = '',
    [string]$MethodFilter = '',
    [switch]$Fields
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Reflection.Metadata | Out-Null

if (-not ('SigProvider' -as [type])) {
    Add-Type -ReferencedAssemblies 'System.Reflection.Metadata', 'System.Collections.Immutable', 'System.Runtime' -TypeDefinition @'
using System;
using System.Collections.Immutable;
using System.Reflection.Metadata;

public sealed class SigProvider : ISignatureTypeProvider<string, object>
{
    private static string Prim(PrimitiveTypeCode code) => code switch
    {
        PrimitiveTypeCode.Boolean => "bool",
        PrimitiveTypeCode.Byte => "byte",
        PrimitiveTypeCode.SByte => "sbyte",
        PrimitiveTypeCode.Char => "char",
        PrimitiveTypeCode.Int16 => "short",
        PrimitiveTypeCode.UInt16 => "ushort",
        PrimitiveTypeCode.Int32 => "int",
        PrimitiveTypeCode.UInt32 => "uint",
        PrimitiveTypeCode.Int64 => "long",
        PrimitiveTypeCode.UInt64 => "ulong",
        PrimitiveTypeCode.Single => "float",
        PrimitiveTypeCode.Double => "double",
        PrimitiveTypeCode.String => "string",
        PrimitiveTypeCode.Object => "object",
        PrimitiveTypeCode.IntPtr => "nint",
        PrimitiveTypeCode.UIntPtr => "nuint",
        PrimitiveTypeCode.Void => "void",
        PrimitiveTypeCode.TypedReference => "typedref",
        _ => code.ToString()
    };

    public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + new string(',', Math.Max(0, shape.Rank - 1)) + "]";
    public string GetByReferenceType(string elementType) => "ref " + elementType;
    public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";
    public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => genericType + "<" + string.Join(", ", typeArguments) + ">";
    public string GetGenericMethodParameter(object genericContext, int index) => "!!" + index;
    public string GetGenericTypeParameter(object genericContext, int index) => "!" + index;
    public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
    public string GetPinnedType(string elementType) => elementType;
    public string GetPointerType(string elementType) => elementType + "*";
    public string GetPrimitiveType(PrimitiveTypeCode typeCode) => Prim(typeCode);
    public string GetSZArrayType(string elementType) => elementType + "[]";
    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => reader.GetString(reader.GetTypeDefinition(handle).Name);
    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => reader.GetString(reader.GetTypeReference(handle).Name);
    public string GetTypeFromSpecification(MetadataReader reader, object genericContext, TypeSpecificationHandle handle, byte rawTypeKind) => "typespec";
}
'@ | Out-Null
}

$provider = [SigProvider]::new()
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

        Write-Output ("TYPE  {0}" -f $full)
        foreach ($mh in $td.GetMethods()) {
            $m = $md.GetMethodDefinition($mh)
            $mn = $md.GetString($m.Name)
            if ($MethodFilter.Length -gt 0 -and $mn -notmatch $MethodFilter) { continue }
            try {
                $sig = $m.DecodeSignature($provider, $null)
                $params = @()
                for ($i = 0; $i -lt $sig.ParameterTypes.Length; $i++) {
                    $params += ("{0} p{1}" -f $sig.ParameterTypes[$i], $i)
                }
                $static = if ($m.Attributes -band [System.Reflection.MethodAttributes]::Static) { 'static ' } else { '' }
                Write-Output ("  {0}{1} {2}({3})" -f $static, $sig.ReturnType, $mn, ($params -join ', '))
            }
            catch {
                Write-Output ("  <undecodable> {0}" -f $mn)
            }
        }
        if ($Fields) {
            foreach ($fh in $td.GetFields()) {
                $f = $md.GetFieldDefinition($fh)
                try {
                    $fsig = $f.DecodeSignature($provider, $null)
                    $static = if ($f.Attributes -band [System.Reflection.FieldAttributes]::Static) { 'static ' } else { '' }
                    Write-Output ("  FIELD {0}{1} {2}" -f $static, $fsig, $md.GetString($f.Name))
                }
                catch {
                    Write-Output ("  FIELD <undecodable> {0}" -f $md.GetString($f.Name))
                }
            }
        }
    }
}
finally {
    $stream.Dispose()
}
