// Editor 的語言切換：C# 換了介面語言後，傳來翻好的字串表與目錄，這裡就地更新畫布上已經存在的節點
// （標題、插槽名稱、元件名稱、類型名稱），並重新註冊節點類型（右鍵選單的分類與名稱）。
// 不重建畫布：節點 id、選取、模擬狀態都保持不變。JS 不存字典，文字都由 C# 提供（見 shared.js 的 t）。
import { registerNodeTypes } from "./nodes.js";
import { noteTypeName, setStrings, sourceTypeName, t, typeName } from "./shared.js";

export class LanguageMethods {
    /** catalog：目前語言的目錄（名稱已翻譯）；strings：目前語言的介面文字。 */
    setLanguage(catalog, strings) {
        setStrings(strings);
        this.typesById = new Map(catalog.nodeTypes.map(nt => [`${nt.machineId}|${nt.recipeId}`, nt]));
        this.productsById = new Map(catalog.products.map(p => [p.productId, p]));
        this.transportsByKind = new Map(catalog.transports.map(tr => [tr.kind, tr]));
        registerNodeTypes(catalog);
        for (const node of this.graph._nodes) this.relabelNode(node);
        // 插槽文字（含模擬速率）依新語言重畫；標籤長度變了時節點只加寬不縮窄
        this.applyNodeStyles();
        this.closeLinkPopup();
        this.canvas.setDirty(true, true);
    }

    /** 把一個節點上所有由資料決定的文字換成目前語言；使用者自己輸入的（註解內容、註解標題）不動。 */
    relabelNode(node) {
        const kind = node.properties.kind;
        if (kind === "note") {
            node.type = noteTypeName();
            return;
        }
        if (kind === "source") {
            const p = this.productsById.get(node.properties.productId);
            if (!p) return;
            node.type = sourceTypeName(p);
            node.title = t("node.sourceTitle", p.name);
            node.slotInfo = { inputs: [], outputs: [p] };
            node.rateWidget.name = t("node.rate", p.unit);
            for (const o of node.outputs) o.name = p.name;
        } else {
            const nt = this.typesById.get(`${node.properties.machineId}|${node.properties.recipeId}`);
            if (!nt) return;
            node.type = typeName(nt);
            node.title = `${nt.machineName} · ${nt.recipeName}`;
            node.slotInfo = { inputs: nt.inputs, outputs: nt.outputs };
            node.countWidget.name = t("node.count");
            // 合流插槽（疊在原插槽上、標籤留白）也要換名稱，依物品對應
            for (const slot of node.inputs) {
                const p = nt.inputs.find(i => i.productId === slot.type);
                if (p) slot.name = p.name;
            }
            for (const slot of node.outputs) {
                const p = nt.outputs.find(o => o.productId === slot.type);
                if (p) slot.name = p.name;
            }
        }
    }
}
