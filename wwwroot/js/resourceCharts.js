// 資源儀表板的圖表（ECharts，全域 echarts 由 index.html 載入 lib/echarts/echarts.min.js）。深色主題。
// 只負責畫：資料與標籤由 C# 算好傳進來。

const colors = { produced: "#22c55e", consumed: "#ef4444", quantity: "#38bdf8", stored: "#f5a524" };
const text = "#8fa6c8";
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
        dispose() {
            observer.disconnect();
            chart.dispose();
        },
    };
}

export function createChart(el) {
    return create(el);
}
