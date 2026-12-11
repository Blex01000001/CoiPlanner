// 機器關聯圖（/graph 頁）：每台機器／倉庫一張圓角矩形卡片（上方名稱，下面左欄輸入、右欄輸出物品），連線像彈簧互相吸引（力導向佈局）。
// 只負責畫面：節點與邊由 C#（MachineGraphBuilder）算好傳進來，這裡不做任何遊戲數字的計算。
// - 亂數種子固定、開頁時先同步跑完佈局，所以每次開啟的布局都相同；拖動節點時會重新加熱、其他節點跟著動。
// - 連線由使用者建立：滑過機器會在右上角出現連線點，從連線點拖到另一台放開，就通知 C#（OnLinkRequested）去選物品；
//   連線上一直標著傳送的物品名稱。滑過節點會突顯它的連線與相鄰機器。滾輪縮放、拖動空白處平移。
// - 卡片大小依內容（名稱與物品數）而不同，每個節點各有 hw／hh（半寬／半高）；箭頭、點擊、連線點、外框、佈局都以卡片外框計算。
const SEED = 20240607;
const LINK_GAP = 120;        // 連線露在兩張卡片之間的自然長度（世界座標）
const CARD_GAP = 24;         // 卡片之間最少的空隙
const SPRING = 0.04;         // 連線吸引力
const REPULSION = 40000;     // 節點互斥
const CORNER = 8;            // 卡片圓角
const TITLE_H = 26;          // 名稱列高度
const ROW_H = 16;            // 物品列高度
const PAD = 8;               // 卡片內距
const DOT = 4;               // 物品顏色點半徑
const ITEM_MAX_W = 96;       // 物品名稱最寬（超過用 … 結尾）
const TITLE_MAX_W = 200;     // 名稱最寬
const COL_GAP = 22;          // 輸入、輸出兩欄之間（中間畫 →）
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
        delete c.graphView;
    }

    // ---- 資料 ----

    build(data, previous = new Map()) {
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
            .map(e => ({ a: index.get(e.from), b: index.get(e.to), productId: e.productId, productName: e.productName, color: e.color ?? "#9aa0a6" }));
        this.placeFreshNodes(rng);

        // 同一對機器之間的多條邊分開成弧線；彈簧只算一次（邊越多拉得越緊一點）
        const pairs = new Map();
        for (const e of this.edges) {
            const key = Math.min(e.a, e.b) + "|" + Math.max(e.a, e.b);
            if (!pairs.has(key)) pairs.set(key, []);
            pairs.get(key).push(e);
        }
        this.springs = [];
        for (const list of pairs.values()) {
            list.forEach((e, i) => { e.curve = i - (list.length - 1) / 2; });
            this.springs.push({ a: Math.min(list[0].a, list[0].b), b: Math.max(list[0].a, list[0].b), weight: 1 + Math.log2(list.length) });
        }
        this.neighbors = this.nodes.map(() => new Set());
        for (const e of this.edges) { this.neighbors[e.a].add(e.b); this.neighbors[e.b].add(e.a); }
    }

    /**
     * 卡片內容與大小：名稱一行；機器下面左欄輸入、右欄輸出（沒選配方時一行「未選配方」）；倉庫只有它存的那一種物品，置中一行。
     * 文字太長用 … 截斷。回傳的 hw／hh 是半寬／半高。
     */
    layoutCard(d) {
        const ctx = this.ctx;
        ctx.font = TITLE_FONT;
        const title = fit(ctx, d.warehouse ? "倉庫" : d.name, TITLE_MAX_W);
        const titleW = ctx.measureText(title).width;
        ctx.font = ITEM_FONT;
        const item = it => ({ name: fit(ctx, it.name, ITEM_MAX_W), color: it.color ?? "#9aa0a6" });
        const colW = list => Math.max(0, ...list.map(it => DOT * 2 + 4 + ctx.measureText(it.name).width));
        let inputs = [], outputs = [], single = null, note = null, bodyW, inW = 0, outW = 0;
        if (d.warehouse) {
            single = item(d.inputs[0] ?? { name: "" });
            bodyW = colW([single]);
        } else if (d.inputs.length === 0 && d.outputs.length === 0) {
            note = "未選配方";
            bodyW = ctx.measureText(note).width;
        } else {
            inputs = d.inputs.map(item); outputs = d.outputs.map(item);
            inW = Math.max(colW(inputs), 12); outW = Math.max(colW(outputs), 12);
            bodyW = inW + COL_GAP + outW;
        }
        const rows = Math.max(1, inputs.length, outputs.length);
        const w = Math.max(96, titleW + PAD * 2, bodyW + PAD * 2);
        const h = TITLE_H + rows * ROW_H + PAD;
        return { title, inputs, outputs, single, note, inW, outW, hw: w / 2, hh: h / 2 };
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

    /** 機器（依名稱）的連線點在頁面上的座標，測試用。 */
    locateHandle(name) {
        const n = this.nodes.find(x => x.name === name);
        if (!n) return null;
        const h = handlePos(n), r = this.canvas.getBoundingClientRect();
        return { x: r.left + this.view.x + h.x * this.view.k, y: r.top + this.view.y + h.y * this.view.k };
    }

    /** 世界座標 w 是否落在「滑過或選取中的機器」的連線點上；是的話回傳那台的索引。 */
    handleAt(w) {
        const reach = Math.max(9, 11 / this.view.k);
        for (const i of new Set([this.hover, this.nodes.findIndex(n => n.id === this.selectedId)])) {
            if (i === null || i < 0) continue;
            const h = handlePos(this.nodes[i]);
            if (Math.hypot(h.x - w.x, h.y - w.y) <= reach) return i;
        }
        return null;
    }

    /** 由 C# 設定選取的機器（null＝取消）。 */
    select(id) {
        this.selectedId = id;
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
                // 卡片不可重疊：外框（加上空隙）重疊時，沿重疊較少的那一軸推開
                const ox = p.hw + q.hw + CARD_GAP - Math.abs(dx), oy = p.hh + q.hh + CARD_GAP - Math.abs(dy);
                if (ox > 0 && oy > 0) {
                    if (ox / (p.hw + q.hw) < oy / (p.hh + q.hh)) { const push = Math.sign(dx || 1) * ox * 0.15; p.vx -= push; q.vx += push; }
                    else { const push = Math.sign(dy || 1) * oy * 0.15; p.vy -= push; q.vy += push; }
                }
            }
        }
        for (const s of this.springs) {
            const p = nodes[s.a], q = nodes[s.b];
            const dx = q.x - p.x, dy = q.y - p.y;
            const d = Math.sqrt(dx * dx + dy * dy) || 1;
            // 自然長度＝兩張卡片從中心到外框的距離＋露出來的一段，卡片大小不同時連線露出的長度仍差不多
            const rest = boxReach(p, dx / d, dy / d) + boxReach(q, dx / d, dy / d) + LINK_GAP;
            const f = (d - rest) * SPRING * s.weight * alpha;
            const fx = dx / d * f, fy = dy / d * f;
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
        const k = Math.min((this.width - pad * 2) / (maxX - minX), (this.height - pad - top) / (maxY - minY), 1.5);
        this.view = { k, x: this.width / 2 - (minX + maxX) / 2 * k, y: top + (this.height - top - pad / 2) / 2 - (minY + maxY) / 2 * k };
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
        const handle = this.handleAt(w);
        const hit = handle ?? this.nodeAt(w);
        this.canvas.setPointerCapture(e.pointerId);
        this.downAt = { x: e.clientX, y: e.clientY, hit };
        if (handle !== null) {
            this.drag = { type: "link", index: handle, x: w.x, y: w.y };
            this.hover = handle;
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
            if (this.handleAt(w) !== null) { this.canvas.style.cursor = "crosshair"; return; }   // 連線點一半在卡片外，移過去時不要取消滑過
            const hit = this.nodeAt(w);
            if (hit !== this.hover) { this.hover = hit; this.draw(); }
            this.canvas.style.cursor = hit === null ? "grab" : "pointer";
        }
    }

    pointerUp(e) {
        if (this.drag?.type === "node") this.nodes[this.drag.index].fixed = false;
        if (this.drag?.type === "link") {
            // 從連線點拖到另一台放開：請 C# 建立連線（可連的物品不只一種時由使用者選）
            const target = e.type === "pointerup" ? this.nodeAt(this.toWorld(e)) : null;
            if (target !== null && target !== this.drag.index)
                this.dotnetRef?.invokeMethodAsync("OnLinkRequested", this.nodes[this.drag.index].id, this.nodes[target].id);
            this.drag = null;
            this.downAt = null;
            this.draw();
            this.canvas.style.cursor = "grab";
            return;
        }
        // 幾乎沒移動就是點擊：點機器＝選取，點空白＝取消選取
        if (e.type === "pointerup" && this.downAt && Math.hypot(e.clientX - this.downAt.x, e.clientY - this.downAt.y) < 4) {
            const id = this.downAt.hit === null ? null : this.nodes[this.downAt.hit].id;
            this.selectedId = id;
            this.dotnetRef?.invokeMethodAsync("OnNodeSelected", id);
            this.draw();
        }
        this.downAt = null;
        this.drag = null;
        this.canvas.style.cursor = this.hover === null ? "grab" : "pointer";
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
            this.drawEdge(e, lit && focus !== null);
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

    // 邊畫成二次曲線（同一對機器的多條邊錯開），箭頭在消費者那一端的卡片外框上
    drawEdge(e, strong) {
        const ctx = this.ctx, A = this.nodes[e.a], B = this.nodes[e.b];
        const lo = e.a < e.b ? A : B, hi = e.a < e.b ? B : A;
        const dx = hi.x - lo.x, dy = hi.y - lo.y, d = Math.hypot(dx, dy) || 1;
        const off = (e.curve ?? 0) * 26;
        const cx = (A.x + B.x) / 2 - dy / d * off * 2, cy = (A.y + B.y) / 2 + dx / d * off * 2;
        ctx.strokeStyle = e.color; ctx.fillStyle = e.color;
        ctx.lineWidth = strong ? 2.5 : 1.5;
        ctx.beginPath();
        ctx.moveTo(A.x, A.y);
        ctx.quadraticCurveTo(cx, cy, B.x, B.y);
        ctx.stroke();

        const tx = B.x - cx, ty = B.y - cy, tl = Math.hypot(tx, ty) || 1;
        const ux = tx / tl, uy = ty / tl;
        const reach = boxReach(B, ux, uy);
        const px = B.x - ux * reach, py = B.y - uy * reach;
        ctx.beginPath();
        ctx.moveTo(px, py);
        ctx.lineTo(px - ux * 11 - uy * 5, py - uy * 11 + ux * 5);
        ctx.lineTo(px - ux * 11 + uy * 5, py - uy * 11 - ux * 5);
        ctx.closePath();
        ctx.fill();

        {   // 連線上一直標出傳送的物品名稱：放在兩張卡片之間露出來那一段的中間，才不會被卡片蓋住
            const at = t => ({ x: (1 - t) ** 2 * A.x + 2 * (1 - t) * t * cx + t * t * B.x, y: (1 - t) ** 2 * A.y + 2 * (1 - t) * t * cy + t * t * B.y });
            const inside = (n, q) => Math.abs(q.x - n.x) <= n.hw && Math.abs(q.y - n.y) <= n.hh;
            let t0 = 0, t1 = 1;
            while (t0 < 1 && inside(A, at(t0))) t0 += 0.02;
            while (t1 > t0 && inside(B, at(t1))) t1 -= 0.02;
            const { x: mx, y: my } = at((t0 + t1) / 2);
            ctx.font = `${strong ? 12 : 11}px sans-serif`;
            ctx.textAlign = "center"; ctx.textBaseline = "middle";
            const w = ctx.measureText(e.productName).width + 8;
            ctx.save();
            ctx.fillStyle = "rgba(255,255,255,0.92)";
            ctx.fillRect(mx - w / 2, my - 8, w, 16);
            ctx.restore();
            ctx.fillStyle = "#222";
            ctx.fillText(e.productName, mx, my);
        }
    }

    // 拖曳連線時：從出發的機器畫一條虛線到游標，游標下的機器標出外圈
    drawLinkDrag() {
        const ctx = this.ctx, from = this.nodes[this.drag.index];
        ctx.globalAlpha = 1;
        ctx.setLineDash([8, 6]);
        ctx.strokeStyle = "#ffb300"; ctx.lineWidth = 3;
        ctx.beginPath(); ctx.moveTo(from.x, from.y); ctx.lineTo(this.drag.x, this.drag.y); ctx.stroke();
        ctx.setLineDash([]);
        const target = this.nodeAt({ x: this.drag.x, y: this.drag.y });
        if (target !== null && target !== this.drag.index) {
            const t = this.nodes[target];
            ctx.beginPath(); cardPath(ctx, t, 6); ctx.stroke();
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
            const rowY = i => top + TITLE_H + PAD / 2 + ROW_H * i + ROW_H / 2;
            if (n.single) {
                ctx.textAlign = "left";
                const w = DOT * 2 + 4 + ctx.measureText(n.single.name).width;
                this.drawItem(n.single, n.x - w / 2, rowY(0));
            } else if (n.note) {
                ctx.textAlign = "center"; ctx.fillStyle = "rgba(255,255,255,0.75)";
                ctx.fillText(n.note, n.x, rowY(0));
            } else {
                ctx.textAlign = "left";
                n.inputs.forEach((it, i) => this.drawItem(it, left + PAD, rowY(i)));
                if (n.inputs.length === 0) { ctx.fillStyle = "rgba(255,255,255,0.6)"; ctx.fillText("—", left + PAD, rowY(0)); }
                ctx.textAlign = "right";
                n.outputs.forEach((it, i) => this.drawItem(it, n.x + n.hw - PAD, rowY(i), true));
                if (n.outputs.length === 0) { ctx.fillStyle = "rgba(255,255,255,0.6)"; ctx.fillText("—", n.x + n.hw - PAD, rowY(0)); }
                ctx.textAlign = "center"; ctx.fillStyle = "rgba(255,255,255,0.8)";
                const arrowX = (left + PAD + n.inW + n.x + n.hw - PAD - n.outW) / 2;   // 兩欄之間的空隙中間
                ctx.fillText("→", arrowX, top + TITLE_H + PAD / 2 + Math.max(1, n.inputs.length, n.outputs.length) * ROW_H / 2);
            }
        }
        if (active || selected) {   // 連線點：從這裡拖到另一台機器
            const h = handlePos(n);
            ctx.beginPath();
            ctx.arc(h.x, h.y, 8, 0, Math.PI * 2);
            ctx.fillStyle = "#ffb300";
            ctx.fill();
            ctx.lineWidth = 2; ctx.strokeStyle = "#ffffff"; ctx.stroke();
            ctx.fillStyle = "#222"; ctx.font = "bold 12px sans-serif";
            ctx.textAlign = "center"; ctx.textBaseline = "middle";
            ctx.fillText("→", h.x, h.y + 0.5);
        }
    }

    /** 一個物品：顏色點＋名稱。alignRight＝從右邊界往左排（輸出欄），顏色點在名稱右邊。 */
    drawItem(it, x, y, alignRight = false) {
        const ctx = this.ctx;
        const dotX = alignRight ? x - DOT : x + DOT;
        ctx.beginPath(); ctx.arc(dotX, y, DOT, 0, Math.PI * 2);
        ctx.fillStyle = it.color; ctx.fill();
        ctx.lineWidth = 1; ctx.strokeStyle = "rgba(255,255,255,0.8)"; ctx.stroke();
        ctx.fillStyle = "#ffffff";
        ctx.fillText(it.name, alignRight ? x - DOT * 2 - 4 : x + DOT * 2 + 4, y + 0.5);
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

// 連線點在卡片右上角
function handlePos(n) {
    return { x: n.x + n.hw, y: n.y - n.hh };
}

// 從卡片中心沿 (ux, uy)（單位向量）走到外框的距離（圓角忽略不計）
function boxReach(n, ux, uy) {
    const ax = Math.abs(ux), ay = Math.abs(uy);
    return Math.min(ax < 1e-6 ? Infinity : n.hw / ax, ay < 1e-6 ? Infinity : n.hh / ay);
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
