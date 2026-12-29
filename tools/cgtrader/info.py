"""For each CGTrader model URL: licence, formats, polygons, features (one JSON line each).
  python3 tools/cgtrader/info.py <url> [<url> ...]"""
import json, os, sys, time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from cdp import WS, page_ws, evaluate

JS = r"""(() => {
  const t = document.body.innerText;
  const grab = (re) => { const m = t.match(re); return m ? m[1].trim() : ''; };
  return {
    title: document.title.replace(/ \| CGTrader$/, ''),
    licence: grab(/\n([^\n]*License[^\n]*)\n/),
    polys: grab(/\n([0-9,]+) polygons/),
    features: grab(/3D Features\n([\s\S]*?)\n3D printing/).split('\n').join(', '),
  };
})()"""

ws = WS(page_ws())
for url in sys.argv[1:]:
    ws.call("Page.navigate", url=url)
    time.sleep(7)
    info = evaluate(ws, JS)
    info["url"] = url
    print(json.dumps(info, ensure_ascii=False), flush=True)
