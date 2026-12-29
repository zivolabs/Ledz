#!/bin/sh
# SPDX-License-Identifier: GPL-2.0-only
# Monta a aplicação do Android em fone/pronto/ledz.apk, sem Gradle nem bibliotecas.
# No Ubuntu: apt install aapt apksigner zipalign dalvik-exchange libandroid-23-java openjdk-17-jdk-headless
#   CHAVE=ledz.jks SENHA=... fone/android/montar.sh
# Sem CHAVE, cria uma chave de teste. Uma aplicação assinada com outra chave não atualiza a que
# já está instalada: a chave definitiva nunca vai para o repositório e tem de ficar bem guardada.
set -e
cd "$(dirname "$0")"
J=${ANDROID_JAR:-/usr/lib/android-sdk/platforms/android-23/android.jar}
T=$(mktemp -d); trap 'rm -rf "$T"' EXIT
if [ -z "$CHAVE" ]; then
  CHAVE=${XDG_CACHE_HOME:-$HOME/.cache}/ledz-teste.jks; SENHA=ledz-teste; mkdir -p "$(dirname "$CHAVE")"
  [ -f "$CHAVE" ] || keytool -genkeypair -keystore "$CHAVE" -storepass "$SENHA" -keypass "$SENHA" -alias ledz -keyalg RSA -keysize 3072 -validity 10000 -dname "CN=ledz teste"
fi
mkdir "$T/gen" "$T/classes"
aapt package -f -m -J "$T/gen" -M AndroidManifest.xml -S res -I "$J" -F "$T/a.apk"
# Classe do Android 8 que falta no android.jar 23: só para compilar, não vai na aplicação.
mkdir -p "$T/falta/android/webkit"; echo "package android.webkit; public abstract class RenderProcessGoneDetail {}" > "$T/falta/android/webkit/RenderProcessGoneDetail.java"
javac -nowarn -encoding UTF-8 -source 8 -target 8 -bootclasspath "$J" -d "$T/classes" "$T"/gen/com/zivolabs/ledz/R.java java/com/zivolabs/ledz/*.java "$T/falta/android/webkit/RenderProcessGoneDetail.java"
rm -r "$T/classes/android"
dalvik-exchange --dex --min-sdk-version=24 --output="$T/classes.dex" "$T/classes"
(cd "$T" && aapt add a.apk classes.dex >/dev/null)
zipalign -f 4 "$T/a.apk" "$T/b.apk"
SENHA=$SENHA apksigner sign --ks "$CHAVE" --ks-pass env:SENHA --v4-signing-enabled false --out ../pronto/ledz.apk "$T/b.apk"
apksigner verify --min-sdk-version 24 ../pronto/ledz.apk
ls -l ../pronto/ledz.apk
