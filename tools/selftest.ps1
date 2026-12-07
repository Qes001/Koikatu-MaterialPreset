$ErrorActionPreference = 'Stop'

$managed = 'E:\game\GDAkk\Koikatu\Koikatu_Data\Managed'
$core    = 'E:\game\GDAkk\Koikatu\BepInEx\core'
$dist    = 'E:\Dowond\009\dist\KK_MaterialPreset.dll'

[System.Reflection.Assembly]::LoadFrom((Join-Path $core 'BepInEx.dll')) | Out-Null
[System.Reflection.Assembly]::LoadFrom((Join-Path $managed 'UnityEngine.dll')) | Out-Null
$asm = [System.Reflection.Assembly]::LoadFrom($dist)
Write-Output "loaded: $($asm.FullName)"

$t = $asm.GetType('KK_MaterialPreset.MaterialPresetPlugin')
foreach ($a in $t.GetCustomAttributes($false)) {
    $vals = @()
    foreach ($p in $a.GetType().GetProperties()) {
        if ($p.DeclaringType -eq $a.GetType()) { $vals += ($p.Name + '=' + $p.GetValue($a, $null)) }
    }
    Write-Output ("attr: " + $a.GetType().FullName + " :: " + ($vals -join ', '))
}

$B = [System.Reflection.BindingFlags]
$presetType = $asm.GetType('KK_MaterialPreset.PresetData')
$ioType     = $asm.GetType('KK_MaterialPreset.PresetIO')

$p = [Activator]::CreateInstance($presetType, $true)
$p.ShaderName   = 'StockingsPBR'
$p.MaterialName = 'cf_m_panst_02'
$p.Note         = 'black 0.35 "quoted" / slash'
$p.RenderQueue  = 3000
$p.Created      = '2026-12-07 21:30:00'
$p.Floats.Add('_Alpha', [single]0.35)
$p.Floats.Add('_Solidness', [single]0.35)

$unityAsm  = [AppDomain]::CurrentDomain.GetAssemblies() | Where-Object { $_.GetName().Name -eq 'UnityEngine' } | Select-Object -First 1
Write-Output "unity: $($unityAsm.FullName)"
$colorType = $unityAsm.GetType('UnityEngine.Color')
$vecType   = $unityAsm.GetType('UnityEngine.Vector4')
$c = [Activator]::CreateInstance($colorType, @([single]0.2, [single]0.2, [single]0.22, [single]1.0))
$v = [Activator]::CreateInstance($vecType, @([single]1.0, [single]1.0, [single]0.0, [single]0.0))
$p.Colors.Add('_Color', $c)
$p.TextureUV.Add('_MainTex', $v)

$tmpJson = Join-Path $env:TEMP 'preset_test.json'
$tmpTxt  = Join-Path $env:TEMP 'preset_test.txt'
$writeJson = $ioType.GetMethod('WriteJson', $B::Static -bor $B::Public)
$writeTxt  = $ioType.GetMethod('WriteTxt',  $B::Static -bor $B::Public)
$a1 = New-Object 'System.Object[]' 2
$a1[0] = $p
$a1[1] = [string]$tmpJson
$writeJson.Invoke($null, $a1)
$a1[1] = [string]$tmpTxt
$writeTxt.Invoke($null, $a1)

Write-Output '---- json ----'
Write-Output ([System.IO.File]::ReadAllText($tmpJson))
Write-Output '---- txt ----'
Write-Output ([System.IO.File]::ReadAllText($tmpTxt))

$read = $ioType.GetMethod('Read', $B::Static -bor $B::Public)
$a2 = New-Object 'System.Object[]' 1
$a2[0] = [string]$tmpJson
$r1 = $read.Invoke($null, $a2)
$a2[0] = [string]$tmpTxt
$r2 = $read.Invoke($null, $a2)

foreach ($pair in @(@('json', $r1), @('txt', $r2))) {
    $r = $pair[1]
    $okNote  = ($r.Note -eq $p.Note)
    $okAlpha = ([math]::Abs([single]$r.Floats['_Alpha'] - [single]0.35) -lt 0.0001)
    $okRQ    = ($r.RenderQueue -eq 3000)
    $okColor = ($r.Colors.ContainsKey('_Color') -and ([math]::Abs([single]$r.Colors['_Color'].r - [single]0.2) -lt 0.0001))
    $okUV    = ($r.TextureUV.ContainsKey('_MainTex'))
    Write-Output ("{0}: note={1} alpha={2} rq={3} color={4} uv={5} shader={6} count={7}" -f `
        $pair[0], $okNote, $okAlpha, $okRQ, $okColor, $okUV, $r.ShaderName, $r.Count)
}

Remove-Item $tmpJson, $tmpTxt -Force -ErrorAction SilentlyContinue
