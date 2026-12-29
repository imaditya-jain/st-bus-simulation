#!/bin/sh
# Opens Google Chrome with its own profile (Staging/cgtrader-profile, git-ignored: it holds the CGTrader login cookies)
# and the DevTools port on 127.0.0.1:9222 for tools/cgtrader/*.py. The user logs in to CGTrader in this window.
cd "$(dirname "$0")/../.." || exit 1
mkdir -p Staging/cgtrader-profile
exec google-chrome --user-data-dir="$PWD/Staging/cgtrader-profile" --remote-debugging-port=9222 --remote-debugging-address=127.0.0.1 \
  --no-first-run --no-default-browser-check "https://www.cgtrader.com/login"
