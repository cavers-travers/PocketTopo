#!/bin/bash
# Builds the APK. Usage (Git Bash): bash Android/build.sh -c Release
# The .NET SDK with the Android workload is taken from ../../tools/dotnet (or $DOTNET_ROOT),
# the Android SDK from $ANDROID_SDK and the JDK from $ANDROID_JDK.
P="$(cd "$(dirname "$0")/../.." && pwd -W)"
export DOTNET_ROOT="${DOTNET_ROOT:-$P/tools/dotnet}" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_CLI_HOME="${DOTNET_CLI_HOME:-$P/tools/home}"
cd "$(dirname "$0")/App" || exit 1
"$DOTNET_ROOT/dotnet.exe" build -nologo -v q "$@" \
  -p:AndroidSdkDirectory="${ANDROID_SDK:-C:/Users/$USERNAME/AppData/Local/Android/Sdk}" \
  -p:JavaSdkDirectory="${ANDROID_JDK:-C:/Program Files/Android/Android Studio/jbr}"
