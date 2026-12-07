param(
    [string]$GameRoot = 'E:\game\GDAkk\Koikatu',
    [string]$OutDir = '',
    [switch]$Deploy
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrEmpty($OutDir)) { $OutDir = Join-Path $root 'dist' }
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

$managed = Join-Path $GameRoot 'Koikatu_Data\Managed'
$core = Join-Path $GameRoot 'BepInEx\core'

$refs = @(
    (Join-Path $managed 'mscorlib.dll')
    (Join-Path $managed 'System.dll')
    (Join-Path $managed 'System.Core.dll')
    (Join-Path $managed 'UnityEngine.dll')
    (Join-Path $managed 'UnityEngine.UI.dll')
    (Join-Path $managed 'Assembly-CSharp.dll')
    (Join-Path $core 'BepInEx.dll')
    (Join-Path $core '0Harmony.dll')
)
foreach ($r in $refs) { if (-not (Test-Path $r)) { throw "missing reference: $r" } }

$sources = Get-ChildItem (Join-Path $root 'src\MaterialPreset') -Filter *.cs |
    ForEach-Object { $_.FullName }
$outDll = Join-Path $OutDir 'KK_MaterialPreset.dll'

function Invoke-Csc([string]$csc) {
    $args = @('/nologo', '/noconfig', '/target:library', '/nostdlib+', '/optimize+', "/out:$outDll") +
        ($refs | ForEach-Object { "/r:$_" }) + $sources
    & $csc @args
    return $LASTEXITCODE
}

# 优先用系统自带的 .NET Framework 编译器；不可用或失败时回退到 Roslyn
$frameworks = @(
    'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    'C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe'
)
$compiled = $false
foreach ($csc in $frameworks) {
    if (-not (Test-Path $csc)) { continue }
    $code = Invoke-Csc $csc
    if ($code -eq 0) { $compiled = $true; break }
    Write-Host "csc failed ($code), trying next"
}

if (-not $compiled) {
    # 系统编译器不可用时才用 Roslyn（这台机器上另一个工程里带着一份）
    $roslyn = 'C:\Users\muse\Desktop\py\SceneBrowser\_tools\roslyn\tasks\net472\csc.exe'
    if (Test-Path $roslyn) {
        $roslynArgs = @('/nologo', '/noconfig', '/target:library', '/nostdlib+', '/langversion:11', '/optimize+', "/out:$outDll") +
            ($refs | ForEach-Object { "/r:$_" }) + $sources
        & $roslyn @roslynArgs
        if ($LASTEXITCODE -eq 0) { $compiled = $true }
    }
}

if (-not $compiled) { throw 'compile failed' }
Write-Host "OK -> $outDll"

if ($Deploy) {
    $plugins = Join-Path $GameRoot 'BepInEx\plugins'
    $target = Join-Path $plugins 'KK_MaterialPreset.dll'
    if (Test-Path $target) {
        $bak = "$target.bak_" + (Get-Date -Format 'yyyyMMdd_HHmmss')
        Copy-Item $target $bak -Force
        Write-Host "backup -> $bak"
    }
    Copy-Item $outDll $target -Force
    Write-Host "deployed -> $target"
}
