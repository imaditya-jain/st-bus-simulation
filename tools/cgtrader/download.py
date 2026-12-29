"""Download a free CGTrader model's files through the logged-in Chrome (tools/cgtrader/open_browser.sh).

  python3 tools/cgtrader/download.py <dest_dir> <model_url> [prefer_regex]

Only Royalty Free models (never Editorial). Opens the model page, presses Download, waits for the file list, presses
the download button of every file whose name matches prefer_regex (default: FBX and texture archives; else OBJ/BLEND)
and waits for Chrome to finish (Browser.downloadProgress)."""
import json, os, re, sys, time

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from cdp import WS, page_ws, browser_ws, evaluate

dest, url = os.path.abspath(sys.argv[1]), sys.argv[2]
prefer = sys.argv[3] if len(sys.argv) > 3 else r"fbx|textur|tex|maps|png|jpg"
os.makedirs(dest, exist_ok=True)

br = WS(browser_ws())
br.call("Browser.setDownloadBehavior", behavior="allow", downloadPath=dest, eventsEnabled=True)
pg = WS(page_ws())
pg.call("Page.navigate", url=url)
time.sleep(7)
info = evaluate(pg, r"""(() => { const t = document.body.innerText; const m = t.match(/\n([^\n]*License[^\n]*)\n/);
  return {licence: m ? m[1] : '', title: document.title}; })()""")
print("licence:", info["licence"], "|", info["title"], flush=True)
if "Royalty Free" not in info["licence"]:
    sys.exit("not Royalty Free - skipped")
# the Download button is disabled while the page finishes loading: wait for it (up to 25 s), then press it
for _ in range(25):
    state = evaluate(pg, "(() => { const b = [...document.querySelectorAll('button')].find(e => e.textContent.trim() == 'Download'); return b ? (b.disabled ? 'disabled' : 'ready') : 'none'; })()")
    if state == "ready":
        break
    time.sleep(1)
print("download button:", state, flush=True)
try:
    evaluate(pg, "[...document.querySelectorAll('button')].find(e => e.textContent.trim() == 'Download').click()")
except RuntimeError:
    pass  # the page navigates away while the click returns
files = []
for _ in range(30):
    time.sleep(2)
    try:
        pg = WS(page_ws())
        files = evaluate(pg, "[...document.querySelectorAll('.files-container-area__item-name')].map(e => e.textContent.trim())")
    except Exception:
        files = []
    if files:
        break
print("files:", files, flush=True)
pick = [f for f in files if re.search(prefer, f, re.I)] or [f for f in files if re.search(r"obj|blend|gltf|glb", f, re.I)][:1] or files[:1]
print("taking:", pick, flush=True)
for name in pick:
    evaluate(pg, "[...document.querySelectorAll('.files-container-area__item-name')].find(e => e.textContent.trim() == " + json.dumps(name) +
             ").closest('.files-container-area__item').querySelector('.files-container-area__item-action button').click()")
    time.sleep(3)
started, done, deadline = {}, set(), time.time() + 900
br.s.settimeout(30)
while time.time() < deadline:
    try:
        m = br.recv()
    except Exception:
        if len(done) >= len(pick):
            break
        continue
    if m.get("method") == "Browser.downloadWillBegin":
        started[m["params"]["guid"]] = m["params"]["suggestedFilename"]
    elif m.get("method") == "Browser.downloadProgress" and m["params"]["state"] in ("completed", "canceled"):
        g = m["params"]["guid"]
        done.add(g)
        print("  ", m["params"]["state"], started.get(g, g), m["params"].get("totalBytes"), flush=True)
        if len(done) >= max(len(pick), len(started)):
            break
# give the browser back its own download folder (the user browses in this window too)
br.call("Browser.setDownloadBehavior", behavior="default")
print("in", dest, ":", os.listdir(dest), flush=True)
