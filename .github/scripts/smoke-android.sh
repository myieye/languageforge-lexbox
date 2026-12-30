#!/usr/bin/env bash
# Smoke test: install a FW Lite APK on the running emulator, launch it and wait for it to log
# "Viewer loaded" (console logging lands in logcat under the DOTNET tag), then follow links to a project. Leaves logcat and a
# screenshot in $SMOKE_OUT (default $RUNNER_TEMP/smoke).
# Usage: smoke-android.sh <path to .apk>   (run inside reactivecircus/android-emulator-runner)
# Used by fw-lite.yaml (launch-android) and pr.yaml (tier android).
set -euo pipefail
APK="$1"
TIMEOUT="${SMOKE_TIMEOUT:-240}"
OUT_DIR="${SMOKE_OUT:-$RUNNER_TEMP/smoke}"
mkdir -p "$OUT_DIR"
AAPT2="$(ls -d "$ANDROID_HOME"/build-tools/* | sort -V | tail -1)/aapt2"
PKG="$("$AAPT2" dump packagename "$APK")"
LOGCAT="$OUT_DIR/logcat.txt"

adb install -r "$APK"
# Host environment variables don't reach the app; it turns analytics off when this setting is set, as on Firebase Test Lab.
adb shell settings put global firebase.test.lab true
adb logcat -c
adb shell monkey -p "$PKG" -c android.intent.category.LAUNCHER 1 > /dev/null
found=false
for i in $(seq "$TIMEOUT"); do
  # To a file, not a pipe: grep -q closing the pipe early would fail adb under pipefail.
  adb logcat -d > "$LOGCAT"
  grep -q 'Viewer loaded' "$LOGCAT" && { found=true; break; }
  # Give the process a moment to start before treating its absence as a crash.
  if [ "$i" -gt 15 ] && ! adb shell pidof "$PKG" > /dev/null; then echo "The app exited early"; break; fi
  sleep 1
done
adb exec-out screencap -p > "$OUT_DIR/android.png" || true
adb logcat -d > "$LOGCAT"
grep -E 'DOTNET|AndroidRuntime|FATAL' "$LOGCAT" | tail -300 || true
[ "$found" = true ] || { adb shell am force-stop "$PKG" || true; echo "::error::The Android app never logged 'Viewer loaded'"; exit 1; }
echo "The Android app logged 'Viewer loaded'"

# Links to a project (https://lexbox.org/open/<id>), first while the app is open and then when it isn't.
fail() { echo "::error::$1"; grep -E 'DOTNET|AndroidRuntime|FATAL|ActivityTaskManager' "$LOGCAT" | tail -100 || true; adb shell am force-stop "$PKG" || true; exit 1; }
follow_link() {
  adb logcat -c
  adb shell am start -a android.intent.action.VIEW -c android.intent.category.BROWSABLE -p "$PKG" -d "$1"
}
wait_for_log() {
  for _ in $(seq "$TIMEOUT"); do
    adb logcat -d > "$LOGCAT"
    grep -q "$1" "$LOGCAT" && return 0
    sleep 1
  done
  fail "The Android app never logged '$1'"
}
LINK="https://lexbox.org/open/0f8fad5b-d9cb-469f-a165-70867728950e"
PID="$(adb shell pidof "$PKG")"
follow_link "$LINK"
wait_for_log 'Received a link to a project'
follow_link "https://lexbox.org/open/not-an-id"
wait_for_log 'Ignored a link'
sleep 5
adb exec-out screencap -p > "$OUT_DIR/android-link.png" || true
[ "$(adb shell pidof "$PKG")" = "$PID" ] || fail "The Android app restarted when a link was followed"
ACTIVITIES="$(adb shell dumpsys activity activities | grep -cE 'Hist .*\.MainActivity' || true)"
[ "$ACTIVITIES" = 1 ] || fail "Expected 1 main activity after following a link, found $ACTIVITIES"

adb shell am force-stop "$PKG"
follow_link "$LINK"
wait_for_log 'Received a link to a project'
wait_for_log 'Viewer loaded'
sleep 5
adb exec-out screencap -p > "$OUT_DIR/android-link-start.png" || true
adb shell am force-stop "$PKG" || true
echo "The Android app opened with links to a project"
