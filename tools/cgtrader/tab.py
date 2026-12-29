"""Drive a tab of the CDP Chrome (tools/cgtrader/open_browser.sh) to look at reference pages.

  python3 tools/cgtrader/tab.py open <url> <out_prefix> [wait_s]      new 1600x900 tab: screenshot, resources, text;
                                                                       prints TARGET <id>
  python3 tools/cgtrader/tab.py act <targetId> <action>...             act on that tab
      actions: wait:<s>  key:<KeyC|Enter|Escape|Space|ArrowUp..>  hold:<code>:<s>  down:<code>  up:<code>
               click:<x>:<y>  js:<expr>  shot:<file.jpg>
"""
import base64, json, os, sys, time, urllib.request
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import cdp

KEYS = {"Enter": ("Enter", 13, "\r"), "Escape": ("Escape", 27, ""), "Space": (" ", 32, " ")}
ARROWS = {"ArrowLeft": 37, "ArrowUp": 38, "ArrowRight": 39, "ArrowDown": 40}


def tab_ws(tid):
    tabs = json.load(urllib.request.urlopen(f"http://{cdp.HOST}:{cdp.PORT}/json/list"))
    return cdp.WS(next(t for t in tabs if t["id"] == tid)["webSocketDebuggerUrl"])


def shot(ws, name):
    d = ws.call("Page.captureScreenshot", format="jpeg", quality=85)["data"]
    open(name, "wb").write(base64.b64decode(d))
    print("shot", name)


def key(ws, code, typ):
    if code in KEYS:
        k, vk, txt = KEYS[code]
    elif code.startswith("Key"):
        k, vk, txt = code[3:].lower(), ord(code[3:]), code[3:].lower()
    elif code in ARROWS:
        k, vk, txt = code, ARROWS[code], ""
    else:
        k, vk, txt = code, 0, ""
    p = dict(type=typ, code=code, key=k, windowsVirtualKeyCode=vk)
    if typ == "keyDown" and txt:
        p["text"] = txt
    ws.call("Input.dispatchKeyEvent", **p)


def open_tab(url, out, wait):
    bw = cdp.WS(cdp.browser_ws())
    tid = bw.call("Target.createTarget", url="about:blank")["targetId"]
    time.sleep(1)
    ws = tab_ws(tid)
    ws.call("Emulation.setDeviceMetricsOverride", width=1600, height=900, deviceScaleFactor=1, mobile=False)
    ws.call("Page.enable")
    ws.call("Page.navigate", url=url)
    time.sleep(wait)
    shot(ws, out + "_a.jpg")
    res = json.loads(cdp.evaluate(ws, "JSON.stringify(performance.getEntriesByType('resource').map("
                                      "r=>[r.name, Math.round(r.transferSize||r.encodedBodySize||0), r.initiatorType]))"))
    with open(out + "_res.txt", "w") as f:
        for n, s, i in res:
            f.write(f"{s:>10} {i:10} {n}\n")
    txt = cdp.evaluate(ws, "document.title + '\\n' + (document.body ? document.body.innerText.slice(0, 3000) : '')") or ""
    open(out + "_text.txt", "w").write(txt)
    print("resources", len(res))
    print(txt[:1200])
    print("TARGET", tid)


def act(tid, actions):
    ws = tab_ws(tid)
    for a in actions:
        op, _, arg = a.partition(":")
        if op == "wait":
            time.sleep(float(arg))
        elif op == "key":
            key(ws, arg, "keyDown"); time.sleep(0.08); key(ws, arg, "keyUp")
        elif op == "hold":
            c, s = arg.split(":"); key(ws, c, "keyDown"); time.sleep(float(s)); key(ws, c, "keyUp")
        elif op == "down":
            key(ws, arg, "keyDown")
        elif op == "up":
            key(ws, arg, "keyUp")
        elif op == "click":
            x, y = map(float, arg.split(":"))
            for typ in ("mouseMoved", "mousePressed", "mouseReleased"):
                ws.call("Input.dispatchMouseEvent", type=typ, x=x, y=y, button="left", clickCount=1)
        elif op == "js":
            print("js ->", str(cdp.evaluate(ws, arg))[:3000])
        elif op == "shot":
            shot(ws, arg)


if __name__ == "__main__":
    if sys.argv[1] == "open":
        open_tab(sys.argv[2], sys.argv[3], float(sys.argv[4]) if len(sys.argv) > 4 else 12)
    else:
        act(sys.argv[2], sys.argv[3:])
