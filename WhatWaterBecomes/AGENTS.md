# WhatWaterBecomes 개발 지침

이 폴더가 `Assets`, `Packages`, `ProjectSettings`가 있는 Unity 프로젝트 루트다. Git 저장소의 최상위 폴더에서 시작할 때는 `WhatWaterBecomes`로 이동한다. 도구의 대상은 이 프로젝트의 절대 경로로 지정한다.

## 프로젝트 설정 확인

- 에디터 버전과 리비전은 `ProjectSettings/ProjectVersion.txt`에서 확인한다. 열린 에디터가 같은 버전과 실제 경로를 보고하는지 `unity status`로 확인한다.
- 렌더 파이프라인은 `Packages/manifest.json`과 `Packages/packages-lock.json`의 URP 버전, `ProjectSettings/GraphicsSettings.asset`의 기본 렌더 파이프라인 에셋, `ProjectSettings/QualitySettings.asset`의 품질 등급별 재정의를 함께 확인한다.
- 입력 방식은 `ProjectSettings/ProjectSettings.asset`의 `activeInputHandler`와 `Packages/manifest.json`의 `com.unity.inputsystem`을 확인한다.

## 에디터 작업

Unity CLI와 프로젝트에 고정된 Unity Pipeline을 사용한다. macOS에서는 Unity 프로젝트 루트에서 `cd -P .`을 실행해 아래 `"$PWD"`가 실제 경로를 가리키게 한다. PowerShell에서는 `"$($PWD.Path)"`를 사용한다. 사용자별 준비와 실패 진단은 [AI 개발 환경 설정](docs/AI_DEVELOPMENT_SETUP.md)을 참고한다.

```sh
unity status --project-path "$PWD" --json
unity command --project-path "$PWD" --detail compact
unity command --project-path "$PWD" --json editor status
unity command --project-path "$PWD" --json scene list_open
unity command --project-path "$PWD" --json console status
```

에디터가 백그라운드에 있으면 자동 새로고침이 켜져 있어도 임포트가 늦어질 수 있다. 디스크에서 수정한 에셋이 아직 반영되지 않았으면 대상 에디터의 편집 모드와 미저장 상태를 확인한 뒤 다음 명령으로 새로고침한다. 사용자 작업과 충돌할 경우 현재 상태를 유지하고 확인하지 못한 항목을 알린다.

```sh
unity command --project-path "$PWD" --caller plugin --skill unity-pipeline script eval 'UnityEditor.AssetDatabase.Refresh();'
```

구현 후 `editor status`로 컴파일과 도메인 리로드가 끝났는지 확인한다. 필요하면 `script recompile`을 호출하고 `script recompile_status`가 `completed` 또는 `up_to_date`가 될 때까지 확인한다. `console status`와 `console get --level warn --tail 20`으로 에러와 경고를 확인하고 작업 전부터 있던 항목을 기록한다. 실행 동작을 확인할 때는 열려 있는 씬과 활성 씬, 미저장 상태, Play Mode 상태를 먼저 확인한다. 임시 검증은 별도 씬이나 에셋에서 진행하고 종료 후 이번 작업에서 만든 항목을 정리한다. 깨끗한 상태에서 전환한 씬 구성과 활성 씬을 복원한다.

## 소스와 에셋

- 작업 전 Git 상태와 해당 디렉터리의 지침을 읽고 주변 코드의 스타일과 프로젝트 관례를 따른다.
- 기존 Git 변경, 에셋, 열린 씬, 사용자 편집과 Play Mode 세션을 보존한다. 에셋을 이동하거나 이름을 바꿀 때 Unity의 에셋 이동 기능 또는 `.meta` 파일의 동반 이동을 사용해 GUID와 참조를 유지한다.
- 구현 결과에는 직접 성공한 확인, 실패한 확인, 실행하지 않은 확인을 근거와 함께 적는다. 다음 작업자가 이어받아야 할 결정과 검증 상태는 [개발 상태](docs/DEVELOPMENT_STATUS.md)에 갱신한다.
