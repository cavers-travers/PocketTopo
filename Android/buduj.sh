#!/bin/bash
# Buduje APK. Uzycie (Git Bash): bash buduj.sh -c Release
P="$(cd "$(dirname "$0")/../.." && pwd -W)"
export DOTNET_ROOT="$P/narzedzia/dotnet" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_HOME="$P/narzedzia/home"
cd "$(dirname "$0")/Aplikacja" || exit 1
"$DOTNET_ROOT/dotnet.exe" build -nologo -v q "$@" \
  -p:AndroidSdkDirectory="${ANDROID_SDK:-C:/Users/$USERNAME/AppData/Local/Android/Sdk}" \
  -p:JavaSdkDirectory="${ANDROID_JDK:-C:/Program Files/Android/Android Studio/jbr}"
