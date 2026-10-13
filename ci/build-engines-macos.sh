#!/usr/bin/env bash
set -euo pipefail
repo_root="$(cd "$(dirname "$0")/.." && pwd)"
unity_editor="${UNITY_EDITOR_PATH:-}"
unreal_root="${UNREAL_ENGINE_ROOT:-}"
unreal_project="${GAMESHIELD_UNREAL_TEST_PROJECT:-}"
while [[ $# -gt 0 ]]; do
  case "$1" in
    --unity) unity_editor="$2"; shift 2 ;;
    --unreal) unreal_root="$2"; shift 2 ;;
    --unreal-test-project) unreal_project="$2"; shift 2 ;;
    *) echo "Unknown option: $1" >&2; exit 1 ;;
  esac
done
if [[ "$(uname -s)" != Darwin || ( -z "$unity_editor" && -z "$unreal_root" ) ]]; then
  echo 'Run on macOS and supply --unity <editor-executable> or --unreal <engine-root>.' >&2
  exit 1
fi
"$repo_root/ci/build-native-macos.sh"
build_directory="$(mktemp -d "${TMPDIR:-/tmp}/gameshield-engines.XXXXXX")"
if [[ -n "$unity_editor" ]]; then
  project="$build_directory/UnityChecks"
  mkdir -p "$project/Assets" "$project/Packages" "$project/ProjectSettings"
  python3 - "$project" "$repo_root" <<'PY'
import json
from pathlib import Path
import sys
project, repo = map(Path, sys.argv[1:])
(project / 'Packages/manifest.json').write_text(json.dumps({
    'dependencies': {'com.unity.test-framework': '1.1.33', 'com.gameshield.runtime': 'file:' + str(repo / 'runtime-sdk/unity/com.gameshield.runtime')},
    'testables': ['com.gameshield.runtime'],
}))
PY
  results="$build_directory/unity-results.xml"
  "$unity_editor" -batchmode -nographics -projectPath "$project" -runTests -testPlatform EditMode -testResults "$results" -logFile "$build_directory/unity.log"
  python3 - "$results" <<'PY'
import sys
import xml.etree.ElementTree as ET
root = ET.parse(sys.argv[1]).getroot()
assert int(root.get('failed', '0')) == 0 and int(root.get('passed', '0')) > 0, 'Unity failed or no tests ran'
PY
fi
if [[ -n "$unreal_root" ]]; then
  "$unreal_root/Engine/Build/BatchFiles/RunUAT.sh" BuildPlugin \
    "-Plugin=$repo_root/runtime-sdk/unreal/GameShield/GameShield.uplugin" "-Package=$build_directory/UnrealPlugin" -TargetPlatforms=Mac
  if [[ -n "$unreal_project" ]]; then
    reports="$build_directory/unreal-reports"
    "$unreal_root/Engine/Binaries/Mac/UnrealEditor.app/Contents/MacOS/UnrealEditor" "$unreal_project" \
      '-ExecCmds=Automation RunTests GameShield' '-TestExit=Automation Test Queue Empty' \
      "-ReportExportPath=$reports" -unattended -nullrhi -nosplash
    python3 - "$reports/index.json" <<'PY'
import json
from pathlib import Path
import sys
value = json.loads(Path(sys.argv[1]).read_text())
assert value.get('failed', 0) == 0 and value.get('succeeded', 0) + value.get('succeededWithWarnings', 0) > 0, 'Unreal failed or no tests ran'
PY
  else
    echo 'Unreal automation not run; provide a compiled host containing this plugin.'
  fi
fi
echo "Engine output: $build_directory"
