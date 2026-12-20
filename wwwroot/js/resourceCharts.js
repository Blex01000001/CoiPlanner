// 資源儀表板的圖表（ECharts，全域 echarts 由 index.html 載入 lib/echarts/echarts.min.js）。
// 只負責畫：資料與標籤由 C# 算好傳進來。

const colors = { produced: "#2e7d32", consumed: "#c62828", quantity: "#1565c0", stored: "#6a1b9a" };

function create(el) {
    const chart = echarts.init(el);
    const observer = new ResizeObserver(() => chart.resize());
    observer.observe(el);
    return {
        // 月產出與消耗長條圖：data = { labels, produced, consumed }
        showMonthly(data) {
            chart.setOption({
                color: [colors.produced, colors.consumed],
                tooltip: { trigger: "axis", axisPointer: { type: "shadow" } },
                legend: { data: ["產出", "消耗"] },
                grid: { left: 56, right: 16, top: 36, bottom: 28 },
                xAxis: { type: "category", data: data.labels },
                yAxis: { type: "value" },
                series: [
                    { name: "產出", type: "bar", data: data.produced },
                    { name: "消耗", type: "bar", data: data.consumed },
                ],
            }, true);
        },
        // 日存量折線圖：data = { labels, quantity, stored }
        showDaily(data) {
            chart.setOption({
                color: [colors.quantity, colors.stored],
                tooltip: { trigger: "axis" },
                legend: { data: ["存量", "倉庫"] },
                grid: { left: 56, right: 16, top: 36, bottom: 28 },
                xAxis: { type: "category", data: data.labels, boundaryGap: false },
                yAxis: { type: "value", scale: true },
                series: [
                    { name: "存量", type: "line", showSymbol: false, data: data.quantity },
                    { name: "倉庫", type: "line", showSymbol: false, data: data.stored },
                ],
            }, true);
        },
        dispose() {
            observer.disconnect();
            chart.dispose();
        },
    };
}

// 點選產品後把詳細面板捲到看得見的位置
export function reveal(el) {
    el.scrollIntoView({ block: "start" });
}

export function createChart(el) {
    return create(el);
}
