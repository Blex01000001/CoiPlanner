namespace CoiPlanner.Domain.Services;

/// <summary>
/// 介面文字表（資源儀表板）：鍵 → (英文, 中文)。新增文字時兩種語言一起寫；<c>{0}</c> 是 <see cref="Loc.Format"/> 的參數。
/// 預設語言是英文；英文用詞盡量對照遊戲內的儀表板。測試（UiStringsTests）檢查兩種語言都有內容、參數位置一致。
/// </summary>
public static class UiStrings
{
    /// <summary>依語言把鍵組成句子（和 <c>Loc.Format</c> 一樣的規則，給不經過介面的地方用，例如測試）；找不到鍵就回傳鍵本身。</summary>
    public static string Format(string key, bool chinese, params object?[] args)
    {
        if (!All.TryGetValue(key, out var s))
            return key;
        return string.Format(System.Globalization.CultureInfo.InvariantCulture, chinese ? s.Zh : s.En, args);
    }

    public static readonly IReadOnlyDictionary<string, (string En, string Zh)> All = new Dictionary<string, (string, string)>
    {
        ["lang.switch"] = ("中文", "English"),
        ["lang.switchTip"] = ("切換為中文 (Switch to Chinese)", "Switch to English (切換為英文)"),

        ["page.title"] = ("Resource Dashboard - CoiPlanner", "資源儀表板 - CoiPlanner"),
        ["page.loading"] = ("Loading data…", "讀取資料中…"),

        // 最下面的資訊橫條
        ["footer.label"] = ("Status bar", "狀態列"),
        ["footer.api"] = ("API", "API"),
        ["footer.save"] = ("Save", "存檔"),
        ["footer.saveTip"] = ("The game API has no save name; this is the save's gameId", "遊戲 API 沒有提供存檔名稱，這裡是存檔的 gameId"),
        ["footer.updated"] = ("Last update", "上次更新"),
        ["footer.ago"] = ("{0} s ago", "{0} 秒前"),

        // 標題列
        ["status.date"] = ("Game date", "遊戲日期"),
        ["status.speed"] = ("Speed", "速度"),
        ["status.factory"] = ("Factory", "工廠"),
        ["status.paused"] = ("Paused", "暫停中"),
        ["status.running"] = ("Running", "運行中"),
        ["status.connection"] = ("Connection", "連線"),
        ["status.connected"] = ("Connected", "已連線"),
        ["status.connecting"] = ("Connecting…", "連線中…"),
        ["status.disconnected"] = ("Disconnected", "未連線"),
        ["status.postOrigins"] = ("Other pages can send commands", "其他網頁可送指令"),
        ["status.postOriginsTip"] = ("The game currently lets other web pages send commands; this page only needs read access", "遊戲目前允許其他網頁送指令；這個頁面只需要讀取"),
        ["status.retrying"] = ("{0}. Retrying automatically.", "{0}，自動重試中。"),
        ["status.help1"] = ("Open Captain of Industry and load a game first. This page reads game data from the website (not from the game itself), so run these in the game console:", "請先開啟 Captain of Industry 並載入遊戲。這個頁面是從網站（不是遊戲本身）讀取遊戲資料，需要在遊戲的主控台執行："),
        ["status.help2"] = ("Read-only is enough: you don't need to add, and should not add, ", "只讀取，不需要也不要加 "),
        ["status.help3"] = (". Address: {0}. Open ", "。連線位址 {0}；開 "),
        ["status.help4"] = (": ", "，"),
        ["status.help5"] = (" should be ", " 要是 "),
        ["status.updateFailed"] = ("Data update failed: {0}", "資料更新失敗：{0}"),
        ["err.timeout"] = ("The game did not respond in time", "遊戲沒有在時限內回應"),
        ["err.game"] = ("The game returned an error: {0}", "遊戲回了錯誤：{0}"),
        ["err.format"] = ("Unexpected response format from the game", "遊戲的回應格式不對"),
        ["err.connect"] = ("Can't reach the game", "連不上遊戲"),

        // 資源清單
        ["list.title"] = ("Watch list", "資源清單"),
        ["tab.pinned"] = ("Pinned", "釘選"),
        ["tab.custom"] = ("Custom", "自選"),
        ["tab.all"] = ("All", "全部"),
        ["list.emptyPinned"] = ("No pinned products in the game yet.", "遊戲裡還沒有釘選的產品。"),
        ["list.empty"] = ("No matching products.", "沒有符合的產品。"),
        ["col.name"] = ("Name", "名稱"),
        ["col.stock"] = ("Stock", "存量"),
        ["col.net"] = ("Net", "淨產量"),
        ["col.capacity"] = ("Capacity", "容量"),
        ["col.capacityShort"] = ("Cap.", "容量"),   // 清單欄位標題用的簡寫（英文欄寬放不下完整名稱），完整名稱放在滑鼠提示
        ["col.trend"] = ("Trend{0}", "{0}天庫存"),   // 英文欄寬窄、只寫 Trend：標題把 {0} 換成空字串（中文才帶天數），完整說明在 col.trendTip
        ["col.trendTip"] = ("Stock trend over the last {0} days", "最近 {0} 天的庫存趨勢"),
        ["list.locked"] = (" (locked)", "（未解鎖）"),
        ["list.noWarehouse"] = ("No warehouse", "沒有倉庫"),
        ["list.remove"] = ("Remove from custom", "從自選移除"),
        ["alert.critical"] = ("Critical", "危急"),
        ["alert.warning"] = ("Warning", "警告"),
        ["alert.rowTip"] = ("{0}: stock keeps falling and net production stays negative, about {1} months left", "{0}：存量連續下降、淨產量連續為負，剩約 {1} 個月"),
        ["all.search"] = ("Search name", "搜尋名稱"),
        ["all.onlyNegative"] = ("Negative net only", "只看淨產量為負"),
        ["all.showLocked"] = ("Show locked", "顯示未解鎖"),
        ["custom.addPlaceholder"] = ("Type a name to add an item", "輸入名稱，新增自選項目"),
        ["custom.addLabel"] = ("Add custom item", "新增自選項目"),
        ["custom.empty"] = ("No custom items yet. Search by name above and click to add.", "還沒有自選項目。用上面的輸入框搜尋名稱，點一下就加入。"),

        // 廢棄物面板
        ["waste.title"] = ("Waste", "廢棄物"),
        ["waste.sub"] = ("Last month; ▲ = piling up", "上月；▲＝在累積"),
        ["waste.empty"] = ("No waste products in the game yet.", "遊戲裡還沒有廢棄物產品。"),
        ["waste.accumulating"] = ("Produced more than disposed last month: it is piling up", "上月產出比處理多：正在累積"),
        ["col.produced"] = ("Made", "產出"),
        ["col.disposed"] = ("Used", "消耗"),

        // 摘要
        ["summary.title"] = ("Factory summary", "工廠摘要"),
        ["summary.sub"] = ("All unlocked resources", "已解鎖全部資源"),
        ["summary.stock"] = ("Units in stock", "庫存總量"),
        ["summary.negative"] = ("{0} with negative net", "淨產量為負 {0} 項"),
        ["summary.lifetime"] = ("Lifetime output", "累計產出"),
        ["summary.lastYear"] = ("Last year {0}", "去年 {0}"),
        ["summary.load"] = ("Warehouse load", "倉庫負載"),
        ["summary.active"] = ("Active products", "活躍產品"),
        ["summary.activeNote"] = ("Produced or consumed last month, of {0} unlocked", "已解鎖 {0} 項中上月有產出或消耗"),

        // 警報跑馬燈
        ["ticker.label"] = ("Alerts", "警報"),
        ["nav.menu"] = ("Pages", "切換頁面"),
        ["nav.planner"] = ("Production planner", "產線規劃"),
        ["nav.data"] = ("Data browser", "資料瀏覽"),
        ["nav.cost"] = ("Recipe cost", "配方成本"),
        ["nav.graph"] = ("Machine graph", "機器關聯圖"),
        ["nav.resources"] = ("Resource dashboard", "資源儀表板"),
        ["ticker.ok"] = ("✔ No stock alerts and no production surges", "✔ 目前沒有存量警報，也沒有產量突增"),
        ["ticker.critical"] = ("▲ Critical", "▲ 危急"),
        ["ticker.warning"] = ("▲ Warning", "▲ 警告"),
        ["ticker.tip"] = ("{0}: about {1} months left; ▼ is the average monthly net consumption (output minus consumption) over the last 3 months", "{0}：剩約 {1} 個月；▼ 是最近 3 個月平均每月淨消耗（產出減消耗）"),
        ["ticker.surge"] = ("△ Surge", "△ 突增"),
        ["ticker.surgeTip"] = ("Production surge: output so far this month is {0}, {2} above the average of {1} per month over the last 3 months (scaled by how much of the month has passed)", "產量突增：本月到目前為止的產出 {0}，比最近 3 個月平均每月 {1}（依本月已過比例換算）多 {2}"),
        ["ticker.surgeDetail"] = ("output +{0}\u3000this month {1}\u3000avg {2}", "產出 +{0}\u3000本月 {1}\u3000月均 {2}"),
        ["ticker.detail"] = ("about {0} months left\u3000Stock {1}\u3000▼{2}", "剩約 {0} 個月\u3000存量 {1}\u3000▼{2}"),

        // 圖表
        ["range.days30"] = ("30 days", "30 天"),
        ["range.days180"] = ("180 days", "180 天"),
        ["range.year1"] = ("1 year", "1 年"),
        ["range.year5"] = ("5 years", "5 年"),
        ["range.year10"] = ("10 years", "10 年"),
        ["day.today"] = ("today", "今天"),
        ["hist.flows"] = ("Output & consumption", "產出與消耗"),
        ["hist.flowsDailyNote"] = ("The game only records monthly flows; the 30-day range shows the last 3 months", "遊戲只記錄每月的流量，30 天範圍顯示最近 3 個月"),
        ["hist.stock"] = ("Stock history", "歷史存量"),
        ["hist.daily"] = ("{0}, daily", "{0}，每日"),
        ["hist.monthly"] = ("{0}, monthly", "{0}，每月"),
        ["hist.origins"] = ("Monthly sources", "每月來源"),
        ["hist.sinks"] = ("Monthly sinks", "每月去向"),
        ["hist.byMachine"] = ("{0}, by machine & recipe{1}", "{0}，依機器與配方{1}"),
        ["who.none"] = (". No machine breakdown recorded yet; showing categories (names end with “(category)”)", "。尚未記錄機器明細，改顯示分類（名稱後面有「（分類）」）"),
        ["who.partial"] = (". Machine breakdown from {0}; the earlier {1} months show categories (names end with “(category)”)", "。{0} 起有機器明細，更早的 {1} 個月顯示分類（名稱後面有「（分類）」）"),
        ["hist.error"] = ("Couldn't read this product's history; will retry on the next update.", "讀不到這個產品的歷史資料，下次更新時再試。"),
        ["series.produced"] = ("Output", "產出"),
        ["series.consumed"] = ("Consumption", "消耗"),
        ["series.quantity"] = ("Stock", "存量"),
        ["series.stored"] = ("Warehouse", "倉庫"),
        ["chart.noData"] = ("No data", "沒有資料"),
        ["chart.noDataPeriod"] = ("No data in this period", "這段期間沒有資料"),

        // 來源與去向的分類（鍵是 Domain 的中文名稱）
        ["cat.suffix"] = ("(category)", "（分類）"),
        ["cat.建築生產"] = ("Buildings", "建築生產"),
        ["cat.採礦"] = ("Mining", "採礦"),
        ["cat.回收"] = ("Recycling", "回收"),
        ["cat.研究"] = ("Research", "研究"),
        ["cat.聚落"] = ("Settlements", "聚落"),
        ["cat.進口"] = ("Import", "進口"),
        ["cat.拆除"] = ("Deconstruction", "拆除"),
        ["cat.工廠配方"] = ("Factory recipes", "工廠配方"),
        ["cat.建設"] = ("Construction", "建設"),
        ["cat.維修"] = ("Maintenance", "維修"),
        ["cat.農場"] = ("Farms", "農場"),
        ["cat.出口"] = ("Export", "出口"),
        ["cat.燃料"] = ("Fuel", "燃料"),
        ["cat.丟棄"] = ("Dumped", "丟棄"),
        ["cat.未記錄來源"] = ("Unrecorded source", "未記錄來源"),
        ["cat.其他實體"] = ("Other entities", "其他實體"),

        // 產出／消耗面板
        ["flow.title"] = ("Output / Consumption", "產出 / 消耗"),
        ["flow.sub"] = ("Last month · {0}", "上月 · {0}"),
        ["flow.error"] = ("Couldn't read last month's output and consumption; will retry on the next update.", "讀不到上月的產出與消耗，下次更新時再試。"),
        ["flow.produced"] = ("Output ▲", "產出 ▲"),
        ["flow.consumed"] = ("Consumption ▼", "消耗 ▼"),
        ["flow.barTip"] = ("Output {0}\u3000Consumption {1}", "產出 {0}\u3000消耗 {1}"),
        ["flow.none"] = ("None", "沒有"),
        ["flow.shareProduced"] = ("{0}: {1}% of output", "{0}：占產出 {1}%"),
        ["flow.shareConsumed"] = ("{0}: {1}% of consumption", "{0}：占消耗 {1}%"),

        // 進出口
        ["trade.title"] = ("Imports / Exports", "進出口"),
        ["period.thisMonth"] = ("This month", "本月"),
        ["period.lastMonth"] = ("Last month", "上月"),
        ["period.thisYear"] = ("This year", "今年"),
        ["period.lifetime"] = ("Lifetime", "累計"),
        ["trade.import"] = ("Imports", "進口"),
        ["trade.export"] = ("Exports", "出口"),
        ["trade.legendTip"] = ("The treemap refreshes every 60 s; click the current period again to refresh now", "樹狀圖每 60 秒更新一次；再按一次目前的期間會馬上更新"),
        ["trade.updated"] = ("Updated {0}", "更新 {0}"),
        ["trade.help1"] = ("Tile size = quantity; imports and exports are mixed together, largest first.", "方塊大小＝數量，進口與出口混在一起由大到小排。"),
        ["trade.help2"] = ("Green = import, red = export; the darker, the bigger the change vs. the previous period (▲ up, ▼ down, percentage on the tile).", "綠色進口、紅色出口；顏色越深，和上一期比的變化越大（▲增加、▼減少，百分比在方塊上）。"),
        ["trade.cmpThisMonth"] = ("This month is compared with the same stretch of last month (scaled by days elapsed).", "本月和上月同期（按已過的天數換算）比。"),
        ["trade.cmpLastMonth"] = ("Last month is compared with the month before it.", "上月和再上個月比。"),
        ["trade.cmpThisYear"] = ("This year is compared with the same stretch of last year (scaled by time elapsed).", "今年和去年同期（按已過的時間換算）比。"),
        ["trade.cmpLifetime"] = ("Lifetime has no previous period, so no comparison.", "累計沒有上一期，不比較。"),
        ["trade.help3"] = ("Tiles show the product's short code (hover for the full name); tiny tiles drop the icon. Quantities of different units are simply added; the game provides no prices.", "方塊上是產品的英文縮寫（滑鼠移上去看全名）；太小的方塊省略圖示。數量不分單位直接相加；遊戲沒有提供金額。"),
        ["trade.vsPrevious"] = ("vs. previous period", "和上一期比"),
        ["trade.new"] = ("new", "新"),
        ["trade.empty"] = ("No imports or exports in this period", "這段期間沒有進口或出口"),
        // 規劃檢查的問題（PlanCalculator 只給鍵與參數；名稱類參數是資料檔裡的名稱）
        ["issue.duplicateNode"] = ("Node id '{0}' is duplicated.", "節點 id '{0}' 重複。"),
        ["issue.powerShortage"] = ("Not enough power: machines use {0} kW in total but generation is only {1} kW.", "電力不足：機器共耗電 {0} kW，發電只有 {1} kW。"),
        ["issue.sourceProductMissing"] = ("Resource '{0}': product '{1}' does not exist.", "資源 '{0}' 的物品 '{1}' 不存在。"),
        ["issue.sourceNegative"] = ("Resource '{0}': the rate per minute cannot be negative.", "資源 '{0}' 的每分鐘產量不能是負數。"),
        ["issue.nodeCount"] = ("Node '{0}': the machine count must be greater than 0.", "節點 '{0}' 的機器數量必須大於 0。"),
        ["issue.nodeMachineMissing"] = ("Node '{0}': machine '{1}' does not exist.", "節點 '{0}' 的機器 '{1}' 不存在。"),
        ["issue.nodeRecipeMissing"] = ("Node '{0}': recipe '{1}' does not exist.", "節點 '{0}' 的配方 '{1}' 不存在。"),
        ["issue.machineCannotRun"] = ("Machine '{0}' cannot run recipe '{1}'.", "機器 '{0}' 不能執行配方 '{1}'。"),
        ["issue.edgeProductMissing"] = ("Link #{0}: product '{1}' does not exist.", "連線 #{0} 的物品 '{1}' 不存在。"),
        ["issue.edgeSelfLoop"] = ("Link #{0}: the source and the target are the same node.", "連線 #{0} 的來源與目標是同一個節點。"),
        ["issue.edgeSourceMissing"] = ("Link #{0}: source node '{1}' does not exist.", "連線 #{0} 的來源節點 '{1}' 不存在。"),
        ["issue.edgeSourceNoOutput"] = ("Link #{0}: source node '{1}' does not produce '{2}'.", "連線 #{0}：來源節點 '{1}' 不產出 '{2}'。"),
        ["issue.edgeTargetMissing"] = ("Link #{0}: target node '{1}' does not exist.", "連線 #{0} 的目標節點 '{1}' 不存在。"),
        ["issue.edgeTargetNoInput"] = ("Link #{0}: target node '{1}' does not use '{2}'.", "連線 #{0}：目標節點 '{1}' 不使用 '{2}'。"),
        ["issue.edgeBackground"] = ("Link #{0}: '{1}' is a background statistic and cannot be linked.", "連線 #{0}：'{1}' 是背景統計值，不能連線。"),
        ["issue.edgeNoTransport"] = ("Link #{0}: product '{1}' has no matching transport.", "連線 #{0}：物品 '{1}' 沒有對應的運輸方式。"),
        ["issue.edgeTransportUnset"] = ("Link #{0}: '{1}' must use {2}, but no transport is set.", "連線 #{0}：'{1}' 必須用{2}運輸，目前為 未指定。"),
        ["issue.edgeWrongTransport"] = ("Link #{0}: '{1}' must use {2}, but it is set to '{3}'.", "連線 #{0}：'{1}' 必須用{2}運輸，目前為 '{3}'。"),
        ["issue.edgeNoTier"] = ("Link #{0}: {1} has no tier {2} (it has {3} tiers).", "連線 #{0}：{1}沒有 {2} 級（共 {3} 級）。"),

        // 配方成本的展開警告（{0} ＝ 物品名稱）
        ["cost.warnCycle"] = ("Cycle: {0} is needed again upstream, so it is treated as an external input.", "循環：{0} 的上游又需要它，視為外部輸入。"),
        ["cost.warnNoRecipe"] = ("{0} has no usable recipe, so it is treated as an external input.", "{0} 沒有可行的做法，視為外部輸入。"),
    };
}
