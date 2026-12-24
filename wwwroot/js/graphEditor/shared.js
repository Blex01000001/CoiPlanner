// 各模組共用：目前的編輯器、數字格式、節點類型名稱，以及跨模組使用的常數。

// litegraph 的節點類型是全域註冊的，同一時間只會有一個編輯器；節點類別透過它回報修改
export const state = { editor: null };

// 背景格線的細線間距，也是按住 Shift 時的對齊間距（viewport.js 畫格線、editor.js 設定 litegraph 的對齊間距）
export const GRID_SIZE = 20;

// 介面文字：由 C# 依目前語言翻好傳進來（UiStrings 裡 js. 開頭的鍵，傳來時去掉前綴）；JS 不存字典
let strings = {};

export function setStrings(table) {
    strings = table ?? {};
}

/** 取介面文字；{0}、{1} 換成參數。找不到鍵時回傳鍵本身（開發時才看得到）。 */
export function t(key, ...args) {
    const text = strings[key] ?? key;
    return args.length ? text.replace(/\{(\d+)\}/g, (m, i) => args[i] ?? m) : text;
}

// 註解節點的類型名稱（右鍵選單的分類路徑，會隨語言改變）
export function noteTypeName() {
    return `${t("type.other")}/${t("note.title")}`;
}

// 節點狀態標籤與連線流量標籤共用的底色
export const FLOW_LABEL_BGCOLOR = "rgba(24, 24, 24, 0.9)";

export function typeName(t) {
    return `${t.machineCategory}/${t.machineName}/${t.recipeName}`;
}

export function sourceTypeName(p) {
    return `${t("type.source")}/${p.name}`;
}

export function formatRate(value) {
    return Number.isInteger(value) ? String(value) : value.toFixed(2).replace(/\.?0+$/, "");
}

export function round1(value) {
    return Math.round(value * 10) / 10;
}
