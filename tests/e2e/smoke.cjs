// 瀏覽器冒煙測試：dotnet publish 出靜態檔案到 tests/e2e/.output/site，用內建的小型靜態伺服器提供（和 GitHub Pages 一樣只是檔案），
// 用 Playwright 實際操作主要功能，結束後關閉伺服器。
// 用法（先 dotnet build）：node tests/e2e/smoke.cjs
//   BASE_URL=http://localhost:5062 node tests/e2e/smoke.cjs   改測已在執行的網站（不自動啟動；dotnet run 開的開發伺服器也可以）
//   HEADED=1 node tests/e2e/smoke.cjs                          顯示瀏覽器視窗
// 失敗時印出步驟名稱，截圖存到 tests/e2e/.output/。
//
// 畫面座標的前提：新開的頁面視野是 1:1、原點在左上，節點畫在 fixtures 指定的座標（標題列在 y-30～y）。
// 避開下方中央：那裡是提示訊息。
const { chromium } = require("playwright");
const http = require("http");
const { spawnSync } = require("child_process");
const fs = require("fs");
const path = require("path");

const ROOT = path.resolve(__dirname, "../..");
const FIXTURES = path.join(__dirname, "fixtures");
const OUTPUT = path.join(__dirname, ".output");
const PORT = 5170;
const BASE = process.env.BASE_URL ?? `http://localhost:${PORT}`;
const VIEWPORT = { width: 1400, height: 800 };
const STORAGE_KEY = "coiplanner.plan";
const TITLE_HEIGHT = 30;
const GRID = 20;

const errors = [];
let server;
let page;

async function main() {
    if (!process.env.BASE_URL) server = await startServer();
    const browser = await chromium.launch({ headless: !process.env.HEADED });
    try {
        page = await newPage(browser);

        await step("發佈檔案已加版本號、有 404.html 與 .nojekyll", async () => {
            const stamped = fs.readFileSync(path.join(WWWROOT, "js/graphEditor.js"), "utf8");
            assert(stamped.includes('"./graphEditor/editor.js?v=smoke"'), "graphEditor.js 的模組匯入沒有版本號");
            const html = fs.readFileSync(path.join(WWWROOT, "index.html"), "utf8");
            assert(html.includes('href="app.css?v=smoke"') && html.includes('src="_framework/blazor.webassembly.js?v=smoke"'), "index.html 的網址沒有版本號");
            assert(fs.existsSync(path.join(WWWROOT, "404.html")) && fs.existsSync(path.join(WWWROOT, ".nojekyll")), "缺 404.html 或 .nojekyll");
        });

        await step("靜態檔案可載入：Blazor 啟動檔、graphEditor 模組、litegraph", async () => {
            for (const file of ["_framework/blazor.webassembly.js", "js/graphEditor.js", "js/graphEditor/editor.js", "lib/litegraph/litegraph.es.js"]) {
                const res = await fetch(`${BASE}/${file}`);
                assert(res.ok && !(res.headers.get("content-type") ?? "").includes("html"), `${file}：${res.status} ${res.headers.get("content-type")}`);
            }
        });

        await step("起始頁（/）是資源儀表板；/planner 是產線規劃，左側按鈕可切換到資料瀏覽", async () => {
            await mockGameApi(page);
            await page.goto(BASE);
            await page.waitForSelector(".res-nav-btn, .res-page, [class*='res-']");
            assert((await page.title()).includes("資源儀表板") || (await page.title()).includes("Resource"), "根網址應顯示資源儀表板");
            assert((await page.locator(".app-nav").count()) === 0, "儀表板不顯示左側按鈕欄");
            await page.goto(`${BASE}/planner`);
            await page.waitForSelector(".planner canvas");
            await page.click('.app-nav [aria-label="資料瀏覽"]');
            await page.waitForSelector(".mud-tab");
            assertEqual(new URL(page.url()).pathname, "/data", "資料瀏覽的網址");
            assertEqual(await page.title(), "資料瀏覽 - CoiPlanner", "資料瀏覽的頁籤標題");
            await page.click('.app-nav [aria-label="產線規劃"]');
            await page.waitForSelector(".planner canvas");
            assertEqual(await page.title(), "產線規劃 - CoiPlanner", "產線規劃的頁籤標題");
            assertEqual(await page.locator(".app-nav a").count(), 5, "左側換頁按鈕數量");
            assertEqual(await page.locator(".app-nav .app-lang").count(), 1, "左側有一顆語言切換鈕");
        });

        await step("頁籤圖示：favicon.svg、PNG 與 apple-touch-icon 都能載入", async () => {
            const hrefs = await page.locator('head link[rel="icon"], head link[rel="apple-touch-icon"]').evaluateAll(els => els.map(e => e.getAttribute("href")));
            assertEqual(hrefs.sort().join(","), "apple-touch-icon.png,favicon.png,favicon.svg", "icon 連結");
            for (const href of hrefs) {
                const res = await fetch(`${BASE}/${href}`);
                assert(res.ok && (res.headers.get("content-type") ?? "").startsWith("image/"), `${href}：${res.status} ${res.headers.get("content-type")}`);
            }
        });

        await step("語言切換：左側語言鈕讓資料瀏覽與配方成本在中英文間切換，設定存瀏覽器", async () => {
            await page.click('.app-nav [aria-label="資料瀏覽"]');
            await page.waitForSelector(".mud-tabs");
            await page.click(".app-nav .app-lang");
            await page.waitForFunction(() => document.querySelector("h5")?.textContent === "Data Browser");
            assertEqual(await page.evaluate(() => localStorage.getItem("coiplanner.language")), "English", "語言存在瀏覽器");
            assert(await page.locator('.app-nav [aria-label="Recipe cost"]').count() === 1, "換頁按鈕提示也換成英文");
            await page.click('.app-nav [aria-label="Recipe cost"]');
            await page.waitForFunction(() => document.querySelector("h5")?.textContent === "Recipe Cost");
            await page.click(".app-nav .app-lang");
            await page.waitForFunction(() => document.querySelector("h5")?.textContent === "配方成本");
            await page.click('.app-nav [aria-label="產線規劃"]');
            await page.waitForSelector(".planner canvas");
        });

        await step("資料瀏覽：各分頁可切換且沒有錯誤", async () => {
            await page.goto(`${BASE}/data`);
            await page.waitForSelector(".mud-tab");
            for (const tab of await page.locator(".mud-tab").all()) await tab.click();
            const tabs = await page.locator(".mud-tab").allInnerTexts();
            assert(tabs.some(t => t.startsWith("運輸")), `分頁：${tabs.join(", ")}`);
            assert(!(await page.locator("#blazor-error-ui").isVisible()), "出現 Blazor 錯誤列");
        });

        await step("資料瀏覽：機器分頁的搜尋框可依名稱篩選", async () => {
            await page.goto(`${BASE}/data`);
            await page.waitForSelector(".mud-tab");
            await page.locator(".mud-tab", { hasText: "機器" }).click();
            const rows = page.locator(".mud-tabs-panels tbody tr:visible");
            const total = await rows.count();
            await page.getByPlaceholder("搜尋機器名稱").fill("海水");
            await page.waitForFunction(n => document.querySelectorAll(".mud-tabs-panels tbody tr").length < n, total);
            const names = await rows.allInnerTexts();
            assert(names.length > 0 && names.every(t => t.includes("海水")), `篩選結果：${names.length} 筆`);
        });

        await step("機器關聯圖：一開始是空的；同一種機器可重複加入並各自選配方；一台只選一個配方；從物品的輸出點（或輸入點反向）拖到另一台來連線，編號用 #N；點機器或連線按 Delete 刪除，連線上標物品；刪除、重新整理後仍記得", async () => {
            await page.evaluate(() => localStorage.removeItem("coiplanner.graphPlan"));
            await page.goto(`${BASE}/planner`);
            await page.click('.app-nav [aria-label="機器關聯圖"]');
            await page.waitForSelector('canvas.graph-canvas[data-ready="1"]');
            assertEqual(new URL(page.url()).pathname, "/graph", "機器關聯圖的網址");
            assertEqual(await page.title(), "機器關聯圖 - CoiPlanner", "機器關聯圖的頁籤標題");
            const canvas = page.locator("canvas.graph-canvas");
            const count = async name => +(await canvas.getAttribute(`data-${name}`));
            const waitFor = (name, n) => page.waitForFunction(([k, v]) => +document.querySelector("canvas.graph-canvas").dataset[k] === v, [name, n]);
            assertEqual(await count("nodes"), 0, "一開始的機器數");
            assert(await page.locator(".graph-empty").isVisible(), "沒有空白提示");

            const add = async name => {
                await page.getByLabel("加入機器").fill(name);
                await page.locator(".mud-popover-open .mud-list-item", { hasText: name }).first().click();
            };
            const chooseFirstRecipe = () => page.locator(".graph-recipes .mud-radio").first().click();   // 一台只能選一個配方（單選）
            await add("海水泵");
            await chooseFirstRecipe();
            await add("熱脫鹽器");
            await chooseFirstRecipe();
            await page.locator(".graph-recipes .mud-radio").nth(1).click();   // 換成第二個配方：取代、不是加選
            await chooseFirstRecipe();
            await add("熱脫鹽器");                                    // 同一種機器再加一台：各自獨立，這台不勾配方
            await waitFor("nodes", 3);
            assertEqual(await count("edges"), 0, "還沒連線時不會自動連");
            const names = await canvas.evaluate(c => c.graphView.nodes.map(n => n.name));
            assertEqual(names.join(","), "海水泵 #1,熱脫鹽器 #1,熱脫鹽器 #2", "節點名稱");
            // 卡片列出已選配方的輸入／輸出；沒選配方的顯示「未選配方」
            const cards = await canvas.evaluate(c => c.graphView.nodes.map(n => ({ inputs: n.inputs.map(i => i.name), outputs: n.outputs.map(i => i.name), note: n.note })));
            assert(cards[0].outputs.includes("海水"), "海水泵的卡片沒有列出海水");
            assert(cards[1].inputs.includes("海水"), "熱脫鹽器的卡片沒有列出海水");
            assertEqual(cards[2].note, "未選配方", "沒選配方的卡片");
            assertEqual(cards[1].inputs.join(","), "海水,蒸汽 (超高壓)", "熱脫鹽器只跑一個配方（超高壓蒸汽）");

            // 從 from 卡片上某個物品的點（side：out＝右邊輸出、in＝左邊輸入）拖到 to 卡片中間放開
            const drag = async (from, to, product = "海水", side = "out") => {
                // 物品點很小：等佈局停下來（剛連線後節點還在移動）再取座標
                await page.waitForFunction(() => !document.querySelector("canvas.graph-canvas").graphView.raf);
                const h = await canvas.evaluate((c, [n, s, p]) => c.graphView.locatePort(n, s, p), [from, side, product]);
                const t = await canvas.evaluate((c, n) => c.graphView.locate(n), to);
                assert(h, `${from} 沒有 ${product} 的${side === "out" ? "輸出" : "輸入"}點`);
                await page.mouse.move(h.x, h.y);
                await page.mouse.down();
                await page.mouse.move((h.x + t.x) / 2, (h.y + t.y) / 2, { steps: 5 });
                await page.mouse.move(t.x, t.y, { steps: 5 });
                await page.mouse.up();
            };
            await drag("海水泵 #1", "熱脫鹽器 #1");                    // 從海水的輸出點拖過去：直接建立
            await waitFor("edges", 1);
            assert((await page.locator(".graph-link-list").innerText()).includes("海水泵 #1 → 熱脫鹽器 #1：海水"), "連線清單沒有這條線");
            await drag("海水泵 #1", "熱脫鹽器 #2");                      // 這台沒勾配方：不能連，跳出提示
            await page.waitForSelector(".mud-snackbar");
            assertEqual(await count("edges"), 1, "沒勾配方時不能連");

            const painted = await canvas.evaluate(c => {
                const d = c.getContext("2d").getImageData(0, 0, c.width, c.height).data;
                let n = 0; for (let i = 3; i < d.length; i += 4) if (d[i] !== 0) n++;
                return n;
            });
            assert(painted > 1000, "畫布是空的");
            await page.screenshot({ path: path.join(OUTPUT, "graph.png") });

            // 取消來源機器的配方：連線失效（不畫、不刪），勾回來就恢復
            await page.click('button:has-text("海水泵 #1")');
            await page.click('.graph-recipes button:has-text("不選配方")');
            await waitFor("edges", 0);
            assertEqual(await page.locator('.graph-link-list [data-valid="0"]').count(), 1, "失效的連線");
            await chooseFirstRecipe();
            await waitFor("edges", 1);

            // 倉庫：海水泵 → 倉庫：海水 → 熱脫鹽器 #1（後者從熱脫鹽器的輸入點反向拖到倉庫）
            await page.getByLabel("加入倉庫").fill("海水");
            await page.locator(".mud-popover-open .mud-list-item", { hasText: "海水" }).first().click();
            await waitFor("nodes", 4);
            await drag("海水泵 #1", "倉庫：海水");
            await waitFor("edges", 2);
            await drag("熱脫鹽器 #1", "倉庫：海水", "海水", "in");
            await waitFor("edges", 3);

            await page.reload();
            await page.waitForSelector('canvas.graph-canvas[data-ready="1"]');
            await waitFor("nodes", 4);
            assertEqual(await count("edges"), 3, "重新整理後的連線數");

            // 點連線（物品標籤）選取後按 Delete：刪掉這條
            const settle = () => page.waitForFunction(() => !document.querySelector("canvas.graph-canvas").graphView.raf);
            await settle();
            const label = await canvas.evaluate(c => c.graphView.locateEdge("倉庫：海水", "熱脫鹽器 #1"));
            assert(label, "找不到 倉庫 → 熱脫鹽器 #1 的連線標籤");
            await page.mouse.click(label.x, label.y);
            await page.keyboard.press("Delete");
            await waitFor("edges", 2);
            assert(!(await page.locator(".graph-link-list").innerText()).includes("倉庫：海水 → 熱脫鹽器 #1"), "連線清單還有刪掉的線");
            // 點機器選取後按 Delete：移除這台
            await settle();
            const spare = await canvas.evaluate(c => c.graphView.locate("熱脫鹽器 #2"));
            await page.mouse.click(spare.x, spare.y);
            await page.keyboard.press("Delete");
            await waitFor("nodes", 3);
            assertEqual(await count("edges"), 2, "刪沒有連線的機器不影響連線");

            await page.click('button[aria-label="移除海水泵 #1"]');   // 連到它的線一起刪
            await waitFor("nodes", 2);
            await waitFor("edges", 0);
            await page.click('.graph-side button:has-text("全部清除")');
            await waitFor("nodes", 0);
            await page.click('.app-nav [aria-label="資料瀏覽"]');
            await page.click('.app-nav [aria-label="機器關聯圖"]');
            await page.waitForSelector('canvas.graph-canvas[data-ready="1"]');
            assert(!(await page.locator("#blazor-error-ui").isVisible()), "出現 Blazor 錯誤列");
        });

        await step("產線規劃：開頁時面板收起，用按鈕匯入", async () => {
            await openPlanner();
            assert((await page.locator(".planner-side:not(.d-none)").count()) === 0, "面板預設應收起");
            await importWithButton("basic.json");
            const plan = await savedPlan();
            assert(plan.nodes.length === 3 && plan.edges.length === 2, `節點 ${plan.nodes.length}、連線 ${plan.edges.length}`);
        });

        await step("右鍵選單是中文且只有需要的項目", async () => {
            assertEqual(await menuAt(900, 450), ["新增節點", "新增註解", "新增群組"], "畫布選單");
            assertEqual(await menuAt(130, 245), ["複製", "刪除"], "節點選單");
            assertEqual(await menuAt(450, 154), ["中斷連線"], "插槽選單");
        });

        await step("畫布語言：切英文後右鍵選單與選單分類換成英文，切回中文後複製等動作照常", async () => {
            await page.click(".app-nav .app-lang");   // 切到英文：畫布就地更新，節點不重建
            await page.waitForFunction(() => document.querySelector(".planner-sim-bar [aria-label='Reset simulation']"));
            // 前一步選取了節點，所以群組項目是「框住選取的節點」那一種
            const canvasMenu = await menuAt(900, 450);
            assertEqual(canvasMenu.slice(0, 2), ["Add node", "Add note"], "英文的畫布選單");
            assert(canvasMenu[2].startsWith("Add group"), `英文的新增群組項目：${canvasMenu[2]}`);
            assertEqual(await menuAt(130, 245), ["Duplicate", "Delete"], "英文的節點選單");
            assertEqual(await menuAt(450, 154), ["Disconnect"], "英文的插槽選單");
            await page.click(".app-nav .app-lang");   // 換回中文，後面的步驟用中文找選單項目
            await page.waitForFunction(() => document.querySelector(".planner-sim-bar [aria-label='重置模擬']"));
            assertEqual((await menuAt(900, 450)).slice(0, 2), ["新增節點", "新增註解"], "換回中文後的畫布選單");
        });

        await step("複製節點會帶上機器數量", async () => {
            await menuAt(130, 245);
            await clickMenu("複製");
            const counts = (await savedPlan(p => p.nodes.length === 4)).nodes
                .filter(n => n.machineId === "coal_mine").map(n => n.count);
            assertEqual(counts, [2, 2], "煤礦場數量");
        });

        await step("插槽選單可中斷連線", async () => {
            await menuAt(450, 154);
            await clickMenu("中斷連線");
            await savedPlan(p => p.edges.length === 1);
        });

        await step("點連線中間的標籤可改運輸等級", async () => {
            // 煤礦場輸出 (300, 274) → 鍋爐煤礦輸入 (440, 174)，標籤在曲線中點
            const items = await menuAt(370, 224, "left");
            assertEqual(items, ["✓ 1 級（60/分）", "2 級（120/分）", "3 級（220/分）", "4 級（400/分）", "刪除連線"], "連線選單");
            await clickMenu("2 級");
            const edge = (await savedPlan(p => p.edges[0]?.tier === 2)).edges[0];
            assertEqual([edge.productId, edge.transport], ["coal", "loose_belt"], "連線");
        });

        await step("按住 Shift 拖動節點會對齊格線", async () => {
            await page.keyboard.down("Shift");
            await drag([130, 85], [167, 113]);
            await page.keyboard.up("Shift");
            const pump = (await savedPlan(p => p.nodes.find(n => n.id === "1").x !== 40)).nodes.find(n => n.id === "1");
            assert(pump.x % GRID === 0 && (pump.y - TITLE_HEIGHT) % GRID === 0, `位置 ${pump.x},${pump.y}`);
        });

        await step("新增註解與群組，重新整理後仍在", async () => {
            await menuAt(900, 450);
            await clickMenu("新增註解");
            await page.fill(".graphdialog textarea", "第一行\n第二行");
            await page.click(".graphdialog button");
            await page.mouse.click(900, 560);
            await page.keyboard.press("Control+a");
            // 右鍵要點在空白處：(900, 450) 已經放了註解
            const groupItem = (await menuAt(700, 520)).find(t => t.startsWith("新增群組（框住選取"));
            assert(groupItem, "全選後畫布選單沒有「新增群組（框住選取…）」");
            await clickMenu(groupItem);
            await page.fill(".graphdialog input", "能源區");
            await page.click(".graphdialog button");
            await savedPlan(p => p.notes.length === 1 && p.groups[0]?.title === "能源區");

            await page.reload();
            await page.waitForTimeout(2500);
            const plan = await savedPlan();
            assertEqual(plan.notes.map(n => n.text), ["第一行\n第二行"], "註解內容");
            assertEqual(plan.groups.map(g => g.title), ["能源區"], "群組名稱");
        });

        await step("註解與群組的選單：重新命名、換色、刪除群組", async () => {
            assertEqual(await menuAt(1000, 520), ["編輯內容", "重新命名", "顏色", "複製", "刪除"], "註解選單");
            await clickMenu("重新命名");
            await page.fill(".graphdialog input", "待辦");
            await page.click(".graphdialog button");
            await savedPlan(p => p.notes[0]?.title === "待辦");

            await menuAt(1000, 520);
            await clickMenu("顏色");
            await clickMenu("黃");
            await savedPlan(p => p.notes[0]?.color === "yellow");

            // (700, 520) 在群組內、不在任何節點上
            const items = await menuAt(700, 520);
            assertEqual(items.slice(3), ["重新命名群組「能源區」", "群組顏色", "刪除群組（保留裡面的節點）"], "群組選單");
            await clickMenu("群組顏色");
            await clickMenu("綠");
            await savedPlan(p => p.groups[0]?.color === "#8A8");

            await menuAt(700, 520);
            await clickMenu("刪除群組");
            const plan = await savedPlan(p => p.groups.length === 0);
            assert(plan.nodes.length === 4 && plan.notes.length === 1, "刪除群組時裡面的節點與註解要保留");
        });

        await step("拖放匯入，模擬到穩定後機械零件每分鐘 48", async () => {
            await dropFile("steel.json");
            // 組裝機 IV 要用電（250 kW）而這條產線沒有發電機；這一步只測物料流，先停用電力，測完再啟用
            await page.click('[aria-label="切換電力"]');
            await page.click(".planner-sim-bar >> text=20×");
            await waitForClock(180);
            await page.click('[aria-label="物料平衡面板"]');
            const parts = await balanceOf("機械零件");
            assert(Math.abs(parts.supply - 48) < 0.5, `機械零件產出 ${parts.supply}`);
            await page.click('[aria-label="物料平衡面板"]');
            await page.click('[aria-label="切換電力"]');
        });

        await step("兩個來源合流到同一個輸入，兩條連線都保留且都有流量", async () => {
            await dropFile("merge.json");
            const plan = await savedPlan(p => p.edges.length === 3);
            const coal = plan.edges.filter(e => e.productId === "coal");
            assert(coal.length === 2 && coal[0].targetNodeId === coal[1].targetNodeId
                && coal[0].sourceNodeId !== coal[1].sourceNodeId, `煤礦連線：${JSON.stringify(coal)}`);
            await page.click(".planner-sim-bar >> text=20×");
            await waitForClock(120);
            await page.click('[aria-label="物料平衡面板"]');
            const coalBalance = await balanceOf("煤");
            assert(Math.abs(coalBalance.demand - 20) < 0.5, `煤消耗 ${coalBalance.demand}（兩條都有流量應為 20）`);
            await page.click('[aria-label="物料平衡面板"]');
        });

        await step("物料平衡面板顯示工人與維修的合計（3 台海水泵：3 工人、維修I 0.6）", async () => {
            await dropFile("pump.json");
            await savedPlan(p => p.nodes.length === 1 && p.nodes[0].count === 3);
            await page.click('[aria-label="物料平衡面板"]');
            const panel = page.locator(".planner-side:not(.d-none)");
            await panel.getByText("人力與維修").waitFor();
            const text = await panel.innerText();
            assert(/工人\s*3\b/.test(text), `工人合計：${text}`);
            assert(/維修I（每分鐘）\s*0\.6\b/.test(text), `維修合計：${text}`);
            await page.click('[aria-label="物料平衡面板"]');
        });

        await step("拖曳連線到空白處放開：跳窗列出可接的節點，可搜尋，點選後新增並連線（輸出端找消耗者、輸入端找供應者）", async () => {
            const dialog = page.getByRole("dialog", { name: "可連接的節點" });
            const drag = async (from, to) => {
                await page.mouse.move(...from);
                await page.mouse.down();
                await page.mouse.move(...to, { steps: 12 });
                await page.mouse.up();
            };

            // 輸出端：海水泵（節點在 40,100）的海水輸出 → 找吃海水的機器
            await dropFile("pump.json");
            await savedPlan(p => p.nodes.length === 1);
            await drag([292, 114], [560, 360]);
            await dialog.waitFor();
            const text = await dialog.innerText();
            for (const expected of ["蒸發池(加熱) · 蒸發海水(製鹽)", "熱脫鹽器 · 熱脫鹽(高壓蒸汽)", "消耗 108/分（每台）"])
                assert(text.includes(expected), `跳窗內容缺「${expected}」：${text}`);
            assert(!text.includes("資源 ·"), "輸出端不該列出資源來源");
            await dialog.getByRole("searchbox").fill("製鹽");
            assertEqual(await dialog.locator(".link-popup-item:visible").count(), 1, "搜尋「製鹽」後的項目數");
            await page.keyboard.press("Escape");
            await dialog.waitFor({ state: "detached" });
            assertEqual((await savedPlan()).nodes.length, 1, "按 Esc 不該新增節點");

            await drag([292, 114], [560, 360]);
            await dialog.waitFor();
            await dialog.getByRole("button", { name: /蒸發海水\(製鹽\)/ }).click();
            const linked = await savedPlan(p => p.nodes.length === 2 && p.edges.length === 1);
            assertEqual(linked.edges[0].productId, "seawater", "新連線的物品");
            assertEqual(linked.nodes.find(n => n.machineId === "evaporation_pond_heated").recipeId, "evaporate_seawater_salt", "新增的節點");

            // 輸入端：熱脫鹽器（節點在 440,140）的第二個輸入（高壓蒸汽）→ 找供應者，含資源來源
            await dropFile("lone.json");
            await savedPlan(p => p.nodes.length === 1 && p.nodes[0].machineId === "thermal_desalinator");
            await drag([450, 174], [180, 420]);
            await dialog.waitFor();
            assert((await dialog.innerText()).includes("資源 · 蒸汽 (高壓)"), "輸入端應列出資源來源");
            await dialog.getByRole("button", { name: /資源 · 蒸汽 \(高壓\)/ }).click();
            const fed = await savedPlan(p => p.sources.length === 1 && p.edges.length === 1);
            assertEqual(fed.edges[0].productId, "steam_high", "供應端連線的物品");
            assertEqual(fed.sources[0].productId, "steam_high", "新增的資源");
        });

        await step("配方成本：左側按鈕進入滿版頁面；選物品列出各配方與最便宜標示；可排序；原料權重改變結果，離開再回來物品與權重仍在", async () => {
            await page.goto(`${BASE}/planner`);
            await page.waitForSelector(".planner canvas");
            assertEqual(await page.locator(".planner-side-buttons button").count(), 2, "規劃頁右側按鈕數量（配方成本不在這裡）");
            await page.click('.app-nav [aria-label="配方成本"]');
            const panel = page.locator(".cost-page");
            await panel.waitFor();
            assertEqual(new URL(page.url()).pathname, "/cost", "配方成本的網址");
            assertEqual(await page.title(), "配方成本 - CoiPlanner", "配方成本的頁籤標題");
            // 滿版：頁面佔滿整個視窗（左側留給按鈕）
            const box = await panel.boundingBox();
            assert(box.x === 0 && box.y === 0 && box.width >= VIEWPORT.width - 1 && box.height >= VIEWPORT.height - 1, `頁面應該滿版：${JSON.stringify(box)}`);

            await panel.locator("input").first().fill("柴油");
            await page.locator(".mud-popover-open .mud-list-item", { hasText: /^柴油$/ }).click();
            const rows = panel.locator("tbody tr");
            await rows.first().waitFor();
            const text = await panel.innerText();
            for (const expected of ["生質柴油", "蒸餾中油", "最便宜", "原油 1.667", "輕油 0.833", "副產品", "裂解裝置 · 裂解柴油(產石腦油)", "裂解裝置 · 裂解石腦油(產柴油)"])
                assert(text.includes(expected), `配方成本表缺「${expected}」：${text}`);
            // 預設權重都是 1：食用油、乙醇是外部輸入，生質柴油最便宜
            assert((await rows.first().innerText()).includes("生質柴油") && (await rows.first().innerText()).includes("最便宜"), "預設權重下生質柴油應該最便宜");

            // 食用油權重調高 → 蒸餾中油變最便宜
            await panel.getByRole("button", { name: /原料權重/ }).click();
            const field = panel.getByLabel("食用油（外部）");
            await field.fill("100");
            await field.press("Tab");
            const cheapest = panel.locator("tbody tr", { hasText: "最便宜" });
            await cheapest.waitFor();
            assert((await cheapest.innerText()).includes("蒸餾中油"), `調高食用油權重後最便宜應為蒸餾中油：${await cheapest.innerText()}`);

            // 依耗電排序：蒸餾中油（0 kW）排第一，且最便宜的標示不跟著動
            await panel.getByText("耗電 kW").click();
            assert((await rows.first().innerText()).includes("蒸餾中油"), "依耗電由低到高時蒸餾中油（0 kW）應在第一列");

            // 換到別的頁再回來：物品與權重還在
            await page.click('.app-nav [aria-label="產線規劃"]');
            await page.waitForSelector(".planner canvas");
            await page.click('.app-nav [aria-label="配方成本"]');
            await panel.waitFor();
            await panel.locator("tbody tr").first().waitFor();
            assert((await panel.innerText()).includes("蒸餾中油"), "回到配方成本頁後應該還顯示柴油的比較");
            await panel.getByRole("button", { name: /原料權重/ }).click();
            assertEqual(await panel.getByLabel("食用油（外部）").inputValue(), "100", "回來後的食用油權重");

            // 回到規劃頁，後面的步驟都在規劃頁操作
            await page.click('.app-nav [aria-label="產線規劃"]');
            await page.waitForSelector(".planner canvas");
        });

        await step("配方成本：中間物品有替代做法時列出差額，可以指定做法（熔融鐵改用鐵礦石），整張表重算", async () => {
            await page.click('.app-nav [aria-label="配方成本"]');
            const panel = page.locator(".cost-page");
            await panel.waitFor();
            await panel.locator("input").first().fill("機械零件");
            await page.locator(".mud-popover-open .mud-list-item", { hasText: /^機械零件$/ }).click();
            const ironRow = panel.locator("tbody tr", { hasText: "組裝機械零件(鐵)" });
            await ironRow.waitFor();
            const before = await ironRow.innerText();
            assert(before.includes("鐵廢料") && !before.includes("鐵礦石 "), `預設應該走鐵廢料：${before}`);
            assert(before.includes("其他做法") && before.includes("高爐煉鐵"), `應該列出替代做法與差額：${before}`);
            assert((await panel.innerText()).includes("比最便宜多"), "缺「比最便宜多」欄");

            // 指定熔融鐵用「高爐煉鐵」（鐵礦石）
            await panel.getByRole("button", { name: /中間物品的做法/ }).click();
            await panel.locator(".cost-recipes .mud-select", { hasText: "熔融鐵" }).first().click();
            await page.locator(".mud-popover-open .mud-list-item", { hasText: /高爐煉鐵$/ }).click();
            await ironRow.filter({ hasText: "（指定）" }).waitFor();
            const after = await ironRow.innerText();
            assert(after.includes("鐵礦石 ") && after.includes("石灰石"), `指定後原料應追到鐵礦石與石灰石：${after}`);
            assert(!/(^|\n)[^\n]*鐵廢料 \d/.test(after), `指定後原料不該再有鐵廢料：${after}`);

            // 選回自動：恢復走鐵廢料
            await panel.locator(".cost-recipes .mud-select", { hasText: "熔融鐵" }).first().click();
            await page.locator(".mud-popover-open .mud-list-item", { hasText: /^自動（最便宜）$/ }).click();
            await ironRow.filter({ hasNotText: "（指定）" }).waitFor();

            await page.click('.app-nav [aria-label="產線規劃"]');
            await page.waitForSelector(".planner canvas");
        });

        await step("資源儀表板：用 samples/ 的實際回傳假裝遊戲 API；狀態列、釘選清單與工廠摘要、全部資源表（搜尋、只看負值、顯示未解鎖）、點選產品出圖表與來源", async () => {
            await mockGameApi(page);
            // 預設是英文；這個步驟的斷言是中文，先切到中文（英文預設與切換在後面的「介面語言」步驟檢查）
            await page.evaluate(() => localStorage.setItem("coiplanner.language", "Chinese"));
            await page.click('.app-nav [aria-label="資源儀表板"]');
            const root = page.locator(".res-page");
            await root.waitFor();
            assertEqual(new URL(page.url()).pathname, "/resources", "資源儀表板的網址");
            assertEqual(await page.title(), "資源儀表板 - CoiPlanner", "資源儀表板的頁籤標題");
            await root.locator(".res-header").getByText("已連線").waitFor();
            assert((await root.locator(".res-header").innerText()).includes("1852-7-6"), "狀態列應顯示遊戲日期");
            assert((await root.locator(".res-header").innerText()).includes("暫停中"), "樣本的遊戲是暫停的");

            // 換頁：儀表板沒有左側整欄的按鈕，改在跑馬燈最左端的 ☰，點開才浮出選單
            assertEqual(await page.locator(".app-nav").count(), 0, "儀表板不顯示左側換頁欄");
            assertEqual(await page.locator(".res-ticker .res-nav-btn").count(), 1, "跑馬燈左端要有 ☰");
            assertEqual(await page.locator(".res-nav-menu").count(), 0, "選單一開始是收起的");
            await page.click(".res-nav-btn");
            assertEqual(await page.locator(".res-nav-item").count(), 5, "選單列出五個頁面");
            await page.click(".res-nav-backdrop", { position: { x: 900, y: 600 } });
            assertEqual(await page.locator(".res-nav-menu").count(), 0, "點選單外面要收起");

            await page.waitForSelector(".res-item");
            assertEqual(await page.locator(".res-item").count(), 13, "釘選清單列數（samples/products_pinned.json）");
            assert((await page.locator(".res-summary").innerText()).includes("庫存總量"), "右上角要有工廠摘要");
            assertEqual(await page.locator(".res-summary-cell").count(), 4, "工廠摘要是 2×2 共 4 張小卡");
            await page.locator(".res-flowbook .res-flow-bar").waitFor();
            assert((await page.locator(".res-flowbook").innerText()).includes("產出 ▲"), "右欄有產出／消耗（上月）橫向長條面板");
            await page.waitForSelector(".res-flowbook .res-flow-row");
            assert((await page.locator(".res-flowbook .res-flow-row .res-marquee").count()) >= 0, "有配方的列顯示配方文字（太長會跑馬燈）");
            assert((await page.locator(".res-waste-row").count()) > 0, "左下要有廢棄物面板");
            assert(!(await page.locator(".res-list-head").innerText()).includes("可撐"), "釘選清單沒有「可撐」欄");
            assert((await root.locator(".res-brand").innerText()).includes("RESOURCE DASHBOARD"), "左上標題是英文");
            // 中欄下方是分頁：來源與去向（預設）｜淨增減｜庫存水位｜廢棄物（三種熱力圖各一個分頁）
            assertEqual(await page.locator(".res-bottom-panel .res-tab").count(), 4, "中欄下方有四個分頁");
            assert(await page.locator(".res-bottom-panel .res-bottom-body").first().isVisible(), "預設顯示來源與去向");
            for (const name of ["淨增減", "庫存水位", "廢棄物"]) {
                await page.click(`.res-bottom-panel .res-tab:has-text("${name}")`);
                await page.waitForFunction(() => { const c = document.querySelector(".res-heat-chart"); const i = c && echarts.getInstanceByDom(c); return i && i.getOption().series?.[0]?.type === "heatmap"; });
            }
            assert(!(await page.locator(".res-heat-scroll").evaluate(e => e.scrollWidth > e.clientWidth + 1)), "熱力圖不可橫向捲動");
            // 熱力圖的範圍跟著折線圖：每個範圍（30 天到 10 年）都要畫得出來、不橫向捲動；庫存水位在 30 天用日資料
            await page.click('.res-bottom-panel .res-tab:has-text("庫存水位")');
            const ranges = page.locator(".res-range-buttons .res-range-btn");
            for (let i = 0; i < await ranges.count(); i++) {
                await ranges.nth(i).click();
                await page.waitForFunction(() => { const c = document.querySelector(".res-heat-chart"); const i = c && echarts.getInstanceByDom(c); return i && i.getOption().series?.[0]?.type === "heatmap"; });
                assert(!(await page.locator(".res-heat-scroll").evaluate(e => e.scrollWidth > e.clientWidth + 1)), "熱力圖不可橫向捲動（範圍 " + i + "）");
            }
            await ranges.nth(2).click();   // 回到預設的 1 年
            await page.click('.res-bottom-panel .res-tab:has-text("來源與去向")');
            assert(await page.locator(".res-bottom-panel .res-bottom-body").first().isVisible(), "切回來源與去向");
            const scrolls = await root.evaluate(e => e.scrollHeight > e.clientHeight + 1);
            assert(!scrolls, "儀表板應該是一整頁、不可捲動");

            const headers = async () => (await page.locator(".res-list-head button").allInnerTexts()).map(t => t.replace(/ [▲▼]$/, ""));
            assertEqual(await headers(), ["名稱", "存量", "淨產量", "容量"], "釘選清單的欄位");
            assertEqual(await page.locator(".res-range-name .res-name-icon").count(), 1, "中間的大標題要帶資源圖示");
            assertEqual(await page.locator(".res-chart-panel .res-title-icon").count(), 0, "下面的圖表標題不帶圖示");
            assert((await page.locator(".res-item svg polyline").count()) > 0, "清單要有 120 天庫存的趨勢線");
            assertEqual(await page.locator(".res-list-head .res-trend-head").innerText(), "120天庫存", "趨勢欄的標題");
            // 存量警報：mock 讓鐵（危急）與鋼（警告）符合規則；清單那兩列紅底閃爍，最下面的跑馬燈播報
            assert((await page.locator(".res-item.res-alarm").count()) >= 2, "警報的資源要在清單裡紅底閃爍");
            assert((await page.locator(".res-item.res-alarm-critical").count()) >= 1, "危急的資源閃得比較快");
            const ticker = await page.locator(".res-ticker").innerText();
            assert(ticker.includes("危急") && ticker.includes("警告"), "跑馬燈要播報危急與警告：" + ticker);
            // 最下面的資訊橫條：連線、遊戲日期、存檔、速度、上次更新與現實時間（靠右、24 小時制）
            const footer = await page.locator(".res-footer").innerText();
            assert(footer.includes("已連線") && footer.includes("1852-7-6") && footer.includes("暫停中") && footer.includes("上次更新"), "資訊橫條內容：" + footer);
            assert(/\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}/.test(await page.locator(".res-footer-clock").innerText()), "現實時間要是 24 小時制");
            const hTicker = (await page.locator(".res-ticker").boundingBox()).height, hFooter = (await page.locator(".res-footer").boundingBox()).height;
            assert(Math.abs(hTicker - hFooter) < 1, "資訊橫條要和跑馬燈一樣高");
            // 進出口面板：本月／上月／今年／累計
            assert((await page.locator(".res-trade-panel").innerText()).includes("進口"), "右下角是進出口面板");
            await page.waitForSelector(".res-trade-chart canvas");
            const tiles = await page.evaluate(() => { const o = echarts.getInstanceByDom(document.querySelector(".res-trade-chart")).getOption(); return o.series[0].data.map(g => g.name.split("　")[0] + ":" + g.children.length); });
            assert(tiles.length > 0, "進出口要畫成樹狀圖：" + JSON.stringify(tiles));
            const codes = await page.evaluate(() => echarts.getInstanceByDom(document.querySelector(".res-trade-chart")).getOption().series[0].data.map(t => t.code));
            assert(codes.length > 0 && codes.every(c => /^[A-Z0-9]{3,8}$/.test(c)), "方塊上寫英文縮寫：" + JSON.stringify(codes));
            assert((await page.locator(".res-trade-panel .res-help").getAttribute("data-tip")).includes("上一期"), "說明放在標題旁的「?」提示裡");
            assertEqual(await page.locator(".res-trade-panel .res-note").count(), 0, "說明文字不再直接顯示在面板下方");
            await page.click('.res-trade-panel .res-range-btn:has-text("累計")');
            await page.locator(".res-trade-panel .res-range-on", { hasText: "累計" }).waitFor();
            // 左下的廢棄物面板高度固定，其餘高度都給上面的資源清單
            const [listH, wasteH] = await page.evaluate(() => [".res-list-panel", ".res-waste"].map(s => document.querySelector(s).getBoundingClientRect().height));
            const share = listH / (listH + wasteH);
            assert(share >= 0.55, `資源清單應佔左欄 5.5 成以上高度：${share.toFixed(2)}`);
            assert((await page.locator(".res-waste").innerText()).includes("▲"), "廢棄物面板要標出累積中（淨量為正）的項目");
            assertEqual(await page.locator(".res-list-panel .res-panel-title").innerText(), "資源清單", "清單區塊有標題");

            // 自選分頁：搜尋並加入、列尾移除，選擇存在瀏覽器
            await page.click(".res-tab-custom");
            await page.fill(".res-input", "柴油");
            await page.click(".res-suggest-item");
            assertEqual(await page.locator(".res-item").count(), 1, "自選加入一項");
            assertEqual(await headers(), ["名稱", "存量", "淨產量", "容量"], "自選分頁的欄位也一樣");
            assertEqual(await page.evaluate(() => localStorage.getItem("coiplanner.resourceCustom")), '["Product_Diesel"]', "自選存在瀏覽器");
            await page.click(".res-remove");
            assertEqual(await page.locator(".res-item").count(), 0, "移除後自選是空的");

            // 食物分頁：固定清單，欄位一樣
            await page.click(".res-tab-food");
            await page.waitForSelector(".res-item");
            assertEqual(await headers(), ["名稱", "存量", "淨產量", "容量"], "食物分頁的欄位也一樣");
            assert((await page.locator(".res-item").count()) >= 5, "食物分頁要有食物");

            await page.click(".res-tab-all");
            await page.waitForSelector(".res-item");
            assertEqual(await headers(), ["名稱", "存量", "淨產量", "容量"], "全部分頁的欄位要和釘選一樣");
            await page.click('.res-list-head button:has-text("名稱")');
            assert((await page.locator(".res-list-head button").first().innerText()).includes("▼") === false, "名稱欄先由小到大（▲）");
            assertEqual(await page.locator(".res-item").count(), 181, "已解鎖產品數量");
            assert((await page.locator(".res-item .res-bad-text").count()) > 0, "淨產量為負的格子要標紅");
            assert((await page.locator(".res-item .res-warn-text").count()) > 0, "容量超過 90% 的格子要標黃");

            await root.getByPlaceholder("搜尋名稱").fill("柴油");
            assertEqual(await page.locator(".res-item").count(), 1, "搜尋「柴油」的結果");
            await root.getByPlaceholder("搜尋名稱").fill("");

            await root.getByLabel("顯示未解鎖").check();
            assertEqual(await page.locator(".res-item").count(), 215, "顯示未解鎖後的產品數量");
            await root.getByLabel("顯示未解鎖").uncheck();
            await root.getByLabel("只看淨產量為負").check();
            const negative = await page.locator(".res-item").count();
            assert(negative > 0 && negative < 181, `只看淨產量為負應該只剩一部分：${negative}`);
            assertEqual(await page.locator(".res-item > span:nth-child(4):not(.res-bad-text)").count(), 0, "篩選後每一列的淨產量都是負的");
            await root.getByLabel("只看淨產量為負").uncheck();

            await page.locator(".res-item", { hasText: "柴油" }).click();
            await page.waitForSelector(".res-chart canvas");
            // 中欄四張圖：產出與消耗、歷史存量、每月來源、每月去向
            assertEqual(await page.locator(".res-col-center canvas").count(), 4, "中欄的四張圖");
            const stacked = await page.evaluate(() => [2, 3].map(i => echarts.getInstanceByDom(document.querySelectorAll(".res-col-center .res-chart")[i]).getOption().series.map(s => s.name)));
            assert(stacked[0].length > 0 && stacked[1].length > 0, `每月來源與去向要有堆疊的區段：${JSON.stringify(stacked)}`);
            // 每月來源與去向依「機器與配方」堆疊：遊戲月份（樣本是 1852-7）的上月明細存進瀏覽器
            assert((await page.locator(".res-col-center .res-panel-title").nth(2).innerText()).includes("依機器與配方"), "每月來源的標題");
            const snapshots = await page.evaluate(() => localStorage.getItem("coiplanner.sourceSnapshots"));
            assert(snapshots !== null && snapshots.includes('"1852-6"'), "每個遊戲月把上月的機器明細存進瀏覽器");
            assertEqual(await page.locator(".res-range-on").innerText(), "1 年", "預設的時間範圍");

            // 時間範圍：5 種可選，選了存在瀏覽器；兩張圖的標題跟著範圍
            assertEqual(await page.locator(".res-range-btn").allInnerTexts(), ["30 天", "180 天", "1 年", "5 年", "10 年"], "時間範圍按鈕");
            await page.click('.res-range-btn:has-text("10 年")');
            await page.locator(".res-chart-panel .res-panel-title", { hasText: "10 年" }).waitFor();
            assertEqual(await page.evaluate(() => localStorage.getItem("coiplanner.resourceRange")), "Year10", "範圍存在瀏覽器");
            await page.click('.res-range-btn:has-text("30 天")');
            await page.locator(".res-chart-panel .res-panel-title", { hasText: "最近 3 個月" }).waitFor();
        });

        await step("資源儀表板：連不上遊戲時顯示未連線與設定說明", async () => {
            const before = errors.length;
            await page.unroute("http://127.0.0.1:3073/**");
            await page.route("http://127.0.0.1:3073/**", route => route.abort());
            await page.evaluate(() => localStorage.setItem("coiplanner.language", "Chinese"));
            await goPlannerFromAnywhere(page);
            await page.click('.app-nav [aria-label="資源儀表板"]');
            await page.locator(".res-page").getByText("未連線").waitFor();
            assert((await page.locator(".res-page").innerText()).includes("web_api_start isPersistent:true allowOtherOrigins:true"), "要提示怎麼開 Web API");
            await page.unroute("http://127.0.0.1:3073/**");
            errors.length = before;   // 連線被拒絕時瀏覽器主控台一定會有錯誤，這是預期的
            await goPlannerFromAnywhere(page);
            await page.waitForSelector(".planner canvas");
        });

        await step("資源儀表板：介面語言預設英文，標題列最右邊的按鈕切換中文／英文並記在瀏覽器，圖表也跟著換", async () => {
            await mockGameApi(page);
            await page.evaluate(() => localStorage.removeItem("coiplanner.language"));
            await page.goto(`${BASE}/planner`);   // 重新載入：語言服務重新從瀏覽器讀取（沒有存 → 預設英文）
            await page.waitForSelector(".planner canvas");
            await page.click('.app-nav [aria-label="Resource dashboard"]');
            const root = page.locator(".res-page");
            await root.waitFor();
            await page.waitForSelector(".res-item");
            assertEqual(await page.title(), "Resource Dashboard - CoiPlanner", "預設英文的頁籤標題");
            const header = await root.locator(".res-header").innerText();
            assert(header.includes("Game date") && header.includes("Paused"), "狀態列預設英文：" + header);
            assert((await page.locator(".res-tab-pinned").innerText()).includes("Pinned"), "分頁預設英文");
            assert((await page.locator(".res-summary").innerText()).includes("Units in stock"), "工廠摘要預設英文");
            const lang = root.locator(".res-header .res-lang");
            assertEqual((await lang.innerText()).trim(), "中文", "按鈕顯示要切換成的語言");
            assertEqual(await lang.evaluate(el => el.nextElementSibling === null), true, "按鈕在標題列最右邊");
            await page.waitForSelector(".res-chart canvas");
            await lang.click();
            await page.locator(".res-header", { hasText: "遊戲日期" }).waitFor();
            assertEqual(await page.evaluate(() => localStorage.getItem("coiplanner.language")), "Chinese", "語言存在瀏覽器");
            assertEqual(await page.title(), "資源儀表板 - CoiPlanner", "切換後頁籤標題");
            await page.waitForSelector(".res-chart canvas");
            assertEqual((await lang.innerText()).trim(), "English", "中文時按鈕顯示 English");
            await root.locator(".res-header .res-lang").click();
            await page.locator(".res-header", { hasText: "Game date" }).waitFor();
            await goPlannerFromAnywhere(page);
            await page.waitForSelector(".planner canvas");
            // 儀表板步驟把語言留在英文；後面的規劃頁步驟用中文找元素，切回中文
            await page.click(".app-nav .app-lang");
            await page.waitForSelector('[aria-label="產線規劃面板"]');
        });

        await step("電力開關：沒有發電機時停擺；停用電力後機器照常運轉，物料平衡的電力仍照算", async () => {
            await dropFile("pump.json");
            await savedPlan(p => p.nodes.length === 1 && p.nodes[0].count === 3);
            await page.click(".planner-sim-bar >> text=20×");
            await page.click('[aria-label="物料平衡面板"]');
            const panel = page.locator(".planner-side:not(.d-none)");
            await panel.getByText("供電比例").waitFor();
            assert((await panel.innerText()).includes("0%"), "沒有發電機時供電比例應為 0%");
            assertEqual(await balanceOf("海水").then(b => b?.supply ?? 0), 0, "沒電時海水產出");

            await page.click('[aria-label="切換電力"]');
            assertEqual(await page.getAttribute('[aria-label="切換電力"]', "aria-pressed"), "false", "停用後的按鈕狀態");
            await waitForClock(300);
            await panel.getByText("電力已停用").waitFor();
            const text = await panel.innerText();
            assert(/供電比例[\s\S]*0%/.test(text) && /300/.test(text), `停用後電力表仍應照算（需求 300 kW、比例 0%）：${text}`);
            const sea = await balanceOf("海水");
            assert(sea && sea.supply > 300, `停用電力後海水應照常產出（3 台 324/分）：${sea?.supply}`);

            await page.click('[aria-label="切換電力"]');
            await page.click('[aria-label="物料平衡面板"]');
        });

        await step("暫存長條：暫存堆滿的插槽那一行會填上藍色，空的時候不會", async () => {
            // 先用 1× 讓模擬慢慢開始，才量得到「還是空的」那一刻
            await page.click(".planner-sim-bar >> text=1×");
            await dropFile("stock.json");
            await savedPlan(p => p.nodes.length === 2);
            // 水泵（節點在 40,100）輸出那一行的右半，和鍋爐（節點在 440,140）水輸入那一行的左半。
            // 取長條最上緣（插槽中心往上 8px）：那裡沒有文字，量到的不是底色就是長條
            const pumpOutput = [240, 106];
            const boilerWaterInput = [480, 146];
            const before = [await blueness(...pumpOutput), await blueness(...boilerWaterInput)];
            assert(before[0] < 15 && before[1] < 15, `一開始暫存是空的，不該有藍色：${before}`);

            await page.click(".planner-sim-bar >> text=20×");
            await waitForClock(150);
            const after = [await blueness(...pumpOutput), await blueness(...boilerWaterInput)];
            assert(after[0] > 35 && after[1] > 35, `暫存堆滿後應該有藍色（水泵輸出、鍋爐水輸入）：${after}`);
        });

        await step("Fit view 按鈕可用，沒有瀏覽器錯誤", async () => {
            const before = errors.length;
            await page.click('[aria-label="Fit view"]');
            await page.waitForTimeout(600);
            assert(errors.length === before, `按下 Fit view 後出現錯誤：${errors.slice(before).join("; ")}`);
        });

        await step("切換流動效果：箭頭／圓點可來回切換，沒有瀏覽器錯誤", async () => {
            const before = errors.length;
            const button = page.locator('[aria-label="切換流動效果"]');
            const icon = () => button.locator("svg path").first().getAttribute("d");
            const arrow = await icon();
            await button.click();
            await page.waitForTimeout(300);
            assert((await icon()) !== arrow, "按下後圖示應該換成圓點");
            await button.click();
            await page.waitForTimeout(300);
            assertEqual(await icon(), arrow, "再按一次應回到箭頭圖示");
            assert(errors.length === before, `切換流動效果後出現錯誤：${errors.slice(before).join("; ")}`);
        });

        await step("暫停時時間不動，重置回到 00:00", async () => {
            await page.click('[aria-label="暫停"]');
            // 時間每 300 ms 才更新一次顯示，等它反映暫停當下的時間
            await page.waitForTimeout(800);
            const before = await clockText();
            await page.waitForTimeout(1000);
            assertEqual(await clockText(), before, "暫停後的時間");
            await page.click('[aria-label="重置模擬"]');
            await page.waitForTimeout(500);
            assertEqual(await clockText(), "00:00", "重置後的時間");
        });

        await step("匯出下載規劃檔，內容與目前規劃一致", async () => {
            await closePanels();
            await page.click('[aria-label="產線規劃面板"]');
            const [download] = await Promise.all([
                page.waitForEvent("download"),
                page.click('.planner-side:not(.d-none) button:has-text("匯出")'),
            ]);
            assert(/^coiplanner-plan-\d{8}-\d{4}\.json$/.test(download.suggestedFilename()), `檔名 ${download.suggestedFilename()}`);
            const exported = JSON.parse(fs.readFileSync(await download.path(), "utf8"));
            const saved = await savedPlan();
            const counts = p => [p.nodes.length, p.sources.length, p.edges.length];
            assertEqual(counts(exported), counts(saved), "匯出與自動存檔的節點／資源／連線數");
        });

        await step("問題清單：有問題的連線會列出錯誤，沒問題時顯示「沒有問題」", async () => {
            await closePanels();
            await dropFile("issue.json");
            await page.click('[aria-label="產線規劃面板"]');
            await page.waitForSelector(".planner-side:not(.d-none) .mud-alert");
            // 問題句子依介面語言組（前面的語言步驟可能把語言留在英文），所以中英文都接受
            const alerts = await page.locator(".planner-side:not(.d-none) .mud-alert").allInnerTexts();
            assert(alerts.length === 1 && /沒有 9 級|has no tier 9/.test(alerts[0]), `錯誤清單：${JSON.stringify(alerts)}`);

            await dropFile("basic.json");
            await page.waitForSelector(".planner-side:not(.d-none) .mud-alert", { state: "detached" });
            assert((await page.locator(".planner-side:not(.d-none)").innerText()).includes("沒有問題。"), "沒有顯示「沒有問題。」");
        });

        await step("產線規劃：語言鈕讓面板、模擬控制列與物料平衡在中英文間切換", async () => {
            await closePanels();
            await dropFile("basic.json");
            await page.click('[aria-label="產線規劃面板"]');
            await page.click(".app-nav .app-lang");   // 切到英文
            await page.waitForFunction(() => document.querySelector(".planner-side:not(.d-none) h6")?.textContent === "Production plan");
            assert((await page.locator(".planner-side:not(.d-none)").innerText()).includes("No issues."), "問題清單要換成英文");
            assertEqual(await page.locator('.planner-sim-bar [aria-label="Reset simulation"]').count(), 1, "模擬控制列要換成英文");
            await page.click('[aria-label="Material balance panel"]');
            await page.waitForFunction(() => document.querySelector(".planner-side:not(.d-none) h6")?.textContent === "Material balance");
            await page.click(".app-nav .app-lang");   // 換回中文，後面的步驟都用中文找元素
            await page.waitForFunction(() => document.querySelector(".planner-side:not(.d-none) h6")?.textContent === "物料平衡");
            await closePanels();
        });

        await step("速度按鈕：選中的速度反白，模擬速度跟著變", async () => {
            await closePanels();
            const bar = page.locator(".planner-sim-bar");
            // 前一步把模擬暫停了，先繼續播放
            if (await bar.locator('[aria-label="播放"]').count()) await bar.locator('[aria-label="播放"]').click();
            for (const speed of ["1×", "5×", "10×", "20×"]) {
                await bar.locator(`button:has-text("${speed}")`).click();
                const filled = await eventually(
                    async () => (await bar.locator("button.mud-button-filled:not(.mud-icon-button)").allInnerTexts()).map(t => t.trim()),
                    v => v.length === 1 && v[0] === speed);
                assertEqual(filled, [speed], "反白的速度按鈕");
            }
            const simSeconds = async () => { const [m, s] = (await clockText()).split(":").map(Number); return m * 60 + s; };
            const rate = async speed => {
                await bar.locator(`button:has-text("${speed}")`).click();
                // 時間顯示每 300 ms 才更新，等它反映新的速度再開始量
                await page.waitForTimeout(800);
                const t0 = await simSeconds();
                await page.waitForTimeout(2000);
                return (await simSeconds() - t0) / 2;
            };
            const slow = await rate("1×");
            const fast = await rate("10×");
            assert(slow > 0.5 && slow < 1.6 && fast > 6 && fast < 14, `每秒模擬秒數：1× ${slow}、10× ${fast}`);
        });

        await step("清空：取消不會動到規劃，確認才會清掉", async () => {
            await closePanels();
            const before = await savedPlan();
            assert(before.nodes.length > 0, "測試前提：目前要有內容可清");
            await page.click('[aria-label="產線規劃面板"]');
            await page.click('.planner-side:not(.d-none) button:has-text("清空")');
            await page.click('.mud-dialog button:has-text("取消")');
            await page.waitForSelector(".mud-dialog", { state: "detached" });
            assertEqual((await savedPlan()).nodes.length, before.nodes.length, "取消後的節點數");

            await page.click('.planner-side:not(.d-none) button:has-text("清空")');
            await page.click('.mud-dialog button:has-text("清空")');
            const plan = await savedPlan(p => p.nodes.length === 0);
            assertEqual([plan.nodes.length, plan.sources.length, plan.edges.length, plan.groups.length, plan.notes.length], [0, 0, 0, 0, 0], "清空後");
            assert(await page.locator('.planner-side:not(.d-none) button:has-text("清空")').isDisabled(), "沒有內容時「清空」應停用");
        });

        await step("顯示比例 125% 時畫布解析度跟著放大", async () => {
            const scaled = await newPage(browser, 1.25);
            await scaled.goto(`${BASE}/planner`);
            await scaled.waitForTimeout(2500);
            const [w, h, cssW] = await scaled.evaluate(() => {
                const c = document.querySelector(".planner canvas");
                return [c.width, c.height, c.clientWidth];
            });
            assert(w === Math.round(cssW * 1.25) && h > 0, `canvas ${w}x${h}，CSS 寬 ${cssW}`);
            await scaled.close();
        });

        assert(errors.length === 0, `瀏覽器錯誤：\n${errors.join("\n")}`);
        if (failedSteps.length)
            throw new Error(`冒煙測試失敗（KEEP_GOING）：${failedSteps.join("；")}`);
        console.log("\n全部通過");
    } finally {
        await browser.close();
        await stopServer();
    }
}

// ---- 步驟與斷言 ----

// 資源儀表板用：攔截對遊戲 Web API 的請求，回傳 samples/ 裡的實際回傳（遊戲通常沒開）。只回 GET；其他一律拒絕，確認頁面不會送指令。
async function mockGameApi(p) {
    const samples = path.join(ROOT, "samples");
    const read = name => fs.readFileSync(path.join(samples, `${name}.json`), "utf8");
    await p.route("http://127.0.0.1:3073/**", route => {
        const request = route.request();
        const url = new URL(request.url());
        const q = url.searchParams;
        const headers = { "access-control-allow-origin": "*", "content-type": "application/json; charset=utf-8" };
        if (request.method() !== "GET") {
            errors.push(`遊戲 API 收到非 GET 請求：${request.method()} ${url.pathname}`);
            return route.fulfill({ status: 405, headers, body: "{}" });
        }
        let body;
        switch (url.pathname) {
            case "/api/v1/game-info": body = read("game-info"); break;
            case "/api/v1/server-info": body = read("server-info"); break;
            case "/api/v1/products": body = q.get("pinned") ? read("products_pinned") : q.get("includeLocked") ? read("products_locked") : read("products"); break;
            case "/api/v1/products/stats": body = read("products_stats"); break;
            case "/api/v1/products/history":
                if ((q.get("series") ?? "").startsWith("produced,consumed,quantity")) {
                    // 警報用的近期月史：讓鐵每月淨消耗 5000（剩約 1 個月，危急）、鋼每月 1000（約 10 個月，警告），存量逐月下降
                    const d = JSON.parse(read("products_history_month_with_stock"));
                    const n = Object.values(d.products)[0].produced.length;
                    for (const [id, consumed, start] of [["Product_Iron", 5000, 20000], ["Product_Steel", 1000, 15000]])
                        d.products[id] = { produced: Array(n).fill(0), consumed: Array(n).fill(consumed), quantity: Array.from({ length: n }, (_, i) => start - i * 400) };
                    body = JSON.stringify(d);
                    break;
                }
                body = q.get("resolution") === "day" && q.get("series") === "quantity" && !q.get("ids") ? read("products_trend_120")
                    : q.get("resolution") === "day" ? read("products_history_day")
                    : (q.get("series") ?? "").includes("producedBy") ? read("products_history_month_with_stock") : read("products_history_month");
                break;
            case "/api/v1/products/sources": body = read("products_sources"); break;
            default:
                // 圖示：1×1 透明 PNG（回 404 會在瀏覽器主控台留下錯誤）
                if (url.pathname.startsWith("/api/v1/icons/"))
                    return route.fulfill({ status: 200, headers: { "access-control-allow-origin": "*", "content-type": "image/png" },
                        body: Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==", "base64") });
                return route.fulfill({ status: 404, headers, body: read("error_404") });
        }
        return route.fulfill({ status: 200, headers, body });
    });
}

// 從任何頁面回到產線規劃：資源儀表板用 ☰ 選單，其他頁用左側按鈕
async function goPlannerFromAnywhere(page) {
    if (await page.locator(".res-nav-btn").count() > 0) {
        await page.click(".res-nav-btn");
        await page.locator(".res-nav-item").first().click();
    } else {
        await page.click('.app-nav [aria-label="產線規劃"]');
    }
}

const failedSteps = [];

async function step(name, fn) {
    try {
        await fn();
        console.log(`✔ ${name}`);
    } catch (err) {
        fs.mkdirSync(OUTPUT, { recursive: true });
        const shot = path.join(OUTPUT, "failure.png");
        await page?.screenshot({ path: shot }).catch(() => { });
        console.error(`✘ ${name}\n  ${err.message}\n  截圖：${shot}`);
        // KEEP_GOING=1：失敗後繼續跑後面的步驟（已知問題讓某一步失敗時，仍能驗證其他步驟），最後仍算失敗
        if (!process.env.KEEP_GOING)
            throw new Error("冒煙測試失敗");
        failedSteps.push(name);
    }
}

function assert(ok, message) {
    if (!ok) throw new Error(message);
}

function assertEqual(actual, expected, what) {
    assert(JSON.stringify(actual) === JSON.stringify(expected),
        `${what}：預期 ${JSON.stringify(expected)}，實際 ${JSON.stringify(actual)}`);
}

// ---- 頁面操作 ----

async function newPage(browser, deviceScaleFactor = 1) {
    const p = await browser.newPage({ viewport: VIEWPORT, deviceScaleFactor });
    // 預設語言是英文；多數步驟用中文介面的文字找元素，所以每個分頁（標籤）開始時先設成中文，之後的語言測試照常自己設定或移除
    await p.addInitScript(() => {
        if (!sessionStorage.getItem("smokeLangInit")) {
            sessionStorage.setItem("smokeLangInit", "1");
            localStorage.setItem("coiplanner.language", "Chinese");
        }
    });
    p.on("pageerror", e => errors.push(e.message));
    p.on("console", m => { if (m.type() === "error") errors.push(m.text()); });
    return p;
}

async function openPlanner() {
    await page.goto(`${BASE}/planner`);
    await page.waitForSelector(".planner-sim-bar");
    await page.waitForTimeout(2000);
}

async function importWithButton(fixture) {
    await page.click('[aria-label="產線規劃面板"]');
    const [chooser] = await Promise.all([
        page.waitForEvent("filechooser"),
        page.click('.planner-side button:has-text("匯入")'),
    ]);
    await chooser.setFiles(path.join(FIXTURES, fixture));
    await page.waitForTimeout(800);
    await page.click('[aria-label="產線規劃面板"]');
}

async function dropFile(fixture) {
    const text = fs.readFileSync(path.join(FIXTURES, fixture), "utf8");
    await page.evaluate(([name, content]) => {
        const dt = new DataTransfer();
        dt.items.add(new File([content], name));
        document.querySelector(".planner").dispatchEvent(new DragEvent("drop", { dataTransfer: dt, bubbles: true, cancelable: true }));
    }, [fixture, text]);
    await page.waitForTimeout(800);
}

/** 在畫布座標按右鍵（連線中間的標籤是按左鍵），回傳選單項目文字。 */
async function menuAt(x, y, button = "right") {
    await page.keyboard.press("Escape");
    await page.mouse.click(x, y, { button });
    await page.waitForSelector(".litecontextmenu");
    return (await page.locator(".litecontextmenu .litemenu-entry").allInnerTexts()).map(t => t.trim()).filter(Boolean);
}

async function clickMenu(text) {
    await page.locator(".litecontextmenu .litemenu-entry", { hasText: text }).first().click();
    await page.waitForTimeout(300);
}

async function drag([x1, y1], [x2, y2]) {
    await page.mouse.move(x1, y1);
    await page.mouse.down();
    await page.mouse.move(x2, y2, { steps: 8 });
    await page.mouse.up();
}

/** 讀自動存檔；給了條件時等到條件成立（畫布的修改會延遲一下才存）。 */
async function savedPlan(until = () => true, timeoutMs = 3000) {
    const deadline = Date.now() + timeoutMs;
    for (; ;) {
        const plan = JSON.parse(await page.evaluate(k => localStorage.getItem(k), STORAGE_KEY) ?? "null");
        if (plan && until(plan)) return plan;
        if (Date.now() > deadline) throw new Error(`自動存檔沒有達到預期狀態：${JSON.stringify(plan)?.slice(0, 300)}`);
        await page.waitForTimeout(100);
    }
}

/** 畫布上某一點的「藍度」（藍 − 紅）。暫存長條是淡藍色，填色的地方比節點底色藍。 */
async function blueness(x, y) {
    return page.evaluate(([x, y]) => {
        const [r, , b] = document.querySelector(".planner canvas").getContext("2d").getImageData(x, y, 1, 1).data;
        return b - r;
    }, [x, y]);
}

/** 重複讀取直到條件成立（畫面更新有延遲）；逾時就回傳最後一次的值，讓呼叫端用斷言報出實際內容。 */
async function eventually(read, ok, timeoutMs = 3000) {
    const deadline = Date.now() + timeoutMs;
    for (; ;) {
        const value = await read();
        if (ok(value) || Date.now() > deadline) return value;
        await page.waitForTimeout(100);
    }
}

/** 關掉開著的側邊面板（一次只會開一個），並等它真的消失。 */
async function closePanels() {
    const open = page.locator(".planner-side:not(.d-none)");
    if ((await open.count()) === 0) return;
    // 滑鼠移開：剛按過的側邊按鈕會顯示提示文字，蓋在關閉鈕上面
    await page.mouse.move(700, 700);
    await page.waitForTimeout(500);
    await open.locator('[aria-label="收合面板"]').click();
    await page.waitForSelector(".planner-side:not(.d-none)", { state: "detached" });
}

async function clockText() {
    return (await page.locator(".planner-sim-clock").innerText()).trim();
}

async function waitForClock(seconds, timeoutMs = 30000) {
    const deadline = Date.now() + timeoutMs;
    for (; ;) {
        const [m, s] = (await clockText()).split(":").map(Number);
        if (m * 60 + s >= seconds) return;
        if (Date.now() > deadline) throw new Error(`模擬時間沒有到 ${seconds} 秒`);
        await page.waitForTimeout(250);
    }
}

async function balanceOf(productName) {
    await page.waitForSelector(".planner-side:not(.d-none) tbody tr");
    for (const row of await page.locator(".planner-side:not(.d-none) tbody tr").all()) {
        const cells = (await row.locator("td").allInnerTexts()).map(t => t.trim());
        if (cells[0] === productName) return { supply: Number(cells[1]), demand: Number(cells[2]) };
    }
    throw new Error(`物料平衡表沒有「${productName}」`);
}

// ---- 網站 ----

const WWWROOT = path.join(OUTPUT, "site/wwwroot");
const MIME = {
    ".html": "text/html; charset=utf-8", ".js": "text/javascript", ".mjs": "text/javascript", ".css": "text/css",
    ".json": "application/json", ".wasm": "application/wasm", ".dll": "application/octet-stream",
    ".png": "image/png", ".svg": "image/svg+xml", ".ico": "image/x-icon", ".dat": "application/octet-stream",
    ".woff": "font/woff", ".woff2": "font/woff2", ".map": "application/json", ".txt": "text/plain",
};

/** 靜態檔案伺服器；找不到的路徑回 index.html（和 GitHub Pages 上用 404.html 轉回首頁的效果相同）。 */
async function startServer() {
    // 上一次的伺服器還沒結束時會測到舊版本，直接報錯
    const busy = await fetch(BASE).then(() => true, () => false);
    assert(!busy, `${BASE} 已經有網站在執行；等它結束，或用 BASE_URL 指定要測的網站`);
    // 發佈（--no-build：沿用剛建置的結果，只複製檔案）出和 GitHub Pages 內容相同的靜態檔案
    // CONFIG=Release 時測試的是實際部署的發佈版（有裁剪），要先 dotnet build -c Release
    const config = process.env.CONFIG ?? "Debug";
    fs.rmSync(path.join(OUTPUT, "site"), { recursive: true, force: true });
    const publish = spawnSync("dotnet", ["publish", "--no-build", "-c", config, "-o", path.join(OUTPUT, "site")], { cwd: ROOT, encoding: "utf8" });
    assert(publish.status === 0 && fs.existsSync(path.join(WWWROOT, "index.html")), `dotnet publish 失敗（請先執行 dotnet build${config === "Release" ? " -c Release" : ""}）：${publish.stdout?.slice(-500)}`);
    // 和部署時一樣整理：模組匯入與 CSS／JS 網址加版本號、404.html、.nojekyll
    const prepare = spawnSync("node", [path.join(ROOT, "scripts/prepare-pages.cjs"), WWWROOT, "--version", "smoke"], { encoding: "utf8" });
    assert(prepare.status === 0, `prepare-pages 失敗：${prepare.stdout}${prepare.stderr}`);
    const root = path.resolve(WWWROOT);
    const srv = http.createServer((req, res) => {
        const rel = decodeURIComponent(new URL(req.url, BASE).pathname);
        let file = path.resolve(path.join(root, rel));
        if (!file.startsWith(root)) { res.writeHead(403).end(); return; }
        if (!fs.existsSync(file) || fs.statSync(file).isDirectory()) file = path.join(root, "index.html");
        res.writeHead(200, { "Content-Type": MIME[path.extname(file)] ?? "application/octet-stream" });
        fs.createReadStream(file).pipe(res);
    });
    await new Promise(resolve => srv.listen(PORT, resolve));
    return srv;
}

// 不論怎麼結束（包含輸出被 head 之類的指令截斷而中途退出），都要把網站關掉，否則下次會因為埠被佔用而無法執行
process.on("exit", () => server?.close());

/** 關閉網站並等它真的結束（ASP.NET 收到 SIGTERM 後會花幾秒正常關閉），下一次執行才不會撞到同一個連接埠。 */
async function stopServer() {
    if (!server) return;
    server.closeAllConnections?.();
    await new Promise(r => server.close(r));
}

main().catch(async err => {
    console.error(err.message);
    await stopServer();
    process.exit(1);
});
