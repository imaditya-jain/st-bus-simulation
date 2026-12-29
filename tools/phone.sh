#!/bin/bash
# Phone test helper (Samsung A35 over adb):
#   tools/phone.sh shot <name> | tap <x> <y> | swipe <x1> <y1> <x2> <y2> [ms] | launch | install | log [n] | errors [n] | fps | size
ADB=/home/aditya/Unity/Hub/Editor/6000.6.3f1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb
OUT=/home/aditya/Documents/Projects/st-simulation/Logs/phone
mkdir -p "$OUT"
case "$1" in
  shot)    $ADB exec-out screencap -p > "$OUT/$2.png" && echo "$OUT/$2.png" ;;
  tap)     $ADB shell input tap "$2" "$3" ;;
  swipe)   $ADB shell input swipe "$2" "$3" "$4" "$5" "${6:-300}" ;;
  launch)  $ADB logcat -c; $ADB shell am force-stop com.stbussim.game; $ADB shell am start -n com.stbussim.game/com.unity3d.player.UnityPlayerGameActivity ;;
  install) $ADB install -r /home/aditya/Documents/Projects/st-simulation/Builds/STBusSim_dev.apk 2>&1 | tail -1 ;;
  log)     $ADB logcat -d -s Unity:V | tail -"${2:-60}" ;;
  errors)  $ADB logcat -d | grep -E "Exception|NullReference|ANR|FATAL|E Unity|Crash" | tail -"${2:-40}" ;;
  fps)     $ADB logcat -d -s Unity:V | grep -iE "fps|frame" | tail -"${2:-20}" ;;
  size)    $ADB shell wm size ;;
  *) echo "usage: phone.sh shot|tap|swipe|launch|install|log|errors|fps|size" ;;
esac
