#!/bin/bash
# Runs inside the emulator job: installs the APK, opens a few pages and takes screenshots.
APK="$1"; OUT="$2"; mkdir -p "$OUT"
shot() { adb exec-out screencap -p > "$OUT/$1.png"; }
view() { adb shell am start -a android.intent.action.VIEW -d "$1" -n app.islamicbrowser/.MainActivity >/dev/null; }
adb install -r "$APK"
adb logcat -c
adb shell am start -n app.islamicbrowser/.MainActivity
sleep 15; shot a0_first
sleep 20; shot a1_home
view "https://123sex.top"; sleep 6; shot a2_blocked_domain
view "https://www.google.com/search?q=porn+videos"; sleep 6; shot a3_blocked_search
view "https://www.google.com/search?q=namaz+time"; sleep 10; shot a4_safe_search
view "https://islamic.home/settings.html"; sleep 6; shot a5_settings
view "https://islamic.home/bookmarks.html"; sleep 5; shot a6_bookmarks
view "https://example.com"; sleep 6; shot a7_example
view "https://islamic.home/home.html"; sleep 12; shot a8_home
adb shell dumpsys alarm | grep -c "app.islamicbrowser" > "$OUT/alarm_count.txt"; adb shell dumpsys alarm | grep -i "islamicbrowser" | head -12 > "$OUT/alarms.txt"; cat "$OUT/alarm_count.txt" "$OUT/alarms.txt"
adb logcat -d -s AndroidRuntime:E ActivityManager:E | head -60 > "$OUT/crash.txt"
cat "$OUT/crash.txt"
