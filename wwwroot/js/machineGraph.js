// 機器關聯圖（/graph 頁）：每台機器／倉庫一張圓角矩形卡片（上方名稱，下面左欄輸入、右欄輸出物品），連線像彈簧互相吸引（力導向佈局）。
// 只負責畫面：節點與邊由 C#（MachineGraphBuilder）算好傳進來，這裡不做任何遊戲數字的計算。
// - 亂數種子固定、開頁時先同步跑完佈局，所以每次開啟的布局都相同；拖動節點時會重新加熱、其他節點跟著動。
// - 物品的點在卡片邊框上（左邊輸入、右邊輸出，和產線規劃頁一樣），連線從來源的輸出點畫到目標的輸入點。
//   連線由使用者建立：從輸出點拖到下游（或從輸入點拖到上游）放開，就通知 C#（OnLinkRequested）檢查並建立；
//   連線上一直標著傳送的物品名稱。點機器或連線會選取它，再按 Delete 就請 C# 刪除（OnNodeDeleteRequested／OnLinkDeleteRequested）。滑過節點會突顯它的連線與相鄰機器。滾輪縮放、拖動空白處平移。
// - 卡片大小依內容（名稱與物品數）而不同，每個節點各有 hw／hh（半寬／半高）；箭頭、點擊、連線點、外框、佈局都以卡片外框計算。
const SEED = 20240607;
const LINK_GAP = 120;        // 來源右邊框到目標左邊框的自然距離（世界座標）
const CARD_GAP = 24;         // 卡片之間最少的空隙
const SPRING = 0.04;         // 連線吸引力
const REPULSION = 40000;     // 節點互斥
const CORNER = 8;            // 卡片圓角
const TITLE_H = 26;          // 名稱列高度
const ROW_H = 16;            // 物品列高度
const PAD = 8;               // 卡片內距
const DOT = 5;               // 物品點（連線的端點）半徑，圓心在卡片邊框上
const ITEM_MAX_W = 96;       // 物品名稱最寬（超過用 … 結尾）
const TITLE_MAX_W = 200;     // 名稱最寬
const COL_GAP = 22;          // 輸入、輸出兩欄之間
const DETAIL_MIN_K = 0.55;   // 縮小到這個倍率以下只畫名稱
const TITLE_FONT = "bold 13px sans-serif";
const ITEM_FONT = "11px sans-serif";
const GRAVITY = 0.012;       // 往中心靠，避免沒有連線的節點飄走
const DECAY = 0.6;           // 速度衰減
const SETTLE_STEPS = 400;    // 開頁時預先跑的步數
const MIN_ALPHA = 0.003;

export function createGraph(canvas, data, dotnetRef) {
    return new MachineGraphView(canvas, data, dotnetRef);
}

function mulberry32(seed) {
    let a = seed;
    return () => {
        a |= 0; a = a + 0x6D2B79F5 | 0;
        let t = Math.imul(a ^ a >>> 15, 1 | a);
        t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t;
        return ((t ^ t >>> 14) >>> 0) / 4294967296;
    };
}

class MachineGraphView {
    constructor(canvas, data, dotnetRef) {
        this.dotnetRef = dotnetRef;
        this.selectedId = null;
        this.selectedEdge = null;   // 選取的連線：edgeKey(e)
        this.canvas = canvas;
        this.ctx = canvas.getContext("2d");
        this.view = { x: 0, y: 0, k: 1 };
        this.alpha = 0;
        this.raf = 0;
        this.hover = null;
        this.drag = null;
        this.build(data);
        this.fitCanvas();
        for (let i = 0; i < SETTLE_STEPS; i++) this.step(1 - i / SETTLE_STEPS * 0.9);
        this.fitView();
        this.draw();
        canvas.dataset.nodes = String(this.nodes.length);
        canvas.dataset.edges = String(this.edges.length);
        canvas.dataset.ready = "1";
        canvas.graphView = this;   // 冒煙測試用：找出機器在畫面上的位置

        this.onResize = () => { this.fitCanvas(); this.draw(); };
        this.resizeObserver = new ResizeObserver(this.onResize);
        this.resizeObserver.observe(canvas);
        this.onDown = e => this.pointerDown(e);
        this.onMove = e => this.pointerMove(e);
        this.onUp = e => this.pointerUp(e);
        this.onLeave = () => { if (!this.drag && this.hover) { this.hover = null; this.draw(); } };
        this.onWheel = e => this.wheel(e);
        this.onKey = e => this.keyDown(e);
        window.addEventListener("keydown", this.onKey);
        canvas.addEventListener("pointerdown", this.onDown);
        canvas.addEventListener("pointermove", this.onMove);
        canvas.addEventListener("pointerup", this.onUp);
        canvas.addEventListener("pointercancel", this.onUp);
        canvas.addEventListener("pointerleave", this.onLeave);
        canvas.addEventListener("wheel", this.onWheel, { passive: false });
    }

    dispose() {
        cancelAnimationFrame(this.raf);
        this.resizeObserver.disconnect();
        const c = this.canvas;
        c.removeEventListener("pointerdown", this.onDown);
        c.removeEventListener("pointermove", this.onMove);
        c.removeEventListener("pointerup", this.onUp);
        c.removeEventListener("pointercancel", this.onUp);
        c.removeEventListener("pointerleave", this.onLeave);
        c.removeEventListener("wheel", this.onWheel);
        window.removeEventListener("keydown", this.onKey);
        delete c.graphView;
    }

    // ---- 資料 ----

    build(data, previous = new Map()) {
        // 介面文字（卡片上的「未選配方」）由 C# 依語言傳入，JS 不存字典
        this.strings = data.strings ?? {};
        const rng = mulberry32(SEED);
        const categories = [...new Set(data.nodes.map(n => n.category))];
        this.categoryColor = new Map(categories.map((c, i) => [c, `hsl(${Math.round(i * 137.5) % 360} 55% 40%)`]));
        const n = data.nodes.length;
        this.nodes = data.nodes.map((d, i) => {
            const angle = i / n * Math.PI * 2;
            const radius = 180 + rng() * 380;
            const old = previous.get(d.id);   // 更新資料時沿用原本的位置，布局不會跳掉
            return {
                id: d.id, name: d.name, category: d.category, color: this.categoryColor.get(d.category),
                x: old ? old.x : Math.cos(angle) * radius, y: old ? old.y : Math.sin(angle) * radius, vx: 0, vy: 0, fixed: false,
                fresh: previous.size > 0 && !old,
                ...this.layoutCard(d),
            };
        });
        const index = new Map(this.nodes.map((nd, i) => [nd.id, i]));
        this.edges = data.edges
            .filter(e => index.has(e.from) && index.has(e.to))
            .map(e => {
                const a = index.get(e.from), b = index.get(e.to);
                return {
                    a, b, productId: e.productId, productName: e.productName, color: e.color ?? "#9aa0a6",
                    rowA: Math.max(0, this.nodes[a].outputs.findIndex(it => it.id === e.productId)),   // 來源的第幾個輸出
                    rowB: Math.max(0, this.nodes[b].inputs.findIndex(it => it.id === e.productId)),    // 目標的第幾個輸入
                };
            });
        this.placeFreshNodes(rng);

        this.neighbors = this.nodes.map(() => new Set());
        for (const e of this.edges) { this.neighbors[e.a].add(e.b); this.neighbors[e.b].add(e.a); }
    }

    /**
     * 卡片內容與大小：名稱一行；機器下面左欄輸入、右欄輸出（沒選配方時一行「未選配方」，沒有物品點）；
     * 倉庫只有它存的那一種物品，名稱置中一行、左右各一個點（吃什麼吐什麼）。
     * 文字太長用 … 截斷。回傳的 hw／hh 是半寬／半高；inputs／outputs 的順序就是物品點由上而下的順序。
     */
    layoutCard(d) {
        const ctx = this.ctx;
        ctx.font = TITLE_FONT;
        const title = fit(ctx, d.warehouse ? (this.strings.warehouse ?? d.name) : d.name, TITLE_MAX_W);
        const titleW = ctx.measureText(title).width;
        ctx.font = ITEM_FONT;
        const item = it => ({ id: it.id, name: fit(ctx, it.name, ITEM_MAX_W), color: it.color ?? "#9aa0a6" });
        const colW = list => Math.max(0, ...list.map(it => DOT + 6 + ctx.measureText(it.name).width));
        let inputs = [], outputs = [], single = false, note = null, bodyW;
        if (d.warehouse) {
            inputs = outputs = d.inputs.slice(0, 1).map(item);
            single = true;
            bodyW = colW(inputs) * 2;
        } else if (d.inputs.length === 0 && d.outputs.length === 0) {
            note = this.strings.noRecipe ?? "";
            bodyW = ctx.measureText(note).width;
        } else {
            inputs = d.inputs.map(item); outputs = d.outputs.map(item);
            bodyW = Math.max(colW(inputs), 12) + COL_GAP + Math.max(colW(outputs), 12);
        }
        const rows = Math.max(1, inputs.length, outputs.length);
        const w = Math.max(96, titleW + PAD * 2, bodyW + PAD);
        const h = TITLE_H + rows * ROW_H + PAD;
        return { title, inputs, outputs, single, note, hw: w / 2, hh: h / 2 };
    }

    /** 新加入的節點：放在已有相鄰機器的中間（沒有相鄰的就放在整體中心附近），再加一點固定的偏移。 */
    placeFreshNodes(rng) {
        const placed = this.nodes.filter(n => !n.fresh);
        const centre = placed.length === 0 ? { x: 0, y: 0 }
            : { x: placed.reduce((s, n) => s + n.x, 0) / placed.length, y: placed.reduce((s, n) => s + n.y, 0) / placed.length };
        this.nodes.forEach((node, i) => {
            if (!node.fresh) return;
            const around = this.edges
                .filter(e => e.a === i || e.b === i)
                .map(e => this.nodes[e.a === i ? e.b : e.a])
                .filter(o => !o.fresh);
            const base = around.length === 0 ? centre
                : { x: around.reduce((s, o) => s + o.x, 0) / around.length, y: around.reduce((s, o) => s + o.y, 0) / around.length };
            node.x = base.x + (rng() - 0.5) * 240;
            node.y = base.y + (rng() - 0.5) * 240;
        });
        for (const node of this.nodes) delete node.fresh;
    }

    /**
     * 換資料（加入／移除機器、勾選配方、隱藏物品後）：原有節點留在原位。
     * 機器數量變了就先排好並重新對齊視角（新機器才看得到）；只是連線改變就慢慢調整，不動視角。
     */
    update(data) {
        const previousCount = this.nodes.length;
        this.build(data, new Map(this.nodes.map(n => [n.id, n])));
        this.hover = null;
        if (this.selectedId !== null && !this.nodes.some(n => n.id === this.selectedId)) this.selectedId = null;
        if (this.selectedEdge !== null && !this.edges.some(e => this.edgeKey(e) === this.selectedEdge)) this.selectedEdge = null;
        this.canvas.dataset.nodes = String(this.nodes.length);
        this.canvas.dataset.edges = String(this.edges.length);
        if (this.nodes.length !== previousCount) {
            for (let i = 0; i < 150; i++) this.step(0.6 - i / 150 * 0.5);
            this.fitView();
        } else {
            this.reheat(0.4);
        }
        this.draw();
    }

    /** 機器（依名稱）目前在頁面上的座標，測試用。 */
    locate(name) {
        const n = this.nodes.find(x => x.name === name);
        if (!n) return null;
        const r = this.canvas.getBoundingClientRect();
        return { x: r.left + this.view.x + n.x * this.view.k, y: r.top + this.view.y + n.y * this.view.k };
    }

    /** 機器（依名稱）某個物品點在頁面上的座標，測試用。side：in／out；product：物品名稱。 */
    locatePort(name, side, product) {
        const n = this.nodes.find(x => x.name === name);
        const row = n ? (side === "in" ? n.inputs : n.outputs).findIndex(it => it.name === product) : -1;
        if (row < 0) return null;
        const p = portPos(n, side, row), r = this.canvas.getBoundingClientRect();
        return { x: r.left + this.view.x + p.x * this.view.k, y: r.top + this.view.y + p.y * this.view.k };
    }

    /** from → to 那條連線的物品標籤在頁面上的座標（點它會選取連線），測試用。 */
    locateEdge(from, to) {
        const e = this.edges.find(x => this.nodes[x.a].name === from && this.nodes[x.b].name === to);
        if (!e?.label) return null;
        const r = this.canvas.getBoundingClientRect();
        return { x: r.left + this.view.x + e.label.x * this.view.k, y: r.top + this.view.y + e.label.y * this.view.k };
    }

    /** 世界座標 w 落在哪個物品點上：{ index, side, row, item }，沒有就 null。縮小到只畫名稱時物品點不顯示，也不能拖。 */
    portAt(w) {
        if (this.view.k < DETAIL_MIN_K) return null;
        const reach = Math.max(DOT + 3, 9 / this.view.k);
        for (let i = this.nodes.length - 1; i >= 0; i--) {
            const n = this.nodes[i];
            if (Math.abs(n.x - w.x) > n.hw + reach || Math.abs(n.y - w.y) > n.hh + reach) continue;
            for (const side of ["out", "in"]) {
                const list = side === "in" ? n.inputs : n.outputs;
                for (let row = 0; row < list.length; row++) {
                    const p = portPos(n, side, row);
                    if (Math.hypot(p.x - w.x, p.y - w.y) <= reach) return { index: i, side, row, item: list[row] };
                }
            }
        }
        return null;
    }

    /** 由 C# 設定選取的機器（null＝取消）。 */
    select(id) {
        this.selectedId = id;
        if (id !== null) this.selectedEdge = null;
        this.draw();
    }

    // ---- 力導向佈局 ----

    step(alpha) {
        const nodes = this.nodes;
        for (let i = 0; i < nodes.length; i++) {
            const p = nodes[i];
            for (let j = i + 1; j < nodes.length; j++) {
                const q = nodes[j];
                let dx = q.x - p.x, dy = q.y - p.y;
                let d2 = dx * dx + dy * dy;
                if (d2 < 1) { dx = (i - j) * 0.5 || 0.5; dy = 0.5; d2 = dx * dx + dy * dy; }
                const d = Math.sqrt(d2);
                const f = REPULSION / d2 * alpha;
                const fx = dx / d * f, fy = dy / d * f;
                p.vx -= fx; p.vy -= fy; q.vx += fx; q.vy += fy;
                // 卡片不可重疊：外框（加上空隙）重疊時推開。連線把下游往右拉、要求物品點同高，容易左右擠在一起，
                // 所以除非左右只差一點點，否則上下推開（同一個來源的幾台下游會上下排列）
                const ox = p.hw + q.hw + CARD_GAP - Math.abs(dx), oy = p.hh + q.hh + CARD_GAP - Math.abs(dy);
                if (ox > 0 && oy > 0) {
                    if (ox < oy * 0.35) { const push = Math.sign(dx || 1) * ox * 0.15; p.vx -= push; q.vx += push; }
                    else { const push = Math.sign(dy || 1) * oy * 0.15; p.vy -= push; q.vy += push; }
                }
            }
        }
        // 連線像彈簧，把目標拉到「來源右邊、隔 LINK_GAP、兩個物品點同高」的位置，連線才會短而平
        for (const e of this.edges) {
            const p = nodes[e.a], q = nodes[e.b];
            const ex = (q.x - q.hw) - (p.x + p.hw) - LINK_GAP;
            const ey = rowY(q, e.rowB) - rowY(p, e.rowA);
            const fx = ex * SPRING * alpha, fy = ey * SPRING * 0.25 * alpha;
            p.vx += fx; p.vy += fy; q.vx -= fx; q.vy -= fy;
        }
        for (const p of nodes) {
            p.vx -= p.x * GRAVITY * alpha;
            p.vy -= p.y * GRAVITY * alpha;
            if (p.fixed) { p.vx = p.vy = 0; continue; }
            p.vx *= DECAY; p.vy *= DECAY;
            p.x += p.vx; p.y += p.vy;
        }
    }

    reheat(alpha) {
        this.alpha = Math.max(this.alpha, alpha);
        if (!this.raf) this.raf = requestAnimationFrame(() => this.tick());
    }

    tick() {
        this.raf = 0;
        this.step(this.alpha);
        this.alpha *= 0.985;
        this.draw();
        if (this.alpha > MIN_ALPHA || this.drag) this.raf = requestAnimationFrame(() => this.tick());
    }

    // ---- 畫布尺寸與視角 ----

    fitCanvas() {
        const c = this.canvas;
        const dpr = window.devicePixelRatio || 1;
        this.width = c.clientWidth;
        this.height = c.clientHeight;
        c.width = Math.max(1, Math.round(this.width * dpr));
        c.height = Math.max(1, Math.round(this.height * dpr));
        this.dpr = dpr;
    }

    fitView() {
        if (this.nodes.length === 0 || !this.width) return;
        let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
        for (const n of this.nodes) {
            minX = Math.min(minX, n.x - n.hw); maxX = Math.max(maxX, n.x + n.hw);
            minY = Math.min(minY, n.y - n.hh); maxY = Math.max(maxY, n.y + n.hh);
        }
        const pad = 60, top = 56;
        const right = this.width > 900 ? 340 : 0;   // 右側面板（.graph-side，寬 320）蓋住的部分不算
        const usable = this.width - right;
        const k = Math.min((usable - pad * 2) / (maxX - minX), (this.height - pad - top) / (maxY - minY), 1.5);
        this.view = { k, x: usable / 2 - (minX + maxX) / 2 * k, y: top + (this.height - top - pad / 2) / 2 - (minY + maxY) / 2 * k };
    }

    toWorld(e) {
        const r = this.canvas.getBoundingClientRect();
        return { x: (e.clientX - r.left - this.view.x) / this.view.k, y: (e.clientY - r.top - this.view.y) / this.view.k };
    }

    nodeAt(w) {
        for (let i = this.nodes.length - 1; i >= 0; i--) {
            const n = this.nodes[i];
            if (Math.abs(n.x - w.x) <= n.hw && Math.abs(n.y - w.y) <= n.hh) return i;
        }
        return null;
    }

    // ---- 操作 ----

    pointerDown(e) {
        const w = this.toWorld(e);
        const port = this.portAt(w);
        const hit = port ? port.index : this.nodeAt(w);
        this.canvas.setPointerCapture(e.pointerId);
        this.downAt = { x: e.clientX, y: e.clientY, hit };
        if (port) {
            this.drag = { type: "link", ...port, x: w.x, y: w.y };
            this.hover = port.index;
            this.draw();
        } else if (hit !== null) {
            this.drag = { type: "node", index: hit };
            this.nodes[hit].fixed = true;
            this.hover = hit;
            this.reheat(0.3);
        } else {
            this.drag = { type: "pan", sx: e.clientX, sy: e.clientY, vx: this.view.x, vy: this.view.y };
        }
        this.canvas.style.cursor = "grabbing";
    }

    pointerMove(e) {
        if (this.drag?.type === "link") {
            const w = this.toWorld(e);
            this.drag.x = w.x; this.drag.y = w.y;
            this.draw();
        } else if (this.drag?.type === "node") {
            const n = this.nodes[this.drag.index], w = this.toWorld(e);
            n.x = w.x; n.y = w.y;
            this.reheat(0.3);
        } else if (this.drag?.type === "pan") {
            this.view.x = this.drag.vx + e.clientX - this.drag.sx;
            this.view.y = this.drag.vy + e.clientY - this.drag.sy;
            this.draw();
        } else {
            const w = this.toWorld(e);
            const port = this.portAt(w);
            const hit = port ? port.index : this.nodeAt(w);   // 物品點有一半在卡片外，滑到那裡也算滑過這台
            if (hit !== this.hover) { this.hover = hit; this.draw(); }
            this.canvas.style.cursor = port ? "crosshair" : hit !== null || this.edgeAt(w) ? "pointer" : "grab";
        }
    }

    pointerUp(e) {
        if (this.drag?.type === "node") this.nodes[this.drag.index].fixed = false;
        if (this.drag?.type === "link") {
            // 從物品點拖到另一台放開：請 C# 檢查並建立連線。輸出點＝這台送出去；輸入點＝對方送過來
            const w = this.toWorld(e);
            const target = e.type === "pointerup" ? (this.portAt(w)?.index ?? this.nodeAt(w)) : null;
            if (target !== null && target !== this.drag.index) {
                const self = this.nodes[this.drag.index].id, other = this.nodes[target].id;
                const [from, to] = this.drag.side === "out" ? [self, other] : [other, self];
                this.dotnetRef?.invokeMethodAsync("OnLinkRequested", from, to, this.drag.item.id);
            }
            this.drag = null;
            this.downAt = null;
            this.draw();
            this.canvas.style.cursor = "grab";
            return;
        }
        // 幾乎沒移動就是點擊：點機器＝選取機器，點連線＝選取連線，點空白＝取消選取
        if (e.type === "pointerup" && this.downAt && Math.hypot(e.clientX - this.downAt.x, e.clientY - this.downAt.y) < 4) {
            const id = this.downAt.hit === null ? null : this.nodes[this.downAt.hit].id;
            const edge = id === null ? this.edgeAt(this.toWorld(e)) : null;
            this.selectedEdge = edge ? this.edgeKey(edge) : null;
            this.selectedId = id;
            this.dotnetRef?.invokeMethodAsync("OnNodeSelected", id);
            this.draw();
        }
        this.downAt = null;
        this.drag = null;
        this.canvas.style.cursor = this.hover === null ? "grab" : "pointer";
    }

    /** 連線的識別：來源 id｜目標 id｜物品 id（和 C# 的 GraphLink 對應）。 */
    edgeKey(e) {
        return `${this.nodes[e.a].id}|${this.nodes[e.b].id}|${e.productId}`;
    }

    /** 世界座標 w 附近的連線（曲線或中間的物品標籤上），沒有就 null；後畫的優先。 */
    edgeAt(w) {
        const reach = Math.max(6, 8 / this.view.k);
        for (let i = this.edges.length - 1; i >= 0; i--) {
            const e = this.edges[i], { P, c1, c2, Q } = this.edgeCurve(e);
            let prev = P;
            for (let s = 1; s <= 24; s++) {
                const t = s / 24, u = 1 - t;
                const q = {
                    x: u * u * u * P.x + 3 * u * u * t * c1.x + 3 * u * t * t * c2.x + t * t * t * Q.x,
                    y: u * u * u * P.y + 3 * u * u * t * c1.y + 3 * u * t * t * c2.y + t * t * t * Q.y,
                };
                if (distToSegment(w, prev, q) <= reach) return e;
                prev = q;
            }
            if (e.label && Math.abs(w.x - e.label.x) <= e.label.w / 2 && Math.abs(w.y - e.label.y) <= 8) return e;
        }
        return null;
    }

    /** 按 Delete：刪除選取的連線或機器（游標在輸入框裡時不管，避免打字時誤刪）。 */
    keyDown(e) {
        if (e.key !== "Delete") return;
        const el = document.activeElement;
        if (el && (el.tagName === "INPUT" || el.tagName === "TEXTAREA" || el.isContentEditable)) return;
        if (this.selectedEdge !== null) {
            const [from, to, product] = this.selectedEdge.split("|");
            this.selectedEdge = null;
            this.dotnetRef?.invokeMethodAsync("OnLinkDeleteRequested", from, to, product);
        } else if (this.selectedId !== null) {
            const id = this.selectedId;
            this.selectedId = null;
            this.dotnetRef?.invokeMethodAsync("OnNodeDeleteRequested", id);
        } else return;
        e.preventDefault();
        this.draw();
    }

    wheel(e) {
        e.preventDefault();
        const r = this.canvas.getBoundingClientRect();
        const mx = e.clientX - r.left, my = e.clientY - r.top;
        const k = Math.min(4, Math.max(0.15, this.view.k * Math.exp(-e.deltaY * 0.0015)));
        this.view.x = mx - (mx - this.view.x) * k / this.view.k;
        this.view.y = my - (my - this.view.y) * k / this.view.k;
        this.view.k = k;
        this.draw();
    }

    // ---- 繪製 ----

    draw() {
        const { ctx, view, nodes, edges } = this;
        const textColor = getComputedStyle(this.canvas).color;
        ctx.setTransform(this.dpr, 0, 0, this.dpr, 0, 0);
        ctx.clearRect(0, 0, this.width, this.height);
        ctx.save();
        ctx.translate(view.x, view.y);
        ctx.scale(view.k, view.k);

        const focus = this.hover;
        const near = focus === null ? null : this.neighbors[focus];
        const isLit = i => focus === null || i === focus || near.has(i);

        for (const e of edges) {
            const lit = focus === null || e.a === focus || e.b === focus;
            ctx.globalAlpha = lit ? (focus === null ? 0.7 : 1) : 0.08;
            const selected = this.selectedEdge !== null && this.edgeKey(e) === this.selectedEdge;
            if (selected) ctx.globalAlpha = 1;
            this.drawEdge(e, (lit && focus !== null) || selected, selected);
        }
        for (let i = 0; i < nodes.length; i++) {
            ctx.globalAlpha = isLit(i) ? 1 : 0.15;
            this.drawNode(nodes[i], i === focus, nodes[i].id === this.selectedId);
        }
        if (this.drag?.type === "link") this.drawLinkDrag(textColor);
        ctx.restore();
        ctx.globalAlpha = 1;
        this.drawLegend(textColor);
    }

    // 邊畫成貝茲曲線：從來源的輸出點往右出、往左進到目標的輸入點（和產線規劃頁的連線一樣）
    edgeCurve(e) {
        const P = portPos(this.nodes[e.a], "out", e.rowA), Q = portPos(this.nodes[e.b], "in", e.rowB);
        const bend = Math.max(40, Math.abs(Q.x - P.x) * 0.5);
        return { P, Q, c1: { x: P.x + bend, y: P.y }, c2: { x: Q.x - bend, y: Q.y } };
    }

    drawEdge(e, strong, selected = false) {
        const ctx = this.ctx;
        const { P, c1, c2, Q } = this.edgeCurve(e);
        if (selected) {   // 選取的連線：底下墊一條較粗的黃色外光（和選取機器的外框同色）
            ctx.strokeStyle = "#ffb300"; ctx.lineWidth = 8;
            ctx.beginPath(); ctx.moveTo(P.x, P.y); ctx.bezierCurveTo(c1.x, c1.y, c2.x, c2.y, Q.x, Q.y); ctx.stroke();
        }
        ctx.strokeStyle = e.color;
        ctx.lineWidth = strong ? 3 : 2;
        ctx.beginPath();
        ctx.moveTo(P.x, P.y);
        ctx.bezierCurveTo(c1.x, c1.y, c2.x, c2.y, Q.x, Q.y);
        ctx.stroke();

        {   // 連線上一直標出傳送的物品名稱（曲線中間）
            const mx = (P.x + 3 * c1.x + 3 * c2.x + Q.x) / 8, my = (P.y + 3 * c1.y + 3 * c2.y + Q.y) / 8;
            ctx.font = `${strong ? 12 : 11}px sans-serif`;
            ctx.textAlign = "center"; ctx.textBaseline = "middle";
            const w = ctx.measureText(e.productName).width + 8;
            e.label = { x: mx, y: my, w };   // 點標籤也能選取連線（edgeAt）
            ctx.save();
            ctx.fillStyle = "rgba(255,255,255,0.92)";
            ctx.fillRect(mx - w / 2, my - 8, w, 16);
            ctx.restore();
            ctx.fillStyle = "#222";
            ctx.fillText(e.productName, mx, my);
        }
    }

    // 拖曳連線時：從出發的物品點畫一條虛線到游標；有同一種物品可接的點（另一邊）都標出外圈，游標下的機器標出外框
    drawLinkDrag() {
        const ctx = this.ctx, d = this.drag, from = portPos(this.nodes[d.index], d.side, d.row);
        ctx.globalAlpha = 1;
        const want = d.side === "out" ? "in" : "out";
        ctx.strokeStyle = "#ffb300"; ctx.lineWidth = 2;
        this.nodes.forEach((n, i) => {
            if (i === d.index) return;
            const row = (want === "in" ? n.inputs : n.outputs).findIndex(it => it.id === d.item.id);
            if (row < 0) return;
            const p = portPos(n, want, row);
            ctx.beginPath(); ctx.arc(p.x, p.y, DOT + 5, 0, Math.PI * 2); ctx.stroke();
        });
        ctx.setLineDash([8, 6]);
        ctx.strokeStyle = d.item.color; ctx.lineWidth = 3;
        ctx.beginPath(); ctx.moveTo(from.x, from.y); ctx.lineTo(d.x, d.y); ctx.stroke();
        ctx.setLineDash([]);
        const target = this.portAt({ x: d.x, y: d.y })?.index ?? this.nodeAt({ x: d.x, y: d.y });
        if (target !== null && target !== d.index) {
            ctx.strokeStyle = "#ffb300"; ctx.lineWidth = 3;
            ctx.beginPath(); cardPath(ctx, this.nodes[target], 6); ctx.stroke();
        }
    }

    drawNode(n, active, selected) {
        const ctx = this.ctx;
        if (selected) {
            ctx.beginPath();
            cardPath(ctx, n, 6);
            ctx.lineWidth = 4;
            ctx.strokeStyle = "#ffb300";
            ctx.stroke();
        }
        ctx.beginPath();
        cardPath(ctx, n, 0);
        ctx.fillStyle = n.color;
        ctx.fill();
        ctx.lineWidth = active ? 4 : 2;
        ctx.strokeStyle = active ? "#ffffff" : "rgba(255,255,255,0.55)";
        ctx.stroke();

        const left = n.x - n.hw, top = n.y - n.hh;
        ctx.fillStyle = "#ffffff";
        ctx.textBaseline = "middle";
        if (this.view.k < DETAIL_MIN_K) {   // 縮小時物品字太小看不清楚，只把名稱放在卡片中間
            ctx.textAlign = "center"; ctx.font = TITLE_FONT;
            ctx.fillText(n.title, n.x, n.y);
        } else {
            ctx.textAlign = "center"; ctx.font = TITLE_FONT;
            ctx.fillText(n.title, n.x, top + TITLE_H / 2 + 1);
            ctx.strokeStyle = "rgba(255,255,255,0.35)"; ctx.lineWidth = 1;
            ctx.beginPath(); ctx.moveTo(left + 4, top + TITLE_H); ctx.lineTo(left + n.hw * 2 - 4, top + TITLE_H); ctx.stroke();

            ctx.font = ITEM_FONT;
            if (n.single) {   // 倉庫：名稱置中，左右各一個點
                const it = n.inputs[0];
                if (it) {
                    ctx.textAlign = "center"; ctx.fillStyle = "#ffffff";
                    ctx.fillText(it.name, n.x, rowY(n, 0) + 0.5);
                    this.drawPort(portPos(n, "in", 0), it.color);
                    this.drawPort(portPos(n, "out", 0), it.color);
                }
            } else if (n.note) {
                ctx.textAlign = "center"; ctx.fillStyle = "rgba(255,255,255,0.75)";
                ctx.fillText(n.note, n.x, rowY(n, 0));
            } else {
                ctx.textAlign = "left";
                n.inputs.forEach((it, i) => {
                    ctx.fillStyle = "#ffffff"; ctx.fillText(it.name, n.x - n.hw + DOT + 6, rowY(n, i) + 0.5);
                    this.drawPort(portPos(n, "in", i), it.color);
                });
                ctx.textAlign = "right";
                n.outputs.forEach((it, i) => {
                    ctx.fillStyle = "#ffffff"; ctx.fillText(it.name, n.x + n.hw - DOT - 6, rowY(n, i) + 0.5);
                    this.drawPort(portPos(n, "out", i), it.color);
                });
            }
        }
    }

    /** 物品點：物品顏色的圓，圓心在卡片邊框上（連線的端點）。 */
    drawPort(p, color) {
        const ctx = this.ctx;
        ctx.beginPath(); ctx.arc(p.x, p.y, DOT, 0, Math.PI * 2);
        ctx.fillStyle = color; ctx.fill();
        ctx.lineWidth = 1.5; ctx.strokeStyle = "#ffffff"; ctx.stroke();
    }

    // 圖例（畫面座標）：分類顏色，左下角
    drawLegend(textColor) {
        const ctx = this.ctx;
        ctx.font = "12px sans-serif";
        ctx.textAlign = "left"; ctx.textBaseline = "middle";
        let y = this.height - 14;
        for (const [category, color] of [...this.categoryColor].reverse()) {
            ctx.fillStyle = color;
            ctx.beginPath(); ctx.arc(80, y, 6, 0, Math.PI * 2); ctx.fill();
            ctx.fillStyle = textColor;
            ctx.fillText(category, 94, y);
            y -= 20;
        }
    }
}

// 點 p 到線段 ab 的距離
function distToSegment(p, a, b) {
    const dx = b.x - a.x, dy = b.y - a.y, len2 = dx * dx + dy * dy;
    const t = len2 === 0 ? 0 : Math.max(0, Math.min(1, ((p.x - a.x) * dx + (p.y - a.y) * dy) / len2));
    return Math.hypot(p.x - a.x - t * dx, p.y - a.y - t * dy);
}

// 第 row 列物品的中心高度（名稱列下面一列一列往下）
function rowY(n, row) {
    return n.y - n.hh + TITLE_H + PAD / 2 + ROW_H * row + ROW_H / 2;
}

// 物品點的位置：輸入在左邊框、輸出在右邊框
function portPos(n, side, row) {
    return { x: side === "in" ? n.x - n.hw : n.x + n.hw, y: rowY(n, row) };
}

// 卡片的圓角矩形路徑；grow＝往外擴（選取、拖曳目標的外框）
function cardPath(ctx, n, grow) {
    ctx.roundRect(n.x - n.hw - grow, n.y - n.hh - grow, (n.hw + grow) * 2, (n.hh + grow) * 2, CORNER + grow);
}

// 文字超過 maxW 時從後面截斷並加上 …（呼叫前先設好 ctx.font）
function fit(ctx, text, maxW) {
    if (ctx.measureText(text).width <= maxW) return text;
    const chars = [...text];
    while (chars.length > 1 && ctx.measureText(chars.join("") + "…").width > maxW) chars.pop();
    return chars.join("") + "…";
}
