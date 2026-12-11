#!/bin/bash
set -euo pipefail

fail() {
  printf '%s\n' "$*" >&2
  exit 1
}

check=false
case "${1:-}" in
  "") ;;
  --check) check=true ;;
  *) fail "사용법은 $0 [--check]입니다." ;;
esac
(( $# <= 1 )) || fail "사용법은 $0 [--check]입니다."
[[ "$(uname -s)" == Darwin ]] || fail "이 스크립트는 macOS에서 실행하세요."

project_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd -P)"
cd "$project_root"
[[ -d Assets && -f ProjectSettings/ProjectVersion.txt && -f Packages/manifest.json &&
   -f Packages/packages-lock.json ]] || fail "Unity 프로젝트 파일을 찾을 수 없습니다."

# 프로젝트로 검증한 CLI 버전. 이미 설치된 CLI는 그대로 사용한다.
cli_pin=1.0.1
editor_version="$(awk '/^m_EditorVersion:/ { print $2 }' ProjectSettings/ProjectVersion.txt)"
editor_revision="$(awk -F '[()]' '/^m_EditorVersionWithRevision:/ { print $2 }' ProjectSettings/ProjectVersion.txt)"
[[ "$editor_version" =~ ^[0-9]+\.[0-9]+\.[0-9]+[abfp][0-9]+$ &&
   "$editor_revision" =~ ^[a-f0-9]+$ ]] || fail "ProjectVersion.txt에서 정확한 에디터 버전과 리비전을 읽을 수 없습니다."

# macOS에 포함된 JavaScript 런타임으로 JSON을 읽어 별도 파서를 설치하지 않는다.
json_value() {
  /usr/bin/osascript -l JavaScript -e "function run(args) { var data = JSON.parse(args[0]); return ($1); }" -- "${@:2}"
}

pipeline_version="$(json_value 'data.dependencies["com.unity.pipeline"] || ""' "$(cat Packages/manifest.json)")"
locked_version="$(json_value '(data.dependencies["com.unity.pipeline"] || {}).version || ""' "$(cat Packages/packages-lock.json)")"
[[ -n "$pipeline_version" && "$pipeline_version" == "$locked_version" ]] ||
  fail "manifest.json과 packages-lock.json에서 같은 Unity Pipeline 버전을 찾을 수 없습니다."
printf '프로젝트 %s\n에디터 %s (%s) · Pipeline %s\n' "$project_root" "$editor_version" "$editor_revision" "$pipeline_version"

unity_bin="$(command -v unity || true)"
unity_default="${UNITY_CLI_HOME:-$HOME/.unity}/bin/unity"
if [[ -z "$unity_bin" && -x "$unity_default" ]]; then
  unity_bin="$unity_default"
fi
if [[ -z "$unity_bin" ]]; then
  "$check" && fail "Unity CLI가 없습니다. 설치하려면 --check 없이 다시 실행하세요."
  curl -fsSL https://unity.com/install.sh |
    UNITY_CLI_SKIP_SETUP=1 UNITY_CLI_VERSION="$cli_pin" /bin/bash
  unity_bin="$unity_default"
fi
[[ -x "$unity_bin" ]] || fail "Unity CLI 실행 파일을 찾을 수 없습니다. Unity CLI가 설치된 폴더를 PATH에 추가하세요."
cli_version="$("$unity_bin" --version)"
printf 'Unity CLI %s (검증 기준 %s)\n' "$cli_version" "$cli_pin"

run_unity() {
  "$unity_bin" --no-banner --no-pager "$@"
}

plugin_id='unity@unity-agent-plugin'
codex_bin="$(command -v codex || true)"
for candidate in "$HOME/.local/bin/codex" "/Applications/ChatGPT.app/Contents/Resources/codex-cli/bin/codex"; do
  if [[ -z "$codex_bin" && -x "$candidate" ]]; then
    codex_bin="$candidate"
  fi
done
plugin_ready=false
if [[ -n "$codex_bin" ]]; then
  plugins="$("$codex_bin" plugin list --marketplace unity-agent-plugin --json)"
  plugin_state="$(json_value '
    (data.installed.filter(function (item) { return item.pluginId === args[1] && item.installed; })
      .map(function (item) { return item.enabled ? "enabled" : "disabled"; })[0]) || "missing"
    ' "$plugins" "$plugin_id")"
  if [[ "$plugin_state" == enabled ]]; then
    plugin_ready=true
    printf 'Unity Codex 플러그인 활성화 확인\n'
  elif [[ "$plugin_state" == disabled ]]; then
    printf 'Unity Codex 플러그인이 비활성화되어 있습니다. 사용하려면 Codex의 Plugins 설정에서 활성화하세요.\n' >&2
  elif "$check"; then
    printf 'Unity Codex 플러그인이 없습니다. 설치하려면 --check 없이 다시 실행하세요.\n' >&2
  else
    codex_config="${CODEX_HOME:-$HOME/.codex}/config.toml"
    if [[ -f "$codex_config" ]]; then
      backup_dir="$(mktemp -d "${TMPDIR:-/tmp}/unity-codex-config.XXXXXXXX")"
      cp -p "$codex_config" "$backup_dir/config.toml"
      chmod 600 "$backup_dir/config.toml"
      printf '원본 Codex 설정 백업 %s\n' "$backup_dir/config.toml"
    fi
    markets="$("$codex_bin" plugin marketplace list --json)"
    registered="$(json_value 'data.marketplaces.some(function (market) { return market.name === "unity-agent-plugin"; })' "$markets")"
    if [[ "$registered" != true ]]; then
      "$codex_bin" plugin marketplace add Unity-Technologies/unity-agent-plugin
    fi
    "$codex_bin" plugin add "$plugin_id"
    plugin_ready=true
    printf '새 Codex 대화에서 /unity: 명령 목록을 확인하세요.\n'
  fi
else
  printf 'Codex CLI를 PATH에 추가한 뒤 이 스크립트를 다시 실행해 Unity 플러그인을 확인하세요.\n' >&2
fi

live_editors="$(run_unity --json pipeline editors)"
editor_running="$(json_value 'data.data.instances.some(function (item) { return item.isRunning && item.projectPath === args[1]; })' "$live_editors" "$project_root")"

lock="$project_root/Temp/UnityLockfile"
if [[ "$editor_running" == false && -e "$lock" ]] && /usr/sbin/lsof -t -- "$lock" >/dev/null 2>&1; then
  editor_running=true
fi

if [[ "$editor_running" == false ]]; then
  editor_list="$(run_unity --json editors --installed)"
  editor_installed="$(json_value 'data.data.items.some(function (item) { return item.version === args[1]; })' "$editor_list" "$editor_version")"
  if "$check"; then
    printf '에디터 설치 감지 %s · 현재 프로젝트 연결 미확인\n' "$editor_installed"
    fail "프로젝트를 열고 연결을 검증하려면 --check 없이 다시 실행하세요."
  fi
  if [[ "$editor_installed" == false ]]; then
    run_unity install "$editor_version" --changeset "$editor_revision"
  fi
  run_unity open "$project_root" --editor-version "$editor_version"
fi

status_options=()
if ! "$check"; then
  status_options=(--until-ready --timeout 300)
fi
if ! live_status="$(run_unity --json status --project-path "$project_root" ${status_options[@]+"${status_options[@]}"})"; then
  if [[ -n "$live_status" ]]; then
    json_value '(data.errors || []).map(function (item) { return item.message; }).join("\n")' "$live_status" >&2
  fi
  fail "에디터에서 Unity 로그인, 패키지 임포트 또는 표시된 대화상자를 확인한 뒤 다시 실행하세요."
fi
live_version="$(json_value '(data.data.instances.find(function (item) { return item.projectPath === args[1]; }) || {}).editorVersion || ""' "$live_status" "$project_root")"
[[ "$live_version" == "$editor_version" ]] ||
  fail "열린 에디터 버전(${live_version:-미확인})이 프로젝트 기록($editor_version)과 일치하는지 확인하세요."
live_state="$(json_value '(data.data.instances.find(function (item) { return item.projectPath === args[1]; }) || {}).state || ""' "$live_status" "$project_root")"
[[ "$live_state" == ready || "$live_state" == playing ]] || fail "에디터 상태가 ${live_state:-미확인}입니다. 임포트 및 컴파일이 끝나면 다시 실행하세요."

live_editors="$(run_unity --json pipeline editors)"
live_pipeline="$(json_value '(data.data.instances.find(function (item) { return item.isRunning && item.projectPath === args[1]; }) || {}).pipelineVersion || ""' "$live_editors" "$project_root")"
[[ "$live_pipeline" == "$pipeline_version" ]] ||
  fail "에디터에서 Pipeline $pipeline_version 임포트 및 컴파일을 확인한 뒤 다시 실행하세요."

if ! editor_status="$(run_unity --json command --project-path "$project_root" editor status)"; then
  fail "Unity 에디터 상태를 읽지 못했습니다. 에디터에서 임포트와 컴파일을 확인한 뒤 다시 실행하세요."
fi
editor_ready="$(json_value 'data.compiling === false && data.domainReloadInProgress === false' "$editor_status")"
[[ "$editor_ready" == true ]] ||
  fail "에디터의 임포트 또는 스크립트 컴파일이 진행 중입니다. 완료 후 다시 실행하세요."
run_unity status --project-path "$project_root"
"$plugin_ready" || fail "Unity 연결은 확인했습니다. Codex 플러그인 확인을 완료한 뒤 다시 실행하세요."
