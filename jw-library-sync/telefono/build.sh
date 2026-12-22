#!/bin/bash
# Builds the helper app into ../programma/telefono.apk: ./build.sh [keystore]
# Needs (Debian/Ubuntu): openjdk, android-sdk-platform-23, dalvik-exchange, aapt, zipalign, apksigner
set -e
cd "$(dirname "$0")"; export JAVA_TOOL_OPTIONS= _JAVA_OPTIONS=
SDK=/usr/lib/android-sdk/platforms/android-23/android.jar; OUT=${OUT:-build}; KEY=${1:-$OUT/key.jks}
rm -rf "$OUT/classes" "$OUT/stubs"; mkdir -p "$OUT/classes" "$OUT/stubs"
javac -nowarn -source 8 -target 8 -bootclasspath "$SDK" -d "$OUT/stubs" $(find stubs -name '*.java') 2>&1 | grep -vE 'warning|^Note' || true
javac -nowarn -source 8 -target 8 -bootclasspath "$OUT/stubs:$SDK" -d "$OUT/classes" src/jwlsync/*.java 2>&1 | grep -vE 'warning|^Note' || true
dalvik-exchange --dex --min-sdk-version=26 --output="$OUT/classes.dex" "$OUT/classes"
aapt package -f -M AndroidManifest.xml -I "$SDK" -F "$OUT/helper.unsigned.apk"
(cd "$OUT" && aapt add helper.unsigned.apk classes.dex > /dev/null)
zipalign -f 4 "$OUT/helper.unsigned.apk" "$OUT/helper.aligned.apk"
[ -f "$KEY" ] || keytool -genkeypair -keystore "$KEY" -storepass android -keypass android -alias key -keyalg RSA -keysize 2048 -validity 20000 -dname "CN=Sincronizzazione JW Library" 2>/dev/null
apksigner sign --ks "$KEY" --ks-pass pass:android --key-pass pass:android --min-sdk-version 30 --v4-signing-enabled false --out ../programma/telefono.apk "$OUT/helper.aligned.apk"
ls -la ../programma/telefono.apk
