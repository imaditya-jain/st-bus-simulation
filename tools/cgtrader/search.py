"""Free CGTrader search results with thumbnails: python3 tools/cgtrader/search.py <outdir> <tag> "<keywords>" [max]
Prints index, url, title; saves thumbnails as <outdir>/<tag>_<i>.jpg (for tools/cgtrader/sheet.py)."""
import os, sys, time, urllib.parse, urllib.request

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from cdp import WS, page_ws, evaluate

JS = r"""(() => {
  const out = [], seen = new Set();
  for (const a of document.querySelectorAll('a[href]')) {
    if (!/cgtrader\.com\/free-3d-models\/[a-z0-9-]+\/[a-z0-9-]+\/[a-z0-9-]+$/.test(a.href) || seen.has(a.href)) continue;
    const img = a.querySelector('img') || (a.closest('article, li, div') || a).querySelector('img');
    if (!img) continue;
    seen.add(a.href);
    out.push({url: a.href, title: (img.alt || a.title || a.textContent || '').trim().slice(0, 80), img: img.currentSrc || img.src});
  }
  return out;
})()"""

out, tag, kw = sys.argv[1], sys.argv[2], sys.argv[3]
n = int(sys.argv[4]) if len(sys.argv) > 4 else 16
os.makedirs(out, exist_ok=True)
ws = WS(page_ws())
ws.call("Page.navigate", url="https://www.cgtrader.com/search?" + urllib.parse.urlencode({"keywords": kw, "free": 1}))
time.sleep(8)
evaluate(ws, "window.scrollTo(0, document.body.scrollHeight / 2)")
time.sleep(2)
for i, it in enumerate(evaluate(ws, JS)[:n]):
    try:
        req = urllib.request.Request(it["img"], headers={"User-Agent": "Mozilla/5.0"})
        with urllib.request.urlopen(req, timeout=30) as r, open(f"{out}/{tag}_{i:02d}.jpg", "wb") as f:
            f.write(r.read())
    except Exception as e:
        print("  thumb failed", i, e)
    print(i, it["url"], "::", it["title"], flush=True)
