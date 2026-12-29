#!/usr/bin/env python3
"""
Downloads the real recordings listed in tools/sounds.json (public domain, CC0 and CC-BY only) into Staging/Sounds/src as
<key>.<ext>. Nothing is executed from them: Unity's audio importer decodes them (SoundDecode, step 2) and
tools/make_sounds.py cuts the game's loops and one-shots (step 3).

    python3 tools/fetch_sounds.py            # fetch what is missing
    python3 tools/fetch_sounds.py --list     # show the sources and their licences

Freesound sounds come as their high-quality previews (no account needed). To use an original instead, log in to
freesound.org, download it and save it as Staging/Sounds/src/<key>.<ext> (wav, flac, ogg or mp3): an existing file of
that key is never fetched again.
"""
import json
import os
import sys
import time
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MANIFEST = os.path.join(ROOT, "tools", "sounds.json")
OUT = os.path.join(ROOT, "Staging", "Sounds", "src")
UA = {"User-Agent": "st-bus-sim-asset-fetch/1.0"}
ALLOWED = ("Public domain", "CC0", "CC BY 3.0", "CC BY 4.0")


def sources():
    with open(MANIFEST, encoding="utf-8") as f:
        return json.load(f)["sources"]


def existing(key):
    for ext in (".wav", ".flac", ".ogg", ".mp3"):
        p = os.path.join(OUT, key + ext)
        if os.path.exists(p):
            return p
    return None


def download(url, path):
    tmp = path + ".part"
    last = None
    for attempt in range(4):
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=300) as r, open(tmp, "wb") as f:
                while True:
                    chunk = r.read(1 << 16)
                    if not chunk:
                        break
                    f.write(chunk)
            os.replace(tmp, path)
            return
        except Exception as e:          # flaky DNS / rate limits: wait and try again
            last = e
            time.sleep(4 + attempt * 6)
    raise last


def main():
    src = sources()
    if "--list" in sys.argv:
        for s in src:
            print(f"{s['key']:22s} {s['license']:14s} {s['author']:22s} {s['title']}")
        return
    os.makedirs(OUT, exist_ok=True)
    bad = [s["key"] for s in src if s["license"] not in ALLOWED]
    if bad:
        sys.exit("not a commercial-use licence: " + ", ".join(bad))
    got = skipped = 0
    for s in src:
        if existing(s["key"]):
            skipped += 1
            continue
        ext = os.path.splitext(s["file"].split("?")[0])[1].lower() or ".mp3"
        path = os.path.join(OUT, s["key"] + ext)
        print(f"fetch {s['key']} ({s['license']}, {s['author']})")
        download(s["file"], path)
        got += 1
        time.sleep(1.0 if s["site"] == "freesound" else 3.0)
    print(f"done: {got} fetched, {skipped} already there -> {OUT}")


if __name__ == "__main__":
    main()
