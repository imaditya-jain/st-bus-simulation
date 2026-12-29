"""Minimal Chrome DevTools Protocol client (stdlib only) for a Chrome started with --remote-debugging-port=9222
(tools/cgtrader/open_browser.sh): the user logs in to CGTrader in that window themselves; these scripts only drive it.

  python3 tools/cgtrader/cdp.py eval  "<js expression>"     evaluate in the CGTrader tab, print the JSON result
  python3 tools/cgtrader/cdp.py goto  "<url>" [wait_s]        navigate the tab, wait, print the final URL and title
"""
import base64, json, os, socket, struct, sys, time, urllib.request

HOST, PORT = "127.0.0.1", 9222


def page_ws():
    tabs = json.load(urllib.request.urlopen(f"http://{HOST}:{PORT}/json/list"))
    pages = [t for t in tabs if t["type"] == "page"]
    pick = next((t for t in pages if "cgtrader.com" in t["url"]), pages[0])
    return pick["webSocketDebuggerUrl"]


def browser_ws():
    return json.load(urllib.request.urlopen(f"http://{HOST}:{PORT}/json/version"))["webSocketDebuggerUrl"]


class WS:
    def __init__(self, url):
        path = "/" + url.split("/", 3)[3]
        self.s = socket.create_connection((HOST, PORT), timeout=60)
        key = base64.b64encode(os.urandom(16)).decode()
        self.s.sendall((f"GET {path} HTTP/1.1\r\nHost: {HOST}:{PORT}\r\nUpgrade: websocket\r\nConnection: Upgrade\r\n"
                        f"Sec-WebSocket-Key: {key}\r\nSec-WebSocket-Version: 13\r\n\r\n").encode())
        head = b""
        while b"\r\n\r\n" not in head:
            head += self.s.recv(1)
        if b" 101 " not in head.split(b"\r\n")[0]:
            raise RuntimeError(head.decode(errors="replace"))
        self.n = 0

    def _read(self, k):
        buf = b""
        while len(buf) < k:
            chunk = self.s.recv(k - len(buf))
            if not chunk:
                raise EOFError
            buf += chunk
        return buf

    def send(self, text, opcode=1):
        data = text.encode() if isinstance(text, str) else text
        mask = os.urandom(4)
        n = len(data)
        head = bytes([0x80 | opcode])
        if n < 126:
            head += bytes([0x80 | n])
        elif n < 65536:
            head += bytes([0x80 | 126]) + struct.pack(">H", n)
        else:
            head += bytes([0x80 | 127]) + struct.pack(">Q", n)
        self.s.sendall(head + mask + bytes(b ^ mask[i % 4] for i, b in enumerate(data)))

    def recv(self):
        msg = b""
        while True:
            b0, b1 = self._read(2)
            op, n = b0 & 0x0F, b1 & 0x7F
            if n == 126:
                n = struct.unpack(">H", self._read(2))[0]
            elif n == 127:
                n = struct.unpack(">Q", self._read(8))[0]
            data = self._read(n)
            if op == 9:
                self.send(data, 10)
                continue
            if op == 8:
                raise EOFError
            msg += data
            if b0 & 0x80:
                return json.loads(msg)

    def call(self, method, **params):
        self.n += 1
        self.send(json.dumps({"id": self.n, "method": method, "params": params}))
        while True:
            m = self.recv()
            if m.get("id") == self.n:
                if "error" in m:
                    raise RuntimeError(m["error"])
                return m.get("result", {})


def evaluate(ws, js):
    r = ws.call("Runtime.evaluate", expression=js, returnByValue=True, awaitPromise=True)
    if "exceptionDetails" in r:
        raise RuntimeError(r["exceptionDetails"].get("exception", {}).get("description", r["exceptionDetails"]))
    return r["result"].get("value")


if __name__ == "__main__":
    cmd = sys.argv[1]
    if cmd == "eval":
        print(json.dumps(evaluate(WS(page_ws()), sys.argv[2]), indent=1, ensure_ascii=False))
    elif cmd == "goto":
        ws = WS(page_ws())
        ws.call("Page.navigate", url=sys.argv[2])
        time.sleep(float(sys.argv[3]) if len(sys.argv) > 3 else 6)
        print(evaluate(ws, "location.href + '  |  ' + document.title"))
