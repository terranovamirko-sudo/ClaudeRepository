# Temporary: starts one emulator on the Windows test machine, installs JW Library and writes a note.
SDK=$(cygpath -u "$ANDROID_HOME"); export PATH="$SDK/platform-tools:$SDK/emulator:$PATH" ANDROID_AVD_HOME="$(cygpath -w "$RUNNER_TEMP")\\avd" PYTHONIOENCODING=utf-8; mkdir -p "$RUNNER_TEMP/avd"
now() { echo "[tel $(date +%T)] $*"; }
T=$(ls -d "$SDK"/cmdline-tools/*/bin | tail -1)
curl -sSL -o jw.apk https://cfp2.jw-cdn.org/a/4e11804/16/o/jwlb_E.apk &
(yes | "$T/sdkmanager.bat" --install "$IMG" emulator platform-tools 2>&1 | tail -1 | cut -c1-200); wait; now "scaricato $(ls -la jw.apk | cut -c1-90)"
now "$("$SDK/emulator/emulator.exe" -version | head -1) ; $("$SDK/emulator/emulator.exe" -accel-check 2>&1 | tr '\r\n' '  ')"
DEV=$("$T/avdmanager.bat" list device -c | tr -d '\r' | grep -xE 'small_phone|medium_phone' | tail -1)
echo no | "$T/avdmanager.bat" create avd -n prova -k "$IMG" -d "${DEV:-pixel_5}" 2>&1 | tail -1; now "modello ${DEV:-pixel_5} $IMG $GPU $MEM $CORES"
"$SDK/emulator/emulator.exe" -avd prova -no-window -gpu $GPU -no-snapshot -noaudio -no-boot-anim -memory $MEM -cores $CORES $EXTRA > emulator.log 2>&1 &
for i in $(seq 200); do [ "$(timeout 10 adb shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')" = 1 ] && break; sleep 3; done; now "acceso: $(timeout 10 adb shell getprop sys.boot_completed 2>&1 | tr -d '\r')"
if [ "$NAV" = 3 ]; then for i in $(seq 40); do R=$(timeout 10 adb shell 'cmd overlay enable-exclusive --category com.android.internal.systemui.navbar.threebutton && settings put secure navigation_mode 0 && cmd overlay list | grep navbar' 2>&1 | tr -d '\r' | tr '\n' ' '); case "$R" in *'[x] com.android.internal.systemui.navbar.threebutton'*) break;; esac; sleep 1; done; now "pulsanti: $R"; fi
look() { now "$1: $(timeout 20 adb shell 'uptime; pidof system_server surfaceflinger; dumpsys -t 5 meminfo 2>/dev/null | grep -E "Free RAM|Used RAM|Lost RAM"' 2>&1 | tr -d '\r' | tr '\n' ' ' | tr -s ' ')"; }
good=0; for i in $(seq 60); do if timeout 15 adb shell 'pm path android; settings get global device_name' 2>/dev/null | grep -q package:; then good=$((good+1)); else good=0; fi; [ $((i % 6)) = 1 ] && look "prova $i"; [ $good -ge 8 ] && break; sleep 4; done; look "stabile $good"
for i in 1 2 3 4; do R=$(timeout 400 adb install -g jw.apk 2>&1 | tr -d '\r' | head -4 | cut -c1-200); now "installazione: $R"; case "$R" in *Success*) break;; esac; look 'dopo'; sleep 25; done
if [[ "$R" != *Success* ]]; then
  R=$(timeout 400 adb install -g --no-streaming jw.apk 2>&1 | tr -d '\r' | head -4 | cut -c1-200); now "installazione in due passi: $R"
fi
now 'registro:'; timeout 60 adb logcat -b crash -d 2>/dev/null | tr -d '\r' | grep -E 'Abort message|Fatal signal|FATAL' | cut -c1-200 | tail -12; grep -iE 'feature|unknown|warn' emulator.log | cut -c1-200 | head -8
timeout 60 adb logcat -b all -d 2>/dev/null | tr -d '\r' | grep -E 'WATCHDOG|Watchdog.*(KILL|kill)|Fatal signal|FATAL EXCEPTION|lowmemorykiller: Kill|am_low_memory|Exit zygote|Zygote.*exited|system_server_start|boot_progress_start|sf_stop|SurfaceFlinger.*(died|restart)|servicemanager.*died|killing' | cut -c1-220 | head -50
tail -5 emulator.log | cut -c1-300
if [[ "$R" == *Success* ]]; then
  sed -i "s/part = part.replace(\"say('JW Library:'.*/part = part.replace(\"say('JW Library:', adb('install', '-g', 'jw.apk', t=240))\", 'pass')/" .github/prova-completa.py
  python .github/prova-completa.py prepara 2>&1 | tail -25 | cut -c1-200; now 'preparato'; python .github/prova-completa.py scrivi Una prova 2>&1 | tail -4 | cut -c1-200; python .github/prova-completa.py mostra Una prova 2>&1 | tail -3 | cut -c1-200; look 'fine'
fi
timeout 20 adb emu kill; sleep 5; echo ESITO
