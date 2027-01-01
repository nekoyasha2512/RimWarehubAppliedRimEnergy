# 應用能源 背景自動測試（不開視窗）。
# 用法：powershell -NoProfile -ExecutionPolicy Bypass -File run_tests.ps1 [-Rounds 2] [-Only zh] [-Work 資料夾]
# 每輪同時跑三場：DLC＋Harmony 繁中、加上 Pick Up And Haul 英文、使用者自己的模組清單。
# 使用者的設定與存檔只會被複製，不會被修改；遊戲記錄在測試後放回原樣。
param([int]$Rounds = 2, [string[]]$Only = @(), [string]$Work = "$env:TEMP\rimenergy_test", [int]$Timeout = 600)
$ErrorActionPreference = 'Stop'
$game = (Resolve-Path "$PSScriptRoot\..\..\..\..").Path
$user = "$env:USERPROFILE\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios"
if (Get-Process RimWorld -ErrorAction SilentlyContinue) { throw '遊戲正在執行，先不要測試' }

$base = 'brrainz.harmony','ludeon.rimworld','ludeon.rimworld.royalty','ludeon.rimworld.biotech','ludeon.rimworld.odyssey'
$mine = 'matchaneko.rimwarehub','matchaneko.rimwarehubappliedrimenergy'
$setups = @(
    @{ name = 'zh';   lang = 'ChineseTraditional (繁體中文)'; mods = $base + $mine },
    @{ name = 'puah'; lang = 'English'; mods = $base + 'mehni.pickupandhaul' + $mine },
    @{ name = 'user'; lang = $null; mods = $null }
)
if ($Only) { $setups = @($setups | Where-Object { $_.name -in $Only }) }
foreach ($s in $setups) {
    $cfg = "$Work\$($s.name)\Config"
    New-Item -ItemType Directory -Force $cfg | Out-Null
    Copy-Item "$user\Config\*" $cfg -Recurse -Force
    [xml]$x = Get-Content "$cfg\ModsConfig.xml" -Encoding UTF8
    if ($s.mods) {
        $x.ModsConfigData.activeMods.RemoveAll()
        foreach ($m in $s.mods) { $li = $x.CreateElement('li'); $li.InnerText = $m; [void]$x.ModsConfigData['activeMods'].AppendChild($li) }
        $x.Save("$cfg\ModsConfig.xml")
        $p = Get-Content "$cfg\Prefs.xml" -Raw -Encoding UTF8
        $p -replace '<langFolderName>[^<]*', "<langFolderName>$($s.lang)" | Set-Content "$cfg\Prefs.xml" -Encoding UTF8
    }
}

$logs = 'Player.log','Player-prev.log'
New-Item -ItemType Directory -Force "$Work\logbak" | Out-Null
foreach ($l in $logs) { if (Test-Path "$user\Logs\$l") { Copy-Item "$user\Logs\$l" "$Work\logbak\$l" -Force } }
$bad = 0
try {
    for ($r = 1; $r -le $Rounds; $r++) {
        $run = foreach ($s in $setups) {
            $out = "$Work\$($s.name)\result.txt"
            if (Test-Path $out) { Remove-Item $out }
            $env:RIMENERGY_DEVTEST = $out
            $proc = Start-Process "$game\RimWorld.exe" -PassThru -WorkingDirectory $game -ArgumentList "`"-savedatafolder=$Work\$($s.name)`"", '-Headless', '-NoCrashDialog', '-quicktest'
            [pscustomobject]@{ name = $s.name; proc = $proc; out = $out }
        }
        $env:RIMENERGY_DEVTEST = $null
        foreach ($t in $run) {
            if (-not $t.proc.WaitForExit($Timeout * 1000)) { Stop-Process -Id $t.proc.Id -Force }
            $text = if (Test-Path $t.out) { Get-Content $t.out -Encoding UTF8 } else { @() }
            $result = $text | Where-Object { $_ -match '^RESULT' }
            "$r $($t.name) $(if ($result) { $result } else { '沒有結果' })"
            if ($result -notmatch 'failed=0') {
                $bad++
                $text | Where-Object { $_ -match '^FAIL' }
                if ($text) { Copy-Item $t.out "$Work\failed_${r}_$($t.name).txt" -Force }
            }
        }
    }
} finally {
    foreach ($l in $logs) { if (Test-Path "$Work\logbak\$l") { Copy-Item "$Work\logbak\$l" "$user\Logs\$l" -Force } }
}
"失敗 $bad 場；報告在 $Work"
exit $bad
