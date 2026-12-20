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

function create(el) {
    const chart = echarts.init(el);
    const observer = new ResizeObserver(() => chart.resize());
    observer.observe(el);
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
                color: data.series.map(s => categoryColors[s.name] ?? "#64748b"),
                legend: { ...b.legend, data: data.series.map(s => s.name), top: 0, right: 0, itemWidth: 10, itemHeight: 8, textStyle: { color: text, fontSize: 10 } },
                tooltip: { ...b.tooltip, trigger: "axis", axisPointer: { type: "shadow" }, confine: true },
                grid: { left: 52, right: 8, top: 28, bottom: 24 },
                xAxis: { type: "category", data: data.labels, ...categoryAxis },
                yAxis: { type: "value", ...axisStyle },
                graphic: data.series.length === 0
                    ? { type: "text", left: "center", top: "middle", style: { text: "這段期間沒有資料", fill: text, fontSize: 13 } }
                    : [],
                series: data.series.map(s => ({ name: s.name, type: "bar", stack: data.kind, data: s.values, emphasis: { focus: "series" } })),
            }, true);
        },
        // 上月來源與去向堆疊長條圖：data = { categories: [產出, 消耗], series: [{ name, values: [產出量, 消耗量] }] }
        showSources(data) {
            const b = base();
            const palette = ["#38bdf8", "#22c55e", "#f5a524", "#a78bfa", "#f472b6", "#2dd4bf", "#fb923c", "#818cf8", "#facc15", "#4ade80", "#e879f9", "#60a5fa"];
            chart.setOption({
                ...b,
                color: palette,
                legend: { type: "scroll", bottom: 0, textStyle: { color: text, fontSize: 10 }, pageTextStyle: { color: text }, pageIconColor: text, itemWidth: 10, itemHeight: 8 },
                tooltip: {
                    ...b.tooltip,
                    trigger: "item",
                    confine: true,
                    formatter: p => `${p.seriesName}<br/>${p.name}：<b>${Number(p.value).toLocaleString()}</b>`,
                },
                grid: { left: 52, right: 8, top: 12, bottom: 56 },
                xAxis: { type: "category", data: data.categories, ...categoryAxis },
                yAxis: { type: "value", ...axisStyle },
                series: data.series.map(s => ({
                    name: s.name,
                    type: "bar",
                    stack: "sources",
                    barMaxWidth: 70,
                    // 未記錄來源的區段用灰色，不和真實來源混淆
                    ...(s.name === "未記錄來源" ? { itemStyle: { color: "#3a4660" } } : {}),
                    emphasis: { focus: "series" },
                    data: s.values,
                })),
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
