#!/bin/bash
# Trial only: wraps the published Mac files in an app, opens it three ways and photographs each.
# usage: tools/mac-trial.sh <published folder> <pictures folder>
set -u
pub="$1"; out="$2"; mkdir -p "$out"; here="$PWD"
app="$RUNNER_TEMP/Course Designer Studio.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp -R "$pub/" "$app/Contents/MacOS/"
cat > "$app/Contents/Info.plist" <<P
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>Course Designer Studio</string>
<key>CFBundleIdentifier</key><string>studio.trial</string>
<key>CFBundleExecutable</key><string>CourseDesignerStudio</string>
<key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>8.2.0</string>
<key>NSHighResolutionCapable</key><true/>
</dict></plist>
P
sw_vers; uname -m
log="$HOME/Library/Application Support/CourseDesignerStudio/crash.log"
course="$RUNNER_TEMP/cassimbo.course"; cp samples/courses/cassimbo.course "$course"
cat > "$RUNNER_TEMP/win.swift" <<'S'
import CoreGraphics
let pid = Int(CommandLine.arguments[1])!
for w in CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as! [[String: Any]] where w["kCGWindowOwnerPID"] as? Int == pid && w["kCGWindowLayer"] as? Int == 0 {
  print(w["kCGWindowNumber"] as! Int); break
}
S
swiftc "$RUNNER_TEMP/win.swift" -o "$RUNNER_TEMP/win"
shot() { # name, pid: Studio's own window only, so a system message in front of it doesn't cover it
  local w; w=$("$RUNNER_TEMP/win" "$2"); echo "[$1] window $w"
  if [ -n "$w" ]; then screencapture -x -o -l"$w" "$out/$1.png"; else screencapture -x "$out/$1.png"; fi
}
run() { # name, first wait, second wait, args
  local name="$1" a="$2" b="$3"; shift 3
  "$app/Contents/MacOS/CourseDesignerStudio" "$@" > "$out/$name.log" 2>&1 & local pid=$!
  sleep "$a"; osascript -e "tell application \"System Events\" to set frontmost of (first process whose unix id is $pid) to true" 2>&1; sleep 1; shot "$name-a" $pid
  sleep "$b"; shot "$name-b" $pid
  if kill -0 $pid 2>/dev/null; then echo "[$name] still running: OK, memory KB $(ps -o rss= -p $pid)"; kill $pid; else wait $pid; echo "[$name] CLOSED BY ITSELF, exit $?"; fi
  wait $pid 2>/dev/null; echo "--- $name output"; head -c 3000 "$out/$name.log"
}
run home 15 1 "$course"
run view3d 45 25 "$course" --3d
[ -f "$log" ] && { echo "--- error log"; cp "$log" "$out/errors.txt"; head -c 8000 "$log"; } || echo "no error log written"
ls -la "$HOME/Library/Application Support/CourseDesignerStudio"
