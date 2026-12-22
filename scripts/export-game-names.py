#!/usr/bin/env python3
"""把遊戲（目前的語言）的產品、配方、機器名稱匯出成對照表，存成 Resources/names.<語言>.json。

遊戲要開著，並已執行 web_api_start（見 README）。只送 GET（/api/v1/products、/api/v1/products/sources），不呼叫 POST /command。
資料的鍵是遊戲穩定的 id（Product_Iron、IronCasting、CasterT2…），名稱是「遊戲現在的語言」，所以要匯出英文版就先把遊戲切成英文。

用法：
    python scripts/export-game-names.py              # 預設英文，埠 3073
    python scripts/export-game-names.py en 3073
    python scripts/export-game-names.py zh 3073     # 遊戲切成繁體中文後
"""
import json
import sys
import urllib.request

language = sys.argv[1] if len(sys.argv) > 1 else "en"
port = sys.argv[2] if len(sys.argv) > 2 else "3073"
base = f"http://127.0.0.1:{port}/api/v1"


def get(path):
    with urllib.request.urlopen(base + path, timeout=30) as response:
        return json.loads(response.read().decode("utf-8"))


products = {p["id"]: p["name"] for p in get("/products?includeLocked=true")["products"]}
# 配方與機器的名稱只出現在 sources 的 names（配方沒有自己的名稱時，遊戲用它的入料與產出組成名稱）
sources = get("/products/sources?period=lifetime")
names = sources["names"]
machines, recipes = {}, {}
for product in sources["products"].values():
    for side in ("produced", "consumed"):
        for row in product[side]["rows"]:
            if row.get("machine") in names:
                machines[row["machine"]] = names[row["machine"]]
            if row.get("recipe") in names:
                recipes[row["recipe"]] = names[row["recipe"]]

if language == "en":
    non_ascii = sum(1 for n in products.values() if any(ord(c) > 127 for c in n))
    if non_ascii > len(products) * 0.2:
        sys.exit(f"匯出英文版，但 {non_ascii}/{len(products)} 個名稱不是英文：請先把遊戲的語言切成英文再執行。")

if language.startswith("zh"):
    cjk = sum(1 for n in products.values() if any("\u4e00" <= c <= "\u9fff" for c in n))
    if cjk < len(products) * 0.5:
        sys.exit(f"匯出中文版，但只有 {cjk}/{len(products)} 個名稱是中文：請先把遊戲的語言切成中文再執行。")

result = {
    "language": language,
    "products": dict(sorted(products.items())),
    "machines": dict(sorted(machines.items())),
    "recipes": dict(sorted(recipes.items())),
}
path = f"Resources/names.{language}.json"
with open(path, "w", encoding="utf-8", newline="\n") as f:
    json.dump(result, f, ensure_ascii=False, indent=1)
    f.write("\n")
print(f"{path}: 產品 {len(products)}、機器 {len(machines)}、配方 {len(recipes)}")
