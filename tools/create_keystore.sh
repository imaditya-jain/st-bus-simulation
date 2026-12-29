#!/usr/bin/env bash
# Creates the upload keystore used to sign your release builds. Run it ONCE.
# keytool asks for the passwords and your name; nothing secret is stored in this script.
#
# Usage:   tools/create_keystore.sh [output file]
# keytool comes with Unity: <Unity install>/Editor/Data/PlaybackEngines/AndroidPlayer/OpenJDK/bin/keytool
# (or any JDK). Point KEYTOOL at it if "keytool" is not on your PATH:
#          KEYTOOL=/path/to/keytool tools/create_keystore.sh
set -euo pipefail
KEYTOOL="${KEYTOOL:-keytool}"
OUT="${1:-$HOME/stbussim-upload.keystore}"
if [ -e "$OUT" ]; then echo "$OUT already exists: not overwriting it."; exit 1; fi
"$KEYTOOL" -genkeypair -v -keystore "$OUT" -alias upload -keyalg RSA -keysize 2048 -validity 10000
echo
echo "Created $OUT   (alias: upload)"
echo "1. BACK IT UP now (cloud drive AND an offline copy) together with both passwords."
echo "2. NEVER commit it to Git or send it to anyone, including to Claude."
echo "3. Tell Unity about it for one session, in the shell you start Unity from:"
echo "     export STBUS_KEYSTORE_PATH=\"$OUT\""
echo "     export STBUS_KEYSTORE_PASS='the keystore password'"
echo "     export STBUS_KEY_ALIAS=upload"
echo "     export STBUS_KEY_PASS='the key password'"
