#!/bin/sh
# p14 t8: background lock run + logcat watcher. Output: $TEMP/p14t8-lock.out, Mac ~/p14-t8-logcat.log
cd "C:/Users/khaled/Desktop/internal design" || exit 1
pwsh -NoProfile -File scripts/mobile-e2e.ps1 -Devices android -Suite lock -ClientPhone +966500000173 -ClientPhone2 +966500000174 > "$TEMP/p14t8-lock.out" 2>&1 &
i=0
while [ $i -lt 40 ]; do
  r=$(ssh -o BatchMode=yes ci-agent@100.125.255.16 'export PATH=$HOME/Library/Android/sdk/platform-tools:$PATH; adb devices 2>/dev/null | grep -c "emulator-5554.*device"')
  [ "$r" = 1 ] && break
  i=$((i+1)); sleep 10
done
ssh -o BatchMode=yes ci-agent@100.125.255.16 'export PATH=$HOME/Library/Android/sdk/platform-tools:$PATH; nohup sh -c "adb logcat -v time | grep -iE \"consent|SmsRetriever|smart_auth\"" > ~/p14-t8-logcat.log 2>&1 &'
wait
echo FINISHED >> "$TEMP/p14t8-lock.out"
