#!/usr/bin/env python3
"""p8 M6: drives Google's own account picker on the Android emulator while a Flutter integration test waits.

Flutter tests can't touch Google Play services screens, so this helper (started by scripts/mobile-e2e.ps1 for the
`google_signin` suite, on the Mac) polls `uiautomator dump` and taps:
  1. the first account row (a node of a Google package whose text contains "@"),
  2. a consent button (Continue / Agree / Allow / I agree) on a Google screen.
It never prints the account or any screen text: only "tapped account" / "tapped consent". Stops after --seconds.
"""
import re
import subprocess
import sys
import time
import xml.etree.ElementTree as ET

GOOGLE_PKGS = ("com.google.android.gms", "com.google.android.gsf", "com.android.credentialmanager")
CONSENT = {"continue", "agree", "i agree", "allow", "accept"}


def adb(*args):
    return subprocess.run(["adb", *args], capture_output=True, text=True, timeout=20).stdout


def centre(bounds):
    x1, y1, x2, y2 = map(int, re.findall(r"\d+", bounds))
    return (x1 + x2) // 2, (y1 + y2) // 2


def main():
    seconds = int(sys.argv[1]) if len(sys.argv) > 1 else 150
    end = time.time() + seconds
    taps = 0
    while time.time() < end and taps < 6:
        try:
            xml = adb("exec-out", "uiautomator", "dump", "/dev/tty")
            xml = xml[xml.find("<?xml"): xml.rfind("</hierarchy>") + len("</hierarchy>")]
            root = ET.fromstring(xml) if xml else None
        except Exception:
            root = None
        target = None
        if root is not None:
            nodes = [n for n in root.iter("node") if n.get("package", "") in GOOGLE_PKGS]
            for n in nodes:
                if "@" in (n.get("text") or "") or "@" in (n.get("content-desc") or ""):
                    target = ("account", n.get("bounds"))
                    break
            if target is None:
                for n in nodes:
                    if (n.get("text") or "").strip().lower() in CONSENT and n.get("clickable") == "true":
                        target = ("consent", n.get("bounds"))
                        break
        if target:
            x, y = centre(target[1])
            adb("shell", "input", "tap", str(x), str(y))
            print(f"tapped {target[0]}", flush=True)
            taps += 1
            time.sleep(4)
        else:
            time.sleep(2)
    print(f"tapper done ({taps} taps)", flush=True)


if __name__ == "__main__":
    main()
