# Windows Steam 출시를 위한 서브모듈 계획

**현재: 독립 서브모듈 4개를 Unity 로컬 패키지로 연결했다.** 각 패키지의 첫 버전은 0.1.0이다. 실제 사용 버전은 게임 저장소가 가리키는 하위 커밋으로 고정한다.

**서브모듈 개발 총괄**은 게임 연결, 모듈 간 경계, 통합 검증과 출시 순서를 관리한다. 같은 이름의 전담 대화에서 각 모듈의 코드·테스트·문서를 관리한다. Steam 연동과 첫 체크포인트 구현은 독립적으로 진행할 수 있다.

## 구성과 소유 범위

| 최상위 폴더 · C# 이름 | 개인 GitHub 저장소 | Unity 패키지 ID | 책임 |
|---|---|---|---|
| [PCGameKit](../../PCGameKit/README.md) | [pc-game-kit](https://github.com/backsonghoon/pc-game-kit) | `com.pcgamekit.utilities` | FPS 진단, 음소거 저장, 화면 설정 미리보기와 복원 |
| [SteamBridge](../../SteamBridge/README.md) | [steam-bridge](https://github.com/backsonghoon/steam-bridge) | `com.steambridge.runtime` | Steamworks 초기화·종료, 오버레이와 업적 API |
| [SaveKit](../../SaveKit/README.md) | [save-kit](https://github.com/backsonghoon/save-kit) | `com.savekit.runtime` | 로컬 진행 파일, 슬롯, 백업, 버전별 복구 절차 |
| [BuildToolkit](../../BuildToolkit/README.md) | [build-toolkit](https://github.com/backsonghoon/build-toolkit) | `com.buildtoolkit.editor` | Windows x64 빌드, 배포물 검사, SteamPipe 미리보기 파일 생성 |

- 네 저장소는 개인 계정 `backsonghoon`의 비공개 저장소로 관리한다. 각 폴더는 Unity 프로젝트와 나란히 두며, 게임 안에 소스를 복제하지 않는다.
- **게임이 모듈을 조합한다.** 모듈은 게임 코드·씬·에셋을 참조하지 않으며, 서로를 필수 의존성으로 두지 않는다. Steam SDK가 없어도 PC 옵션과 로컬 저장을 사용할 수 있어야 한다.
- 게임이 결정할 것: 옵션 화면과 기본값, 입력 액션, 실제 진행 데이터와 업적 달성 조건, App ID·업적 ID·Depot ID 및 배포 대상. 예를 들어 ‘모든 물 형태 사용’은 게임이 판단하고 SteamBridge는 전달받은 업적 ID만 처리한다.

## 새 환경에서 시작하기

네 비공개 저장소를 읽을 수 있는 개인 계정으로 게임을 재귀 복제한다. 이미 복제했다면 하위 저장소의 로컬 변경을 먼저 확인하고, 상위 저장소 루트에서 다음을 실행한다. SourceTree에서는 **서브모듈** 항목에서 각각의 커밋을 확인할 수 있다.

```sh
git submodule sync --recursive
git submodule update --init --recursive
git submodule status --recursive
```

네 줄의 커밋 앞에 `-`(미설치), `+`(다른 커밋), `U`(충돌)가 없는지 확인한 뒤 Unity 프로젝트를 연다. 다른 게임에서는 필요한 저장소만 복제하고 Package Manager에서 해당 패키지의 매니페스트를 선택한다.

## 0. PCGameKit — 기존 모듈 전환

**변경 전 기준:** `GameDevelopmentKit` / `game-development-kit` / `com.gamedevelopmentkit.utilities` / `be6501f`. 새 저장소로 복사하지 않고 이력을 유지한다.

- [x] [기존 비공개 저장소](https://github.com/backsonghoon/pc-game-kit)를 `pc-game-kit`으로 변경했다. [Git 등록](../../.gitmodules)에서 이름·경로는 `PCGameKit`, 상대 URL은 `../pc-game-kit.git`이다. SourceTree에서 새 경로의 저장소가 열리는 것을 확인했다.
- [x] Unity 표시명은 **PC Game Kit**, 어셈블리·네임스페이스는 `PCGameKit`, [패키지 경로](../Packages/manifest.json)는 `file:../../PCGameKit`으로 통일했다. 어셈블리 정의와 스크립트의 GUID를 유지했다.
- [x] Unity 6000.7.0f1에서 새 패키지만 로드되고, F3 표시·숨김과 일시정지 중 측정이 동작하는 것을 확인했다.
- [x] [음소거 키와 버튼](../Assets/Game/Scripts/WaterMorph.cs)은 게임에 두고, [오디오 초기화](../Assets/Game/Scripts/LakeAudio.cs)에서 키트로 음소거를 저장·복원한다. Play 모드 재시작 후 두 소스가 함께 복원된다.
- [x] 창 모드·해상도·VSync·FPS 제한 미리보기와 취소를 구현했다. 기본 15초 내에 확정하지 않으면 이전 값으로 돌아간다.
- [ ] 게임의 옵션 화면에서 적용·확인·취소를 연결하고 Windows 모니터에서 확인한다. 현재 화면 설정을 확정해도 별도 파일에는 저장하지 않는다.

## 1. SteamBridge — 첫 Steam 연동 시

- [ ] 개발용 App ID와 Windows x64 테스트 환경을 준비한다. Steamworks 연동 라이브러리는 이 모듈에서만 참조한다.
- [x] 초기화 결과, 콜백 처리, 종료, 오버레이 이벤트와 업적 저장 결과·시간 초과 복구를 구현했다. 게임이 명시적으로 초기화하기 전에는 Steam에 접근하지 않는다.
- [ ] 테스트 업적 하나를 게임에서 요청하고, 성공·실패를 구분한다. 통계와 순위표는 해당 게임 기능이 생길 때 확장한다.

**완료 기준:** Steam에서 실행해 오버레이와 업적 반영을 확인한다. Steam 클라이언트가 없는 개발 환경에서도 초기화 실패를 명시적으로 보고하고 일반 플레이와 로컬 저장을 방해하지 않는다. [Steamworks API](https://partner.steamgames.com/doc/sdk/api?l=english) · [도전 과제](https://partner.steamgames.com/doc/features/achievements)

## 2. SaveKit — 첫 체크포인트 구현 시

Steam 연동보다 체크포인트가 먼저 필요하면 이 단계를 먼저 진행한다. SteamBridge 설치는 선행 조건이 아니다.

- [ ] Windows 저장 경로에 사용되는 [회사명과 제품명](../ProjectSettings/ProjectSettings.asset)을 확정한다. 기본 회사명 `DefaultCompany`를 변경할 때 기존 사용자 데이터가 있다면 이전 경로도 검사한다. [Unity 저장 경로](https://docs.unity3d.com/6000.7/Documentation/ScriptReference/Application-persistentDataPath.html)
- [x] 슬롯별 진행 데이터의 검증·교체, 이전 정상본 복구, 구버전 변환과 더 새 버전의 덮어쓰기 방지를 구현했다. PC별 설정은 `Settings/`, 진행 데이터는 `Saves/`로 분리한다.
- [ ] 게임이 첫 체크포인트와 데이터 형식을 정해 저장·불러오기를 연결한다. 설치만으로 진행 파일을 생성하지 않는다.
- [ ] [Steam Auto-Cloud](https://partner.steamgames.com/doc/features/cloud) 대상은 `Saves/*.sav`로 시작한다. PC 설정·백업·로그·임시 파일은 제외한다.

**완료 기준:** 저장 후 재실행, 저장 중 중단, 손상 파일 복구, 구버전 변환을 검증한다. 클라우드 사용 시 두 PC에서 같은 계정의 진행도는 이어지고 화면 설정은 각각 유지되는지 확인한다.

## 3. BuildToolkit — 첫 비공개 배포 전

- [x] 에디터 메뉴 **Tools → Build Toolkit → Windows x64**와 명령줄에서 Development·Release를 분리했다. 게임 버전과 Git 커밋, 하위 모듈 상태를 플레이어 밖에 기록한다.
- [x] 배포본의 개발 플래그·디버그 심볼·필수 DLL·개발용 `steam_appid.txt` 혼입을 검사한다. Steam을 연동하면 실제 DLL 경로를 추가 필수 목록으로 지정한다.
- [x] 테스트용 ID로 로컬 미리보기 VDF 생성을 확인했다. 이 도구는 SteamCMD를 실행하거나 업로드하지 않는다.
- [ ] [SteamPipe](https://partner.steamgames.com/doc/sdk/uploading) 미리보기로 파일 목록을 먼저 확인한다. 업로드와 공개 전환은 별도 작업으로 두고, 최초 배포는 비공개 테스트 브랜치로 한정한다.

**완료 기준:** 새 체크아웃에서 동일한 모듈 버전으로 빌드하고, 별도 Windows PC에서 Steam 설치 → 실행 → 저장 → 업데이트 → 이어하기를 통과한다. 문제가 생기면 이전 테스트 빌드로 되돌릴 수 있어야 한다.

## 모듈을 추가할 때마다 확인할 사항

1. 전담 작업자는 해당 모듈의 최소 기능·사용 예시·테스트를 준비하고, 게임 에셋이 없는 Unity 프로젝트에서도 검증한다.
2. 총괄은 하위 커밋이 개인 원격에 있는지 확인한 후 상위 Git에 서브모듈을 등록한다. SourceTree에서 이름·경로·커밋이 일치해야 한다.
3. Unity Package Manager로 `file:../../<모듈명>`을 연결하고 [잠금 파일](../Packages/packages-lock.json)을 확인한다. 에디터 전용 코드는 플레이어에 포함하지 않는다.
4. 상위 변경은 다른 게임 수정과 분리한다. 비공개 저장소 읽기 권한이 있는 별도 환경에서 재귀 복제, 컴파일, 핵심 동작을 확인하고 [개발 상태](DEVELOPMENT_STATUS.md)에 검증 결과와 미확인 항목을 남긴다.
