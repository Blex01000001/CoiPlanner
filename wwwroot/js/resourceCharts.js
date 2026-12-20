// 資源儀表板的圖表（ECharts，全域 echarts 由 index.html 載入 lib/echarts/echarts.min.js）。深色主題。
// 只負責畫：資料與標籤由 C# 算好傳進來。

const colors = { produced: "#22c55e", consumed: "#ef4444", quantity: "#38bdf8", stored: "#f5a524" };
const text = "#8fa6c8";

// 來源與去向的分類顏色（名稱對應 Domain 的 FlowCategories）
const categoryColors = {
    "建築生產": "#38bdf8", "採礦": "#a16207", "回收": "#2dd4bf", "研究": "#a78bfa", "聚落": "#f472b6", "進口": "#22c55e", "拆除": "#94a3b8",
    "工廠配方": "#38bdf8", "建設": "#f59e0b", "維修": "#fb923c", "農場": "#84cc16", "出口": "#ef4444", "燃料": "#facc15", "丟棄": "#6b7280",
};
const line = "#131d30";

// 每月來源／去向堆疊圖的顏色：進口、出口、燃料、建設、未記錄來源有固定顏色；「分類」（沒有機器明細的月份）用分類的顏色但半透明；
// 其他（機器：配方）依名稱算出穩定的顏色，同一個配方在來源圖與去向圖、不同月份顏色一致
const whoPalette = ["#38bdf8", "#22c55e", "#f5a524", "#a78bfa", "#f472b6", "#2dd4bf", "#fb923c", "#818cf8", "#facc15", "#4ade80", "#e879f9", "#60a5fa", "#f87171", "#34d399", "#c084fc", "#fbbf24"];
const fixedColors = { "進口": "#22c55e", "出口": "#ef4444", "燃料": "#facc15", "建設": "#f59e0b", "未記錄來源": "#4b5563" };
const categorySuffix = "（分類）";

function hash(name) {
    let h = 0;
    for (const ch of name) h = (h * 31 + ch.codePointAt(0)) >>> 0;
    return h;
}

function seriesStyle(name) {
    if (name.endsWith(categorySuffix)) {
        const base = name.slice(0, -categorySuffix.length);
        return { color: categoryColors[base] ?? "#64748b", opacity: 0.45 };
    }
    return { color: fixedColors[name] ?? whoPalette[hash(name) % whoPalette.length], opacity: 1 };
}
const font = "Consolas, 'Cascadia Mono', 'Microsoft JhengHei', monospace";

// 透明底（面板自己有底色）、暗色格線
function base() {
    return {
        backgroundColor: "transparent",
        textStyle: { color: text, fontFamily: font },
        legend: { textStyle: { color: text }, top: 0, right: 0 },
        tooltip: { backgroundColor: "#04070c", borderColor: line, textStyle: { color: "#cfe3ff" } },
        grid: { left: 56, right: 12, top: 30, bottom: 28 },
    };
}

const axisStyle = { axisLine: { lineStyle: { color: line } }, axisLabel: { color: text }, splitLine: { lineStyle: { color: line } } };
const categoryAxis = { ...axisStyle, splitLine: { show: false } };

// 進出口樹狀圖的顏色：綠色是進口、紅色是出口；顏色越深（越飽和）代表和上一期比的變化幅度越大（不分增減，增減看方塊上的 ▲▼）。
// 沒有比較（累計、資料不足）用固定的中間色，新出現的（上一期是 0）用最深的顏色。
const tradeTones = { import: { dim: [22, 52, 38], vivid: [22, 163, 74] }, export: { dim: [60, 26, 26], vivid: [220, 38, 38] } };

function tradeShade(kind, change, ratio) {
    const tone = tradeTones[kind];
    const t = change === "change" ? 0.15 + 0.85 * Math.min(Math.sqrt(Math.abs(ratio)), 1) : change === "new" ? 1 : 0.45;
    const mix = i => Math.round(tone.dim[i] + (tone.vivid[i] - tone.dim[i]) * t);
    return `rgb(${mix(0)},${mix(1)},${mix(2)})`;
}

// 方塊上和上一期比的文字：▲12.3%（增加）、▼5%（減少）、新（上一期是 0）；沒有比較時是空字串
function changeText(d) {
    if (d.change === "new") return "新";
    if (d.change !== "change") return "";
    const percent = Math.abs(d.ratio) * 100;
    return (d.ratio >= 0 ? "▲" : "▼") + percent.toFixed(percent < 100 ? 1 : 0) + "%";
}

function create(el) {
    const chart = echarts.init(el);
    const observer = new ResizeObserver(() => chart.resize());
    observer.observe(el);

    // 樹狀圖方塊排好版之後的大小（像素），讓方塊太小時省略圖示與文字；拿不到時當成很大（不省略）
    const tileSize = p => {
        try {
            const layout = chart.getModel().getSeriesByIndex(0).getData().getItemLayout(p.dataIndex);
            return { w: layout.width, h: layout.height };
        } catch {
            return { w: 999, h: 999 };
        }
    };
    return {
        // 產出與消耗折線圖（月資料）：data = { labels, produced, consumed }
        showFlows(data) {
            const b = base();
            chart.setOption({
                ...b,
                color: [colors.produced, colors.consumed],
                tooltip: { ...b.tooltip, trigger: "axis" },
                legend: { ...b.legend, data: ["產出", "消耗"] },
                xAxis: { type: "category", data: data.labels, boundaryGap: false, ...categoryAxis },
                yAxis: { type: "value", ...axisStyle },
                series: [
                    { name: "產出", type: "line", showSymbol: false, data: data.produced, lineStyle: { width: 2, shadowBlur: 6, shadowColor: "rgba(34,197,94,0.5)" } },
                    { name: "消耗", type: "line", showSymbol: false, data: data.consumed, lineStyle: { width: 2, shadowBlur: 6, shadowColor: "rgba(239,68,68,0.5)" } },
                ],
            }, true);
        },
        // 歷史存量折線圖：data = { labels, quantity, stored }
        showStock(data) {
            const b = base();
            chart.setOption({
                ...b,
                color: [colors.quantity, colors.stored],
                tooltip: { ...b.tooltip, trigger: "axis" },
                legend: { ...b.legend, data: ["存量", "倉庫"] },
                xAxis: { type: "category", data: data.labels, boundaryGap: false, ...categoryAxis },
                yAxis: { type: "value", scale: true, ...axisStyle },
                series: [
                    {
                        name: "存量", type: "line", showSymbol: false, data: data.quantity, lineStyle: { width: 2 },
                        areaStyle: { color: new echarts.graphic.LinearGradient(0, 0, 0, 1, [{ offset: 0, color: "rgba(56,189,248,0.35)" }, { offset: 1, color: "rgba(56,189,248,0)" }]) },
                    },
                    { name: "倉庫", type: "line", showSymbol: false, data: data.stored, lineStyle: { width: 1.5, type: "dashed" } },
                ],
            }, true);
        },
        // 每月來源／去向堆疊長條圖：data = { labels, series: [{ name, values }], kind: "origins" | "sinks" }
        // 每個分類固定一個顏色（進口、出口、維修在來源與去向的圖裡顏色一致），沒有資料時顯示「沒有資料」
        showStacked(data) {
            const b = base();
            chart.setOption({
                ...b,
                legend: { type: "scroll", data: data.series.map(s => s.name), top: 0, left: 8, right: 8, itemWidth: 10, itemHeight: 8, textStyle: { color: text, fontSize: 10 }, pageTextStyle: { color: text }, pageIconColor: text },
                // 滑鼠移到某個月：只列出這個月有數量的區段，大的在前（機器配方很多時不會塞滿整個畫面）
                tooltip: {
                    ...b.tooltip, trigger: "axis", axisPointer: { type: "shadow" }, confine: true,
                    formatter: ps => {
                        const rows = ps.filter(p => p.value > 0).sort((a, c) => c.value - a.value).slice(0, 12);
                        if (rows.length === 0) return ps[0] ? ps[0].axisValueLabel + "<br/>沒有資料" : "";
                        return ps[0].axisValueLabel + "<br/>" + rows.map(p => p.marker + p.seriesName + "：<b>" + Number(p.value).toLocaleString() + "</b>").join("<br/>");
                    },
                },
                grid: { left: 52, right: 8, top: 40, bottom: 24 },
                xAxis: { type: "category", data: data.labels, ...categoryAxis },
                yAxis: { type: "value", ...axisStyle },
                graphic: data.series.length === 0
                    ? { type: "text", left: "center", top: "middle", style: { text: "這段期間沒有資料", fill: text, fontSize: 13 } }
                    : [],
                series: data.series.map(s => {
                    const style = seriesStyle(s.name);
                    return { name: s.name, type: "bar", stack: data.kind, data: s.values, itemStyle: { color: style.color, opacity: style.opacity }, emphasis: { focus: "series" } };
                }),
            }, true);
        },
        // 進出口樹狀圖：data = { items: [{ id, name, value, icon, kind: "import" | "export" }] }（呼叫端已依數量由大到小排好）
        // 進口與出口的方塊混在同一張圖，大小是數量，顏色分進口（綠）與出口（紅），方塊之間有明顯的黑色分隔；
        // 方塊上畫資源圖示、名稱與數量；點方塊回報給 .NET（dotnetRef.OnTileClicked）
        showTrade(data, dotnetRef) {
            const rich = {
                n: { fontSize: 11, color: "#fff", lineHeight: 14 },
                q: { fontSize: 10, color: "rgba(255,255,255,0.85)", lineHeight: 12 },
                c: { fontSize: 10, color: "#fff", fontWeight: "bold", lineHeight: 12 },
            };
            const tiles = data.items.map((item, index) => {
                const key = "ic" + index;
                rich[key] = { width: 22, height: 22, align: "center", backgroundColor: { image: item.icon } };
                return {
                    id: item.id, name: item.name, code: item.code, value: item.value, rk: key, kind: item.kind, change: item.change, ratio: item.ratio,
                    itemStyle: { color: tradeShade(item.kind, item.change, item.ratio) },
                };
            });
            chart.off("click");
            chart.on("click", p => { if (p.data && p.data.id && dotnetRef) dotnetRef.invokeMethodAsync("OnTileClicked", p.data.id); });
            chart.setOption({
                backgroundColor: "transparent",
                textStyle: { fontFamily: font },
                tooltip: {
                    backgroundColor: "#04070c", borderColor: line, textStyle: { color: "#cfe3ff" }, confine: true,
                    formatter: p => p.data.id
                        ? `${p.data.name}<br/>${p.data.kind === "import" ? "進口" : "出口"}：<b>${Number(p.value).toLocaleString()}</b>` + (changeText(p.data) ? `<br/>和上一期比：<b>${changeText(p.data)}</b>` : "")
                        : p.name,
                },
                graphic: tiles.length === 0 ? { type: "text", left: "center", top: "middle", style: { text: "這段期間沒有進口或出口", fill: text, fontSize: 13 } } : [],
                series: tiles.length === 0 ? [] : [{
                    type: "treemap",
                    data: tiles,
                    left: 0, right: 0, top: 0, bottom: 0,
                    roam: false,
                    nodeClick: false,
                    breadcrumb: { show: false },
                    squareRatio: 1,
                    visibleMin: 60,
                    // 方塊之間留 3px 的間隙、每個方塊再加 2px 的黑邊（黑底上看起來是一條粗的分隔線），邊界一眼就看得出來
                    itemStyle: { borderColor: "#000", borderWidth: 2, gapWidth: 3 },
                    levels: [{ itemStyle: { borderColor: "#000", borderWidth: 2, gapWidth: 3 } }],
                    upperLabel: { show: false },
                    emphasis: { itemStyle: { borderColor: "#fff", borderWidth: 2 } },
                    label: {
                        show: true,
                        position: "inside",
                        align: "center",
                        verticalAlign: "middle",
                        overflow: "truncate",
                        // 方塊上寫英文縮寫（像官方那樣）、數量與百分比；方塊越小省略越多：太小只寫縮寫、更小什麼都不寫，圖示要夠大的方塊才畫
                        formatter: p => {
                            if (!p.data || !p.data.rk) return "";
                            const { w, h } = tileSize(p);
                            if (h < 20 || w < 30) return "";
                            let text = (h >= 72 && w >= 56 ? `{${p.data.rk}|}\n` : "") + `{n|${p.data.code}}`;
                            if (h >= 36) text += `\n{q|${Number(p.value).toLocaleString()}}`;
                            if (h >= 50 && changeText(p.data)) text += `\n{c|${changeText(p.data)}}`;
                            return text;
                        },
                        rich,
                    },
                }],
            }, true);
        },
        dispose() {
            observer.disconnect();
            chart.dispose();
        },
    };
}

export function createChart(el) {
    return create(el);
}
