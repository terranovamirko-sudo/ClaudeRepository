# Temporary: starts Google's Android 17 emulator on the Windows test machine and prepares JW Library in it.
SDK=$(cygpath -u "$ANDROID_HOME"); export PATH="$SDK/platform-tools:$SDK/emulator:$PATH" ANDROID_AVD_HOME="$(cygpath -w "$RUNNER_TEMP")\\avd"; mkdir -p "$RUNNER_TEMP/avd"
now() { echo "[tel $(date +%T)] $*"; }
now "sdk: $(ls "$SDK" | tr '\n' ' ') ; strumenti: $(ls "$SDK/cmdline-tools" | tr '\n' ' ')"; df -h | cat; T=$(ls -d "$SDK"/cmdline-tools/*/bin | tail -1); IMG='system-images;android-36;google_apis;x86_64' # with version 17 the emulator itself is not stable on this machine
curl -sSL -o jw.apk https://cfp2.jw-cdn.org/a/4e11804/16/o/jwlb_E.apk &
(yes | "$T/sdkmanager.bat" --install "$IMG" emulator platform-tools 2>&1 | tail -1 | cut -c1-200); wait; now "scaricato: $(ls -la jw.apk)"
"$SDK/emulator/emulator.exe" -accel-check 2>&1 | tail -4
if ! "$SDK/emulator/emulator.exe" -accel-check > /dev/null 2>&1; then
  (yes | "$T/sdkmanager.bat" --install 'extras;google;Android_Emulator_Hypervisor_Driver' 2>&1 | tail -2)
  (cd "$SDK/extras/google/Android_Emulator_Hypervisor_Driver" && ls && cmd //c silent_install.bat 2>&1 | tail -6); "$SDK/emulator/emulator.exe" -accel-check 2>&1 | tail -4
fi
"$T/avdmanager.bat" list device -c | tr -d '\r' | tr '\n' ' '; DEV=$("$T/avdmanager.bat" list device -c | tr -d '\r' | grep -xE 'small_phone|medium_phone' | tail -1)
echo no | "$T/avdmanager.bat" create avd -n prova -k "$IMG" -d "${DEV:-pixel_5}" 2>&1 | tail -1; now "modello ${DEV:-pixel_5}"
"$SDK/emulator/emulator.exe" -avd prova -no-window -gpu swiftshader_indirect -no-snapshot -noaudio -no-boot-anim -memory 6144 -cores 4 > emulator.log 2>&1 &
for i in $(seq 240); do [ "$(timeout 10 adb shell getprop sys.boot_completed 2>/dev/null | tr -d '\r')" = 1 ] && break; sleep 3; done
now "acceso: $(timeout 10 adb shell getprop sys.boot_completed 2>&1 | tr -d '\r')"; tail -2 emulator.log | cut -c1-300
for i in $(seq 100); do timeout 10 adb shell 'pm path android; settings get global device_name' 2>/dev/null | grep -q package: && break; sleep 3; done; sleep 30; now "risponde: $(timeout 10 adb shell 'uptime; pm path android' 2>&1 | tr -d '\r' | tr '\n' ' ')"
python .github/prova-completa.py prepara; echo $? > "$RUNNER_TEMP/telefono-pronto"
wait
