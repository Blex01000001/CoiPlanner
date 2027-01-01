# CoiPlanner

A production planning and monitoring toolkit for [Captain of Industry](https://www.captain-of-industry.com/), built as a static Blazor WebAssembly site (.NET 8 + MudBlazor). There is no server: everything runs in the browser.

It has five pages. The headline feature is the **Resource Dashboard**, a live, read-only view of a running game. The other four pages work offline from the game data in `Data/*.json`.

| Page | Route | What it does |
|---|---|---|
| Production planner | `/planner` | ComfyUI-style node editor with a step-by-step simulation |
| Data browser | `/data` | Products, recipes, machines and transports |
| Recipe cost | `/cost` | Compare every recipe that produces an item, expanded down to raw materials |
| Machine relation graph | `/graph` | Free-form graph of machines and warehouses |
| **Resource dashboard** | `/` (`/resources`) | Live dashboard fed by the game's built-in local Web API |

---

## Resource Dashboard

The dashboard (`/resources`) reads your running game through the Web API that Captain of Industry ships with, and shows stock, flows, trade and alarms on one screen. It is laid out like the game's own dashboard, in a dark theme, and is designed to fill a **1920×1080 full-screen window without scrolling** (below 1100 px wide it falls back to a single scrollable column).

<img src="docs/images/dashboard.png" alt="The resource dashboard at 1920×1080 (English UI)" width="900">


**It is strictly read-only.** The page only sends `GET /api/v1/*` requests and never calls `POST /command`.

### Connecting to the game

In the game console, run:

```
web_api_start isPersistent:true allowOtherOrigins:true
```

- Do **not** add `allowOtherOriginsPost`; the dashboard never writes to the game.
- `allowOtherOrigins:true` is needed because the site (for example on GitHub Pages) is a different origin from the game's local server. Your browser may ask for permission to access the local network.
- The default address is `http://127.0.0.1:3073`. If the game uses another port, set `coiplanner.gameApiBase` in the browser's `localStorage`.
- If the game cannot be reached, the page shows "not connected" and retries at 3, 6, 12, then 30 second intervals.

### What you see

**Left column: watch list and waste**
- The **WATCH LIST** (called "資源清單" in the Chinese UI) has three tabs: **Pinned** (from the game), **Custom** (your own picks, stored in the browser) and **All**.

- Columns: name, stock, net production (last month's output minus consumption, red when negative), a 120-day stock trend sparkline colored by net production, and a capacity bar (yellow above 90%, exact numbers in the tooltip). Click a header to sort.

  <img src="docs/images/watch-list.png" alt="The WATCH LIST panel (English UI)" width="360">

  Custom tab (search a name and click to add; ✕ removes) and All tab (search, negative-net filter, show locked):

  <img src="docs/images/watch-list-custom.png" alt="The Custom tab" width="360"> <img src="docs/images/watch-list-all.png" alt="The All tab" width="360">

- Below it, a **Waste** panel listing exhaust, waste water, waste, slag, pollution and similar products: stock, last month made and used, and net. A positive net (more made than disposed) means it is piling up and is shown in red.

  <img src="docs/images/waste-panel.png" alt="The Waste panel" width="360">


**Center column: four charts**
- Production and consumption lines
- Stock history lines
- Monthly **sources**, stacked by `machine: recipe`
- Monthly **destinations**, stacked by `machine: recipe` (imports, exports, fuel and construction get their own segments)
- All four share one time range: 30 days, 180 days, 1, 5 or 10 years (default 1 year, remembered in the browser). The 30-day range uses daily stock data; longer ranges use monthly data. The charts refresh on their own as the game runs and stop refreshing while it is paused.

  <img src="docs/images/charts.png" alt="The four charts (center column)" width="640">


**Right column: factory overview**
- A compact 2×2 factory summary: total stock, lifetime production (with last year), storage load, and active products.

  <img src="docs/images/factory-summary.png" alt="Factory summary" width="480">

- **Produce / consume (last month)** panel, modeled on the game's order book: a green/red ratio bar on top, then who produces and who consumes the selected resource, with the recipe for each row, a share bar behind it, and a marquee for long names.

  <img src="docs/images/flow-book.png" alt="Produce / consume panel" width="480">

- **Trade treemap** of imports and exports (ECharts). Tile area is the quantity, green is import and red is export, and darker means a bigger change versus the previous period. Each tile shows an icon, a short product code (like the game's `STEE`, `FUEG`, `CONP2`), the quantity and a ▲▼ percentage; small tiles drop the percentage, quantity and code in that order. Choose this month, last month, this year or lifetime. Click a tile to select that resource. A "?" next to the title explains the comparison rules.

  <img src="docs/images/trade-treemap.png" alt="Trade treemap" width="480">


**Header: title bar, menu and stock alarm ticker**
- The title bar shows the game date, tick, speed, running state and connection, plus the game id, session id and the 中文/English language switch (default English).

  <img src="docs/images/header.png" alt="Title bar" width="900">

- The ☰ button at the left end of the ticker opens a menu to the other pages (the dashboard has no side navigation of its own):

  <img src="docs/images/nav-menu.png" alt="Page menu" width="260">

- A marquee under the title lists resources that are about to run out. The rule (in `Domain/Services/StockAlerts.cs`): net production negative for each of the last 3 full months and stock falling month over month. Less than 3 months of stock left is **critical**, less than 12 is a **warning**. Alarmed rows blink red in the list (not when the OS asks for reduced motion). The same ticker also announces production surges: resources whose output so far this month is far above their recent monthly average.

  <img src="docs/images/alert-ticker.png" alt="Alert ticker" width="900">


**Footer: status bar**
- A one-line bar at the bottom shows the API connection, the game date, the save's game id, speed and pause state, the time of the last update and the real-world date and time.

<img src="docs/images/status-footer.png" alt="Status bar" width="900">

### A note on monthly machine breakdowns

The game API only exposes this month, last month, this year, last year and lifetime. It has no per-month machine detail. To build the monthly source and destination charts, the dashboard saves last month's per-machine breakdown for every product once per game month into the browser's `localStorage` (up to 120 months, discarded when the save game changes).

- Keep the dashboard open during a game month to record that month.
- Months without a snapshot fall back to the API's category series (marked "(category)" and drawn semi-transparent).
- Past months cannot be backfilled.

### How polling works

`ResourceStore` polls `game-info` every 3 s and `stats` every 5 s (within the same game tick it does not refetch while the game runs, but it does when paused). A changed `sessionId` drops all caches. The product catalog and recent monthly history refresh once per game month. History and sources for a product are fetched only when you select it, and cached per session and date. The trade treemap data refreshes every 60 s, or immediately when you change its period.

---

## Other pages

- **Production planner** (`/planner`): place machines and resource sources on a canvas, wire them up, pick a transport tier per connection, and run a step-by-step simulation showing real flow, utilization, status (green running, yellow throttled, red stalled or invalid, blue starting) and a material balance panel. Plans autosave to the browser and can be exported or imported as JSON.
- **Data browser** (`/data`): browse products, recipes, machines and transports.
- **Recipe cost** (`/cost`): pick an item and compare every recipe that makes it, expanded to raw materials, with weighted input cost, by-products, and the power, workers and maintenance needed to sustain 1 unit per minute.
- **Machine relation graph** (`/graph`): add machines (several of the same kind, one recipe each) and single-item warehouses as rounded cards, then draw links between item ports. Saved in the browser and independent from planning and simulation.

All rates are **per minute**. Recipe and throughput numbers come only from `Data/*.json`.

---

## Tech

- .NET 8, Blazor WebAssembly standalone (static site), MudBlazor 9
- Node editor: [@comfyorg/litegraph](https://www.npmjs.com/package/@comfyorg/litegraph) 0.17.2 (MIT, vendored in `wwwroot/lib/litegraph/`, unmodified)
- Dashboard charts: ECharts 5.5.1 (vendored in `wwwroot/lib/echarts/`, no CDN)
- JavaScript only draws; **all calculation lives in C# `Domain/`** (no UI dependency), tested with xUnit

## Running

**Windows, one click:** double-click `start.bat`. It pulls the latest `feature/domain-model` from GitHub (fast-forward only; skipped with a notice if offline, on another branch, or if the pull fails), builds only when the version changed, starts the site on `http://localhost:5062` (next free port if busy) and opens the browser. Needs Git and the .NET 8 SDK. Browser storage (plans, custom watch list) is per address, so it is separate from the GitHub Pages copy; export and re-import the plan once.

Manual commands:

```bash
dotnet run --project CoiPlanner.csproj    # dev server (serves static files only)
dotnet test                               # unit tests (Domain)
node tests/e2e/smoke.cjs                  # browser smoke test (run dotnet build first)
```

After changing `Data/*.json`, rebuild: the data is compiled into the assembly.

## Deployment (GitHub Pages)

- Pushing to `feature/domain-model` (the default branch) runs `.github/workflows/deploy.yml`: tests, publish, then deploy to `https://<user>.github.io/CoiPlanner/`.
- First time: repository Settings → Pages → Build and deployment → Source → **GitHub Actions**.
- `scripts/prepare-pages.cjs` post-processes the published files (sub-path, version numbers, `404.html`, `.nojekyll`).

## Project structure

| Path | Contents |
|---|---|
| `Data/*.json` | Game data split by purpose: products (`10-products.json`), transports (`11-transports.json`), machines and their recipes per industry (`20-mining.json` … `71-electronics.json`). Merged and validated at startup |
| `Domain/Models` | Game data, production plan, simulation, recipe cost, and Web API models (`GameApi.cs`) |
| `Domain/Services` | `GameDataLoader`, `PlanCalculator`, `ProductionSimulator`, `RecipeCostCalculator`, `MachineGraphBuilder`, `ProductionPlanSerializer`; dashboard logic: `ResourceMetrics`, `HistoryRanges`, `MonthlyWho`, `TradeChange`, `StockAlerts`, `ProductCodes` |
| `Services/` | `GameApiClient` (read-only HTTP client for the game API), `ResourceStore` (polling and caching), `BrowserStorage` (localStorage access and key names) |
| `Components/Pages/` | `Planner`, `Home` (data browser), `Cost`, `MachineRelations`, `Resources` |
| `Components/Resources/` | Dashboard parts: `ResourceList`, `AllResourcesTable`, `CustomList`, `HistoryCharts`, `FlowBookPanel`, `TradePanel`, `FactorySummaryPanel`, `AlertTicker`, `StatusBar` |
| `Components/Planning/` | Planner UI: simulation bar, plan panel, balance panel |
| `Components/Layout/MainLayout.razor` | Shared layout with the floating page buttons on the left |
| `wwwroot/js/` | `graphEditor.js` and `graphEditor/` (litegraph wrapper), `machineGraph.js`, `resourceCharts.js` (dashboard ECharts) |
| `wwwroot/resources.css` | Dashboard dark theme (only affects `/resources`) |
| `samples/` | Real responses captured from the game's Web API; used by the smoke test and `ResourceMetricsTests` |
| `tests/CoiPlanner.Domain.Tests/` | xUnit tests; `Fixtures/` holds fictional test data that the site never loads |
| `tests/e2e/` | Browser smoke test and test plan files |
| `scripts/` | `prepare-pages.cjs` (Pages post-processing), `assign-colors.cjs` (auto-assign unique item colors) |
| `NAMES.md` | Name map: aliases, similar-but-different items, naming rules |
| `docs/TODO.md` | Current status, to-dos, known issues |

## History and known issues

See `git log` for history and [docs/TODO.md](docs/TODO.md) for known limitations and to-dos.
