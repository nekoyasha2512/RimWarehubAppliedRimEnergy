# 應用能源 展示場景（會開遊戲視窗，不會自己關閉）。設定與存檔都在獨立資料夾，不影響平常的遊戲。
param([string]$Work = "$env:TEMP\rimenergy_demo")
$ErrorActionPreference = 'Stop'
$game = (Resolve-Path "$PSScriptRoot\..\..\..\..").Path
$user = "$env:USERPROFILE\AppData\LocalLow\Ludeon Studios\RimWorld by Ludeon Studios"
if (Get-Process RimWorld -ErrorAction SilentlyContinue) { throw '遊戲正在執行，先不要開' }
New-Item -ItemType Directory -Force "$Work\Config", "$Work\logbak" | Out-Null
Copy-Item "$user\Config\*" "$Work\Config" -Recurse -Force
[xml]$x = Get-Content "$Work\Config\ModsConfig.xml" -Encoding UTF8
$x.ModsConfigData.activeMods.RemoveAll()
foreach ($m in 'brrainz.harmony','ludeon.rimworld','ludeon.rimworld.royalty','ludeon.rimworld.biotech','ludeon.rimworld.odyssey','matchaneko.rimwarehub','matchaneko.rimwarehubappliedrimenergy') {
    $li = $x.CreateElement('li'); $li.InnerText = $m; [void]$x.ModsConfigData['activeMods'].AppendChild($li)
}
$x.Save("$Work\Config\ModsConfig.xml")
$p = Get-Content "$Work\Config\Prefs.xml" -Raw -Encoding UTF8
$p = $p -replace '<langFolderName>[^<]*', '<langFolderName>ChineseTraditional (繁體中文)' -replace '<fullscreen>[^<]*', '<fullscreen>False' -replace '<screenWidth>[^<]*', '<screenWidth>1920' -replace '<screenHeight>[^<]*', '<screenHeight>1080' -replace '<uiScale>[^<]*', '<uiScale>1' -replace '<runInBackground>[^<]*', '<runInBackground>True'
Set-Content "$Work\Config\Prefs.xml" $p -Encoding UTF8
foreach ($l in 'Player.log','Player-prev.log') { if (Test-Path "$user\Logs\$l") { Copy-Item "$user\Logs\$l" "$Work\logbak\$l" -Force } }
if (Test-Path "$Work\result.txt") { Remove-Item "$Work\result.txt" }
$env:RIMENERGY_DEVTEST = "$Work\result.txt"
$env:RIMENERGY_DEVTEST_DEMO = '1'
$proc = Start-Process "$game\RimWorld.exe" -PassThru -WorkingDirectory $game -ArgumentList "`"-savedatafolder=$Work`"", '-NoCrashDialog', '-quicktest'
"PID $($proc.Id)"
# 等玩家自己關掉遊戲，再把記錄檔放回原樣
$proc.WaitForExit()
foreach ($l in 'Player.log','Player-prev.log') { if (Test-Path "$Work\logbak\$l") { Copy-Item "$Work\logbak\$l" "$user\Logs\$l" -Force } }
'遊戲已關閉，記錄檔已還原'
