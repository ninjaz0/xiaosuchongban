#!/bin/sh
set -eu
if [ "$#" -ne 2 ]; then
    echo "Usage: check-content.sh <Content directory> <synthetic verification corpus directory>" >&2
    exit 2
fi
root=$(CDPATH= cd -- "$(dirname -- "$0")/../.." && pwd)
scripting=${UNITY_SCRIPTING_DIR:-/Applications/Unity/Hub/Editor/6000.3.28f1/Unity.app/Contents/Resources/Scripting}
build=$(mktemp -d)
trap 'rm -rf "$build"' EXIT
sdk="$scripting/NetCoreRuntime/dotnet"
"$sdk" "$scripting/DotNetSdkRoslyn/csc.dll" -nologo -langversion:9 -target:exe -nostdlib \
  -reference:"$scripting/NetStandard/ref/2.1.0/netstandard.dll" -out:"$build/CheckContent.dll" \
  "$root"/Assets/_Project/Core/*.cs "$root"/Assets/_Project/Core/Companion/*.cs \
  "$root"/Assets/_Project/CompanionAI/LLM/*.cs "$root"/Assets/_Project/CompanionAI/Orchestrator/*.cs \
  "$root/Tools/BackendTests/CheckContent.cs"
cat > "$build/CheckContent.runtimeconfig.json" <<'JSON'
{"runtimeOptions":{"tfm":"net6.0","framework":{"name":"Microsoft.NETCore.App","version":"6.0.0"}}}
JSON
"$sdk" "$build/CheckContent.dll" "$1" "$2"
