# 開發說明

**繁體中文** | [English](DEVELOPMENT_en.md)

## 建置與測試

1. 專案放在 `RimWorld\Mods\RimWarehubAppliedRimEnergy`，旁邊要有 `RimWorld\Mods\RimWarehub`（建置會用到它的 DLL 和引用清單）。
2. 執行 `_build\build.bat`，確認 `_build\build_log.txt` 最後一行是 `exit=0`。需要的工具與環境變數和 [RimWarehub](https://github.com/nekoyasha2512/RimWarehub/blob/main/DEVELOPMENT.md) 相同。
3. 背景測試（不開視窗，需要 Royalty、Biotech、Odyssey 與 Pick Up And Haul）：

```
powershell -NoProfile -ExecutionPolicy Bypass -File _build\tools\run_tests.ps1 -Rounds 2
```

`-Only zh` 只跑一種組合。`run_demo.ps1` 會開視窗展示場景。測試只在設定了環境變數 `RIMENERGY_DEVTEST` 時執行。

## 程式結構（`Source`）

| 資料夾 | 內容 |
| --- | --- |
| `Core` | 進入點、向 RimWarehub 登記 |
| `Network` | 線纜網路、控制器、終端、交易 |
| `Storage` | 儲存單元、驅動陣列、存入與取出 |
| `Bus`、`Hub`、`Bridge`、`Wireless`、`Rymtus` | 匯流排、供應中樞、量子橋、無線與發信器、晶體 |
| `Fetch` | 小人從網路取用物品 |
| `DevTest` | 自動測試與展示場景 |

## 給其他模組

這個模組沒有自己的穩定公開 API。擴充請優先用 [RimWarehub API](https://github.com/nekoyasha2512/RimWarehub/blob/main/API.md)；下面的 public 類別可以用，但以後可能改變。命名空間是 `RimWarehub.AppliedRimEnergy`。

- 新的儲存單元：XML 繼承 `RWARE_StorageUnitBase`，設定 `CompProperties_REStorageUnit` 的 `fields`、`powerDraw`、`slotTexPath`。
- 新的網路裝置：加上 `CompProperties_RENode`（`powerDraw`）。耗電會變動時實作 `IREPowerDraw`。
- 網路內容：`REDigital.AllThings`、`DigitalThings`、`Deposit`、`Extract`。`RimWarehubAPI.NetworkThings` 只包含櫃子，不含數位物品。
- 數位物品沒有生成在地圖上。不要把它們直接放進原版工作，要先取出。
- 所有工作台都會自動支援供應中樞，包含其他模組的。
- 控制器的電力元件必須是原版 `CompPowerTrader` 本身，子類別不會接上電網。
