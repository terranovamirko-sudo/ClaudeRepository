# Temporary: starts Google's Android 17 emulator on the Windows test machine and prepares JW Library in it.
SDK=$(cygpath -u "$ANDROID_HOME"); export PATH="$SDK/platform-tools:$SDK/emulator:$PATH" ANDROID_AVD_HOME="$(cygpath -w "$RUNNER_TEMP")\\avd"; mkdir -p "$RUNNER_TEMP/avd"
now() { echo "[tel $(date +%T)] $*"; }
now "sdk: $(ls "$SDK" | tr '\n' ' ') ; strumenti: $(ls "$SDK/cmdline-tools" | tr '\n' ' ')"; df -h | cat; T=$(ls -d "$SDK"/cmdline-tools/*/bin | tail -1)
curl -sSL -o jw.apk https://cfp2.jw-cdn.org/a/4e11804/16/o/jwlb_E.apk &
(yes | "$T/sdkmanager.bat" --install "$IMG" emulator platform-tools 2>&1 | tail -1 | cut -c1-200); wait; now "scaricato: $(ls -la jw.apk)"
"$SDK/emulator/emulator.exe" -accel-check 2>&1 | tail -4
if ! "$SDK/emulator/emulator.exe" -accel-check > /dev/null 2>&1; then
  (yes | "$T/sdkmanager.bat" --install 'extras;google;Android_Emulator_Hypervisor_Driver' 2>&1 | tail -2)
  (cd "$SDK/extras/google/Android_Emulator_Hypervisor_Driver" && ls && cmd //c silent_install.bat 2>&1 | tail -6); "$SDK/emulator/emulator.exe" -accel-check 2>&1 | tail -4
fi
"$T/avdmanager.bat" list device -c | tr -d '\r' | tr '\n' ' '; DEV=$("$T/avdmanager.bat" list device -c | tr -d '\r' | grep -xE 'small_phone|medium_phone' | tail -1)
echo no | "$T/avdmanager.bat" create avd -n prova -k "$IMG" -d "${DEV:-pixel_5}" 2>&1 | tail -1; now "modello ${DEV:-pixel_5}"
"$SDK/emulator/emulator.exe" -avd prova -no-window -gpu swiftshader_indirect -no-snapshot -noaudio -no-boot-anim -memory $MEM -cores $CORES > emulator.log 2>&1 &
for i in $(seq 240); do [ "$(timeout 10 adb shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')" = 1 ] && break; sleep 3; done
now "acceso: $(timeout 10 adb shell getprop sys.boot_completed 2>&1 | tr -d '\r')"; tail -2 emulator.log | cut -c1-300
for i in $(seq 100); do timeout 10 adb shell 'pm path android; settings get global device_name' 2>/dev/null | grep -q package: && break; sleep 3; done; sleep 30; now "risponde: $(timeout 10 adb shell 'uptime; pm path android' 2>&1 | tr -d '\r' | tr '\n' ' ')"
for i in $(seq 60); do R=$(timeout 10 adb shell 'cmd overlay enable-exclusive --category com.android.internal.systemui.navbar.threebutton && settings put secure navigation_mode 0 && cmd overlay list | grep navbar' 2>&1 | tr -d '\r' | tr '\n' ' '); case "$R" in *'[x] com.android.internal.systemui.navbar.threebutton'*) break;; esac; sleep 2; done; now "pulsanti: $R" # with gestures the screen of version 17 crashes again and again on this machine
K=0; for i in $(seq 100); do timeout 10 adb shell pm path android 2>/dev/null | grep -q package: && K=$((K+1)) || K=0; [ $K -ge 10 ] && break; sleep 3; done; now "stabile: $K"
powershell -NoProfile -Command "Get-Process qemu* | ForEach-Object { \$_.PriorityClass = 'BelowNormal'; \$_.Name + ' ' + \$_.PriorityClass + ' ' + [int](\$_.WorkingSet64 / 1MB) + ' MB' }"
for i in 1 2 3; do python .github/prova-completa.py prepara; R=$?; [ $R = 0 ] && break; done; echo $R > "$RUNNER_TEMP/telefono-pronto"
wait
