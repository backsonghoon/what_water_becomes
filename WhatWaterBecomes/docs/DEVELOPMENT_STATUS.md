# 개발 상태

## 2026-12-11 Game 폴더 통합

기존 에셋 폴더 14개를 `Assets/Game` 아래로 옮겼다. 프로젝트 에셋은 `Assets/Game`의 유형별 폴더에 추가하고, 별도로 구분할 외부 에셋은 `Assets` 아래에 배치할 수 있다. 파일 54개를 대조해 폴더와 에셋의 기존 GUID, `.gitkeep`을 보존했음을 확인했다.

빌드 설정과 프로젝트 템플릿의 기본 씬을 `Assets/Game/Scenes/SampleScene.unity`로 변경했다. URP 안내 스크립트의 레이아웃 로드 및 정리 경로도 `Assets/Game/TutorialInfo`를 가리킨다. 설정을 저장하는 동안 추가된 App UI 기본값은 이전 값으로 복원했다.

도메인 리로드 이후 Unity 에디터에서 활성 씬과 빌드 씬, 전역 입력, 품질 등급별 URP 에셋, 볼륨 프로필, URP 안내 에셋의 참조를 확인했다. 최종 컴파일이 완료됐고 Console의 오류와 경고는 각각 0건이었다. 작업 중 기존 유형의 Unity AI 계정 API 지연 경고가 한 차례 기록됐다. Play Mode와 플레이어 빌드는 실행하지 않았다.

## 2026-12-11 에셋 유형별 폴더 정리 (Game 폴더 통합 전)

프로젝트 전역 입력 액션은 `Assets/Input`에, URP 템플릿 안내 에셋은 `Assets/Documentation`에 둔다. 템플릿 편집기의 레이아웃 및 정리 경로는 `Assets/TutorialInfo`를 사용한다. 씬은 `Assets/Scenes`, 렌더링 설정과 볼륨 프로필은 `Assets/Settings`에 둔다.

새 게임 에셋의 경로는 `Assets/Prefabs`, `Assets/Models`, `Assets/Textures`, `Assets/Materials`, `Assets/Shaders`, `Assets/Scripts`, `Assets/Animations`, `Assets/Audio`, `Assets/UI`로 나눈다. 비어 있는 폴더는 내부의 `.gitkeep`과 Unity가 생성한 폴더 `.meta`로 Git에서 유지한다.

Unity 에디터의 에셋 이동 기능으로 에셋 2개를 옮겼다. 기존 에셋과 메타데이터 파일 34개가 이동 전과 바이트 단위로 일치했고, `ProjectSettings`와 `Packages`에 Git 변경이 없었다. 열린 에디터에서 입력 액션의 프로젝트 참조, 안내 에셋의 스크립트와 아이콘 참조, 빌드 씬, 기본 URP 에셋과 볼륨 프로필을 확인했다. 활성 `SampleScene`에 미저장 변경이 없었고 Console 오류 0건과 기존 Unity AI 계정 API 경고 1건을 확인했다. Play Mode와 플레이어 빌드는 실행하지 않았다.

## 2026-12-11 AI 개발 환경

WhatWaterBecomes 프로젝트는 Unity `6000.3.30f1 (2fdaaa454674)`와 공식 Unity CLI/Pipeline `1.0.1` 조합을 사용한다. 패키지 레지스트리에서 복원되는 기존 Pipeline 고정을 유지했다. 작업 범위와 연결 방법은 [AI 개발 환경 설정](AI_DEVELOPMENT_SETUP.md)을 참고한다.

| 항목 | 결과 | 근거 |
| --- | --- | --- |
| Mac 에디터 연결 및 대상 확인 | 성공 | 실행 중인 에디터, `ProjectVersion.txt`, CLI의 프로젝트 경로와 `6000.3.30f1`가 일치했다. |
| 씬 및 Hierarchy 조회 | 성공 | 활성 씬 `Assets/Scenes/SampleScene.unity`, 루트 `Main Camera`, `Directional Light`, `Global Volume`을 조회했다. |
| 명령 목록 및 Console 조회 | 성공 | 184개 명령을 조회했다. 기존 Unity AI 계정 API 지연 경고를 확인했다. |
| 초기 Play Mode 상태 명령 | 실패 | `editor.playmode status`가 제공되지 않아 Console 오류 기록이 생겼다. `editor status`로 다시 조회해 현재 버전의 명령을 확인했다. |
| 파일 쓰기와 정리 | 성공 | 임시 텍스트 에셋을 만든 뒤 이름을 바꾸고 내용을 조회했다. 이름 변경 후 GUID와 `.meta` 내용이 동일했고 삭제 후 에디터 조회와 디스크에서 모두 사라졌다. |
| 임포트와 컴파일 | 성공 | 초기 임포트 완료 상태를 확인했다. 검증 중 도메인 리로드 후 CLI가 다시 연결되었고 재컴파일 뒤 에디터가 `ready`로 돌아왔다. 새 C# 컴파일 오류가 없었다. |
| Play Mode와 Game View | 성공 | 별도 임시 씬에서 Play Mode 진입과 종료, `capture game_view`의 화면 캡처 PNG(480×270)를 확인했다. 임시 씬과 `.meta`를 정리하고 처음과 같은 `SampleScene` 한 개가 활성 상태로 열려 있으며 미저장 변경이 없음을 확인했다. |
| Unity Codex 플러그인 | 성공 | `0.1.10-beta`를 사용자 범위에 추가했다. 새 Codex 세션의 스킬 목록에서 `unity:using-unity`가 활성 상태임을 확인했다. 기존 MCP 설정을 보존했다. |
| macOS 설정 스크립트 | 성공 | Git 저장소 루트에서 확인 모드와 기본 모드를 실행했다. 기존 에디터에 연결해 `ready`를 확인했다. 실행 전후 프로젝트 버전, 패키지 설정 및 사용자 Codex 설정의 파일 해시가 일치했다. |
| 이 프로젝트의 MCP 호출 | 미실행 | 기본 연결을 Unity CLI로 구성했다. 기존 사용자 MCP 등록은 이 검증에 사용하지 않았다. |
| Windows 스크립트 구문 | 성공 | macOS에서 PowerShell 7.7.1 파서로 구문을 확인했다. |
| Windows 실행 | 미실행 | Windows 네이티브 PowerShell에서의 설치, 패키지 복원, Unity 연결을 실행하지 않았다. |
| 새 Mac에서의 도구 설치 | 미실행 | 현재 Mac에는 확인한 버전의 에디터, CLI, Pipeline이 이미 있었으므로 스크립트의 초기 설치 분기는 실행하지 않았다. |

macOS의 모의 실행으로 두 스크립트의 초기 설치와 반복 실행 분기, 비활성 플러그인 보존을 확인했다. 모의 실행 뒤 두 스크립트에 에디터 준비 상태 확인을 추가했고 최종 macOS 실행 및 PowerShell 구문 검사를 진행했다.

Play Mode와 도메인 리로드 중 Unity가 App UI 기본 항목을 생성했다. `ProjectSettings/EditorBuildSettings.asset`과 `ProjectSettings/ProjectSettings.asset`의 해당 변경을 검증 전 내용으로 복원했고 자동 생성된 `ProjectSettings/SceneTemplateSettings.json`을 프로젝트 밖으로 옮겼다. 이때 에디터가 도메인을 다시 로드했다. 같은 에디터가 재연결 후 `ready`를 보고했으며 컴파일 완료 및 `Assets`, `Packages`, `ProjectSettings`의 Git 상태를 다시 확인했다. 이후 Play Mode 또는 다시 로드할 때 Unity가 해당 기본값을 생성할 수 있다.

Unity Console 재조회에서 현재 오류 0건을 확인했다. 기존 유형의 Unity AI Assistant 계정 API 30초 지연 경고가 도메인 리로드 뒤 재발했고, 최종 재컴파일 직후 집계는 오류와 경고 모두 0건이었다. 과거 경고와 상태 명령 탐색 오류는 Pipeline 이력에 남아 있다. 검증 캡처와 사용자 설정 백업은 Git 밖에서 보관한다.

다른 컴퓨터에서 이어받을 때는 이 문서에 날짜와 운영체제, 확인한 Unity 및 CLI 버전, 검증 명령과 결과, 재현에 필요한 후속 조치를 기록한다. 경고나 오류는 기존 상태와 작업 중 새로 발생한 항목을 구분한다. 기기별 경로, 계정 정보, PID, 포트 및 인증 정보는 기록에서 제외한다.
