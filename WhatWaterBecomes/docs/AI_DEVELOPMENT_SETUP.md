# AI 개발 환경 설정

2026-12-11(한국시간)에 WhatWaterBecomes의 열린 에디터와 로컬 CLI를 확인했다. Git 저장소 루트 아래 `WhatWaterBecomes/`가 `Assets`, `Packages`, `ProjectSettings`를 포함하는 Unity 프로젝트 루트다. 이 문서의 명령은 별도 안내가 없으면 Unity 프로젝트 루트에서 실행한다.

| 항목 | 기준 |
| --- | --- |
| Unity Editor | `6000.3.30f1 (2fdaaa454674)` |
| Unity CLI | macOS에서 검증한 `1.0.1` |
| Unity Pipeline | `com.unity.pipeline` `1.0.1`, Unity 패키지 레지스트리 |
| Unity Codex 플러그인 | `unity@unity-agent-plugin` `0.1.10-beta`, 사용자 범위 |
| 렌더 파이프라인 | URP `17.3.0`, 기본 에셋 `Assets/Game/Settings/PC_RPAsset.asset`, 품질 등급별 설정은 `ProjectSettings/QualitySettings.asset` |
| 입력 | Input System `1.20.1`, `activeInputHandler: 1` |

이미 설정된 Pipeline이 현재 에디터에서 응답하므로 이 패키지와 CLI 버전을 유지한다. Codex는 명시적 프로젝트 경로로 연결하는 CLI를 기본으로 사용한다. Unity 플러그인은 에디터 작업에 관한 스킬을 제공하고 에디터 제어 명령은 CLI에서 호출한다. 기존 사용자 MCP 등록은 보존한다. 이 프로젝트의 공통 연결에는 MCP 등록이 필요하지 않다.

## Mac 최초 설정

1. 저장소를 받은 뒤 Git 루트에서 `cd WhatWaterBecomes`를 실행한다. Codex에서도 이 폴더를 프로젝트로 열거나 실제 Git 저장소를 연 뒤 이 폴더를 도구의 작업 디렉터리로 사용한다.
2. `./Tools/AI/setup-macos.sh`를 실행한다. 도구를 준비하기 전 설치 상태만 보려면 `./Tools/AI/setup-macos.sh --check`를 실행한다. 사용자 계정 로그인이나 OS 승인이 요구되면 해당 앱에서 진행한 뒤 동일 명령을 다시 실행한다.
3. 스크립트가 기존 에디터를 찾으면 그 에디터에 연결한다. 직접 열어야 하는 경우 Unity Hub의 **Projects**에서 프로젝트 폴더를 추가하고 `ProjectSettings/ProjectVersion.txt`에 기록된 버전을 선택한다. 버전이 다르게 표시되면 열린 프로젝트 경로와 설치된 에디터 버전을 먼저 대조한다.
4. 패키지 복원과 임포트가 끝나면 아래 연결 확인 명령을 실행한다. 셸이 `unity`를 찾지 못하면 표준 설치 경로에 `~/.unity/env`가 있는지 확인하고 `. "$HOME/.unity/env"`를 실행하거나 실제 CLI 설치 폴더를 `PATH`에 추가한다. 처음 설치한 Codex 플러그인은 새 대화에서 Unity 스킬이 로드되는지 확인한다.

## Windows 최초 복원

1. Windows 네이티브 Codex와 Unity Hub를 준비한다. 저장소를 clone 또는 pull한 뒤 Git 루트에서 `Set-Location WhatWaterBecomes`를 실행한다.
2. PowerShell에서 `.\Tools\AI\setup-windows.ps1`을 실행한다. 도구 설치나 에디터 실행 없이 설치 상태만 보려면 `.\Tools\AI\setup-windows.ps1 -Check`를 실행한다. 명령이 `PATH`에 반영되지 않으면 PowerShell을 다시 연다. 스크립트가 `codex`를 찾지 못하면 네이티브 Codex CLI를 준비하거나 Codex 앱의 **Plugins**에서 Unity 플러그인을 설치한다. Unity와 Codex 로그인, 프로젝트 신뢰 설정, OS 확인 창은 해당 컴퓨터에서 처리한다.
3. 스크립트로 연결하기 어려워 직접 열어야 하는 경우 Unity Hub **Projects**에서 같은 폴더를 추가하고 `ProjectVersion.txt`의 버전으로 연다. 설치된 에디터의 버전과 프로젝트 기록을 대조하고 패키지 복원과 임포트가 끝날 때까지 기다린다.
4. PowerShell에서 아래 Windows 명령을 실행해 에디터와 콘솔을 확인한다. Windows 스크립트와 네이티브 에디터 연결의 실제 Windows 실행 여부는 [개발 상태](DEVELOPMENT_STATUS.md)에 기록한다.

두 스크립트는 자신의 위치를 기준으로 Unity 프로젝트 루트를 찾는다. 기록된 Unity 버전이 없으면 그 버전으로 설치하고, 로컬에 있는 적합한 CLI와 플러그인은 재사용한다. 프로젝트의 Pipeline 버전은 `manifest.json`과 `packages-lock.json`에서 확인하며 에디터가 해당 버전을 복원한다.

Codex CLI에서 `codex plugin list --marketplace unity-agent-plugin --json`으로 Unity 플러그인이 설치되어 활성화되었는지 확인한다.

## 재연결과 상태 확인

Mac에서 Unity 또는 Codex를 재시작했거나 pull한 후에는 프로젝트 루트에서 다음을 실행한다. Unity Hub에서 해당 버전으로 프로젝트를 열고 임포트가 완료되었는지 확인한 뒤 실행한다.

```sh
unity --version
unity pipeline editors --json
unity status --project-path "$PWD" --until-ready --timeout 30 --json
unity command --project-path "$PWD" --detail compact
unity command --project-path "$PWD" --json editor status
unity command --project-path "$PWD" --json scene list_open
unity command --project-path "$PWD" --json scene get_hierarchy
unity command --project-path "$PWD" --json script recompile_status
unity command --project-path "$PWD" --json console status
unity command --project-path "$PWD" --json console get --level warn --tail 20
```

Windows PowerShell에서는 경로 인자에 `(Get-Location).Path`를 전달한다.

```powershell
$projectRoot = (Get-Location).Path
unity --version
unity pipeline editors --json
unity status --project-path $projectRoot --until-ready --timeout 30 --json
unity command --project-path $projectRoot --detail compact
unity command --project-path $projectRoot --json editor status
unity command --project-path $projectRoot --json scene list_open
unity command --project-path $projectRoot --json scene get_hierarchy
unity command --project-path $projectRoot --json script recompile_status
unity command --project-path $projectRoot --json console status
```

`pipeline editors`의 목록에서 대상 프로젝트의 Pipeline이 응답하는지 확인한다. `status`의 `projectPath`, `version`, `state`를 대조하고 `ready`일 때 씬 및 콘솔을 확인한다. 에디터에 다른 작업이 진행 중이면 끝난 뒤 상태를 다시 조회한다. 설정 스크립트나 고정 도구 버전이 바뀐 pull 이후에는 사용 중인 운영체제의 스크립트를 다시 실행한다. 이미 열린 프로젝트에 두 번째 에디터를 시작하면 같은 프로젝트를 열 수 없으므로 기존 창을 대상으로 연결한다.

Unity CLI가 로그인을 요구하면 `unity auth login`으로 Unity에 로그인한 뒤 스크립트를 다시 실행한다. 설치된 단독 설치형 CLI의 버전이 호환 문제를 일으킬 때는 필요에 따라 `unity self-update --target 1.0.1`로 검증 버전을 선택하고 다시 실행한다.

연결은 되지만 명령이 실패하면 `unity command --project-path "$PWD" --detail compact`로 현재 명령 이름을 찾고 해당 명령에 `--help`를 붙여 인자를 확인한다. `editor status`는 Play Mode, 컴파일과 도메인 리로드 상태를 보여 준다. `script recompile_status`와 `console status`를 함께 확인하면 컴파일 실패와 일반 Console 메시지를 구분할 수 있다.

## Git 공유와 되돌리기

- 게임 소스, 에셋과 `.meta`, `Packages/manifest.json`, `Packages/packages-lock.json`, `ProjectSettings`, `AGENTS.md`, `docs`, `Tools/AI`를 Git으로 공유한다. 기존 Pipeline 항목은 패키지 레지스트리에서 복원된다.
- Unity Editor, CLI, Codex 플러그인과 계정 정보는 컴퓨터별로 유지한다. 사용자 범위 Codex 설정, 실행 파일, `Library`, `Temp`, `Logs`, `obj`, `UserSettings`, 연결 포트와 PID는 공유 대상에서 제외한다. 이 구성에는 프로젝트용 `.codex/config.toml`이 없다.
- Git에서 이번 변경만 되돌릴 때는 추가된 지침, 문서, 스크립트만 대상으로 삼는다. 에디터 버전, 렌더 파이프라인, 입력 설정과 기존 패키지 잠금 파일은 프로젝트의 기존 상태다.
- 사용자 범위에서 이번에 설치한 플러그인을 되돌리려면 `codex plugin remove unity@unity-agent-plugin`을 실행한다. 이 설정으로 추가한 마켓플레이스도 제거할 때는 `codex plugin marketplace remove unity-agent-plugin`을 실행한다. 설치 전에 만든 `config.toml` 사본은 기기별로 보관하며 이후 변경된 다른 사용자 설정에 영향을 주지 않도록 복원 범위를 확인한다.

공식 문서는 [Unity CLI](https://docs.unity.com/en-us/unity-cli), [Unity Pipeline](https://docs.unity.com/en-us/unity-cli/unity-pipeline/unity-pipeline-package), [Unity의 Codex 플러그인](https://docs.unity.com/en-us/ai/unity-plugin/codex)을 참고한다.
