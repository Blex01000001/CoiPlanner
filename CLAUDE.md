# CoiPlanner：Captain of Industry 產線規劃工具

Blazor WebAssembly 獨立版（.NET 8，靜態網站、沒有伺服器，程式整個在瀏覽器執行）＋ MudBlazor 的產線規劃與模擬工具。規劃與模擬不連線遊戲，資料來自 `Data/*.json`（只有資源儀表板頁會唯讀連到本機遊戲的 Web API）；規劃畫面是 ComfyUI 風格節點編輯器（@comfyorg/litegraph）。
**JS 只負責畫面，計算一律在 C# `Domain/`（不依賴 UI，附 xUnit 測試）。** 細節以程式碼與檔案開頭註解為準。

## 檔案地圖
| 檔案 | 負責 | 常見修改 |
|---|---|---|
| `Data/*.json` | 遊戲資料，依用途分檔（數字前綴決定載入順序，也決定資料瀏覽頁與選單的順序）：`10-products.json` 全部物品、`11-transports.json` 運輸方式；機器和它們的配方依產業分檔：`20-mining`（採集）、`30-steam`（鍋爐）、`31-power`（發電機）、`40-metallurgy`（冶金）、`50-petrochemical`（石化）、`60-chemistry`（化工、發酵）、`61-materials`（建材）、`62-agriculture`（農業與有機）、`70-assembly`（組裝）、`71-electronics`（電子：微晶片機、結晶器、鏡片拋光機）。建置時全部編進組件，啟動時 `GameDataLoader.LoadFromAssembly` 合併並驗證（跨檔引用沒問題），有錯網站無法啟動；**改了資料要重新建置** | 新增／刪除機器、配方、物品 |
| `Domain/Models/` | 領域模型。`ProductionPlan.cs`＝規劃檔格式；`Simulation.cs`＝模擬參數與狀態 | 加欄位 |
| `Domain/Services/PlanCalculator.cs` | 規劃檢查（問題清單）、額定速率、連線運輸上限；**不算實際流量**；問題（`PlanIssue`）只有訊息鍵 `issue.*`＋參數，句子在 `UiStrings`，畫面用 `Loc.Issue`，測試用 `IssueText.Zh()` | 新增檢查規則 |
| `Domain/Services/RecipeCostCalculator.cs` | 配方成本比較：選一個物品，列出能產出它的每個配方，展開到原料，算每 1 單位的原料（加權）、副產品，以及維持 1 單位/分的耗電、工人、維修。原料權重與指定的中間物品做法由使用者設定（存在瀏覽器 `coiplanner.costWeights`、`coiplanner.costRecipes`，不屬於規劃檔） | 成本規則 |
| `Domain/Services/MachineGraphBuilder.cs` | 機器關聯圖：機器可重複加入（`GraphMachine`，每台各自選配方）、倉庫（`MachineGraphWarehouse`，只存一種物品）；連線全由使用者建立（`GraphLink`），不會因為物品相同自動連。`LinkableProducts` 決定兩個節點之間能連哪些物品（來源已選配方的產出∩目標已選配方的輸入）、`IsValid` 判斷連線是否仍有效（取消配方後只是不畫，不刪） | 連線規則 |
| `Domain/Services/ProductionSimulator.cs` | 逐步模擬：實際流量、稼動率、狀態、物料平衡 | 模擬行為 |
| `Domain/Services/GameDataLoader.cs` | 載入與跨檔驗證遊戲資料 | 新資料欄位的驗證 |
| `Domain/Services/ProductionPlanSerializer.cs`、`JsonDefaults.cs` | 規劃 JSON（camelCase、允許註解與尾逗號） | 很少改 |
| `Components/Pages/Planner.razor`、`Planner.razor.cs` | 產線規劃頁：`.razor` 只有版面，`.razor.cs` 是 interop、模擬迴圈、面板切換、匯入匯出、自動存檔；**所有狀態都在這裡** | 流程、新的狀態或呼叫 |
| `Components/Planning/` | 規劃頁的畫面元件，只顯示並回報操作：`SimulationBar` 模擬控制列、`PlanPanel` 規劃面板（說明、匯出入、問題）、`BalancePanel` 物料平衡 | 面板與控制項的外觀 |
| `wwwroot/js/graphEditor.js`（入口）、`wwwroot/js/graphEditor/` | litegraph 包裝，拆成 ES 模組（模組表與覆寫清單在入口檔開頭）：`nodes.js` 節點類型、`plan.js` 存檔／載入、`status.js` 狀態與顏色、`colors.js` 物品顏色（連線、插槽、節點）、`stock.js` 暫存長條、`flow.js` 連線外觀、`viewport.js` 格線與 fit view、`menus.js` 選單與其動作、`linkPopup.js` 拖出連線放在空白處的跳窗（列出可接的節點、點選後新增並連線）、`language.js` 換語言（就地更新節點文字並重新註冊節點類型；JS 不存字典，字串表是 `UiStrings` 裡 `js.` 開頭的鍵，由 C# 傳入 `createEditor`／`setLanguage`，JS 用 `shared.js` 的 `t(key, ...args)`）、`editor.js` 核心與對 litegraph 的覆寫、`shared.js` 共用 | 畫布外觀與互動 |
| `Components/Pages/Home.razor` | 資料瀏覽（物品、配方、機器、運輸），路徑 `/data` | 顯示新資料欄位 |
| `Components/Pages/Cost.razor` | 配方成本頁（`/cost`，整頁滿版）：選物品、原料權重、指定中間物品做法、比較表；狀態都在這個頁面，選擇的物品、權重與指定的做法存瀏覽器 | 成本表的外觀與欄位 |
| `Components/Pages/MachineRelations.razor`、`.razor.cs` | 機器關聯圖頁（`/graph`，整頁滿版）：圖一開始是空的，右側面板加入機器（同一種可加很多台，編號以「#N」顯示在名稱後，每台只能選一個配方（單選，剛加入時不選；舊存檔選了多個的只留第一個））與倉庫（只存一種物品、吃什麼吐什麼）；連線由使用者從卡片邊框上物品的點拖到另一台建立（右邊輸出點拖到下游、左邊輸入點拖到上游，拖哪個點就連哪個物品；連線從輸出點畫到輸入點，和產線規劃頁一樣），連線上標出物品，點選機器或連線後按 Delete 刪除，面板也列出連線可刪、失效的會標示；全部存瀏覽器 `coiplanner.graphPlan`（`GraphSave`，不屬於規劃檔，不影響規劃與模擬）。圖由 `wwwroot/js/machineGraph.js` 畫（圓角矩形卡片：名稱＋左欄輸入、右欄輸出物品，物品點在邊框上，大小依內容，縮小時只畫名稱；力導向佈局，連線把下游往右拉並對齊物品點高度，亂數種子固定所以初始布局可重現；只管畫面，連線是否可連由 C# 判斷） | 圖的外觀與面板 |
| `Components/Pages/Resources.razor`、`Components/Resources/`、`Services/GameApiClient.cs`、`Services/ResourceStore.cs`、`Domain/Services/ResourceMetrics.cs`、`HistoryRanges.cs`、`HistoryLabels.cs`、`GameApiJson.cs`、`Domain/Models/GameApi.cs`、`wwwroot/js/resourceCharts.js`、`wwwroot/lib/echarts/` | 資源儀表板頁（`/resources`，整頁滿版，深色主題：樣式在 `wwwroot/resources.css`，覆寫 MudBlazor 色彩變數所以只影響這一頁；版面仿遊戲官方儀表板、**一整頁不捲動**（窄於 1100px 才改單欄可捲動）：左欄上面「資源清單」（佔左欄除了廢棄物面板以外的全部高度，大約 8 成）有「釘選／自選／全部」三個分頁（共用 `ResourceList`，欄位一樣：名稱、存量、淨產量、容量，點標題排序；自選的項目存在 localStorage `coiplanner.resourceCustom`，用自己畫的搜尋結果加入、不用 MudBlazor 彈出選單，深色主題下才不會出白色選單），下面是廢棄物面板（`WastePanel`；挑哪些產品在 `Domain/Services/WasteProducts.cs`（固定的 id 清單，含還沒解鎖的、顯示 0；API 沒有分類欄位，新廢棄物要手動加進去）：廢氣、廢水、垃圾、污泥、礦渣、有毒漿液、核廢料與污染量，列存量、上月產出、上月消耗、淨量，排放與處理在遊戲裡都算消耗，淨量為正＝累積標紅），中欄四張圖（產出與消耗折線、歷史存量折線，下面是分頁面板 `.res-bottom-panel`：「來源與去向」（每月來源堆疊長條、每月去向堆疊長條）｜「淨增減」｜「庫存水位」｜「廢棄物」（三種熱力圖各一個分頁、共用一個 `HeatmapPanel`，範圍跟著上面「產出與消耗」折線圖的時間範圍（30 天／180 天／1／5／10 年；30 天時庫存水位用日存量、其他用月資料）、每列一個資源、整段塞進面板寬度不橫向捲動（欄多時只標年份）、顏色依該列自己的範圍換算，規則在 `Domain/Services/Heatmaps.cs`；範圍跟著左邊清單的分頁，「全部」只取最紅的 20 列；點格子選取該資源；資料是全部產品的月史 `ResourceStore.GetHeatmapHistoryAsync`，切到分頁才抓）；每月來源／去向依「機器：配方」堆疊（例如「装配机 IV：钢 → 机械零件」，進口、出口、燃料、建設各一段）：**API 沒有每個月的機器明細**（只有本月、上月、今年、去年、累計），所以 `SourceSnapshotStore` 每個遊戲月把「上月」全部產品的明細存進瀏覽器 `coiplanner.sourceSnapshots`（`SourceSnapshotData`，最多 120 個月，換 gameId 就丟掉），當月用即時的 period=thisMonth，沒有快照的月份退回 API 的 `producedBy*`／`consumedBy*`／`dumped` 分類序列（`FlowCategories`，其中「工廠配方」＝總消耗減其他各類；圖上名稱後面有「（分類）」、顏色半透明），整理在 `Domain/Services/MonthlyWho.cs`），共用時間範圍 30 天／180 天／1／5／10 年（預設 1 年，存在 localStorage `coiplanner.resourceRange`），右欄工廠摘要（2×2 緊湊小卡：庫存總量、累計產出與去年、倉庫負載、活躍產品）、產出／消耗（上月）橫向長條面板（`FlowBookPanel`，仿官方 Order Book：上面綠紅比例長條，下面左右兩欄列出誰生產、誰消耗與數量，資料是 period=lastMonth 的來源與去向）與進出口樹狀圖（`TradePanel`，ECharts treemap：進口與出口的方塊混在一起依數量由大到小排、方塊大小＝數量、綠色進口、紅色出口、顏色越深代表和上一期比的變化越大，方塊上寫英文縮寫（`Domain/Services/ProductCodes.cs`，像官方的 STEE、FUEG、CONP2；用 `Product_` 之後的 id 拆字，三個單字以上多一個字母避免撞名）、數量與 ▲▼百分比，方塊內容（圖示、縮寫、數量、百分比）排版後用 graphic 畫在每個方塊正中央（上下左右置中；ECharts 自己的樹狀圖文字固定靠上，所以不用它），夠大才畫圖示、太小依序省略百分比、數量、縮寫；開發時注意：JS 模組網址的版本號是 commit SHA，沒 commit 前改了 JS 瀏覽器可能還在用舊的快取，要強制重新整理，點方塊選取該資源；說明文字放在標題旁的「?」提示（`.res-help`，純 CSS，內容在 `data-tip`）；右欄最寬 440px；比較規則在 `Domain/Services/TradeChange.cs`：本月比上月、今年比去年都按「已過的比例」縮小上一期再比（遊戲一個月 30 天、一年 12 個月），已過不到 10% 不算；上月比再上個月（近期月史）；累計沒有上一期；上一期是 0 顯示「新」；資料每 60 秒才更新一次，切換期間時馬上更新；stats 的 `producedByImport`／`consumedByExport`，可選本月／上月／今年／累計，沒有金額），標題下方是存量警報跑馬燈（`AlertTicker`），最下面是同高的資訊橫條（`StatusFooter`：API 連線、遊戲日期、存檔 gameId（API 沒有存檔名）、速度與暫停、上次更新（`ResourceStore.LastUpdatedUtc`）、靠右的現實日期時間 24 小時制，時區向 `resourceCharts.js` 的 `utcOffsetMinutes` 要，因為 WASM 的 TimeZoneInfo.Local 是 UTC）；清單的欄位是 名稱、存量、淨產量、120 天庫存趨勢線（`Sparkline`，顏色跟淨產量，資料是 history 的日存量，換日後才重抓）、容量（只有長條，數字在滑鼠提示裡）；**存量警報規則在 `Domain/Services/StockAlerts.cs`（門檻都是常數）**：最近 3 個完整月淨產量都為負且存量逐月下降，剩不到 3 個月危急、不到 12 個月警告，警報的資源在清單裡紅底閃爍（`.res-alarm`，`prefers-reduced-motion` 時不閃）；版面以 1920×1080 全螢幕為設計與驗證基準）：從遊戲內建的本機 Web API（預設 `http://127.0.0.1:3073`，**只送 GET `/api/v1/*`，不呼叫 `POST /command`**）取資料。`ResourceStore`（Singleton）輪詢：game-info 每 3 秒、stats 每 5 秒（遊戲執行中同一 tick 不重抓，暫停時照抓）；`sessionId` 變了丟掉全部快取；產品目錄與最近月史每個遊戲月重抓一次；點選產品時才抓 history 與 sources；中欄四張圖與產出／消耗面板自己聽 `ResourceStore.Changed`（參數沒變時 Blazor 不會再呼叫 `OnParametersSetAsync`，所以不能靠它）：遊戲日期變了、或遊戲在跑且距離上次抓超過 30 秒（`ResourceStore.InProgressRefresh`，進行中的本月與今天的點）就重抓，暫停時不重抓（遊戲的日資料只有存量、且只留約 4 個月，產出與消耗只有月以上資料，所以只有 30 天的存量用日資料，其餘範圍都用月資料，對應在 `Domain/Services/HistoryRanges.cs`）（依場次＋日期／月份快取）。連不上時顯示未連線並以 3→6→12→30 秒間隔重試。指標在 Domain：存量用 `quantity`（含運輸中）、容量% ＝ `stored ÷ storageCapacity`（>90% 標黃）、淨產量 ＝ 上月產出−消耗（負值標紅）、可撐月數 ＝ 存量 ÷ 淨消耗，上月產出與消耗都是 0 時改用最近 3 個完整月平均。ECharts 5.5.1 放在 `wwwroot/lib/echarts/`（不用 CDN）。位址不是預設埠時，在瀏覽器 localStorage 設 `coiplanner.gameApiBase`。網站在 GitHub Pages，屬於另一個來源，遊戲端要執行 `web_api_start isPersistent:true allowOtherOrigins:true`（不要加 `allowOtherOriginsPost`） | 儀表板外觀與指標 |
| `Services/Loc.cs`、`Domain/Services/UiStrings.cs`、`Components/Resources/StatusBar.razor` | 介面語言（全站共用一個設定；已翻的頁面：資源儀表板、資料瀏覽、配方成本、產線規劃（C# 面板各自聽 `Loc.Changed` 重畫；畫布 JS 由 `Planner` 在語言改變時呼叫 `setLanguage`）、機器關聯圖（C# 傳翻好的名稱與 `graph.js.` 字串表給 `machineGraph.js`））：預設英文，儀表板標題列最右邊與其他頁面左側按鈕欄最下面的按鈕切換中／英（`Loc.InitAsync` 由 `MainLayout` 呼叫），存瀏覽器 `coiplanner.language`。資料檔的物品名稱用 `Loc.DataItemName`（有 `gameId` 查對照表，否則用資料檔名稱）。文字表在 `UiStrings`（鍵 → 英文、中文，兩種一起寫，`UiStringsTests` 檢查），元件用 `L["鍵"]`／`L.Format`；換語言時頁面用 `@key` 讓子元件整個重建。圖表的文字由 C# 翻好傳給 `resourceCharts.js`，JS 不存字典。Domain 的來源／去向分類名稱（中文）是固定的鍵（也存在快照裡），顯示時用 `L.Who`。物品、機器、配方名稱依介面語言顯示：`Resources/names.en.json`／`names.zh.json`（id → 名稱，內嵌，`Domain/Services/GameNames.cs`、`NameBook.cs`、`Services/GameNameMaps.cs`），查不到用遊戲給的名稱；英文名稱載入時統一寫法（`Domain/Services/EnglishNames.cs`：句首大寫、羅馬數字放最後、微晶片階段不加空格；原始表不改，反查仍用原本寫法）；物品用 `Loc.ItemName`，來源／去向的「機器：配方」標籤（遊戲當時語言組好的字串，也存在快照裡）用 `Loc.Who`／`MachineName`／`RecipeName` 以名稱反查 id 再換語言；搜尋兩種名稱都比對。對照表由 `python scripts/export-game-names.py en|zh 3073` 在遊戲切成該語言時從 API（只 GET）重新匯出 | 新增或修改畫面文字 |
| `Components/Layout/MainLayout.razor`、`Components/Resources/NavMenu.razor` | 無 App Bar，左側五顆浮動換頁按鈕（產線規劃、資料瀏覽、配方成本、機器關聯圖、資源儀表板）；**資源儀表板頁不顯示這一欄**，改用跑馬燈最左端的 ☰（`NavMenu`，自己畫的浮出選單，點外面收起）換頁。起始頁 `/` 是資源儀表板（`/resources` 也可），產線規劃是 `/planner`，資料瀏覽是 `/data`，配方成本是 `/cost`，機器關聯圖是 `/graph` | 很少改 |
| `wwwroot/index.html`、`favicon.svg`／`favicon.png`／`apple-touch-icon.png` | 網頁骨架：`<head>`、CSS、啟動 Blazor 的 script、頁籤圖示（PNG 由 SVG 產生） | 新增 CSS |
| `Program.cs` | WebAssembly 啟動、DI、提示訊息位置、載入遊戲資料 | 很少改 |
| `Services/BrowserStorage.cs` | 瀏覽器 `localStorage` 的讀寫（`BrowserStorage`），鍵名集中在 `StorageKeys`；讀 JSON 壞掉時回傳預設值 | 新增要記住的設定時 |
| `wwwroot/app.css` | 版面：畫布滿版、浮動元件位置 | 位置與樣式 |
| `wwwroot/lib/litegraph/` | 第三方 litegraph 0.17.2；搜尋預設略過（`.ignore`），查內部實作時明確指定路徑 | **不可修改** |
| `scripts/assign-colors.cjs`、`scripts/prepare-pages.cjs` | 幫沒有 `color` 的物品自動配色；發佈後整理成 GitHub Pages 內容 | 很少改 |
| `tsconfig.check.json` | 上面 `tsc` 檢查用的設定（只找名稱與匯出，型別錯誤是雜訊） | 很少改 |
| `tests/e2e/smoke.cjs`、`tests/e2e/fixtures/`、`samples/` | 瀏覽器冒煙測試與測試用規劃檔（使用實際的機器 id）；`samples/` 是遊戲 Web API 的實際回傳（`GET /routes`、`/api/v1/*`、`/demo-dashboard`），冒煙測試攔截對 `127.0.0.1:3073` 的請求並回傳它們，`ResourceMetricsTests` 也用它驗證解析。遊戲更新 API 時重抓並和舊檔比對 | 新增畫面功能時補步驟 |
| `tests/CoiPlanner.Domain.Tests/` | xUnit。虛構測試資料只在 `Fixtures/sample.json`（`TestData.Sample` 由它載入）；`RealGameDataTests.cs` 檢查實際的 `Data/*.json` | 每次改 Domain 或資料都補 |
| `NAMES.md` | 名稱對照表：同義名稱（別名→正式名稱）、名稱相近但不同的物品、名稱寫法規則。`NameMapTests` 會檢查它和 `Data/*.json` 一致 | 使用者貼資料出現別名、確認同義關係時 |
| `README.md` | 專案說明、執行方式、專案結構 | 結構或執行方式改變時 |
| `docs/TODO.md` | 目前狀態、待辦、已知問題與限制、想法（維護規則見下方「TODO 維護規則」） | 每次 commit |

## 修改後的驗證
```bash
dotnet build    # 乾淨建置約 30 秒；改 C#／Razor 後必跑
dotnet test     # 約 10 秒（含增量建置）；每次 commit 前必跑
dotnet test --no-build --filter "FullyQualifiedName~ProductionSimulatorTests"   # 只跑一個類別，約 2 秒
```
```bash
for f in wwwroot/js/graphEditor.js wwwroot/js/graphEditor/*.js; do node --check "$f" || break; done   # 改 JS 後必跑（1 秒）；只查語法
tsc -p tsconfig.check.json | grep -E "^wwwroot/js/.*TS(2304|2305|2307|2459|2460|2614|2724|2552)"   # 改 JS 後必跑（2 秒）；列出找不到的名稱或匯出，沒有輸出＝沒問題（需要 tsc，雲端容器內建）
node tests/e2e/smoke.cjs                  # 瀏覽器冒煙測試，約 2 分鐘；改 JS／Razor／CSS 後、commit 前必跑（需先 dotnet build）
# 部署用的是 Release（有裁剪）；改動可能受影響時（JSON 序列化、反射）另跑：dotnet build -c Release && CONFIG=Release node tests/e2e/smoke.cjs
```
- 冒煙測試先 `dotnet publish --no-build` 到 `tests/e2e/.output/site`、跑 `scripts/prepare-pages.cjs`（和部署相同的整理），再用內建的 Node 靜態伺服器在 5170 埠提供（和 GitHub Pages 一樣只是檔案）；失敗時印出步驟並截圖到 `tests/e2e/.output/`。新增畫面功能時在 `smoke.cjs` 補一個 `step`。
- **測試全過才 commit，不可為了通過而跳過或刪除測試。**
- 第一次在雲端容器：沒有 `dotnet` 時執行 `apt-get install -y dotnet-sdk-8.0`（約 1 分鐘）。

## `Data/*.json` 欄位（細節以 `Domain/Models/` 的註解為準）
- **物品**：`id`、`name`、`unit`、`kind`（運輸型態）、`color`；`background: true`＝背景統計值（如空氣污染）；選填 `gameId`（遊戲 id，如 `Product_SteamHi`；有的話 `name` 必須等於 `Resources/names.zh.json` 的中文名稱，`GameNameConsistencyTests` 檢查；遊戲沒有的自訂項目不寫）。
- **配方**：`id`、`name`、必填 `nameEn`（英文介面用，配方都是自訂的；`GameNameConsistencyTests` 檢查）、`inputs`、`outputs`、`cycleSeconds`（一律 60）；選填 `powerMultiplier`（耗電倍率，預設 1）、`locked`（未解鎖，只顯示用）。
- **機器**：`id`、`name`、選填 `gameId`（同物品，如 `CrusherLarge`）、選填 `nameEn`（只給沒有 gameId 的自訂機器，英文介面用）、`category`（右鍵選單第一層分類）、`recipeIds`；選填 `powerUseKw`、`powerGenerationKw`、`workers`、`maintenanceType`＋`maintenancePerMinute`、`computingTf`（只記錄）。
- **運輸方式**：`id`、`name`、`kind`、`tiersPerMinute`（各等級每分鐘吞吐量）。

## 常見任務
1. **新增／刪除機器、配方、物品**：只改 `Data/*.json`。新物品加在 `10-products.json`；新機器連同它的配方放進對應產業的檔案（配方緊接在所屬機器的檔案裡，不跨檔放；找不到合適的檔案就新增一個，檔名用「數字-英文.json」）。**使用者貼的資料出現不確定的名稱時，先查 `NAMES.md`**（別名要換成正式名稱，不要新增物品；沒列在表裡又有疑義就停下來問，確認後把結果加進表）。名稱要符合 `NAMES.md` 第 3 節的寫法規則（污、蒸汽、羅馬數字前加空格、括號前不加空格，測試會檢查）。配方一律 `cycleSeconds: 60`，`quantity` 即每分鐘量；新物品必須有 `kind`（且該型態要有運輸方式）與 `color`（新物品可以先不寫，寫完後跑 `node scripts/assign-colors.cjs` 自動補上不重複的顏色；背景統計值如空氣污染改設 `"background": true`，不要 `kind`，不能連線也沒有資源來源節點，只出現在物料平衡面板）（`#rrggbb`，連線與節點的顏色，不與其他物品重複）。`RealGameDataTests` 會檢查每個配方都有機器執行、每個物品都出現在配方中；每台新機器補一個測試，用 `AssertRecipe(id, 輸入, 輸出, powerMultiplier:)` 寫入使用者給的原始數字。新配方產出原本沒人生產的物品時，配方成本的測試（`IsExternal`、配方數）會跟著失敗，屬預期變化：改成檢查新狀態並在註解寫原因，不可刪除測試。刪除的機器在舊存檔中會於載入時略過並提示（`ReportDropped`）；`tests/e2e/fixtures/` 用到的話一起改。
2. **規劃檔加欄位**：`ProductionPlan.cs`（給預設值，舊檔才能載入）→ `graphEditor/plan.js` 的 `snapshot()` 與 `load()` → `ProductionPlanSerializerTests` 補往返測試。
3. **新增規劃檢查**：`PlanCalculator`；問題要帶 `NodeId` 或 `EdgeIndex`，畫布才會標紅。補 `PlanCalculatorTests`。
4. **改模擬行為**：`ProductionSimulator`／`SimulationSettings`，補 `ProductionSimulatorTests`；畫面只改 `graphEditor/status.js` 的 `applySimulation`、`statusOf`。
5. **畫布互動、選單**：`graphEditor/` 內對應的模組（新方法放進 `plan／status／stock／flow／viewport／menus／linkPopup.js` 的類別，名稱不可與其他模組重複），用節點子類或 canvas 實例覆寫，不改 lib（覆寫清單見 `graphEditor.js` 開頭）。
6. **新增 JS→C# 呼叫**：C# 方法加 `[JSInvokable]`，JS 用 `dotnetRef.invokeMethodAsync`。
7. **新增要存在瀏覽器的設定**：在 `StorageKeys` 加鍵名，用 `BrowserStorage` 讀寫，不要直接呼叫 `localStorage`。

## 架構決策（不要改回去）
- **不修改 `wwwroot/lib/litegraph/`**：檔案原樣複製自 npm，才能直接升級；行為差異全在 `graphEditor/` 覆寫。
- 插槽數固定為配方數；同一輸入的第二條以後連線接到疊在原插槽上的隱藏合流插槽（`mergeSlotFor`、`syncInputSlots`）。原因：使用者要求插槽數固定，而 litegraph 一個輸入只能接一條線。
- 運輸方式由物品 `kind` 決定（一種型態只走一種運輸），使用者只選等級；`Edge.Transport` 仍存檔，供 C# 檢查。
- `PlanCalculator` 只做檢查與額定值，實際數字一律來自 `ProductionSimulator`。原因：使用者選擇「只做模擬」。
- 模擬規則皆為使用者決定：連續流量、依連線建立順序填滿、沒接線的輸入＝0（停擺）、沒接線的輸出送進倉庫。`SimulationSettings` 預設值（暫存每台 1/3 分鐘向上取整、運送 0.5 秒、啟動 0.5 秒）是使用者暫訂，**改動前先問**。
- 模擬在 C# 以 100 ms 計時器推進、推給 JS；面板每 `PanelRefreshTicks` 次才重繪。原因：減少面板重繪，瀏覽器端的計算量也不浪費在面板上。
- 靜態網站，部署在 GitHub Pages（`.github/workflows/deploy.yml`：推到 `feature/domain-model` 時 `dotnet test` → `dotnet publish` → `scripts/prepare-pages.cjs` → 部署）。原因：使用者只有自己用，不想再開 Visual Studio 或維護伺服器。
- 瀏覽器快取靠版本號：Pages 的檔案會被快取約 10 分鐘，而 `graphEditor` 是多個 ES 模組、子模組網址是固定的，所以 `prepare-pages.cjs` 在**發佈的檔案**裡把版本號（commit SHA）加到模組匯入與 `index.html` 的 CSS／JS 網址，入口模組由 `Planner.razor.cs` 用組件的 `InformationalVersion`（部署時設成 SHA）當版本。原始檔不要手動加版本號；新增 JS 匯入時沿用 `from "./x.js"`／`"../x.js"` 的寫法（腳本只認這個格式）。
- 網站在子路徑 `/CoiPlanner/` 下：`index.html` 的 `<base href="/">` 只在發佈時換成子路徑，原始檔維持 `/`（本機開發用）；網址一律用相對路徑，不寫開頭的 `/`。`404.html`（複製自 `index.html`）讓直接開 `/planner` 這類網址時由 Blazor 路由接手。
- `Editor` 的方法分散在 `plan／status／stock／flow／viewport／menus／linkPopup.js` 的類別，由 `editor.js` 的 `mixin()` 併入 `Editor.prototype`；那些類別只是方法容器，不可 `new`。原因：JS 沒有 partial class，這樣才能拆檔而不改方法內容。
- 畫布像素＝CSS 大小 × `devicePixelRatio`，並對前景 ctx `setTransform`（`fitCanvas`）。原因：Windows 顯示比例 125%／150% 時畫面模糊且只畫一部分。
- 格線在 `onRenderBackground` 畫，不用 `onDrawBackground`。原因：後者會蓋掉群組。格線間距＝Shift 對齊間距 `GRID_SIZE`，對齊以含標題的外框為準。
- Shift 在 `window` 追蹤並切換 `LiteGraph.alwaysSnapToGrid`。原因：litegraph 只在 canvas 有焦點時才知道 Shift。
- 保留拖放 .json 匯入（`OnFileDropped`）。原因：VS 偵錯時開檔案選擇視窗可能讓偵錯中斷。
- `PlanPanel` 用 `d-none` 隱藏而非不渲染。原因：`MudFileUpload` 必須一直存在。
- Razor 迴圈中不要在子元件內容使用 `for` 的迴圈變數，改用 `foreach` 的區域變數。原因：子內容延後渲染，曾在 `Home.razor` 造成索引越界。
- 沒有頂端 App Bar、提示訊息放在下方中央。原因：畫布滿版，右上是模擬控制列。

## 介面規範
- 使用者可見文字要有中英兩種（`UiStrings`，預設英文），包含 litegraph 的選單與對話框；新增畫面文字不可寫死單一語言。資料檔裡的中文分類、單位、維修種類、運輸方式靠 `UiStrings` 的 `mcat.`／`unit.`／`maint.`／`transport.` 鍵翻譯（`RealGameDataTests` 檢查有沒有漏）。
- 節點狀態顏色（使用者指定）：運轉中綠、減產黃、停擺或規劃／連線有問題紅（節點也標紅）、啟動中藍。
- 暫存長條（插槽文字後面的填色）用淡藍色，**不用綠黃紅**，避免和節點狀態色混淆。

## 規劃檔與儲存（改格式前須先與使用者確認）
- 規劃檔＝`ProductionPlan` 的 JSON（`nodes`、`sources`、`edges`、`groups`、`notes`），匯出、匯入、自動存檔共用；群組與註解不參與計算。
- 自動存檔在瀏覽器 `localStorage` 鍵 `coiplanner.plan`；讀取失敗時改用空白規劃並提示。匯入上限 1 MB（`MaxImportBytes`）。
- 新欄位必須有預設值，舊檔才能載入；資料中不存在的機器／物品節點於載入時略過並提示。
- `Data/*.json` 的結構由使用者手動維護，同樣視為對外格式。

## 環境陷阱
- 冒煙測試的伺服器是 Node 程序，異常中斷時用 `pkill -x node`；`pkill -f`／`pgrep -f` 會連自己的 shell 一起殺掉。
- 使用者在 Windows＋Visual Studio 開發，瀏覽器為 Brave／Chrome，顯示比例常不是 100%。
- 使用者的 Windows 會保留一些埠（Hyper-V／WSL／Docker 的 NAT），綁定時出現「存取權限不足」（10013）。ASP.NET 範本預設的 7xxx HTTPS 埠就曾在保留範圍內，所以本機開發伺服器（`dotnet run`）的 HTTPS 埠用 5443（`launchSettings.json`）。可用 `netsh interface ipv4 show excludedportrange protocol=tcp` 查；新增埠時避開保留範圍。

## 規則（使用者訂定，不可刪改）
- 速率單位統一為「每分鐘」
- 所有配方與吞吐量數字只能來自 Data/*.json，不可自行編造
- 缺資料時請停下來問我

## 工作方式（使用者訂定，不可刪改）
- 每次只做一個階段，做完要能 build 通過並跑測試
- 改動前先說明計畫

## Git 規則（使用者訂定，不可刪改）
- 每完成一個獨立的修改就 commit
- commit 訊息第一行簡述改了什麼，需要時空一行補充原因
- commit 訊息只描述本次修改，不要附上待辦清單
- 需要了解過去的修改時，用 git log 查詢
- commit 訊息一律使用英文

## 完成任務後的回覆（使用者訂定，不可刪改）
簡短列出：
1. **本次修改**：做了什麼
2. **尚待改善項目／問題、已知問題**：還沒做完的、發現但未處理的問題、已知限制（沒有就省略）
3. **建議改善方向或功能**：之後可以考慮的改進或新功能，或是可以提高CLAUDE CODE效率的建議（沒有就省略）

## TODO 維護規則（`docs/TODO.md`）
- 每次 commit 時一併更新：做完的刪掉、新發現的加進去、不適用的刪掉或改寫，並更新「目前狀態」。
- 只記目前狀態，不寫完成紀錄或歷史（歷史看 `git log`）；每項一行為主，保持精簡，整份約 80 行內。
- 待辦有編號與標記（【直接做】【先討論】【使用者】）；使用者說「做待辦 N」時以這份檔案的編號為準，整理時可重新編號。
- 不要放在 `.claude/` 底下（寫入可能被權限模式擋下）。

## CLAUDE.md 自身的維護
- 超過約 150 行時，把只有特定任務才用得到的內容移到 `docs/`，CLAUDE.md 留一行指引。
- 發現內容和程式不一致時，以程式為準並順手修正文件。

## 分支
- GitHub 只能用 `gh api` REST（GitHub MCP 與 GraphQL、`gh pr` 都不能用）。使用者說「開PR合併」時：`gh api repos/Blex01000001/CoiPlanner/pulls -f base=feature/domain-model -f head=<工作分支> -f title=… -f body=…` 建立，再 `gh api -X PUT repos/Blex01000001/CoiPlanner/pulls/<n>/merge -f merge_method=merge` 合併。
- 只推送到指定的工作分支；合併到 `feature/domain-model`（預設分支）要等使用者明確要求。`feature/domain-model` 有新 commit（例如使用者在 GitHub 上直接修改）時，先合併進工作分支再推送，不可 force push。回覆用繁體中文。
