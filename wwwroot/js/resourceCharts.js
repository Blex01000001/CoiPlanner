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
const categorySuffix = "（分類）";   // Domain 的固定名稱（series 的 key）；顯示名稱由 C# 依語言給（name）

// 顯示用的文字由 C# 依目前語言傳進來（showTrade 的 data.text）；沒傳時的預設是英文
let tradeText = { import: "Imports", export: "Exports", vsPrevious: "vs. previous period", new: "new", empty: "" };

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
    if (d.change === "new") return tradeText.new;
    if (d.change !== "change") return "";
    const percent = Math.abs(d.ratio) * 100;
    return (d.ratio >= 0 ? "▲" : "▼") + percent.toFixed(percent < 100 ? 1 : 0) + "%";
}

// 一個方塊的內容（圖示、英文縮寫、數量、▲▼百分比）：整組在方塊正中央，水平置中、垂直置中；
// 方塊太小時依序省略：先圖示、再百分比、再數量、最後連縮寫都不寫。
// 文字寬度用字數估計（ECharts 的 graphic 文字不會自動縮短），放不下就省略那一行。
function tileLabel(tile, layout) {
    const { x, y, width, height } = layout;
    const cx = x + width / 2;
    const cy = y + height / 2;
    const percent = changeText(tile);
    const lines = [{ text: String(tile.code || tile.name || ""), size: 11, weight: "bold", fill: "#fff", h: 14 }];
    lines.push({ text: Number(tile.value).toLocaleString(), size: 10, weight: "normal", fill: "rgba(255,255,255,0.85)", h: 12 });
    if (percent) lines.push({ text: percent, size: 10, weight: "bold", fill: "#fff", h: 12 });

    const fits = line => line.text.length * line.size * 0.62 <= width - 6;
    // 由下往上省略：放不下寬度或高度的行
    let shown = lines.filter(fits);
    const ICON = 22;
    const GAP = 3;
    const blockHeight = (list, icon) => list.reduce((sum, l) => sum + l.h, 0) + (icon ? ICON + GAP : 0);
    let icon = width >= 56 && height >= blockHeight(shown, true) + 10;
    while (shown.length > 0 && blockHeight(shown, icon) + 6 > height) {
        if (icon) { icon = false; continue; }
        shown = shown.slice(0, -1);   // 從最下面的一行（百分比、再來是數量）開始省略
    }
    if (shown.length === 0) return [];

    const elements = [];
    let top = cy - blockHeight(shown, icon) / 2;
    if (icon) {
        if (tile.icon) elements.push({ type: "image", silent: true, z: 10, x: cx - ICON / 2, y: top, style: { image: tile.icon, width: ICON, height: ICON } });
        top += ICON + GAP;
    }
    for (const line of shown) {
        elements.push({
            type: "text", silent: true, z: 10, x: cx, y: top,
            style: { text: line.text, fill: line.fill, fontSize: line.size, fontWeight: line.weight, fontFamily: font, textAlign: "center", textVerticalAlign: "top" },
        });
        top += line.h;
    }
    return elements;
}

function heatLabel(data) {
    const label = { color: text, fontSize: 10, interval: 0 };
    if (data.labelMode === "year") return { ...label, interval: (i, v) => String(v).endsWith("-1"), formatter: v => String(v).split("-")[0] };
    if (data.labelMode === "sparse") return { ...label, interval: i => (data.labels.length - 1 - i) % 5 === 0 };
    return label;
}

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
                legend: { ...b.legend, data: [data.names.produced, data.names.consumed] },
                xAxis: { type: "category", data: data.labels, boundaryGap: false, ...categoryAxis },
                yAxis: { type: "value", ...axisStyle },
                series: [
                    { name: data.names.produced, type: "line", showSymbol: false, data: data.produced, lineStyle: { width: 2, shadowBlur: 6, shadowColor: "rgba(34,197,94,0.5)" } },
                    { name: data.names.consumed, type: "line", showSymbol: false, data: data.consumed, lineStyle: { width: 2, shadowBlur: 6, shadowColor: "rgba(239,68,68,0.5)" } },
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
                legend: { ...b.legend, data: [data.names.quantity, data.names.stored] },
                xAxis: { type: "category", data: data.labels, boundaryGap: false, ...categoryAxis },
                yAxis: { type: "value", scale: true, ...axisStyle },
                series: [
                    {
                        name: data.names.quantity, type: "line", showSymbol: false, data: data.quantity, lineStyle: { width: 2 },
                        areaStyle: { color: new echarts.graphic.LinearGradient(0, 0, 0, 1, [{ offset: 0, color: "rgba(56,189,248,0.35)" }, { offset: 1, color: "rgba(56,189,248,0)" }]) },
                    },
                    { name: data.names.stored, type: "line", showSymbol: false, data: data.stored, lineStyle: { width: 1.5, type: "dashed" } },
                ],
            }, true);
        },
        // 熱力圖：data = { labels, ids, names, cells: [[月序, 列序, 顏色值 -1..1, 實際數量]], noData }；點格子或列名回報 .NET 的 OnCellClicked(id)
        showHeatmap(data, dotnetRef) {
            const b = base();
            chart.setOption({
                ...b,
                tooltip: { ...b.tooltip, confine: true, formatter: p => p.value ? data.names[p.value[1]] + "<br/>" + data.labels[p.value[0]] + "：<b>" + Number(p.value[3]).toLocaleString(undefined, { maximumFractionDigits: 1 }) + "</b>" : "" },
                grid: { left: 150, right: 10, top: 22, bottom: 4 },
                // 橫軸標籤：labelMode all＝每欄都標、year＝欄很多（5、10 年）只在每年 1 月標年份、sparse＝日資料每 5 天標一個（加最後一天）
                                xAxis: { type: "category", data: data.labels, position: "top", ...categoryAxis, axisLabel: heatLabel(data), axisTick: { show: false } },
                yAxis: { type: "category", data: data.names, inverse: true, triggerEvent: true, ...categoryAxis, axisLabel: { color: text, fontSize: 10, interval: 0 }, axisTick: { show: false } },
                visualMap: { show: false, min: -1, max: 1, dimension: 2, inRange: { color: ["#ef4444", "#1b2638", "#22c55e"] } },
                graphic: data.ids.length === 0 ? { type: "text", left: "center", top: "middle", style: { text: data.noData, fill: text, fontSize: 13 } } : [],
                series: [{ type: "heatmap", data: data.cells, itemStyle: { borderColor: "#04070c", borderWidth: data.labels.length > 60 ? 0 : 1 }, emphasis: { itemStyle: { borderColor: "#fff" } } }],
            }, true);
            chart.off("click");
            chart.on("click", p => {
                if (!dotnetRef) return;
                const id = p.componentType === "yAxis" ? data.ids[data.names.indexOf(p.value)] : p.value ? data.ids[p.value[1]] : null;
                if (id) dotnetRef.invokeMethodAsync("OnCellClicked", id);
            });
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
                        if (rows.length === 0) return ps[0] ? ps[0].axisValueLabel + "<br/>" + data.noData : "";
                        return ps[0].axisValueLabel + "<br/>" + rows.map(p => p.marker + p.seriesName + "：<b>" + Number(p.value).toLocaleString() + "</b>").join("<br/>");
                    },
                },
                grid: { left: 52, right: 8, top: 40, bottom: 24 },
                xAxis: { type: "category", data: data.labels, ...categoryAxis },
                yAxis: { type: "value", ...axisStyle },
                graphic: data.series.length === 0
                    ? { type: "text", left: "center", top: "middle", style: { text: data.noDataPeriod, fill: text, fontSize: 13 } }
                    : [],
                series: data.series.map(s => {
                    const style = seriesStyle(s.key);
                    return { name: s.name, type: "bar", stack: data.kind, data: s.values, itemStyle: { color: style.color, opacity: style.opacity }, emphasis: { focus: "series" } };
                }),
            }, true);
        },
        // 進出口樹狀圖：data = { items: [{ id, name, code, value, icon, kind: "import" | "export", change, ratio }] }（呼叫端已依數量由大到小排好）
        // 進口與出口的方塊混在同一張圖，大小是數量，顏色分進口（綠）與出口（紅）、深淺是和上一期比的變化幅度，方塊之間有明顯的黑色分隔；
        // 點方塊回報給 .NET（dotnetRef.OnTileClicked）。
        // 方塊上的內容（圖示、英文縮寫、數量、▲▼百分比）不用 ECharts 自己的 label（它固定靠上），而是排好版之後依每個方塊的位置，
        // 用 graphic 在方塊正中央（上下左右都置中）一一畫上去；方塊太小時依序省略圖示、百分比、數量、縮寫。
        showTrade(data, dotnetRef) {
            if (data.text) tradeText = data.text;
            const tiles = data.items.map(item => ({
                id: item.id, name: item.name, code: item.code, value: item.value, kind: item.kind, change: item.change, ratio: item.ratio,
                icon: item.icon,
                itemStyle: { color: tradeShade(item.kind, item.change, item.ratio) },
            }));
            chart.off("click");
            chart.on("click", p => { if (p.data && p.data.id && dotnetRef) dotnetRef.invokeMethodAsync("OnTileClicked", p.data.id); });

            let placedKey = "";
            let usedFallback = false;
            let attempts = 0;
            // 方塊排好版之後（第一次畫、或視窗大小改變重新排版時）把內容擺到每個方塊的正中央
            const place = () => {
              try {
                const series = chart.getModel().getSeriesByIndex(0);
                if (!series) return;
                const list = series.getData();
                const elements = [];
                const layoutKey = [];
                tiles.forEach((tile, index) => {
                    const layout = list.getItemLayout(index + 1);   // 第 0 個是整張圖的根節點
                    if (!layout) return;
                    layoutKey.push(Math.round(layout.x) + "," + Math.round(layout.y) + "," + Math.round(layout.width) + "," + Math.round(layout.height));
                    elements.push(...tileLabel(tile, layout));
                });
                if (layoutKey.length === 0) return;   // 還沒排好版，等下一次
                const key = layoutKey.join(";") + "|" + tiles.map(t => t.id + t.kind + t.value).join(",");
                // 排版沒變、而且內容真的畫上去了就不要再重畫（避免 rendered 事件一直觸發）。
                // 只看排版沒變是不夠的：內容若在圖表第一次畫完之前就設定，會被那次畫圖蓋掉，之後排版沒變就永遠擺不回去。
                // 所以還要確認畫面上真的有我們的內容（z=10）；同一個排版最多補擺 5 次，避免無限重畫。
                const present = elements.length === 0 || chart.getZr().storage.getDisplayList().some(x => x.z === 10);
                if (key === placedKey && (present || attempts >= 5)) return;
                attempts = key === placedKey ? attempts + 1 : 1;
                placedKey = key;
                // 備援文字已經顯示過的話才一併關掉（平常不碰 series，避免重新排版）
                chart.setOption(usedFallback ? { graphic: { elements }, series: [{ label: { show: false } }] } : { graphic: { elements } });
                usedFallback = false;
              } catch (e) {
                console.error("treemap labels", e);
                useBuiltInLabels();
              }
            };
            // 備援：用 ECharts 自己的文字（固定靠方塊上方，但至少看得到縮寫與數量）
            const useBuiltInLabels = () => {
                placedKey = "fallback";
                usedFallback = true;
                chart.setOption({
                    graphic: { elements: [] },
                    series: [{
                        label: {
                            show: true, position: "inside", align: "center", verticalAlign: "middle", overflow: "truncate", color: "#fff", fontSize: 11,
                            formatter: p => p.data && p.data.id ? String(p.data.code || p.data.name) + "\n" + Number(p.value).toLocaleString() : "",
                        },
                    }],
                });
            };
            // 重畫完（含視窗大小改變後重新排版）就檢查一次；排版沒變時 place 什麼都不做
            chart.off("rendered");
            chart.on("rendered", place);

            chart.setOption({
                backgroundColor: "transparent",
                textStyle: { fontFamily: font },
                tooltip: {
                    backgroundColor: "#04070c", borderColor: line, textStyle: { color: "#cfe3ff" }, confine: true,
                    formatter: p => p.data.id
                        ? `${p.data.name}（${p.data.code}）<br/>${p.data.kind === "import" ? tradeText.import : tradeText.export}：<b>${Number(p.value).toLocaleString()}</b>` + (changeText(p.data) ? `<br/>${tradeText.vsPrevious}: <b>${changeText(p.data)}</b>` : "")
                        : p.name,
                },
                graphic: { elements: tiles.length === 0 ? [{ type: "text", left: "center", top: "middle", silent: true, style: { text: tradeText.empty, fill: text, fontSize: 13 } }] : [] },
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
                    label: { show: false },
                    // 不要動畫：方塊一排好版就把內容擺上去，切換期間時不會先看到空方塊
                    animation: false,
                    emphasis: { itemStyle: { borderColor: "#fff", borderWidth: 2 } },
                }],
            }, true);
            // 排版在 setOption 時已經完成，下一個畫面就擺內容（rendered 事件也會再檢查一次）
            if (tiles.length > 0) {
                // 排版在 setOption 時已經同步算好，馬上擺內容（不等動畫畫面：頁面在背景或被遮住時動畫畫面會暫停，內容就一直擺不上去）
                place();
                requestAnimationFrame(place);
                // 1 秒後內容還是沒擺上去（例如瀏覽器暫停了動畫畫面）就用備援，不讓方塊一直是空白
                setTimeout(() => { if (placedKey === "") useBuiltInLabels(); }, 1000);
            }
        },
        dispose() {
            observer.disconnect();
            chart.dispose();
        },
    };
}

// 瀏覽器目前時區與 UTC 的差（分鐘，東八區是 480）。WASM 的 TimeZoneInfo.Local 是 UTC，所以現實時間要靠這個換算。
export function utcOffsetMinutes() {
    return -new Date().getTimezoneOffset();
}

// 用瀏覽器內建的語音合成唸出英文提示（連上、斷線）。
// 瀏覽器在頁面載入後還沒被點擊或按鍵前會擋掉語音（重新整理後尤其常見），所以擋掉時先記著，
// 等第一次點擊或按鍵再補念（只補最新的一句）。沒有語音支援時靜默略過。
let pendingSpeech = null;
let gestureHooked = false;

// 語言碼統一成 en-GB 的寫法（Android 的語音是 en_GB）
function normLang(lang) {
    return (lang ?? "").replace("_", "-");
}

// opts.accent 是口音（en-GB 等，空字串＝en-US）；opts.voice 是選的 voiceURI（要和口音相符才用）。
// 該口音沒有已安裝的語音時退回其他英文語音（口音就不會對）。
function pickVoice(accent, voiceURI) {
    const voices = window.speechSynthesis.getVoices();
    const lang = accent || "en-US";
    const sameAccent = voices.filter(v => normLang(v.lang).toLowerCase() === lang.toLowerCase());
    return sameAccent.find(v => v.voiceURI === voiceURI)
        ?? sameAccent[0]
        ?? voices.find(v => normLang(v.lang).startsWith("en")) ?? null;
}

// 電腦上可用的英文語音（給設定面板的下拉選單）。回傳 { total: 瀏覽器回報的語音總數, voices: 英文語音 }。
// 語音清單常在頁面載入後才準備好（也有瀏覽器的隱私保護會把清單藏起來，total 就是 0），
// 所以每 0.2 秒查一次、最多等 3 秒，有 voiceschanged 事件也馬上重查。
export async function englishVoices() {
    if (!("speechSynthesis" in window))
        return { total: 0, voices: [] };
    const synth = window.speechSynthesis;
    await new Promise(resolve => {
        const started = Date.now();
        const check = () => {
            if (synth.getVoices().length > 0 || Date.now() - started > 3000) {
                clearInterval(timer);
                synth.removeEventListener("voiceschanged", check);
                resolve();
            }
        };
        const timer = setInterval(check, 200);
        synth.addEventListener("voiceschanged", check);
        check();
    });
    const all = synth.getVoices();
    return {
        total: all.length,
        voices: all
            .filter(v => normLang(v.lang).toLowerCase().startsWith("en"))
            .map(v => ({ uri: v.voiceURI, name: v.name, lang: normLang(v.lang) })),
    };
}

function deferUntilGesture(text, opts) {
    pendingSpeech = { text, opts };
    if (gestureHooked)
        return;
    gestureHooked = true;
    const go = () => {
        for (const ev of ["pointerdown", "keydown"])
            window.removeEventListener(ev, go, true);
        gestureHooked = false;
        const p = pendingSpeech;
        pendingSpeech = null;
        if (p)
            say(p.text, p.opts);
    };
    for (const ev of ["pointerdown", "keydown"])
        window.addEventListener(ev, go, true);
}

function say(text, opts) {
    const synth = window.speechSynthesis;
    const u = new SpeechSynthesisUtterance(text);
    u.lang = opts?.accent || "en-US";
    u.volume = opts?.volume ?? 0.5;
    u.pitch = opts?.pitch ?? 1;
    u.rate = opts?.rate ?? 1;
    const voice = pickVoice(opts?.accent, opts?.voice);
    if (voice)
        u.voice = voice;
    u.onerror = e => {
        if (e.error === "not-allowed")
            deferUntilGesture(text, opts);
    };
    synth.cancel();
    synth.speak(u);
}

// opts：{ volume 0～1, pitch 0～2, rate 0.1～10, accent（en-GB 等，空字串＝en-US）, voice（voiceURI，空字串＝自動） }
export function speak(text, opts) {
    try {
        if (!("speechSynthesis" in window))
            return;
        if (navigator.userActivation && !navigator.userActivation.hasBeenActive) {
            deferUntilGesture(text, opts);
            return;
        }
        // 語音清單常在載入後才準備好；還沒好就等一下（最多 1 秒）再唸
        if (window.speechSynthesis.getVoices().length === 0) {
            let done = false;
            const run = () => {
                if (done)
                    return;
                done = true;
                say(text, opts);
            };
            window.speechSynthesis.addEventListener("voiceschanged", run, { once: true });
            setTimeout(run, 1000);
            return;
        }
        say(text, opts);
    } catch {
        // 語音只是提示，失敗不影響其他功能
    }
}

// 配方文字比欄位長就讓它來回捲動（跑馬燈）：.res-marquee 是固定寬度、裡面第一個子元素是文字。
// 算出溢出的寬度，用 CSS 變數交給動畫；放得下的就不捲動。每次畫面更新後呼叫，不重複計算沒變的。
export function fitMarquees(root) {
    for (const box of root.querySelectorAll(".res-marquee")) {
        const inner = box.firstElementChild;
        if (!inner) continue;
        const overflow = Math.ceil(inner.scrollWidth - box.clientWidth);
        if (overflow > 2) {
            box.style.setProperty("--marquee-shift", -overflow + "px");
            box.style.setProperty("--marquee-seconds", Math.max(4, overflow / 18 + 2).toFixed(1) + "s");
            box.classList.add("res-marquee-on");
        } else {
            box.classList.remove("res-marquee-on");
        }
    }
}

export function createChart(el) {
    return create(el);
}
