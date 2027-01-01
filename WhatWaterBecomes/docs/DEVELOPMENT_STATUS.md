# 개발 상태

## 2027-01-01 쭈디가 가려질 때만 윤곽선 표시

- [SuspendedWater.shader](../Assets/Game/Shaders/SuspendedWater.shader)의 `PlayerOutline`에서 불투명한 사물 뒤에 있는 픽셀에만 기존 굵기의 흰 선과 안쪽 음영을 그린다. 외곽 위치는 몸 전체로 계산하므로 일부가 가려져도 몸 한가운데에 선이 생기지 않는다. 물 표면의 반사와 광택은 그대로다.
- Unity 6000.7.0f1, PC 품질, Metal에서 임시 복제 씬으로 재생했다. 1,100×660 카메라 화면 중앙 200×200 영역에서 윤곽선 패스를 켜고 껐을 때 RGB가 달라진 픽셀은 기본 시점에서 0개였다. 왼쪽 또는 오른쪽만 가리면 가려진 쪽에서만 차이가 났고, 완전히 가리면 양쪽 모두에 선이 나타났다. 출발점에서 카메라를 오른쪽으로 112° 돌려 나무 뒤에 놓으면 1,364개, 시점을 초기화하면 0개였다.
- `script eval`로 확인한 셰이더 진단은 0건이다. `editor status`, `console status`, `console get --level warn --tail 20`에서 작업 전 커서 313 이후 새 오류와 경고는 없었다. 원본 씬을 편집 모드로 복원하고 임시 씬과 검사 코드를 삭제했다. 별도 기기 빌드는 실행하지 않았다.
- Unity Pipeline 1.0.1에서 참고한 문서는 `connectivity.md`, `editor-lifecycle-and-observability.md`, `scenes.md`, `assets-and-files.md`, `scripts.md`, `runtime.md`, `wait.md`다.

## 2027-01-01 열대우림 확장과 쭈디 윤곽선

[InGameScene](../Assets/Game/Scenes/InGameScene.unity)에서 재생한다. 출발점에서 마우스 오른쪽 버튼을 누른 채 오른쪽으로 드래그해 카메라를 약 118° 돌리면 쭈디가 이끼 낀 나무 뒤에 들어간다. 줄기와 덩굴이 그대로 보이며 점프나 변신에 맞춰 흰 윤곽선이 움직인다. **R**로 기본 시점에 돌아온다. 기본 시점에서도 코스 좌표 X 7.4m, Z 9.8m 부근에서 오른쪽 카폭나무 뒤의 윤곽선을 확인할 수 있다.

### 맵과 카메라

- [BuildTideCourt.cs](../Tools/Level/BuildTideCourt.cs)가 [지형](../Assets/Game/Models/TideCourt.asset)을 384×477m에서 576×636m로 늘린다. 동서 방향은 1.5배, 남북 방향은 4/3배다. 기존 96개 메시의 식별자를 유지하고 타일 96개를 추가했다. 타일마다 표시와 충돌에 같은 메시를 쓴다. 지형 표본 간격은 0.75m다. 컨트롤러의 여유 폭을 뺀 이동 경계는 350.83×442.68m에서 526.24×590.24m로 넓어져 면적이 두 배가 됐다. 이 값은 경계 사각형 기준이며 나무와 경사가 차지하는 부분도 포함한다.
- [PlantRainforest.cs](../Tools/Level/PlantRainforest.cs)에서 교차로 양옆에 키 낮은 양치류와 이끼 바위를 두고, 큰 야자는 숲 안쪽에 모았다. 큰 나무의 간격을 넓히고 잎이 무성한 윗가지를 높였다. [Rainforest.asset](../Assets/Game/Models/Rainforest.asset)에는 16개 그룹과 줄기 1,494그루를 포함한 77,393개 배치 지점이 있다. [RainforestLayout.cs](../Assets/Game/Scripts/RainforestLayout.cs)에 실제 지형 크기를 저장한다. [Rainforest.cs](../Assets/Game/Scripts/Rainforest.cs)와 [RainforestLight.hlsl](../Assets/Game/Shaders/RainforestLight.hlsl)이 새 영역에 맞춰 수관, 음영, 높이 데이터를 읽는다.
- [Rainforest.shader](../Assets/Game/Shaders/Rainforest.shader)에서 쭈디와 카메라 사이의 나무를 생략하거나 실루엣 주변의 식물을 잘라 내던 처리를 제거했다. 밑동만 남기는 대체 형상도 없앴다. [CanopyWeather.shader](../Assets/Game/Shaders/CanopyWeather.shader)에서 캐릭터 주변의 나비나 화면 중앙의 빗줄기를 따로 흐리게 하던 처리도 없앴다. 원거리 세부 단계와 시야 밖 배치 제외, 가까운 풀의 휘어짐, 날씨에 따른 곤충 변화는 유지한다.
- 씬의 카메라 높이는 11.71m에서 14.35m, 내림각은 26°에서 48°가 됐다. 수평 회전은 45°다. 초점까지의 거리 18m와 세로 화각 53°를 조합해 캐릭터의 화면 크기를 유지하면서 카메라와 캐릭터 사이 수평 거리를 22.02m에서 12.04m로 줄였다. [WaterMorph.cs](../Assets/Game/Scripts/WaterMorph.cs)의 지면 회피와 수동 회전, 확대·축소 동작은 유지하고 주석을 갱신했다.
- [WaterOutline.cs](../Assets/Game/Scripts/WaterOutline.cs)가 불투명한 물체의 깊이를 읽어 몸체와 연결된 물의 표시 여부를 카메라별 R8 마스크에 기록한다. [SuspendedWater.shader](../Assets/Game/Shaders/SuspendedWater.shader)는 물과 투명 효과를 그린 다음 윤곽선을 합성한다. 보이는 부분은 가는 은백색, 가려진 부분은 굵은 흰색이며 햇빛 아래에서도 구별되도록 선 안쪽에 음영을 준다. 나뭇가지가 몸을 가로질러도 몸 안쪽에 선이 생기지 않는다. 분리된 물방울과 바닥 파동은 제외한다.
- 일반 재생에는 별도 명령이 필요 없다. 지형을 다시 만들 때는 저장한 원본 씬 하나만 편집 모드에서 열고 Unity Pipeline의 `script run --file Tools/Level/BuildTideCourt.cs --entry BuildTideCourt.Main`, `script run --file Tools/Level/PlantRainforest.cs --entry PlantRainforest.Main` 순으로 실행한다. 나무 배치와 기본 카메라는 두 번째 명령이 저장한다.

### 시야와 이동 검증

- macOS의 Unity 6000.7.0f1 (ea2b73bb28cf), URP 17.7.0, Input System 6.7.0, PC 품질, Metal에서 임시 복제 씬으로 검사했다. 기존 배치와 최종 배치에서 가림 제거를 끈 채 출발길 26개, 출발지 회전 16개, 주요 지형 24곳의 네 방향, 무작위 64개로 구성한 202개 시점을 비교했다. 위치는 각 맵의 이동 경계에 맞춰 비례 조정했다. 지름 2.3m 표식의 투영 면적 중 25% 미만이 보이는 경우가 114개에서 11개로 줄었다.
- 별도로 **최종 맵을 고정**하고 실제 캐릭터의 마스크를 읽었다. 같은 202개 시점에서 이전 카메라는 27개, 새 카메라는 11개에서 몸체의 75% 넘게 가려졌다. 평균적으로 보이는 면적은 81.2%에서 89.2%로 늘었다. 측정 지점을 1,044개로 늘린 검사에서는 88개가 75% 넘게 가려졌고 31개에서 완전히 가려졌다. 출발점에서 동서·남북으로 각각 ±60m 구간을 1m 간격으로 확인한 242개 시점은 모두 몸체가 25% 이상 보였다. 고정 시점 검사는 실제 플레이 시간의 비율과 다르다. 울창한 숲 안쪽과 사용자가 직접 회전한 시점에서는 여전히 나무가 앞을 가릴 수 있다.
- 여섯 각도에서 윤곽선을 켜고 꺼서 1,100×660 화면을 비교했다. 730~1,146픽셀에서 차이가 났고 화면 중심에서 반경 16픽셀 이내와 90픽셀 밖에는 변화가 없었다. 재생 중 나무 뒤에서 제자리 동작, 점프, 회전, 물방울 변신, 분사와 복귀를 포함한 645프레임 모두 몸체 마스크를 확인했다. 82.5초간 비 강도는 0.16~1.00, 빗소리 음량은 0.163~0.340이었고 2,475프레임 내내 환경음이 재생됐다.
- [VerifyValley.cs](../Tools/Level/VerifyValley.cs)로 192개 지형 메시, 1,494개 줄기 충돌, 출발점에서 도달 가능한 횡단 구간 39곳, 지면 데이터, 주 카메라와 윤곽선 패스를 확인했다. 별도 키 입력 검사에서 출발점부터 네 방향으로 54.67~58.93m를 걸었다. 네 변 안쪽 8m 지점에서 보행과 대시로 각각 X ±263.12m, Z ±295.12m까지 이동했다. 카메라 회전, 최대 확대·축소와 초기화를 포함한 3,621프레임 동안 캐릭터 중심의 화면 이탈, 카메라와 근평면 모서리의 지형 관통이 없었다.
- [VerifySplashes.cs](../Tools/Level/VerifySplashes.cs)의 첫 30Hz 검사에서 옛 X 38m 지점이 완만해져 비탈의 물자국 낙차가 0.143m로 판정 기준 0.15m에 못 미쳤다. 동쪽 비탈의 새 좌표 X 57m로 검사 위치만 변경했다. 최종 저장본에서 15·30·60·120Hz로 걷기, 점프, 착지, 대시, 평지·벽·경사 분사가 모두 통과했다. 경사면의 낙차는 0.207~0.213m였다. 초기 점검에서는 검사용 가상 키보드만 직접 갱신하는 임시 사본을 사용했다. 최종 검사는 프로젝트에 있는 도구를 그대로 실행했다.
- [MeasureWater.cs](../Tools/Level/MeasureWater.cs)에서 프로파일러를 끄고 1,024×665 화면의 1,740프레임을 측정했다. 중앙값 6.769ms, 95백분위 9.521ms, 최댓값 22.206ms다. 에디터에서 한 차례 측정한 값이다. 별도 앱 빌드와 모바일·웹 기기 검사는 수행하지 않았다. 18초짜리 최종 시연은 1,600×900, 30fps로 기록했다. 540프레임 전부 디코딩했고 시각 간격 오류와 연속 중복 프레임은 없었다. 영상에는 기존 빗소리만 넣었다.
- `script recompile_status`는 `completed`, `failed=false`였다. 셰이더 다섯 개의 진단 메시지와 원본 씬의 누락된 스크립트·재질, 지형 및 숲 에셋의 미저장 변경이 모두 0건이다. 검사 중 인라인 `script eval`이 최상위 `using var` 문법을 거부해 직접 `Dispose()`를 호출하도록 고쳐 참조를 확인했다. `console status`와 `console get --level warn --tail 20`에서 기존 세션 기록인 Burst·명령 오류 각 1건과 프로파일러 경고 2건을 보존했다. 작업 전 커서 285 이후 새 오류·경고와 최종 에디터 콘솔 오류·경고는 0건이다. 임시 씬과 메타 파일을 삭제하고 자동 틱과 프로파일러를 끈 뒤 저장된 원본 씬만 편집 모드에서 열었다.
- 변경 전 비교용 사본은 프로젝트 밖 `BeforeWideForest`에 두었다. 직전 씬의 기존 528개 항목을 보존했으며 기존 항목 중 이동 경계, 타일 목록, 카메라와 카메라 위치·회전만 달라졌다. 코드·문서 공백 검사는 통과했다. 전체 `git diff --check`에서 Unity가 빈 필드를 직렬화한 뒤의 공백이 지형 1,440곳과 씬 11곳에 남는다. Unity 에셋의 직렬화 형식은 유지했다.

### 이번 작업에서 참고한 Unity 문서

- Unity의 `unity-cli.md`, `unity-pipeline.md`와 CLI의 `diagnostics-maintenance.md`, `common-workflows.md`, `integration-advanced.md`, `playmode-verification-loop.md`를 참고했다.
- 설치된 Pipeline 1.0.1의 `connectivity.md`, `editor-lifecycle-and-observability.md`, `scenes.md`, `assets-and-files.md`, `materials.md`, `scripts.md`, `build-and-compilation.md`, `runtime.md`, `capture.md`, `wait.md`, `profiling-and-memory.md`를 확인했다. Render Graph의 `ContextContainer.cs`와 `RenderGraphResourceTexture.cs`에서 프레임별 데이터와 텍스처 수명을 확인했다.

## 2027-01-01 아마존 열대우림과 소나기

[InGameScene](../Assets/Game/Scenes/InGameScene.unity)을 열고 재생한다. 출발점에서 나무 사이로 햇빛이 들고 젖은 흙 위에 빗방울이 퍼진다. 약 25초 뒤 소나기가 가장 강해지고 66초 부근에서 잦아든다. **W**로 길을 따라가거나 마우스 오른쪽 버튼을 눌러 옆으로 돌리면 이끼 덮인 판근과 공중뿌리, 덩굴, 잎 사이의 안개가 보인다. **2**로 물을 쏘면 굵은 줄기에 맞는다.

### 장면과 재생성

- 기존 96개 지형 메시, 이동 영역과 물 캐릭터를 유지했다. [PlantRainforest](../Tools/Level/PlantRainforest.cs)가 지형 삼각형의 높이와 기존 물길 경계 채널을 읽어 [Rainforest.asset](../Assets/Game/Models/Rainforest.asset)에 16종의 메시와 41,358개 배치 지점을 저장한다. 카폭나무 2,229그루와 야자, 양치류, 넓은 잎, 헬리코니아, 지피식물, 이끼 낀 돌을 포함한다. 굵은 줄기는 하나의 메시 콜라이더에 모았다. 작은 식물과 장식용 돌은 이동을 막지 않는다.
- [Rainforest](../Assets/Game/Scripts/Rainforest.cs)가 카메라마다 거리에 따라 메시의 세부 단계를 고르고 시야 안의 개체를 모아서 그린다. [나무와 잎](../Assets/Game/Shaders/Rainforest.shader)에 나무껍질, 이끼, 잎맥과 물방울을 적용했다. 가까운 풀은 캐릭터에 밀린다. [공통 조명](../Assets/Game/Shaders/RainforestLight.hlsl)은 1,024×1,024 선형 텍스처의 R·G에서 하늘이 열린 정도와 지면의 음영을, B·A에서 높이를 읽는다.
- [바닥](../Assets/Game/Shaders/PrototypeFloor.shader)의 기존 격자를 젖은 낙엽과 이끼로 바꿨다. 얕게 고인 물과 반사, 데스크톱의 빗방울 파문은 표면 효과다. 별도 수면이나 유체 물리를 추가하지 않았다. 기존 물 그림자 농도 0.5와 물줄기 투영, 분사 자국은 유지한다.
- [날씨와 곤충](../Assets/Game/Shaders/CanopyWeather.shader)은 지면을 따라 높이가 달라지는 비, 낮게 흐르는 안개, 빛줄기, 파란색과 주황색 나비 및 작은 날벌레를 그린다. 비가 강하면 햇빛이 약해지고 일부 나비가 낮은 풀숲으로 들어간다. [하늘](../Assets/Game/Shaders/OpenSky.shader), 젖은 땅과 잎의 움직임, [빗소리](../Assets/Game/Audio/CanopyRain.wav)가 같은 강도 값에 맞춰 변한다. `Tide Court/02 - Rainforest`에서 `weatherPeriod`와 `rainVolume`을 조정할 수 있다. 기본값은 82초와 0.34다. 환경음은 Sound로 생성한 32초 오디오의 양 끝을 2초간 교차해 30초 스테레오 루프로 만들었다. [낙엽](../Assets/Game/Textures/LeafLitter.png), [이끼](../Assets/Game/Textures/Moss.png), [나무껍질](../Assets/Game/Textures/FlutedBark.png)은 ImageGen 내장 도구로 생성했다.
- 숲길과 나무 사이를 보도록 기본 카메라를 거리 24.5m, 내림각 26°, 시야각 41°로 조정했다. [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)의 카메라 높이 검사에서 줄기를 제외했다. 시야를 가리는 나무를 숨길 때 충돌하는 밑동은 남긴다. 급경사에서 지형 자체에 가리면 기존 흰색 외곽선이 나타난다.
- 지형을 바꿀 때는 [BuildTideCourt](../Tools/Level/BuildTideCourt.cs) 실행 후 저장된 `InGameScene` 하나만 편집 모드에서 열고 Unity Pipeline으로 `script run --file Tools/Level/PlantRainforest.cs --entry PlantRainforest.Main`을 실행한다. 지형 메시를 다시 만들지 않고 식생만 갱신할 때는 두 번째 명령만 쓴다. 고정 시드로 기존 하위 에셋을 재사용하며 재질, 카메라, 환경음과 씬을 저장한다. 일반 재생 시에는 생성 명령이 필요 없다.

### 검증

- Unity 6000.7.0f1 (ea2b73bb28cf), URP 17.7.0, Input System 6.7.0, Apple M3 Pro Metal, PC 품질에서 저장본을 임시 `DryCourtValidation`으로 복제해 재생했다. [VerifyValley](../Tools/Level/VerifyValley.cs)에서 타일 96개와 출발점에서 도달 가능한 횡단 구간 27개, 식생과 날씨 재질, 지면 데이터와 충돌면을 확인했다. 기존 지형은 재생성할 필요가 없어 `BuildTideCourt`는 컴파일만 검사했다.
- 임시 검사에서 큰 나무 2,229그루의 줄기에 수평 광선을 쏘아 모두 충돌을 확인했다. 출발점 오른쪽 나무를 향해 분사하면 줄기에서 충돌하고 대시가 줄기 축에서 2.03m 떨어진 지점에서 멈췄다. 82.2초간 411회 표본을 수집했다. 비의 강도는 0.16~1.00, 소리 크기는 0.163~0.340이었고 모든 표본에서 환경음이 재생 중이었다. 출발점과 경사에서 여러 시야각 및 확대·축소 상태를 비교했다. 줄기를 흐리게 처리할 때 남는 점무늬를 피하기 위해 밑동을 별도 형상으로 남겼다.
- [VerifySplashes](../Tools/Level/VerifySplashes.cs)로 15·30·60·120Hz의 게임 시간 간격에서 보행, 파동, 점프, 착지, 대시, 평지·벽·비탈 분사를 확인했다. 이동 속도는 7.20m/s, 한 번에 남은 물자국은 최대 14개, 마지막 자국이 사라지기까지 1.375~1.433초였다. 초반 및 최종 120Hz 재검사 일부에서 `No mouth jet`가 나타났다. 게임 뷰의 포커스가 빠지면 가상 키보드가 비활성화돼 이동 속도도 0이었다. 마지막 120Hz 검사에서는 임시 사본의 동적 입력 갱신에서 검사용 키보드만 활성화하고 `InputState.Change`로 같은 입력을 보냈다. 원본 검사 조건과 프로젝트 입력 설정은 유지했다. 같은 방법으로 줄기 충돌을 다시 확인했다.
- [MeasureWater](../Tools/Level/MeasureWater.cs)로 1024×665, 프로파일러 기록을 끈 상태에서 준비 150프레임 이후 대기, 분사, 이동과 분사, 소멸을 1,740프레임씩 세 번 측정했다. 세 번째는 가상 키보드에 상태를 직접 전달한 임시 사본이다. 출발점의 렌더링 삼각형은 초기 식생 시안 957,051개에서 최종 483,021개로 줄었다. 호스트 부하와 재생 시점, 입력 전달 방식이 달라 프레임 시간을 고정 성능으로 해석하면 안 된다.

| 회차 | 이동 거리 (m) | 중앙값 (ms) | 95백분위 (ms) | 16.67ms 초과 | 최댓값 (ms) |
| --- | --- | --- | --- | --- | --- |
| 1 | 21.68 | 16.527 | 44.675 | 859 | 164.534 |
| 2 | 21.75 | 9.540 | 20.894 | 215 | 78.871 |
| 3 | 21.68 | 7.813 | 30.351 | 193 | 95.761 |

- 기본 시점 영상은 조작 안내를 켜고 숲길을 왕복하며 1600×900, 30Hz로 480프레임을 촬영했다. 누락된 프레임은 없었다. 영상의 소리는 빗소리만 따로 넣었다. 게임에서는 기존 발소리와 물 효과음도 나온다.
- C# 컴파일은 `completed`, `failed=false`다. `PrototypeFloor`, `OpenSky`, `Rainforest`, `CanopyWeather`, `SuspendedWater` 모두 지원되며 셰이더 진단 메시지와 씬의 누락된 스크립트는 0건이었다. 기존 세션에는 Burst와 CLI 명령 오류 각 1건, 프로파일러 경고 2건이 있었다. 중간 도메인 리로드 때 Pipeline 연결이 끊겨 재연결했다. 최종 콘솔의 오류와 경고 및 작업 전 커서 이후 새 오류·경고 모두 0건이다. 자동 틱과 프로파일러를 원래대로 끄고 검사용 씬을 삭제했다. 원본 씬만 편집 모드에서 열려 있다.
- 지면 셰이더의 임포트된 객체는 동기 재임포트 후에도 `EditorUtility.IsDirty`가 참이었다. 디스크의 셰이더 소스가 재임포트 전후 동일하고, 임포터와 재질, 배치 에셋 및 씬에 미저장 변경이 없는 것을 확인했다. 편집 모드에서 재촬영한 화면에도 지면 파문이 보였다. 코드와 문서의 공백 검사는 통과했다. 전체 `git diff --check`는 Unity가 직렬화한 씬의 빈 `m_Name` 뒤 공백 한 곳을 표시한다. 별도 플레이어 빌드, 모바일·웹 및 실물 입력 장치는 검사하지 않았다.
- Unity의 `unity-cli.md`, `unity-pipeline.md`, CLI의 `diagnostics-maintenance.md`, `common-workflows.md`, `integration-advanced.md`, `playmode-verification-loop.md`를 참고했다. Pipeline 1.0.1의 `connectivity.md`, `editor-lifecycle-and-observability.md`, `runtime.md`, `scenes.md`, `scripts.md`, `materials.md`, `assets-and-files.md`, `build-and-compilation.md`, `capture.md`, `wait.md`, `profiling-and-memory.md`와 프로젝트에 설치된 Input System의 `InputManager.cs`, `InputDevice.cs`도 확인했다.

## 2026-12-31 물 그림자 농도를 절반으로 조정

- [PrototypeFloor](../Assets/Game/Shaders/PrototypeFloor.shader)의 `WaterShadowStrength`를 0.5로 두고 쭈디의 접지·투영 음영과 분사 물줄기의 그림자에만 곱했다. 가장자리의 명암 변화도 절반이 된다. 그림자의 범위와 방향, 물을 통과한 빛의 무늬, 물자국, 구름 그늘은 유지했다. 너비까지 늘려 본 미리보기에서는 발밑에 남는 음영이 목표보다 진해 기존 범위를 선택했다. 렌더 패스, 텍스처 읽기, 후처리와 품질 설정은 그대로다.
- 재생 중인 `InGameScene`을 유지하고 별도 미리보기 씬에서 바닥과 쭈디의 현재 자세를 복제했다. 첫 미리보기에서 중복 적용된 캐릭터 배율과 빠진 얼굴 재질 속성을 바로잡고 다시 촬영했다. 1440×864에서 같은 장면을 직전 셰이더, 조정한 셰이더, 물 그림자를 끈 셰이더로 그렸다. 기준 화면 대비 선형 휘도가 0.014 넘게 낮아진 픽셀에서 음영 비율의 중앙값은 쭈디 50.1%, 분사 경로 50.2%였다. 분사는 플레이 입력 없이 미리보기 재질에 9점 포물선을 넣고 본체 음영을 제외했다. 8×8픽셀 단위로 평균한 경계부의 밝기 기울기는 각각 기존의 49.9%, 49.6%였다.
- Unity 6000.7.0f1, Metal, PC 품질에서 대상 셰이더만 동기 임포트했다. 컴파일은 `completed`, `failed=false`였고 관련 셰이더 5개에 진단 메시지가 없었다. 기존 세션 이력은 오류 2건과 경고 2건이며 새 오류·경고는 0건이었다. 미리보기 씬을 닫고 원래 씬의 미저장 변경이 없는지 확인했다. 재생을 중단하거나 입력을 보내지 않았다. 이번에는 프레임 시간과 모바일·웹 빌드를 다시 측정하지 않았다. 되돌리려면 `WaterShadowStrength`를 1로 두면 된다.
- Unity의 `scene-lighting.md`, `unity-cli.md`, `unity-pipeline.md`와 이 문서의 직전 조명 작업에 기록된 에디터 상태·재질·스크립트·컴파일 문서를 참고했다.

## 2026-12-31 마른 계곡의 빛과 물의 반사

[InGameScene](../Assets/Game/Scenes/InGameScene.unity)을 열고 **2**로 물을 쏜다. 마우스 오른쪽 버튼을 눌러 옆으로 돌리면 물줄기 아래 그림자와 충돌점의 광택이 보인다. **2**를 다시 누르면 공중의 물이 끊기고, 바닥에 남은 빛은 물자국과 함께 사라진다. **Space**로 점프하면 쭈디 발밑의 짙은 음영과 햇빛 방향을 따라 움직이는 흐린 그림자를 구별할 수 있다.

### 적용 범위

- 이전 ‘물 상호작용과 지형 개선’ 대화의 [쇼츠 1](https://youtube.com/shorts/soLzh3xSoZw)·[쇼츠 2](https://youtube.com/shorts/4oWWHMVM_Uk)·[쇼츠 3](https://youtube.com/shorts/jh9eGWLXXPY), 당시 확인한 공개 설명·구간별 미리보기 기록과 `b7431453`의 셰이더를 대조했다. 이번 작업에서는 유튜브 원본 영상을 다시 재생하지 못했다. 이후 결정한 마른 지형과 프로토타입 격자, 무색 투명한 물을 유지한다. 호수·저수·범람과 풀은 복구하지 않았다.
- [지형 셰이더](../Assets/Game/Shaders/PrototypeFloor.shader)와 [계곡 조명](../Assets/Game/Shaders/ValleyLight.hlsl)은 기존 정점 음영, 고도와 경사를 이용한다. 구름의 그늘과 낮은 곳의 안개, 넓은 반사광은 지형 정점에서 계산한다. 햇빛과 그늘의 색을 구별하고 멀리 있는 능선은 대기색에 가깝게 그린다. [바닥 재질](../Assets/Game/Materials/PrototypeFloor.mat)의 색은 `g1630` 격자에서 얻는다. 미세 요철과 거칠기에는 기존 `WaterDetail`의 경사·밀도 채널을 정지된 좌표로 읽는다. [맵 생성 도구](../Tools/Level/BuildTideCourt.cs)에도 같은 참조를 지정했다.
- [JetSurface](../Assets/Game/Scripts/JetSurface.cs)는 분사 메시의 중심선에서 최대 9점을 추린다. [CourseContact](../Assets/Game/Shaders/CourseContact.hlsl)는 햇빛 방향을 따라 지면에 부드러운 그림자를 드리며 물줄기가 갈라진 구간을 건너뛴다. 젖은 곳의 반사광은 기존 접촉 자국의 세기에 따라 변한다. [SkyLighting](../Assets/Game/Shaders/SkyLighting.hlsl)은 수평선과 햇빛의 밝기를 근사한다. [SuspendedWater](../Assets/Game/Shaders/SuspendedWater.shader)는 물마루와 골의 명암, 역광을 받는 포말을 강조하고 길게 늘어난 비말의 양 끝만 흐린다. 물에는 별도 색을 넣지 않는다.
- PC와 모바일 내부 해상도는 각각 90%와 80%다. 실시간 그림자 맵, SSAO, HDR, 추가 조명, 카메라 후처리와 안티앨리어싱은 꺼져 있다. 반사 카메라, 화면 공간 반사, 전 화면 모션 블러, 볼륨 광원 패스를 추가하지 않았다. 지형의 세밀한 요철과 물줄기 투영, 쭈디를 통과한 빛의 무늬는 데스크톱 경로에서만 그린다. 기존 쭈디·파동 메시와 비말 개수 상한, 물리와 카메라 조작은 그대로다.

### 검증

- Unity 6000.7.0f1 (ea2b73bb28cf), URP 17.7.0, Input System 6.7.0, Apple M3 Pro의 Metal, PC 품질에서 진행했다. 저장된 씬을 임시 `DryCourtValidation`으로 복제해 재생했다. [VerifySplashes](../Tools/Level/VerifySplashes.cs)에 분사 그림자의 표본 수와 위치, 종료 시 해제를 검사하는 코드를 추가했다. 15·30·60·120Hz 모두 보행, 파동, 점프, 착지, 대시, 평지·벽·경사 분사 검사를 통과했다. 물자국은 동시에 최대 14개였고 분사를 멈춘 뒤 마지막 자국이 사라질 때까지 1.375~1.433초가 걸렸다.
- 별도 950프레임 검사로 분사에 점프·대시·회전을 섞었다. 화면을 그린 뒤 726프레임에서 그림자 위치 6,523개를 비교해 중심선 표본과 일치했고 물줄기가 끊긴 구간 22곳을 건너뛰었다. 준비 실행 후 `ProjectJet` 500회에서 호출 스레드의 관리 메모리 할당은 0바이트였다. 처음 분사할 때 만드는 기존 물줄기 렌더러 외에 그림자 전용 렌더러는 없다.
- [VerifyValley](../Tools/Level/VerifyValley.cs)에 바닥 요철 텍스처의 선형 색 공간과 밉맵 검사를 추가했다. 타일 96개, 시작점에서 도달하는 횡단 구간 27개를 확인했다. 바닥과 물이 동일한 `WaterDetail`을 참조하며 밉맵은 10단계다. 맵 생성 도구는 씬과 메시를 저장하므로 직접 실행하지 않았다.
- 기본 게임 시점과 임시 촬영 각도에서 물줄기를 비교했다. 정지·분사·점프·대시를 담은 영상은 임시 촬영 각도에서 조작 안내를 숨기고 만들었다. 60Hz로 같은 장면 540쌍을 촬영했다. 분사 그림자가 표시된 프레임은 116개, 점프 높이는 2.47m, 대시 거리는 10.40m였다. 마지막에 자국과 그림자 표본은 모두 0개였다. 원경에서 구름 무늬가 안개 위로 비치던 현상은 거리별 감쇠를 조정해 줄였다. 그림자와 물마루가 격자에서 더 잘 구별된다.
- 모바일·웹용으로 화면 색상 복사를 생략하는 셰이더 분기도 Metal에서 별도로 컴파일했다. 메모리에서 `WWB_SCENE_COLOR`를 정의하지 않은 채 대기와 분사, 근접 화면을 그려 확인했다. PC에서 해당 코드만 실행한 검사다.

### 프레임 시간과 렌더링 비용

[MeasureWater](../Tools/Level/MeasureWater.cs)로 프로파일러 기록을 끄고, 매번 새로 재생해 준비 150프레임 뒤 1,740프레임씩 쟀다. 1024×665에서 대기 240, 제자리 분사 420, 분사하며 이동·점프·대시 720, 소멸 360프레임이다. 게임 시간 간격은 1/60초로 고정하고 입력 갱신 사이의 실제 경과 시간을 쟀다. 6회 모두 출발점과 도착점 사이 거리가 32.08m였다.

| 조건 | 3회 중앙값 (ms) | 3회 95백분위 (ms) | 16.67ms 초과 | 가장 긴 프레임 (ms) |
| --- | --- | --- | --- | --- |
| 변경 전 `dcdbd375` | 9.30 / 9.23 / 10.98 | 17.70 / 18.53 / 24.85 | 658 / 5,220 | 70.33 |
| 변경 후 | 5.84 / 5.38 / 5.42 | 8.97 / 9.47 / 8.94 | 21 / 5,220 | 111.13 |

호스트의 부하와 에디터 작업이 포함돼 있어 두 시점의 차이를 그래픽 변경으로 인한 속도 향상으로 해석할 수 없다. 변경 후에도 첫 회 제자리 분사 구간에 111.13ms가 한 번 기록됐다. 이동하며 분사하는 구간의 최종 3회 중앙값은 6.96 / 7.22 / 7.32ms였다.

한 프레임 안에서 이전 지형·물 셰이더를 메모리에 불러와 최종 셰이더와 교대했다. 각 시점에서 두 셰이더를 미리 실행하고 전·후·후·전 순서로 6번 반복했다. 한 묶음은 카메라 렌더링 7회와 동기식 1픽셀 읽기 1회다. 아래는 각 묶음의 회당 평균 12개에서 구한 중앙값이다. CPU 작업과 동기화가 포함되며 별도의 GPU 시간이나 게임 전체 프레임 시간으로 환산할 수 없다. 물줄기 표본을 만드는 C# 코드는 양쪽에서 동일하게 실행됐다.

| 출력 해상도 | 대기 전 → 후 (ms) | 분사 전 → 후 (ms) | 옆에서 본 분사 전 → 후 (ms) |
| --- | --- | --- | --- |
| 1920×1080 1회차 | 0.848 → 0.812 | 0.920 → 0.916 | 1.220 → 1.197 |
| 2560×1440 | 1.377 → 1.291 | 1.903 → 1.883 | 1.784 → 1.767 |
| 1920×1080 2회차 | 0.978 → 0.870 | 1.045 → 0.896 | 1.267 → 1.287 |

9개 비교 중 8개에서 중앙값이 줄었고, 1080p 두 번째 근접 시점에서만 0.020ms 늘었다. 모바일·웹 기기와 Windows, 배포 빌드의 속도는 측정하지 않았다.

### 검증 중 정정과 복구

- Unity Test Runner에 등록된 테스트가 없어 프로젝트 검사 도구로 확인했다. 분사 표본을 그리기 전에 읽던 임시 검사는 프레임 종료 시점으로 옮겼다. 비교용 셰이더 소스와 측정 기록이 같은 이름으로 저장된 경우는 분리해서 다시 실행했다. 재생 시 프로파일러 자동 녹화가 켜진 예비 측정은 비교에서 제외했다.
- `AssetDatabase.Refresh()` 후 컴파일은 `completed`, `failed=false`였다. 지형·물·하늘·장애물·풀 셰이더 5개가 모두 지원되며 메시지가 없었다. 작업 전 세션 이력의 오류 2건과 경고 2건은 그대로이며, 이번 작업 중 새 오류·경고와 최종 콘솔의 현재 오류·경고 모두 0건이다.
- 재생을 중지하고 미저장 변경이 없는 원래 `InGameScene`만 다시 열었다. 복제 씬과 메타를 삭제했다. 자동 틱·백그라운드 실행·프로파일러 녹화가 모두 원래대로 꺼져 있다. 씬, 렌더 파이프라인, 품질 설정과 입력은 수정하지 않았다. 되돌릴 때는 `dcdbd375`를 기준으로 위의 재질과 셰이더, 분사 스크립트, 생성·검증 도구와 이 기록의 변경분을 대조한다.

### 참고 문서

- Unity CLI 1.0.1의 `common-workflows.md`, `integration-advanced.md`, `diagnostics-maintenance.md`, `playmode-verification-loop.md`와 게임 연출 지침의 `scene-lighting.md`, `vfx.md`, `visual-scorecard.md`를 참고했다.
- Unity Pipeline 1.0.1의 `connectivity.md`, `editor-lifecycle-and-observability.md`, `scenes.md`, `assets-and-files.md`, `materials.md`, `scripts.md`, `runtime.md`, `build-and-compilation.md`, `wait.md`, `capture.md`, `profiling-and-memory.md`를 참고했다.

## 2026-12-31 쭈디의 대시 물줄기와 파편

### 동작과 구현

- [InGameScene](../Assets/Game/Scenes/InGameScene.unity)에서 **Shift**로 대시한다. **Space**로 뛰고 공중에서 **Shift**를 누르면 몸에서 늘어난 물줄기가 가는 곳부터 끊겨 물방울로 흩어지는 모습이 잘 보인다. 출발과 제동 때의 물보라는 남기고, 중간에 사방으로 뿌리던 파편 일부를 진행 방향으로 조금씩 따라오는 물줄기로 바꿨다. 이동 거리, 속도, 조작, 카메라, 소리, 투명 물 재질은 그대로다.
- [WaterSplash.Surge](../Assets/Game/Scripts/WaterSplash.Surge.cs)는 실제로 이동한 거리를 따라 굵은 중심 줄기와 가는 두 갈래를 서로 다른 간격과 높이로 내보낸다. 감속할수록 공급이 줄고, 쭈디가 방향을 바꿔도 이미 떨어진 물은 관성에 따라 날아간다. 앞 방울이 떨어지는 시점까지 뒤 방울의 운동을 계산해 둘 사이를 잇는다. 목이 끊어질 때 같은 곡선의 중간에서 작은 방울이 분리된다.
- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)에서 늘어난 만큼 연결부를 가늘게 하고 절단면을 양쪽으로 당긴다. 비틀리던 큰 파편은 점차 둥글어진다. [WaterSplash.Contacts](../Assets/Game/Scripts/WaterSplash.Contacts.cs)에서 경사에 스치는 방울과 연결부의 표면을 지면과 벽에 맞춘다. 기존 방울·물줄기 배열과 메시, 중력·항력·충돌 계산을 재사용한다. 물방울이 많을 때는 바깥쪽 갈래부터 줄인다.

### 확인 결과

- Unity 6000.7.0f1 (ea2b73bb28cf), URP 17.7.0, macOS Metal, PC 품질, Input System 6.7.0에서 검사했다. Unity Test Runner에 등록된 테스트가 없어 원본의 임시 복제 씬 `DryCourtValidation`에서 재생했다. 변경 전후의 지상·공중 대시를 기본 시점과 확대 시점에서 비교했다. 몸과 비말 사이의 빈 곳을 물줄기가 채우고, 궤적 끝의 큰 방울과 잔비말이 구분된다. 정면과 대각선에서 쭈디의 눈이 가려지지 않았다. 이 동작에 한정한 피드백 가시성은 주관적으로 3/5에서 4/5로 평가했다.
- [VerifySplashes](../Tools/Level/VerifySplashes.cs)에 새 물줄기가 이어진 상태와 끊어지는 상태를 구분하는 검사를 추가했다. [실행 방법](WATER_PERFORMANCE.md)에 따라 게임 시간 간격을 15·30·60·120Hz로 고정했다. 각 주기에서 동시에 보인 연결부는 최대 8·7·8·8개, 분리 중인 연결부는 최대 6·3·4·4개였다. 보행·물소리·점프·착지·파동·분사·벽과 비탈의 물자국 및 소멸 검사도 통과했다.
- 별도 입력 검사에서 같은 네 주기와 4~80ms 가변 간격으로 각각 18회씩 대시했다. 평지·공중·벽 두 거리·내리막·오르막 각 1회와 분사·회전·점프를 섞은 연속 왕복 대시 12회다. 평지와 공중의 수평 거리는 모두 10.40m였다. 0.13m 만에 막히면 연결부가 생기지 않았고 5.58m에서 막히면 벽 너머로 뻗지 않았다. 지상·공중 연결부의 끝점 2,644건에서 가장 가까운 방울 중심과의 최대 오차는 0.003mm 미만이었다. 경사면의 연결부 정점 표본 32,806건 중 1mm 넘게 지면 아래로 나온 표본은 없었다.
- 반복 입력 중 물보라 메시의 정점은 최대 47,674개였다. 최초 입 분사 때 생성하는 전용 렌더러 외에 렌더러 수가 늘지 않았고 방울과 연결부 배열도 유지됐다. 입력 종료 6초 뒤 물보라 메시의 정점과 방울·물줄기·파편 수가 모두 0이었다. 준비 실행 후 `BeginDashStreams`와 `ShedDashStreams`를 64회 짝지어 호출한 스레드의 관리 메모리 추가 할당은 0바이트였다. 방울 2,400개와 물줄기 208개 상한을 포함한 8가지 경우에 배열 범위를 넘지 않았다.
- [MeasureWater](../Tools/Level/MeasureWater.cs)로 새로 재생해 1,740프레임을 한 번 측정했다. 1024×665, 프로파일러 기록 끔, 출발점과 종료점 사이 거리 32.08m였다. 프레임 시간 중앙값은 5.33ms, 95백분위는 8.93ms였다. 16.67ms를 넘긴 프레임은 전체에서 3회, 이동과 분사를 섞은 720프레임에서 0회였다. 이동과 분사 구간의 중앙값은 7.34ms였다. 기존 기록과 프로파일러 조건이 달라 성능 증감은 판단하지 않았다. 모바일·웹·배포 빌드는 검사하지 않았다.

### 검증 중 정정과 복구

- 임시 검사에서 플레이어 충돌체를 지형으로 잘못 고른 경우와 최초 입 분사 렌더러를 누적으로 오인한 경우를 수정하고 다시 실행했다. 도메인 리로드 중 일시적으로 연결이 끊겼다가 같은 에디터에 다시 연결됐다. 세션 이력에는 작업 전의 BC1361, 설치 버전에 없는 `editor lifecycle` 조회 오류, 첫 재생 중 프로파일러 전송 지연과 블록 순서 경고가 남아 있다. 후속 재생 검사에서는 프로파일러 기록을 끄고 진행했다.
- `AssetDatabase.Refresh()` 후 컴파일 결과는 `completed`, `failed=false`이고 최종 콘솔의 현재 오류와 경고는 각각 0건이다. 재생을 중지하고 원본 `InGameScene`만 활성화했다. 미저장 변경이 없고 자동 틱·백그라운드 실행·프로파일러 기록이 모두 원래대로 꺼져 있다. 복제 씬과 메타, 임시 코드와 촬영 중간 파일을 정리했다. 변경 전 Git 기준은 `9cbcf779`다. 되돌릴 때는 이 기록, 위의 세 물보라 스크립트와 검증 도구에서 이번 변경만 대조한다.

### 참고 문서

- Unity CLI 1.0.1의 `common-workflows.md`, `integration-advanced.md`, `diagnostics-maintenance.md`, `playmode-verification-loop.md`와 게임 연출 지침의 `vfx.md`, `visual-scorecard.md`를 참고했다.
- 프로젝트에 고정된 Unity Pipeline 1.0.1의 `connectivity.md`, `editor-lifecycle-and-observability.md`, `scenes.md`, `assets-and-files.md`, `scripts.md`, `runtime.md`, `build-and-compilation.md`, `wait.md`, `capture.md`를 참고했다.

## 2026-12-30 마른 지형의 파동과 쭈디의 분사

### 동작과 에셋

- [InGameScene](../Assets/Game/Scenes/InGameScene.unity)의 `Tide Court/Shallows`와 [TideCourt](../Assets/Game/Models/TideCourt.asset)의 `River reaches` 메시를 제거했다. [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)와 [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)는 `01 - Watershed`를 기준으로 맵 경계와 카메라를 계산한다. 기존 지형, 이동 범위, 걷기 속도 7.2m/s, 쭈디의 투명도와 얼굴·동작은 유지했다. 상시 하천음의 원본 파일은 남겨 두었고 씬에서 재생하지 않는다.
- `ValleyRiver`, `RiverFlow`, `RiverFoam`, `ShallowBasin`, `LakeSurface`, `Runoff`, `RunoffGrid`, `RunoffSurface`와 하천 전용 셰이더·재질, 각 메타를 제거했다. [BuildTideCourt](../Tools/Level/BuildTideCourt.cs)는 지형만 다시 만든다. 수심, 유속에 따른 이동, 저수량, 범람과 지형을 따라 물을 옮기는 계산은 없다.
- [WaterTerrain](../Assets/Game/Scripts/WaterTerrain.cs)은 지형 삼각형을 기준으로 높이와 법선을 구한다. [WaterWake](../Assets/Game/Scripts/WaterWake.cs)는 최근 접촉한 곳에서만 60Hz로 파동을 계산하고 [SuspendedWater](../Assets/Game/Shaders/SuspendedWater.shader)로 투명한 물살과 거품을 표시한다. [WaterContact](../Assets/Game/Scripts/WaterContact.cs), [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs), [발구름](../Assets/Game/Scripts/WaterSplash.Surge.cs), [DashWave](../Assets/Game/Scripts/DashWave.cs), [LiquidSurface](../Assets/Game/Scripts/LiquidSurface.cs)가 발걸음과 물소리, 이륙·착지 물막, 대시와 되튀는 물방울을 유지한다. 파동이 잦아들면 메시와 렌더러를 비우고 여분의 격자를 해제한다.
- **2**와 숫자패드 **2**로 분사를 켜고 끈다. [WaterJet](../Assets/Game/Scripts/WaterJet.cs)과 [JetFlight](../Assets/Game/Scripts/JetFlight.cs)가 입과 물줄기의 동작을 유지하고 실제 충돌면에서 물줄기를 끝낸다. [JetSurface](../Assets/Game/Scripts/JetSurface.cs)와 [물방울 충돌](../Assets/Game/Scripts/WaterSplash.Contacts.cs)은 접촉면에 평행한 중력 성분으로 물막과 가는 물줄기를 아래로 움직인다. [CourseContact](../Assets/Game/Shaders/CourseContact.hlsl)는 최대 16개의 자국을 겹칠 때 가장 진한 값만 적용한다. 각 자국은 최대 1.45초 동안 작아지며 흡수된다. [바닥](../Assets/Game/Shaders/PrototypeFloor.shader), [풀](../Assets/Game/Shaders/ShoreGrass.shader), [공통 조명](../Assets/Game/Shaders/SkyLighting.hlsl)에서 이전 수면과 젖음 텍스처 의존성을 뺐다.

### 동작 검증

- Unity 6000.7.0f1 (ea2b73bb28cf), URP 17.7.0, Input System 6.7.0, macOS Metal, PC 품질, CLI와 Pipeline 1.0.1을 사용했다. Git에서 작업 전 기준은 `15980be9`다. Unity Test Runner에 등록된 테스트가 없어 `InGameScene`을 복제한 `DryCourtValidation`에서 `script run`으로 검사했다. 실행 방법은 [물 연출 성능 기록](WATER_PERFORMANCE.md) 앞부분에 있다.
- [VerifyValley](../Tools/Level/VerifyValley.cs)에서 지형 타일 96개와 시작점에서 도달할 수 있는 횡단 구간 27개를 확인했다. 생성기의 지형 계산 결과를 메모리에서 저장된 에셋과 대조했다. 정점 336,960개와 인덱스 1,953,792개가 일치하고 법선과 정점 색도 같다. 원본 씬에 끊긴 로컬 참조가 없고 각 메시를 렌더링과 충돌에 한 번씩 사용한다. 제거한 에셋 12개와 각 메타의 GUID 참조도 남아 있지 않다.
- [VerifySplashes](../Tools/Level/VerifySplashes.cs)가 이전에 물의 양을 검증하던 `VerifyLake`, `VerifyRunoff`, `VerifyExchange`를 대체한다. 게임 간격 15·30·60·120Hz에서 보행 3초 중 발 디딤 8회, 양쪽 물살, 물소리와 비말, 점프·착지·대시, 숫자열과 숫자패드의 **2** 키, 충돌과 소멸을 확인했다. 파동 정점에서 변위를 뺀 뒤 지면과의 최소 간격은 0.011m였다. 별도 검사에서 형태 0~9와 복귀, 회전 중 분사, 경사면 착지 물막 표본 25,296개 중 지면 아래 0개를 확인했다.
- 임시 벽, 평지, 실제 내리막에 각각 4초씩 분사했다. 자국의 높이 차이는 벽 4.01~4.02m, 평지 약 0.001m, 내리막 0.42~0.43m였다. 분사를 끈 뒤 마지막 자국이 사라지기까지 1.38~1.43초가 걸렸다. 처음에는 이전 착지 좌표를 보던 렌더링 검사를 수정해 충돌 지점에서 다시 측정했다. 256×256 메모리 렌더링에서 분사 중, 종료 1초 뒤, 2초 뒤의 자국 픽셀 수는 평지 2,291 → 598 → 0, 벽 4,085 → 679 → 0, 경사면 1,943 → 450 → 0이었다. 물자국이 사라진 뒤에도 파동은 독립적으로 퍼진 후 잦아들었다.
- 파동 메시 최적화 후 정점이 정상이어도 카메라가 시작점에서 멀어지면 파동이 그려지지 않는 현상을 발견했다. 원점에 남은 메시의 표시 범위를 인덱스 계산으로 얻은 실제 범위로 갱신하고 `VerifySplashes`에 범위 검사를 추가했다. 수정 후 물살만 켜고 끄며 비교하니 걷기 시작 1초와 3초에 각각 4,091개와 6,605개 픽셀이 달라졌다. 평지와 경사면에 분사할 때도 파동만으로 각각 5,625개와 4,999개 픽셀이 달라졌다.
- 경계에 60초간 연속 분사했을 때 충돌한 타일이 811회 바뀌며 최초 충돌 연출이 반복되는 문제를 고쳤다. 수정 후에는 같은 구간에서 재시작 0회, 지면 높이 0.02003m, 자국 13~14개였다. 이어서 회전·점프·대시를 반복한 뒤 정지하자 물 연출이 전부 사라졌고 마지막 검사에서 파동 격자는 최대 12개에서 대기용 4개로 줄었다.
- [MeasureWater](../Tools/Level/MeasureWater.cs)에서 1,740프레임 경로의 시작점과 종료점 사이 거리는 32.08m였다. 최적화 전 세 번의 프레임 시간 중앙값은 16.46, 15.97, 12.63ms였고 프로파일러 버퍼 초과도 발생했다. 에디터 재시작과 최적화 후에는 1024×665, 프로파일러가 켜진 상태에서 중앙값 11.95ms, 95백분위 27.30ms, 16.67ms 초과 448프레임이었다. 분사하면서 이동할 때는 중앙값 17.05ms였다. 측정 환경과 부하가 달라 코드 변경만의 효과를 분리하기는 어렵다. 고정한 값은 게임 시간 간격이다. 모바일, 웹과 배포 빌드는 검사하지 않았다.
- 각 파동 격자에서 Burst로 정점과 삼각형을 함께 생성하고, 동시에 활성화된 격자는 병렬 처리한 뒤 메시 하나로 합친다. 별도 C# 대조에서 8개 격자, 250프레임에 걸쳐 정점 11,110,000개의 위치·법선·파동·기울기와 인덱스 59,448,690개가 일치했다. Unity에서 파동 계산과 메시 제출만 따로 재었을 때 대기·걷기·제자리 분사·걷기와 분사·걷기와 회전 분사의 180프레임 중앙값은 각각 0.000, 0.760, 0.419, 0.929, 2.740ms였다.

### 에디터 복구와 최종 상태

- 첫 컴파일의 `WaterSplash.Contacts` 지역 변수 충돌(CS0136)을 바로잡았다. 도메인 리로드 중에는 Pipeline 연결 오류와 Unity AI 구독 조회 오류가 있었다. 장시간 재생 검사 도중에는 프로파일러 버퍼 경고가 발생했고, 이후 `unity status`는 `STATUS_ALL_UNREACHABLE`, `editor status`와 `editor lifecycle`은 `EDITOR_TIMEOUT`을 반환했다. Safe Mode는 아니었다. 스레드 표본에서 두 작업 스레드가 프로파일러 잠금을 기다리고 있었다.
- 사용자 승인 후 이 프로젝트의 멈춘 에디터만 `unity close --force`로 종료했다. `unity open`으로 시작한 에디터가 연결 후 종료되어 같은 Unity와 프로젝트를 macOS에서 다시 열었다. 새로 생성된 복구 씬 중 하나는 저장된 원본과 바이트 단위로 같았고, 다른 하나는 게임 오브젝트가 없는 빈 씬이었다. 외부에 로그를 보내지 않았다.
- 소스만 컴파일할 때 드러나지 않았던 Burst 오류 BC1361이 파동 메시 최적화 후 발생했다. 정점 레이아웃을 정적 초기화에서 렌더러 인스턴스로 옮긴 후 `script recompile_status`가 `completed`, `failed=false`를 반환했다. 마지막 표시 범위 수정 후에도 같은 결과를 확인하고 전체 검사를 다시 실행했다.
- `editor.playmode stop` 후 원본 `InGameScene`만 열었다. `scene list_open`에서 단독 활성 상태와 `isDirty=false`를 확인하고 검증 중 켠 자동 틱을 껐다. 검증 복제 씬과 메타, 위의 중복·빈 복구본과 이번 작업의 임시 검사 파일을 정리했다.
- 저장된 씬을 검증하는 임시 코드에서 폐기된 ID API(CS0619)를 `objectReferenceEntityIdValue`로 고쳐 다시 실행했다. 스크립트 6개, 재질 할당 103건, 누락 0건, 분사 자국 0개였다. 셰이더 6개 모두 `ShaderUtil` 진단 0건이고 지형·사운드 참조가 유효하다. `console get`의 세션 이력에는 이미 수정한 BC1361이 남아 있다. 최종 `console status` 기준 현재 오류와 경고는 각 0건이고 `compilationFailed=false`다.

### Unity CLI와 Pipeline 참조 문서

- CLI에서 `common-workflows.md`, `integration-advanced.md`, `diagnostics-maintenance.md`, `playmode-verification-loop.md`, `projects-templates.md`를 참조했다.
- 프로젝트에 설치된 Pipeline에서 `connectivity.md`, `editor-lifecycle-and-observability.md`, `scenes.md`, `assets-and-files.md`, `scripts.md`, `runtime.md`, `build-and-compilation.md`, `wait.md`를 참조했다.

## 2026-12-30 쭈디와 동작으로 생기는 물의 투명도

- [SuspendedWater](../Assets/Game/Shaders/SuspendedWater.shader)와 [공통 물 재질](../Assets/Game/Materials/SuspendedWater.mat)의 `_Clarity`를 1로 맞췄다. 몸, 변신, 입에서 나오는 물줄기, 착지와 충돌 때 퍼지는 물막, 물방울 및 물안개에서 파란색을 더하던 처리를 제거했다. [SkyLighting](../Assets/Game/Shaders/SkyLighting.hlsl)과 함께 물을 통과하는 배경색은 유지하고 반사광·거품·윤곽에는 밝기만 사용한다. 눈과 입의 명암도 유지한다.
- PC에서는 굴절된 위치의 배경을 읽고, 배경 텍스처 복사가 없는 모바일·웹 경로에서는 현재 화면에 직접 투명하게 합성한다. 두 경로 모두 표면의 기포를 표시한다. 물방울 내부 기포를 통과하는 광선 계산은 굴절에 쓸 배경 복사본이 있을 때만 한다.
- [ShallowBasin](../Assets/Game/Shaders/ShallowBasin.shader)은 분사로 생긴 물막과 웅덩이(`_Runoff`) 아래의 격자를 그대로 비추고 파문과 거품의 빛을 무채색으로 처리한다. [PrototypeFloor](../Assets/Game/Shaders/PrototypeFloor.shader)와 [CourseContact](../Assets/Game/Shaders/CourseContact.hlsl)는 새로 젖은 지면과 벽에 색을 더하지 않는다. 기존 하천의 깊이에 따른 색과 물가, 하늘의 색은 유지했다. 씬, 캐릭터 동작, 물의 양과 이동 계산은 변경하지 않았다.

### 투명도 검증

- Mac Unity 6000.7.0f1, URP 17.7.0, Metal에서 [InGameScene](../Assets/Game/Scenes/InGameScene.unity)의 임시 복제 씬으로 검사했다. 직교 카메라로 검사할 물만 384×384로 렌더링했다. 회색 배경에서 선형 RGB 중 최댓값과 최솟값 차이가 0.004를 넘는 몸체 픽셀은 변경 전 32,503개 중 32,500개, 변경 후 32,498개 중 0개였다. 주황색과 파란색 배경을 교체했을 때 배경의 적·청 채널 변화량이 몸체에 반영된 비율의 중앙값은 35.2%에서 95.2%로 올랐다. 이 수치는 화면에서 측정한 값이며 재질의 알파 설정값과는 다르다.
- Unity Pipeline의 `script run`으로 1,459프레임 동안 대기, 걷기, 점프·착지, 지상·공중 대시와 제동, 회전, 분사, 웅덩이 진입과 점프, 형태 0~9와 복귀를 검사했다. 벽에 부딪힌 물방울과 물막, 젖은 자국이 생겼다가 마르는 과정도 별도 검사했다. 벽의 `_WetCount`는 1에서 0으로 돌아왔다.
- 순차 렌더링 간에 물줄기 일부 픽셀의 밝기가 달라져, 한 화면 안에서 배경의 적·청 채널 차이로 투과율을 구하고 녹색 채널도 같은 비율로 변하는지 검증했다. 최종 32비트 부동소수점 채널 검사 53개 표본에서 총 1,360,541픽셀을 측정했다. 회색 배경의 RGB 간 차이는 0이고, 유색 배경에서 같은 프레임의 채널 순서가 뒤집힌 픽셀은 0개였다. 녹색 채널의 예측 오차는 최대 약 0.000001이었다. 배경을 복사하지 않는 경로는 Mac에서 해당 셰이더 분기를 강제로 선택해 검사했다. 모바일 기기, WebGL 및 배포 빌드는 실행하지 않았다.
- 작업 전 오류 0건과 Profiler 기록 중단 경고 1건이 있었다. 초기 재생 전환 중 Pipeline 통신 오류와 Profiler 경고가 있었고, 메모리에서만 만든 시험 셰이더에서 컴파일러 연결 중단과 함수 인수 오류가 발생했다. 도메인 재로드 후 다시 연결하고 시험 코드와 배경 복사가 없는 경로를 정리한 뒤 재검사했다. 최종 `script recompile_status`는 `up_to_date`, `ShaderUtil` 검사에서 게임 셰이더 8개 모두 지원되며 진단 메시지는 없었다. `console status`와 `console get --level warn`으로 마지막 재생 및 복원 후 오류·경고 0건을 확인했다.
- 검사에 쓴 복제 씬과 메타, 임시 파일을 정리했다. 원본 씬만 편집 모드로 열려 있고 미저장 변경이 없다. 자동 틱은 작업 전과 같이 껐다.

### Unity CLI와 Pipeline 참조 문서

CLI의 `common-workflows.md`, `integration-advanced.md`, `diagnostics-maintenance.md`, `playmode-verification-loop.md`와 프로젝트에 설치된 Pipeline의 `connectivity.md`, `editor-lifecycle-and-observability.md`, `scenes.md`, `assets-and-files.md`, `materials.md`, `scripts.md`, `runtime.md`, `build-and-compilation.md`, `wait.md`를 참조했다.

작업 직전 기준은 변경 없는 `f424353c`다. 되돌릴 때는 SourceTree에서 이 커밋과 작업 트리를 비교해 위에 링크한 여섯 에셋과 이 문서에서 이번에 바뀐 부분만 복원한다.

## 2026-12-30 프로토타입 격자 산골 계곡

[InGameScene](../Assets/Game/Scenes/InGameScene.unity)을 열고 재생한다. 초기 카메라 기준으로 **W+A** 방향의 첫 여울을 거슬러 올라가면 상류로 이어진다. 시작점 오른쪽의 작은 골은 코스 좌표 (39, 9)에 있다. (39, 20)에서 골 쪽으로 **2**를 켜고 3초 뒤 끄면 물이 고인다. 더 올라가면 (53, 38) 부근에 높이 약 21m의 평지가 있다. 좌표는 `Tide Court`의 로컬 X, Z이며 **D**가 +X, **W**가 +Z이다.

- 사용자와 확인한 2배 기준은 플레이어 중심이 이동하는 수평 면적이다. [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)의 `LimitToField`에서 각 변에 적용하는 1.24m 여백을 제외한 뒤 가로를 4/3배, 세로를 3/2배로 넓혔다. 이동 영역은 263.12×295.12m에서 약 350.827×442.68m로, 면적은 77,651.97㎡에서 155,303.95㎡로 늘었다. 바깥 여유 지형까지 포함하면 288×318m에서 384×477m로 늘었다. 메시 간격 0.75m와 격자 한 칸 2.6m, 이동·점프·대시 설정은 유지했다.
- [BuildTideCourt](../Tools/Level/BuildTideCourt.cs)가 본류와 여섯 지류의 굽이마다 폭과 높이를 정한다. 인접 구간의 길이와 거리로 합류부 수위와 방향을 보간하고, 내리막 경사에 따라 유속과 거품을 더한다. 수면이 북쪽으로 되감기는 구간도 물길을 따라 낮아진다. 산비탈은 여러 크기의 노이즈를 겹쳐 깎고 봉우리와 안부 곳곳에 작은 평지와 골을 만든다. 지형을 생성할 때 시드 `301217`을 쓰며, 재생할 때마다 지형이 바뀌지 않는다. 재생성은 저장된 원본 씬 하나만 열린 편집 모드에서 Unity Pipeline의 `script run --file Tools/Level/BuildTideCourt.cs --entry BuildTideCourt.Main`을 사용한다.
- [지형](../Assets/Game/Shaders/PrototypeFloor.shader)과 [수면](../Assets/Game/Shaders/ShallowBasin.shader)은 [프로토타입 격자 g1630](../Assets/iPoly3D/Prototype%20Textures/Textures/Grey/g1630.png)을 같은 좌표와 배율로 사용한다. 수면의 움직이는 잔물결은 수식과 유속으로 표현한다. 물의 높이와 파문, 지면의 젖음은 기존 실시간 시뮬레이션으로 계산한다. 지형 셰이더의 풀·흙·돌 무늬와 물가 풀 묶음 48개를 제거했다. 풀 원본 재질과 셰이더는 프로젝트에 남아 있고 씬은 참조하지 않는다. 캐릭터, 조명, 하늘, 카메라와 음향은 변경하지 않았다.

### 계곡 검증

- 저장된 [TideCourt](../Assets/Game/Models/TideCourt.asset)를 다시 읽었다. 지형 메시 96개의 삼각형 651,264개에 빈자리나 중복이 없었고, 이음새 10,025곳의 위치와 법선이 일치했다. 수면 삼각형 99,497개가 지면과 같은 대각선을 사용했다. 마른 물가까지 포함한 수면 정점 53,629곳의 저장 수심이 두 메시의 높이 차와 일치했다. 이동 범위의 지면은 약 −7.43~72.51m다.
- 지형의 낮은 곳부터 물이 빠져나갈 높이를 계산했다. 깊이 35cm 이상이고 4cm 이상 물이 찰 수 있는 표본이 16개 이상 연결된 골은 9곳이었다. 수면을 제외한 코스 높이가 5m를 넘는 지면에서 경사 4.5° 미만 표본이 40개 이상 연결된 평지는 19곳이었다. 이 중 1곳은 (−103.5, 104.25) 부근으로 높이 약 38.91m다.
- Mac Unity 6000.7.0f1, URP 17.7.0에서 원본의 임시 복제 씬 `RunoffValidation`으로 재생했다. [VerifyValley](../Tools/Level/VerifyValley.cs)에서 42,520칸이 모두 연결됐다. 수면 전체의 낙차는 42.39m, 한 삼각형의 최대 단차는 29.83cm였다. 평균 유속은 1.05m/s였다. 사방이 젖은 칸 중 수면 기울기 12% 이상인 6,535칸에서 모두 내리막 방향으로 흘렀다. 물길을 가로지른 27개 단면에서 유량과 보행 경로를 확인했다.
- [VerifyLake.Main](../Tools/Level/VerifyLake.cs)에서 3초간 분사한 6.936㎥가 수면에 반영됐다. 분사 지점 부근의 최고 상승은 19.13cm였고, 중단 12초 후 1.26cm로 낮아졌다. [VerifyRunoff](../Tools/Level/VerifyRunoff.cs)에서 비탈에 분사한 4.536㎥가 모두 하천으로 합류했다. 물막과 지형 간격은 21,457개 표본에서 최소 1.067cm였다. (39, 9)에서 웅덩이 수심이 점프·착지 때 46.6cm에서 0.4cm로 낮아진 뒤 46.6cm까지 회복됐다.
- [VerifyLake.Spill](../Tools/Level/VerifyLake.cs)에서 30Hz 입력으로 물가에 9.6㎥를 더했다. 땅에 있던 물은 최대 1.735㎥에서 12초 뒤 0.108㎥로 줄었다. [VerifyExchange.Main](../Tools/Level/VerifyExchange.cs)은 60fps 기준으로 점프, 물가 통과, 회전과 대시, 분사를 재생했다. 예상 수량과의 최대 오차는 4.56×10⁻⁸㎥ 이하였다.
- 가장자리 동서남북 두 곳씩에서 실제 이동 키를 입력했다. 네 곳에서는 대시도 사용했다. 8곳 모두 경계에서 멈췄고, 각 지점에서 점프 후 착지했다. 경사에서는 `CharacterController.isGrounded`만 읽으면 8곳 모두 접지가 누락됐다. 지지면 접촉도 반영하는 게임의 `WaterPlayer.Grounded`와 점프 진행도를 함께 확인했다.
- [MeasureWater](../Tools/Level/MeasureWater.cs)가 1,091×611 게임 뷰에서 1,560프레임을 재생했다. 시작점에서 최종 위치까지 거리는 32.20m였다. Profiler가 켜진 에디터에서 1회 측정한 실제 프레임 간격은 중앙값 13.71ms, p95 28.74ms, 최장 172.10ms였다. 470프레임이 16.67ms를 넘었다. 측정 중 기록 버퍼 경고가 있었다. 같은 조건에서 변경 전과 비교하거나 배포 빌드·모바일·WebGL에서 성능을 확인하지 않았다.

### 에디터와 작업 범위

작업 전 Unity 콘솔은 오류 0건, Profiler 기록 중단 경고 1건이었다. 검증 중 재생 모드로 전환하며 Unity Pipeline의 `/api/exec` 연결이 닫혀 통신 오류 2건이 발생했다. 같은 에디터의 도메인 재로드를 기다린 뒤 재연결했고, 다음 재생에서 계곡 검사를 다시 통과했다. 검증용 복제 씬과 메타, 임시 검사 파일은 정리했다. 원본만 편집 모드로 열려 있고 미저장 변경이 없다. 자동 틱은 기존대로 껐다.

최종 `script recompile_status`는 `completed`였고 두 셰이더에 오류가 없었다. `console status`의 현재 오류는 0건, 경고는 2건이었다. `console get --level warn --tail 20`과 에디터 로그에서 Profiler 기록 버퍼가 512MiB 한도에 도달한 경고임을 확인했다.

작업 전 Git 상태는 `caa819f7`에서 깨끗했다. `git diff --check`에서 씬의 공백 5줄이 보고됐다. Unity가 빈 문자열 필드 뒤에 붙인 공백으로, 씬 개체 ID별로 비교했을 때 이 필드의 값은 바뀌지 않았다. 원본과 ID가 같은 개체에서 바뀐 직렬화 항목은 지형 계층과 충돌체 목록, 물가 풀 그룹 제거, 플레이어 이동 범위였다.

참조한 Unity CLI 문서는 `common-workflows.md`, `integration-advanced.md`다. Unity Pipeline 1.0.1 문서는 `connectivity.md`와 `commands/`의 `editor-lifecycle-and-observability.md`, `scenes.md`, `assets-and-files.md`, `scripts.md`, `runtime.md`, `build-and-compilation.md`, `wait.md`다.

## 2026-12-30 쭈디의 점프·착지와 대시 물보라

[InGameScene](../Assets/Game/Scenes/InGameScene.unity)의 시작점에서 **Space**를 여러 번 누르면 물살이 발밑으로 모이고, 갈래마다 다른 높이까지 솟았다가 떨어진다. 착지할 때는 물이 충격 지점에서 바깥으로 퍼진다. **Shift**로 대시하면 수면 위와 마른 땅, 공중 어디서든 몸통의 물막이 늘어지며 떨어진다. 대시 시작과 감속 때는 **1**의 회전 파편도 자동으로 튄다. [물 보라](https://pin.it/4IAEtWiGP)의 말려 올라가는 얇은 가장자리와 둥근 끝방울을 참고했다. 프로젝트에 외부 그림이나 영상은 추가하지 않았다.

- [WaterContact](../Assets/Game/Scripts/WaterContact.cs)는 중심이 마른 곳에 있을 때 점프 직전 발바닥 위치와 착지 때 양발이 닿을 높이에서 수면을 확인한다. [WaterWake](../Assets/Game/Scripts/WaterWake.cs)와 [Runoff](../Assets/Game/Scripts/Runoff.cs)는 젖은 구역 안에서만 물을 끌어올린다. 점프 때 각 갈래의 선두 방울이 강이나 웅덩이에서 꺼낸 물을 운반하고, 닿은 수면이나 지면에 한 번만 돌려준다. 착지 때 물의 이동은 기존 충격파 계산에 맡긴다.
- [WaterSplash.Surge](../Assets/Game/Scripts/WaterSplash.Surge.cs)는 수심, 유속, 점프 속도와 착지 충격을 반영해 물막 양 끝의 운동을 계산한다. 기존 중력·선형 항력 식을 양 끝에 적용하고, 늘어난 만큼 단면을 좁힌다. 수면 아래로 돌아간 구간은 그리지 않는다. 갈래 수와 방향, 분리 시각과 꼬임은 방출할 때 정한다. 잔방울은 막 가장자리의 순간 속도를 이어받는다. 힘과 수량은 기존 얕은 물 계산에 연결하며 막의 주름과 작은 비말은 시각적 근사다.
- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)와 [WaterSplash.Contacts](../Assets/Game/Scripts/WaterSplash.Contacts.cs)는 몸통 메시에서 분리되는 위치를 프레임 사이까지 계산한다. 도중에 벽에 닿으면 멈추는 순간 어깨에서 남은 물막이 떨어진다. 사방으로 흩어지는 파편은 회전의 `CastSpin`을 사용한다. 충돌 검사와 렌더링은 같은 모양을 사용한다. 강 30Hz, 지면 물막·파문 60Hz, Burst, 화면 밖 생략, 기존 버퍼 한도와 렌더 설정을 유지했다. 부하가 커지면 잔방울부터 줄인다.

### 동작과 성능 확인

Mac Unity 6000.7.0f1의 `RunoffValidation` 복제 씬에서 Unity Pipeline `script run`으로 검사했다. 성능과 수량 측정은 매번 새로 불러온 복제 씬에서 추가 수량이 0일 때 시작했다.

- [VerifyExchange.Main](../Tools/Level/VerifyExchange.cs)은 15·30·60·120fps에서 모두 수면 점프, 물가 통과, 분사와 회전·대시를 통과했다. 강, 지면, 이동 중인 물과 반환 대기를 합산한 최대 오차는 9.147×10⁻⁷m³였다. 분사량 4.536m³ 중 종료 시 공중에 남은 물은 네 번 모두 0m³였다.
- 발 하나만 물에 닿는 위치를 포함해 물가 20곳을 점검했다. 추가로 3.5cm 간격의 10곳에서 착지 직전 발 위치가 물에 잠긴 4곳과 수면보다 높은 6곳이 구분됐다. 임시 벽을 0.03~8.5m 앞에 두고 15·60Hz에서 여섯 번씩 대시하자 12회 모두 물막이 떨어졌다.
- 15·30·60·120Hz에서 난수 시드 8개로 25초씩 총 9,375프레임을 재생했다. 시작점 수면에서 세 번씩 뛰고 물 위, 공중, 마른 땅에서 대시한 뒤 분사와 회전까지 겹쳤다. 대시 121회 모두 물막이 분리됐다. 단독 대시 24회는 매번 수평면의 네 사분면으로 방울이 튀었다. 물막 끝과 별도로 계산한 비행 궤적의 최대 차이는 0.005mm 미만이었다. 마지막에는 물막·방울·파편이 모두 사라졌다.
- 이 여덟 검사에서 최대 동시 사용량은 물막 38/88개, 방울 2,343/2,400개, 파편 506/1,024개, 물보라 메시 정점 38,164/65,534개였다. 예열 2회 뒤 점프, 착지 물살, 대시 파편, 물막 분리 함수를 각각 12번 호출했다. 해당 함수 호출 전후의 `GC.GetAllocatedBytesForCurrentThread` 차이는 각각 0B였다. 전체 프레임의 할당량은 별도다.
- [VerifyValley](../Tools/Level/VerifyValley.cs)는 수면 격자 44,129칸의 연결을, [VerifyLake](../Tools/Level/VerifyLake.cs)는 파문 전파와 감쇠를 확인했다. [VerifyRunoff](../Tools/Level/VerifyRunoff.cs)는 별도 재생 세션에서 분사로 만든 웅덩이의 중앙 수심이 착지 전 46.3cm에서 0.4cm까지 낮아진 뒤 46.1cm로 회복되는 것을 확인했다. 지형과 물막의 최소 간격은 25,264개 표본에서 1.07cm였다.

[MeasureWater.Main](../Tools/Level/MeasureWater.cs)을 변경 전후 세 번씩 실행했다. 같은 1,091×611 게임 뷰에서 Profiler 기록을 끄고 매회 1,560프레임을 측정했다. 입력과 게임 시간 간격을 고정하고 실제 경과 시간을 쟀다.

| 구간 | 중앙값 범위 | p95 범위 | 16.67ms 초과 | 최장 프레임 |
| --- | ---: | ---: | ---: | ---: |
| 변경 전 | 8.51~11.17ms | 15.77~20.32ms | 325/4,680 | 107.4ms |
| 변경 후 | 8.29~8.86ms | 12.18~15.45ms | 112/4,680 | 192.8ms |

변경 후 첫 측정의 이동·분사 구간에서 192.8ms 지연이 한 번 있었다. 다음 두 번의 최장 프레임은 각각 25.5ms와 34.2ms였다. 같은 경로를 두 번 더 재생해 점프·대시 시작과 착지 프레임을 구분해 기록했다. 해당 36프레임은 모두 14.4ms 이내였고, 앞선 지연의 원인은 특정하지 못했다. 에디터와 다른 시스템 부하도 반영된 수치다. 모바일·WebGL 실기와 배포 빌드는 검증하지 않았다.

### 에디터와 복원

`editor status`에서 재생이 종료됐고 `script recompile_status`는 `completed`였다. `console status`의 현재 오류·경고는 모두 0건이었다. 작업 전에는 Profiler 기록이 메모리 한도에서 중단된 경고 1건이 있었다. `console get --level warn --tail 20`으로 작업 시작 이후를 조회하니 재생 전환 중 Pipeline 통신 오류 2건과 Unity AI Relay 연결 오류 1건이 남았다. 에디터가 응답한 뒤 같은 복제 씬에서 검사를 마쳤다. 게임 스크립트 오류는 없었다.

복제 씬과 메타를 정리하고 변경 없는 원본 씬을 다시 열었다. 자동 틱을 끄고 Profiler의 기존 기록과 녹화 설정을 복원했다. 저장한 2,000프레임을 다시 불러오면서 Profiler 내부 번호는 6,082~8,081에서 0~1,999로 바뀌었다. 검증 영상 두 개는 저장소 밖에 두었다.

작업 전 기준은 깨끗한 `a3ee9c51`이다. 이 변경만 되돌릴 때는 이후 편집을 보존하고 기존 스크립트 다섯 개와 이 문서의 해당 변경만 복원한 뒤 새 `WaterSplash.Surge.cs`와 `WaterSplash.Surge.cs.meta`를 함께 제거한다.

참조한 Unity Pipeline 문서는 `connectivity.md`와 `commands/`의 `editor-lifecycle-and-observability.md`, `scenes.md`, `assets-and-files.md`, `scripts.md`, `runtime.md`, `build-and-compilation.md`, `wait.md`, `capture.md`, `profiling-and-memory.md`다.

## 2026-12-30 물 연출과 그래픽 최적화

[InGameScene](../Assets/Game/Scenes/InGameScene.unity)에서 강은 30Hz, 물막과 파문은 60Hz로 계속 계산한다. 수량을 전달하는 순서를 유지하면서 강과 경사면의 흐름, 파문, 메시 생성을 Burst 작업으로 나눴다. 가까운 수면과 캐릭터에 쓰는 삼각형 수를 줄이고, 물이 넓게 퍼진 경우에만 시야 밖 물막 그리기를 생략한다. 첫 충돌에 쓰는 버퍼는 씬을 불러올 때 준비한다.

PC 내부 해상도는 90%, 모바일은 기존 80%다. 실시간 그림자, SSAO, 추가 조명, HDR, 카메라 후처리, 화면 공간 반사와 안티앨리어싱을 껐다. 물가 반사와 잔물보라가 단순해진다. PC 굴절에 쓰는 색상 복사와 가려진 캐릭터 윤곽은 유지했다.

Mac 에디터에서 같은 1,560프레임의 조작을 재현하자 중앙값이 20.11ms에서 7.73–9.41ms, p95가 31.31ms에서 12.14–17.71ms로 줄었다. 변경 전 한 번, 최종 세 번의 결과다. 실제 시간으로 진행한 별도 검사에는 최장 104ms 지연이 남았다. 강 연결, 호수 감쇠, 지형 접촉, 15·30·60·120fps 수량 보존, 여섯 곳 동시 범람 검사를 통과했다. 모바일과 WebGL은 실기에서 검증하지 않았다.

[측정 방법과 Profiler 분석](WATER_PERFORMANCE.md)에 실행별 수치, 화질 변화와 검증 한계를 기록했다. [MeasureWater](../Tools/Level/MeasureWater.cs)는 `RunoffValidation` 복제 씬 전용이다.

## 2026-12-30 쭈디의 물줄기와 굽은 얕은 호수

[InGameScene](../Assets/Game/Scenes/InGameScene.unity)을 열고 재생한다. 시작점에서 **2**를 한 번 누르면 쭈디가 물을 쏘고 다시 누르면 멈춘다. 마우스 오른쪽 버튼을 누른 채 드래그해서 옆에서 보면 물줄기와 물마루가 한 화면에 들어온다. **WASD**로 물가를 건너고 **스페이스**로 점프하거나 **Shift**로 대시하면 몸에 밀린 물과 착지한 방울의 파동이 합쳐진다. **1**은 회전, **R**은 시점 초기화다.

### 맵과 조명

- [BuildTideCourt](../Tools/Level/BuildTideCourt.cs)에서 시드 `290317`로 물길과 식생을 재현한다. 수로를 따라 폭이 달라지고 세 갈래의 곁물길이 다시 합류한다. 물가를 다듬은 후 같은 단면에서 모래톱, 호수 바닥, 둥근 능선을 만든다. 씬을 열 때마다 지형이 바뀌지 않는다. 코스의 +X와 +Z는 초기 시점의 오른쪽과 위쪽이다.
- 기존 바위·나무 상자 622개와 숨은 바닥 큐브를 제거했다. [TideCourt](../Assets/Game/Models/TideCourt.asset)의 지형 48개는 보이는 메시를 그대로 충돌체에 사용한다. 물가 풀 48개 묶음은 이동을 막지 않는다. 호수와 수로는 하나의 물 메시다. 바닥에 기존 `g1630` 눈금을 흐리게 남겼다. 분사 거리와 대시는 기존 한 칸 2.6m를 유지한다.
- 코스 좌표 (39, 9), (−62, −22), (52, 82), (−8, −114)에 물이 머물 수 있는 움푹한 지형이 있다. 시작점에서 오른쪽 언덕으로 올라가면 첫 웅덩이를 만난다. 물이 찬 뒤에도 계속 부으면 낮은 턱부터 넘어간다.
- [영상 1](https://youtube.com/shorts/soLzh3xSoZw), [영상 2](https://youtube.com/shorts/4oWWHMVM_Uk), [영상 3](https://youtube.com/shorts/jh9eGWLXXPY)의 공개 설명과 1초 간격 미리보기에서 지면의 요철과 반사, 접촉 그림자, 안개와 입자 표현을 참고했다. 전체 연속 재생과 음성 확인은 하지 못했다. 기존 에셋과 자체 셰이더를 사용했다.
- [PrototypeFloor](../Assets/Game/Shaders/PrototypeFloor.shader)는 지면 높이, 해안까지의 거리, 경사, 흙과 풀의 거친 정도에 맞춰 색과 반사를 바꾼다. [ShoreGrass](../Assets/Game/Shaders/ShoreGrass.shader)는 바람, 몸과 젖은 흔적에 반응한다. [ShallowBasin](../Assets/Game/Shaders/ShallowBasin.shader)은 물밑 투과, 화면 공간 반사, 굴절, 물결에 모이는 빛, 얕은 물가의 거품을 합성한다. 화면 밖 반사는 하늘색으로 이어진다. 모바일에는 별도의 간소화 경로가 있다.

### 물의 이동

- [JetFlight](../Assets/Game/Scripts/JetFlight.cs)가 공중에 있는 각 물 구간을 움직이는 수면과 대조한다. 2번 기술은 0.11초 준비 후 초당 2.4㎥를 분사한다. [WaterSplash.Contacts](../Assets/Game/Scripts/WaterSplash.Contacts.cs)는 큰 방울이 내려올 때 실제 착수 지점을 찾아 운반한 양을 한 번만 더한다. 작은 물보라와 거품은 시각 효과다.
- [RiverFlow](../Assets/Game/Scripts/RiverFlow.cs)는 75㎝ 간격으로 초당 30번 계산한다. 유입으로 생긴 높이 차와 캐릭터가 차지한 부피가 물을 밀어낸다. 각 경계에서 빠져나간 부피만큼 옆 칸이 받는다. 과잉 수심은 주변으로 퍼지고 유속과 마찰에 따라 안정된다. 추가한 물의 총량은 남는다. 샘의 기본 유량은 원래의 수심을 유지한다.
- [WaterWake](../Assets/Game/Scripts/WaterWake.cs)는 따로 초당 60번, 10㎝ 간격으로 물마루와 골을 전파한다. 경계와 수심, 흐름에 따라 파동이 달라진다. [LakeSurface](../Assets/Game/Scripts/LakeSurface.cs)는 쭈디 근처에서 수면 격자를 12.5㎝까지 세분한다. 추가 수면을 덧대지 않고 같은 삼각형을 나누며, 원래 정점의 수위와 속도를 보간한다. 물결 텍스처의 가로·세로 범위는 데스크톱에서 64m, 그 밖의 플랫폼에서 48m다. 화면 바깥으로 이동한 물의 양과 큰 흐름은 계속 계산한다.
- [RunoffGrid](../Assets/Game/Scripts/RunoffGrid.cs)는 25㎝ 간격으로 초당 60번 물막과 웅덩이를 계산한다. 둑보다 높아진 호수의 여분은 땅으로 넘어간다. 지면의 물도 호수 수위에 따라 유출 속도가 달라진다. [RunoffSurface](../Assets/Game/Scripts/RunoffSurface.cs)는 지형과 같은 대각선에서 물막을 만들고 얇은 광학층을 9㎜ 띄운다. 표시용 간격은 저장량에서 제외한다. 인접한 정점으로 구한 기울기를 공유해 반사광이 삼각형 경계에서 끊기는 문제를 줄였다. 강으로 이어지는 가장자리는 호수의 움직이는 수위에 맞추고 두 수면의 색을 섞는다. 흙의 반짝임과 어두워진 색은 물이 빠진 뒤 최대 7.5초에 걸쳐 옅어진다.
- [ValleyRiver.AddedVolume](../Assets/Game/Scripts/ValleyRiver.cs)은 호수 안에 남은 순증분(㎥)이다. 호수의 기존 물을 쭈디가 공중이나 물가로 튀겨 내면 일시적으로 음수가 될 수 있다. 지면, 공중, 유입 대기 중인 양은 각각 별도로 보관한다. 짧은 파동은 수면 모양에 더하며 해당 변위를 다시 유량으로 넣지 않는다.
- 물리 크기와 시간을 게임에 맞춘 얕은 물 모델이다. 맵 한 지점에 바닥 한 층과 자유 수면 한 층을 두고, 분사와 공중의 큰 방울은 궤도로 처리한다. 파도가 완전히 말려 넘어가는 3차원 유동, 잠수와 수영, 장면을 다시 연 뒤에도 물을 유지하는 저장 기능은 포함하지 않는다.

### 검증 방법과 결과

- 기준 커밋은 `9d532411`이다. Unity 6000.7.0f1, URP 17.7.0과 Input System을 사용한다. 재검사할 때는 원본을 `Assets/Game/Scenes/RunoffValidation.unity`로 복사하고 임시 씬을 연다. 검사마다 새 Play 세션을 열어 `job wait`로 프레임 진행과 1.3초 경과를 확인한다. `VerifyValley`는 읽기 전용이므로 같은 세션에서 물을 넣는 검사보다 먼저 실행할 수 있다.
- 프로젝트 루트에서 아래처럼 Unity Pipeline으로 실행한다. `VerifyLake.Spill`은 인수 `'[30]'`, `VerifyExchange.Main`은 `'[15]'`, `'[30]'`, `'[60]'`, `'[120]'` 중 하나를 `--args`로 넘긴다. 이 숫자는 시뮬레이션의 초당 프레임 수를 뜻한다. `VerifyExchange.Flood`에는 전체 시간 제한 320초, 스크립트 시간 제한 295초를 지정한다. `VerifyRunoff.Main`은 160초와 120초를 사용한다. 테스트가 끝나면 플레이를 멈추고 원본으로 돌린 뒤 임시 씬만 제거한다.

```sh
cd -P .
unity command --project-path "$PWD" --caller plugin --skill unity-pipeline \
  --timeout 150 script run --file Tools/Level/VerifyLake.cs --entry VerifyLake.Main -- --timeout 120
```

- [VerifyValley](../Tools/Level/VerifyValley.cs)에서 흐름을 계산하는 44,129칸 모두가 연결되고, 16개 단면에 유량과 걸어갈 길이 있었다. 평균 유속은 0.58m/s, 인접한 수면의 최대 단차는 12.6㎝였다. 메시에 숨은 큐브나 상자 충돌체가 없는지도 확인했다.
- 디스크의 메시 97개를 별도로 읽었다. 지형 삼각형 325,632개에는 빈자리나 중복이 없었고 타일 경계 4,855곳에서 위치와 법선이 일치했다. 이동 영역 삼각형의 경사는 중앙값 10.97°, 95백분위 38.23°, 최대 49.97°다. 호수 삼각형 97,476개는 각각 지형과 같은 대각선을 쓴다. 물가 보간용 마른 정점까지 포함한 51,175곳에서 저장된 부호 있는 수심과 두 메시의 실제 높이 차가 0.000001m 이내에서 일치했다. 음수 값은 해안선에서 잘려 나가는 부분이다.
- [VerifyLake.Main](../Tools/Level/VerifyLake.cs)에서 2번을 3초 켰다. 30fps 기준 12프레임에 분사가 닿았고, 3m 바깥에서는 30프레임에 4㎜를 넘는 상승이 확인됐다. 수면 높이는 분사 전보다 최대 19.92㎝ 높아졌고 중단 12초 뒤 +1.02㎝가 됐다. 3.39m 거리의 잔물결은 −2.36~+3.59㎝, 6.39m에서는 −1.34~+1.29㎝였다. 호수와 땅에 6.935200㎥와 약 0.000801㎥가 남았다. 예상한 총량은 6.936㎥다.
- 같은 도구의 `Spill`은 둑 옆 (15, 0)에 4초간 직접 9.6㎥를 공급했다. 수면이 유입 지점의 기준 높이보다 최대 42.4㎝, 둑 위 측정점보다 최대 22.8㎝ 높아졌다. 땅에 있던 양은 최대 1.7093㎥에서 12초 뒤 0.03604㎥로 줄었고 호수에는 9.56396㎥가 남았다.
- [VerifyRunoff](../Tools/Level/VerifyRunoff.cs)에서 (38, 0)부터 −X 방향으로 2초간 분사했다. 12프레임째 나타난 물이 높이 3.97m에서 0.17m까지 내려갔다. 중단 시 호수 유입량은 0㎥였고 40초 후 4.536㎥ 중 4.48344㎥가 합류했다. 물가 쪽 수면에서 표시 영역의 감쇠를 반영한 파동의 높이는 최대 2.08㎝였다. 보이는 물막 삼각형 내부를 지형 충돌체와 27,451회 대조한 최소 간격은 10.67㎜였다.
- 같은 세션에서 (39, 20)부터 −Z 방향으로 3초간 더 분사했다. (39, 9)에 고인 물에서 점프하고 W로 빠져나오자 중앙 수심이 46.5㎝ → 0.4㎝ → 46.4㎝로 변했다. 수면의 거품 값은 최대 1이었다. 마지막으로 지면에 약 6.830㎥, 호수에 4.6413㎥가 남았다. 물방울의 비산 방향과 측정 시점에 따라 두 위치에 남는 비율은 달라진다.
- [VerifyExchange.Main](../Tools/Level/VerifyExchange.cs)은 호숫가에서 점프와 대시를 한 다음 이동·회전 중 2초 분사하고 멈춘다. 분사 중의 물줄기와 입에서 분리되기 전의 일부, 큰 방울, 지면, 낙하, 호수 유입 대기량, 호수 순증분을 합쳤다. 검사한 시점에서 누적 오차는 1㎖ 미만이었다. 분사 전 발에 튀어 공중에 있던 물의 최고치는 76~79L다.

| 초당 시뮬레이션 프레임 | 마지막 호수 순증분(㎥) | 마지막 지면(㎥) | 최대 오차(㎖) |
|---|---|---|---|
| 15 | 3.852219 | 0.683782 | 0.915 |
| 30 | 3.858013 | 0.677988 | 0.892 |
| 60 | 3.866737 | 0.669263 | 0.046 |
| 120 | 3.820167 | 0.715833 | 0.143 |

- `VerifyExchange.Flood`는 둑 근처, 네 분지, 외곽 경사면에 초당 2.4㎥씩 60초 동안 직접 공급했다. 60초에 호수 467.983㎥, 땅 396.017㎥였다. 공급 중단 35초 뒤에는 각각 665.416㎥와 198.584㎥였다. 1초 간격으로 확인한 864㎥의 누적 부피 오차 최댓값은 1.66×10⁻¹¹㎥였다. 지점별 유입량을 고정해 물이 모이고 퍼지는 과정을 검사했다.
- 대량 유입 직후 별도 임시 검사에서 여섯 위치의 물막을 다시 그렸다. 중복을 뺀 삼각형 66,312개의 중심·변 근처·꼭짓점 근처 중 화면에 표시되는 표본 379,649개를 실제 MeshCollider와 대조했다. 모두 충돌면을 찾았고 최소 간격 10.497㎜, 예상 간격과의 최대 차이는 약 0.01㎜였다. 플레이 중 보이는 물이 있는 지점을 검사한 수치이며 모든 그래픽 장치와 카메라 각도를 포괄하지 않는다.
- 별도 임시 입력 검사에서는 1/120초에서 75㎳ 사이로 시간 간격을 바꾸며 짧은 입력과 긴 분사를 19회 반복했다. 물과 땅을 오가며 대시·회전·점프하는 동작을 섞었다. 32.227초 중 예상 분사량은 56.403845㎥였다. 최종 호수 52.947932㎥, 지면 3.455920㎥, 공중 0㎥였다. 검사한 지점의 최대 오차는 약 6.2㎖였다.

### 임포트와 빌드

- 물 높이 함수 이름 변경으로 생긴 컴파일 오류와 Metal에서 풀 셰이더가 쓰던 예약어를 수정했다. 첫 시험에서는 발에 물이 튀어 호수 순증분과 실제 접촉 시점이 달랐고, 웅덩이에서 흘러나온 양을 합계에서 빠뜨렸다. 접촉 프레임을 따로 읽고 유출량도 세도록 검사를 바로잡아 다시 실행했다. 임시 영상 인코더의 열거형 이름과 가상 입력 검사의 접지 속성 접근 오류도 해당 도구에서 수정한 뒤 다시 실행했다.
- 기본 시점과 옆에서 본 분사, 착지, 비탈과 웅덩이를 녹화해 확인했다. 물가와 웅덩이의 삼각형 단위 반짝임, 물이 오기 전에 생기는 진한 얼룩, 멀리서 합류한 물의 잔물결이 너무 일찍 약해지는 현상을 수정했다. 스크립트를 불러올 때 에디터 연결이 일시적으로 끊긴 경우에는 동일한 에디터가 준비된 후 재시도했다. 작업 전 콘솔은 오류·경고 0건이었다. 장시간 검사 중 Unity 프로파일러의 데이터 전송 버퍼 한도 경고가 나왔다. 네 개의 게임 셰이더에 대해 에디터 지원 여부와 진단 메시지를 확인했다.
- 에디터에서 기본 조작 화면과 전체 지도를 캡처하고, 분사와 잔물결, 점프·대시, 비탈을 통한 유입, 웅덩이에서의 착지를 실제 재생으로 기록했다. 시연본에서는 키 안내를 숨기고 임시 카메라 구도를 사용했다. 각 장면의 시작 위치를 따로 잡았고, 서로 다른 프레임 간격으로 두 번 재생했다. 게임의 원래 물소리는 유지했고 시연 파일은 무음이다. 두 영상은 모두 1920×1080 H.264, 31.2초다. 30fps 936장, 60fps 1,872장 전부 디코딩했고 시간 순서와 간격을 확인했다. 60fps 파일에서 연속 중복 화면과 빈 화면은 없었다. 각 파일에서 다섯 장을 원본 PNG와 비교해 방향을 확인했다.
- `build run`과 `build status`로 원본 씬 하나를 macOS 범용 앱(arm64, x86_64)으로 빌드했다. 51.075초가 걸렸고 오류는 0건이었다. 경고 146건 중 145건은 `com.unity.ai.inference`의 셰이더, 1건은 Intel Mac 지원 종료 예고였다. 게임 에셋에서 발생한 빌드 경고는 0건이었다. 빌드 후 에디터 콘솔에는 오류 0건과 묶인 경고 31건이 표시됐다. 마지막 컴파일은 `completed`, `failed=false`였다.
- 앱은 `codesign --verify --deep --strict`를 통과했다. Apple M3 Pro에서 배치 모드로 시작해 Metal과 PhysX 초기화를 확인했다. 16초 후 종료를 요청했으며 종료 코드 0, 예외 0건이었다. Mono의 스레드 종료 안내(`may have been prematurely finalized`)가 로그에 남았다. 빌드에 새 지형과 수면 코드가 있고 임시 씬과 검증 코드는 포함되지 않았음을 확인했다. 조작 검사는 에디터에서 진행했다. 앱 창에서의 직접 조작, Intel 기기, 모바일, 수 시간에 걸친 연속 분사는 시험하지 않았다.
- Unity가 빌드 도중 자동 갱신한 설정 6개는 그 차이만 되돌리고 다시 임포트했다. 게임 관련 파일, 검증 코드, 프로젝트 설정과 패키지 등 158개의 SHA-256 값이 빌드 직전과 일치했다. 임시 씬과 메타 파일, 녹화 도구를 정리하고 저장한 원본 씬 하나만 편집 모드로 열었다. 백그라운드 재생과 자동 프레임 진행은 꺼져 있다. 코드와 문서의 `git diff --check`를 통과했다. 전체 검사에서 지형 에셋과 씬에 있는 Unity 직렬화 빈 값의 끝 공백은 그대로 두었다.
- 확인한 Unity CLI 문서는 `diagnostics-maintenance.md`, `common-workflows.md`, `integration-advanced.md`, `playmode-verification-loop.md`, `build-run-test.md`다. Unity Pipeline 1.0.1에서는 `connectivity.md`, `editor-lifecycle-and-observability.md`, `scripts.md`, `scenes.md`, `assets-and-files.md`, `build-and-compilation.md`, `wait.md`, `runtime.md`, `capture.md`를 확인했다. URP 후처리 안내도 읽었으며 기존 렌더 에셋과 후처리 설정은 유지했다.

## 2026-12-29 쭈디가 분사한 물의 유출과 저류

- [JetFlight](../Assets/Game/Scripts/JetFlight.cs)는 2번 기술의 기존 0.11초 준비 동작 뒤 초당 2.4㎥를 분사한다. 조작감과 세계 크기에 맞춰 정한 게임 값이다. 각 구간은 입에서 떠난 시간과 충돌 지점을 기억한다. 도착한 물은 한 번만 넘긴다. 회전으로 끊긴 구간과 분사 중지 시 공중에 있던 물은 [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)의 큰 물방울이 운반한다. 물보라 개수와 그래픽 효과의 밀도는 유량에 영향을 주지 않는다.
- [RunoffGrid](../Assets/Game/Scripts/RunoffGrid.cs)는 지형과 박스를 합친 메시 충돌체 69개의 윗면을 코스 좌표로 읽는다. 현재 맵의 격자 간격은 25㎝이며 중력 가속도는 기존 강과 같은 26m/s²다. 물이 있는 칸에서만 초당 60회 수면 높이 차, 중력, 마찰과 들어온 운동량을 계산한다. 흘려보낸 부피와 받은 부피는 같다. 직각 턱을 넘은 물은 낙하 중인 양으로 보관한다. 주변보다 낮은 곳에서는 수면이 턱을 넘어야 다음 지형으로 흐른다. 맵 가장자리 너머로 분사한 물은 가장자리 지면에서 계산한다.
- [Runoff](../Assets/Game/Scripts/Runoff.cs)와 [WaterWake](../Assets/Game/Scripts/WaterWake.cs)는 걸음, 정지한 발밑에 도착하는 물, 도약, 착지와 대시에 반응한다. 발로 밀린 물의 일부는 실제로 웅덩이에서 빠져나와 물방울로 날아간다. [충돌 처리](../Assets/Game/Scripts/WaterSplash.Contacts.cs)가 다시 닿은 곳에 그 양을 더한다. [DashWave](../Assets/Game/Scripts/DashWave.cs)와 [JetSurface](../Assets/Game/Scripts/JetSurface.cs)는 웅덩이의 수면 높이도 사용한다. [RunoffSurface](../Assets/Game/Scripts/RunoffSurface.cs)는 수심 변화에 따른 감쇠 진동과 유속으로 물결을 누르고 늘린다. 같은 지형 삼각형 위에서 늘어난 위치를 다시 찾는다. [ShallowBasin](../Assets/Game/Shaders/ShallowBasin.shader)은 강과 지면의 물에 같은 조명과 흐름 무늬를 적용한다.
- [RiverFlow](../Assets/Game/Scripts/RiverFlow.cs)는 새 물의 수심을 기존 샘물의 수위 복원 계산에서 분리한다. 유입 운동량과 수압이 기존 유속에 작용한다. 유입분은 연결된 강을 따라 흐르고 퍼지며, 섞인 양은 강 전체의 평균 수심에 남는다. [ValleyRiver.AddedVolume](../Assets/Game/Scripts/ValleyRiver.cs)은 현재 씬에서 강에 도착한 누적 부피(㎥)다. [WaterTerrain](../Assets/Game/Scripts/WaterTerrain.cs)의 접촉 판정과 렌더링은 같은 상승분을 참조한다.
- 물은 플레이어가 멀어져도 계속 계산한다. 화면용 메시는 관찰자 기준 110m 이내에서 만든다. 현재 지형처럼 한 위치의 맨 위 지면을 쓰는 얕은 물 모델이다. 다층 동굴, 수로 밖 범람, 수영이나 저장 후 재접속 시 물 복원은 구현 범위에 포함하지 않았다. 강의 계산 범위는 기존 하천 메시다.

### 검증

- 기준 커밋은 `90a9851e`다. Unity 6000.7.0f1, URP 17.7.0, Apple M3 Pro에서 원본 `InGameScene`을 `RunoffValidation`으로 복사해 Play Mode로 검증했다. 재검사할 때 새 복사본에서 1초 이상 진행한 뒤 `script run`으로 [VerifyValley.Main](../Tools/Level/VerifyValley.cs)과 [VerifyRunoff.Main](../Tools/Level/VerifyRunoff.cs)을 순서대로 실행한다. 두 번째 검사는 가상 키보드로 캐릭터를 조작하며 두 경로를 연달아 실행한다. 반복할 때는 새 플레이 세션을 사용한다.
- `job wait`로 프레임 진행을 확인했다. 하천 12,969칸이 모두 연결돼 있었고 16개 경로와 박스 622개를 확인했다. 30fps에서 코스 (31, 27)부터 −Z 방향으로 2번을 켜고 두 번째 입력은 숫자 패드 2번으로 보냈다. 물은 12프레임째 약 49.5° 비탈에 나타났다. 수면 정점은 8.94m에서 0.17m까지 내려갔다. 2초째 강에 들어간 양은 0.00037㎥였다. 분사를 멈추고 40초 뒤 4.536㎥ 전량이 합류했다.
- 이어서 (60, 81)에서 −Z 방향으로 3초간 분사하고, 분지 (47.25, 64.5)에 쭈디를 옮겨 스페이스로 점프한 뒤 W로 빠져나왔다. 독립된 두 플레이 세션에서 수면 메시로 계산한 물의 부피는 점프 전후 모두 6.936㎥였다. 1회차 중앙 수심은 90.4→13.8→92.7㎝, 2회차는 90.5→13.6→92.8㎝였다. 유입이 계속되는 동안 수심이 더 깊어졌다. 따로 충분히 기다린 후 점프한 시험에서는 93.9→14.1→94.2㎝였으며 최대 0.164㎥가 공중에 있었다.
- 별도 검사에서 15·30·60·120fps마다 산비탈, 회전, 벽, 이동·대시·점프를 섞은 네 경로를 실행했다. 총 16회에서 지형·낙하·물방울·강 유입 대기·강의 합과 예상량 차이는 분사당 1㎖ 미만이었다. 1~60프레임 길이로 짧게 켰다 끄는 23회 시험의 합계는 15.184㎥였다. 첫 입력 시험은 키를 떼지 않고 같은 키를 두 번 눌러 토글이 어긋났다. 두 종류의 2번 키를 번갈아 사용하고 매번 종료를 확인했다.
- 코스 (39.75, 33)의 웅덩이에 1.5㎥를 채운 뒤 점프·착지·이동·대시를 재생했다. 중앙 수심은 착지 직후 7㎝까지 낮아졌다가 캐릭터가 떠난 후 53.7㎝로 복구됐다. 최대 약 0.122㎥가 공중에 있었다. 400프레임 후 전체 부피 오차는 0.00000001㎥ 미만이었다. 별도 정지 시험에서는 1.5m 떨어진 곳에서 보낸 물이 움직이지 않은 쭈디에게 닿아 약 2L가 튀었다.
- 네 지점에 각각 60초 동안 144㎥를 공급하고 30초 더 추적했다. 코스 (31, 16)에서는 모두 강에 들어갔고 (60, 70)의 분지에서는 모두 남았다. (39.75, 33)과 (35, 31)에서 강에 도착한 양은 각각 86.133㎥, 106.219㎥였다. 별도로 강에 144㎥를 넣고 100초간 수위 상승분을 면적으로 적분했다. 주입 전부터 있던 4.536㎥를 포함한 부피 오차의 최댓값은 5㎖ 미만이었다.
- 초기 구현에서는 유입 속도를 반복해서 더해 평지에서도 속도 상한에 닿았다. 들어온 질량의 비율로 합치도록 수정했다. 경사면 한 칸의 높이로 전체 접촉을 판단하던 문제도 삼각형 보간과 수직 턱의 충돌 검사로 고쳤다. 최종 7곳에서 지면이 연속이고 수심이 6㎜ 이상인 표본 3,616개 모두 젖은 지면을 올바르게 판정했다. 메시 정점 22,493개의 좌표·법선·인덱스·범위를 검사했다. 같은 카메라로 물막을 끄고 켜서 비교한 GPU 색상 표본에서 물막이 그려지는 영역이 늘었다가 흘러가며 줄었다.
- 약 1,900칸이 활성화된 산비탈에서 정점을 공유하기 전 7,224개였던 메시 정점이 2,068개로 줄었다. 이 Mac에서 분사·한 스텝·메시 갱신 240회 평균은 약 0.65ms였다. 검사한 세 장소에서 해당 루프의 호출 스레드 관리 힙 할당은 0바이트였다. 게임 전체의 프레임 비용은 따로 측정하지 않았다.
- 초기 컴파일에서 `WaterWake.Surface` 이름 중복(CS0102)과 `JetFlight` 지역 변수의 범위 충돌(CS0136)을 수정했다. 도메인 리로드 도중의 일시적인 연결 실패는 같은 에디터가 준비된 뒤 재시도했다. 중간에 프로파일러의 스레드 블록 순서와 전송 버퍼 한도 경고가 있었다. 작업 시작 시 에디터 콘솔은 오류·경고 0건이었다. 마지막 연속 검사 두 번 모두 게임 오류 0건으로 끝났다. 첫 회는 경고 0건, 두 번째는 위 프로파일러 경고 2건이었다. 최종 `script recompile_status`는 `completed`, `failed=false`였다.
- `build run`과 `build status`로 원본 씬을 StandaloneOSX(arm64·x86_64)로 빌드했다. 27.1초가 걸렸고 오류 0건, 경고 146건이었다. `com.unity.ai.inference`의 셰이더 145건과 Intel Mac 지원 종료 예고 1건이다. `codesign --verify --deep --strict`를 통과했다. 백그라운드에서 Metal·PhysX 초기화와 12초 실행을 확인했다. 종료 신호 후 종료 코드는 0이었고 예외는 없었다. 종료 로그에 Mono의 스레드 정리 안내(`may have been prematurely finalized`)가 있었다. 키 조작은 에디터에서 검증했다. 빌드 앱의 직접 조작, 다른 플랫폼과 수 시간 연속 분사는 시험하지 않았다.
- 검증용 복사 씬을 삭제하고 원본만 활성화했다. 빌드 중 Unity가 자동 갱신한 설정 6개는 해당 변경만 되돌렸다. 씬·렌더 설정·패키지·프로젝트 설정 파일 51개의 SHA-256이 빌드 직전과 일치했다.
- 참고한 Unity CLI 문서는 `common-workflows.md`, `integration-advanced.md`, `playmode-verification-loop.md`, `build-run-test.md`다. Unity Pipeline 1.0.1에서는 `connectivity.md`, `editor-lifecycle-and-observability.md`, `scenes.md`, `assets-and-files.md`, `scripts.md`, `runtime.md`, `wait.md`, `build-and-compilation.md`를 확인했다.

## 2026-12-29 쭈디의 급경사 이동과 내리막 쪽으로 늘어지는 몸

- [InGameScene](../Assets/Game/Scenes/InGameScene.unity)의 쭈디에게 설정된 경사 제한을 45°에서 90°로 바꿨다. [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)는 이동 방향 앞쪽의 지면과 발밑의 접촉면을 함께 확인한다. 평지에서 급경사로 진입하는 보폭은 접점에서 나누고, 능선에서는 캡슐 아래쪽이 모서리를 돌아가는 동안에도 지면을 추적한다. 수직인 박스 면은 막히며 대시 충돌 연출이 유지된다.
- 경사 제한만 풀었을 때 60°에서 평지의 두 배인 14.4m/s까지 빨라졌다. 이제 표면을 따라 이동하는 거리를 기준으로 진행 방향의 오르막 각도에 비례해 최대 25% 감속한다. 직진 보행은 평지 7.2, 30° 6.6, 45° 6.3, 60° 6.0, 75° 5.7m/s다. 옆걸음과 내리막은 기본 속도를 유지한다. 지상 대시에도 같은 비율을 적용하며 공중에서는 점프 궤적을 유지한다.
- [WaterContact](../Assets/Game/Scripts/WaterContact.cs)는 중력을 쭈디의 몸이 기울어진 지면에 투영해 허리부터 가슴까지 세 관절에 나눠 적용한다. 가슴이 내리막 방향으로 움직이는 거리는 경사각의 사인에 18cm를 곱한 값이다. 엉덩이와 발은 그대로 두고 머리 물결 끝은 조금 더 늦게 따라온다. 다음 애니메이션을 적용하기 전에 원래 관절 위치를 복원한다. 점프, 대시, 회전, 물 분사 자세가 강해지면 당김이 줄어든다.
- [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)는 빠르게 움직일 때 카메라 앞쪽의 지형을 확인하는 여유 높이를 최대 1m 늘린다. 최대 확대에서 점프와 대시로 산을 올랐을 때 생긴 높이 변화를 완화했다. 기본 X 45°·Y 45°와 줌 범위, 지형·수면 에셋은 유지했다.

### 검증

- 기준 커밋은 `5102ab83`이다. Unity 6000.7.0f1에서 `InGameScene` 복사본으로 비교했다. 실제 맵에서 박스를 피한 경사 구간 326곳을 골라 60fps로 6초 안에 진행 방향의 수평 거리 4m 또는 대각선 약 5.66m를 넘는지 검사했다. 점프 없이 통과한 곳이 68곳에서 326곳으로 늘었다. 15·30·60·120fps에서 같은 구간을 각각 오르내리며 중간에 정지한 2,608회도 모두 통과했고, 보행 중 접지 이탈과 역방향 밀림이 없었다.
- 평지와 경사면 사이의 연결부에서 걷기·점프·대시를 216가지 조건으로 검사했다. 89.99°까지 등판하고 90°에서는 멈췄다. 별도의 일정한 경사 24종에서 직진·횡단·하강·대각선·대시·정지 576개 조합을 검사했다. 초기 검증에서 비탈의 법선 방향으로 캡슐을 2.4cm 띄우면 거의 수직인 면에서 공중에 놓였다. 접촉 상태에서의 속도는 지면 위로 수직 여유를 두고 재측정했고, 평지부터 걷는 진입 시험도 별도로 진행했다. 비탈 끝의 벽에 계속 밀착했을 때 뜨던 문제는 벽에 막힌 이동분의 상승을 취소하고 원래 닿은 지면을 재확인해 해결했다.
- 0·30·60·75·89°의 정지와 등판에서 각각 12,000번씩 이동 함수를 실행해 호출 스레드의 관리 힙 할당 0바이트를 확인했다. 에디터에서 등판 처리 한 번의 평균은 경사별로 약 3.8~5.4µs였다. 렌더링 등 게임 전체 프레임 비용은 포함하지 않았다.
- 가상 키보드 입력 2,915프레임에서 코스 좌표 (−50, 99)부터 −X로 이동해 약 77° 비탈을 점프 없이 14.1m 올라갔다. 출발점에서 왼쪽 대시는 벽과 한 번 충돌했고 오른쪽 연속 점프는 징검발판 네 곳에 착지했다. 얕은 물에서의 점프 높이는 2.475m였다. 카메라와 근평면 네 모서리의 지형 관통, 머리가 화면 밖으로 나간 경우는 없었다.
- 별도 1,950프레임에서 몸통과 발을 확인했다. 60° 오르막에서는 가슴이 경사면을 따라 약 15.6cm 이동했고 그중 수직 하강분은 13.5cm였다. 같은 자세에서 당김 유무에 따라 메시를 비교하니 발 주변 정점의 추가 변위는 0이었고 평지 복귀 후 가슴 이동량도 0이었다. 처음에는 검증 코드가 메시 크기를 중복 반영해 `BakeMesh(mesh,true)`로 바로잡고 다시 측정했다.
- 등판 수정 후 최대 확대·낮은 시점에서 점프와 대시를 겹친 한 구간은 카메라가 한 프레임에 1.02m 올라갔다. 같은 입력에서 앞쪽 여유 높이를 적용하니 0.64m로 줄었다. 확대 시점 332가지 조건에서 지형을 피하려고 감쇠 궤도보다 2mm 이상 급히 들어 올리는 경우가 25회에서 0회로 감소했다. 급경사 80곳에서 반복 점프한 57,600스텝과 기존 경로 14곳의 기본·확대·회전 시점 100,459스텝에서 카메라 관통이나 화면 이탈은 없었다.
- `script recompile_status`에서 컴파일 완료를 확인하고 `editor.playmode`와 `script eval`로 실행했다. 시작과 최종 플레이 직후 `console status`에는 오류·경고가 없었다. 도중에 스크립트를 다시 불러올 때 Unity Pipeline의 HTTP 응답 처리 오류가 두 번 기록됐다. 연결 복구 후 컴파일과 플레이 검사를 다시 통과했다. 검증용 씬과 메타 파일을 제거했고 저장된 원본 씬, 프로파일러와 백그라운드 실행 상태를 복원했다.
- `build run`과 `build status`로 확인한 `JJudy-Uphill.app` 범용 빌드 결과는 오류 0건, `com.unity.ai.inference` 셰이더 경고 145건, Intel Mac 지원 종료 예정 경고 1건이다. 빌드 후 콘솔에는 오류 0건, 묶인 경고 31건이 표시됐다. 자동 저장된 설정 6개를 복원하고 해시를 대조했다. 앱 서명, 게임 코드, 씬에 저장된 등판 제한과 카메라 각도를 확인했다. Apple M3 Pro에서 [배치 모드](https://docs.unity.com/en-us/engine/6000.7/manual/unity-editor/command-line-arguments/player)로 실행해 Metal과 물리 엔진 초기화를 확인했다. 12초 뒤 테스트 프로세스에 종료를 요청해 종료 코드 0을 확인했다. Mono 종료 로그에 스레드 정리 경고가 남았다. 키 입력과 자세 검사는 Unity Play Mode에서 진행했으며 앱에서 직접 조작하지 않았다.
- Unity 6000.7의 [Character Controller](https://docs.unity.com/en-us/engine/6000.7/manual/physics-section/physics-overview/character-control-section/class-character-controller), [Move](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/charactercontroller/move), [isGrounded](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/charactercontroller/isgrounded), [ControllerColliderHit.normal](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/controllercolliderhit/normal), [SphereCast](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/physics/spherecast), [BakeMesh](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/skinnedmeshrenderer/bakemesh)를 참고했다. 작업 절차는 Unity CLI의 `common-workflows.md`, `integration-advanced.md`, `playmode-verification-loop.md`, 물리의 `fix-3d-physics-collisions.md`와 Unity Pipeline 1.0.1의 `connectivity.md`, `editor-lifecycle-and-observability.md`, `scenes.md`, `assets-and-files.md`, `scripts.md`, `runtime.md`, `build-and-compilation.md`를 확인했다.

## 2026-12-29 급경사에서 쭈디를 따라가는 카메라

- [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)의 카메라는 점프 중 높아진 지면을 착지할 때까지 무시해 한 프레임에 큰 높이 차이를 반영했다. 이제 점프 중 발밑 지면이 높아지면 그 높이까지 미리 따라간다. 발보다 높은 곳을 목표로 삼지 않으며, 틈을 뛰어넘을 때는 시선이 바닥으로 떨어지지 않는다. 수직·수평 속도를 따로 유지해 발이 비탈에 닿았다 떨어져도 부드럽게 추적한다. 평지 제자리 점프에서는 쭈디만 화면 안에서 올라간다.
- 최대 확대 상태에서 카메라가 바위 모서리에 닿을 때도 급하게 솟았다. 작은 구로 근평면에 필요한 공간을 확인하고, 큰 구로 진행 방향의 높은 지형을 미리 감지해 카메라를 들어 올린다. 회전과 줌에도 가속·감속을 적용했다. 씬의 기본 X 45°·Y 45°·Z 0°, 화각, 충돌체, 조작 키와 가려진 캐릭터의 윤곽선은 유지했다.
- Unity 6000.7.0f1에서 `InGameScene` 복제본에 동일한 키 입력 12구간을 변경 전후 각각 60fps로 2,340프레임씩 재생했다. 코스 좌표 (58, −26)에서 −Z 방향으로 두 번 뛰었을 때 한 프레임 최대 카메라 상승 폭은 74.5cm에서 14.1cm로, (13, −110)에서 대각선으로 점프와 대시를 겹쳤을 때는 126.0cm에서 26.8cm로 줄었다. 해당 12구간에서 같은 프레임에 기록한 쭈디의 위치 차이는 0.1mm 미만이었다.
- 경사 80곳에서 방향을 비틀며 밀고 반복 점프한 별도 57,600스텝에서 458번 도약했다. 기본 각도가 유지됐고 카메라와 근평면 네 모서리가 지형 아래로 들어간 경우는 없었다. 15·30·60·120fps 간격으로 이동, 점프, 대시를 비교했다. 14개 경로의 기본 시점, 확대, 회전 검사 96,073스텝에서도 쭈디의 몸 중심은 화면 안에 있었다.
- 기본 줌에서는 보행 후보 37,039곳 모두 X 45°·Y 45°였다. 최대 확대에서 지형 회피로 각도를 올리는 지점은 486곳에서 1,195곳으로 늘었다. 임시 검사 중 약 142m 떨어진 위치로 순간이동한 뒤 약 1초 시점에 각도 차이가 최대 0.039° 남았다. 같은 순간이동을 다시 검증해 100번째 프레임에 45° 복귀를 확인했다. 일시정지와 가변 시간 간격을 섞은 검사에서 잘못된 좌표나 정지 중 움직임은 없었다. 정지 상태에서 `FrameView`를 20,000번 호출했을 때 호출 스레드의 관리 힙 할당은 0바이트였다.
- 변경 전 기준은 `fcdf6303`이다. 임시 씬과 메타 파일을 제거하고 저장된 원본 씬으로 돌아왔다. 시작 시 콘솔에 오류 0건, 경고 1건이 있었다. 컴파일·플레이 검사 직후 오류와 경고는 0건이었다. `JJudy-Smooth.app` macOS 범용 빌드는 오류 0건, `com.unity.ai.inference` 셰이더 경고 145건과 Intel Mac 지원 종료 예정 경고 1건이었다. 빌드 후 콘솔에는 오류 0건과 그룹화된 경고 31건이 표시됐다. 앱 서명과 카메라 코드, 씬 포함을 확인했다. 조작 검사는 Unity Play Mode에서 진행했고 별도 앱에서 반복하지 않았다. 자동 저장된 설정 6개는 빌드 전에 기록한 해시와 동일하게 복원했다.
- Unity 6000.7의 [Mathf.SmoothDamp](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/mathf/smoothdamp), [Physics.SphereCast](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/physics/spherecast), [Physics.Raycast](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/physics/raycast)를 참고했다. 검증에는 Unity CLI의 `common-workflows.md`, `integration-advanced.md`, `playmode-verification-loop.md`, 3D 물리의 `raycast-checklist.md`와 Unity Pipeline 1.0.1의 `connectivity.md`, `editor-lifecycle-and-observability.md`, `scenes.md`, `assets-and-files.md`, `scripts.md`, `runtime.md`, `build-and-compilation.md`를 참고했다.

## 2026-12-29 쭈디 기본 카메라를 45° 쿼터뷰로 변경

- [InGameScene](../Assets/Game/Scenes/InGameScene.unity)의 Main Camera와 [맵 생성기](../Tools/Level/BuildTideCourt.cs)의 기본 회전을 X 45°·Y 45°·Z 0°로 맞췄다. 기존 기준점 (0, 2.14, 0)이 화면 중앙에 오도록 카메라를 이동했다. 원근 투영, 세로 화각 30°, 기준점까지의 거리 43.5m를 유지했다. [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)가 씬에서 기본 시점을 읽으므로 별도 카메라 코드는 바꾸지 않았다. 마우스 오른쪽 버튼으로 회전하고 휠로 확대·축소하며 `R`로 기본 시점에 돌아온다.
- Unity 6000.7.0f1에서 복제 씬을 열고 가상 키보드와 마우스로 두 경로를 총 1,320프레임 재생했다. 이동·점프·대시·줌 중 수동 회전 전의 각도 오차와 회전 후 `R`로 복귀한 각도 오차는 0.001° 미만이었다. 쭈디의 몸 중심이 화면 밖으로 나간 프레임은 없었다.
- 출발점과 이어진 1m 간격 보행 후보 37,039곳에서 지면을 다시 확인하고 기본·최대 확대·최대 축소 상태의 카메라 위치를 계산했다. 카메라와 근평면 네 모서리의 지형 관통은 없었다. 기본 거리에서 기울기가 달라진 곳은 없었다. 최대 확대 시 486곳에서 기존 지형 회피 기능이 작동했다. 동쪽 끝 비탈에서 410프레임을 별도로 재생해 최대 확대 시 X가 58.84°로 올라가고 `R`로 45°로 복귀하는 것을 확인했다.
- 맵 생성기는 `script run --dry-run`으로 컴파일만 확인했다. 맵 재생성은 실행하지 않았다. 임시 씬과 메타 파일을 제거하고 저장한 원본 씬으로 돌아왔다. 지형 모델과 바닥 재질은 변경하지 않았다. 이전 카메라는 `5b9fc44b`의 씬과 생성기에서 확인할 수 있다.
- 작업 시작 시점과 플레이 검사 직후 콘솔은 오류·경고 0건이었다. `JJudy-Quarter.app` macOS 범용 빌드는 오류 0건, `com.unity.ai.inference` 셰이더 경고 145건, Intel Mac 지원 종료 예정 경고 1건으로 완료했다. 빌드 후 콘솔은 오류 0건, 묶어서 표시한 경고 31건이었다. 빌드가 자동 저장한 설정 6개만 되돌려 변경 전 해시와 대조했다.
- 샌드박스의 서명 검사에서 `libAppUINativePlugin.dylib`가 실패했으나, 파일을 바꾸지 않고 macOS에서 `codesign --verify --deep --strict`로 재검사해 통과했다. 앱의 `level0`에 저장된 카메라 위치·회전을 씬과 대조했다. 조작은 Unity Play Mode에서 검증했고 앱에서 반복하지 않았다.
- 세부 절차는 Unity CLI의 `common-workflows.md`, `integration-advanced.md`, `playmode-verification-loop.md`와 Unity Pipeline 1.0.1의 `connectivity.md`, `editor-lifecycle-and-observability.md`, `scenes.md`, `assets-and-files.md`, `scripts.md`, `runtime.md`, `build-and-compilation.md`를 참고했다.

## 2026-12-29 산비탈의 2번 물줄기 충돌

- [JetFlight](../Assets/Game/Scripts/JetFlight.cs)에서 입 앞 4칸의 지형이 검사 시작점보다 높으면 아래로 쏜 광선이 산을 지나 숨은 바닥(−9m)만 읽었다. 이때만 [WaterTerrain.Height](../Assets/Game/Scripts/WaterTerrain.cs)로 위에서 다시 찾는다. 발사 높이 보정은 원래의 검사 높이까지만 허용한다. 가까운 면을 먼저 만나는 구체 스윕과 평지 사거리 10.4m를 유지했다. 처음에는 전 구간을 위에서 검사했으나 출발점 왼쪽 박스 윗면이 궤적을 바꿔, 정상적인 낮은 지면을 찾았을 때는 다시 검사하지 않도록 수정했다.
- [JetSurface](../Assets/Game/Scripts/JetSurface.cs)에서 마른 바닥에 맞을 때 작은 파편만 만들고 반환하던 경로를 없앴다. 물이 도달한 지점에서 경사에 맞춰 물막과 물방울이 튀고, 물막의 폭과 방향에 맞게 내리막 쪽 높이 제한도 낮춘다. 파동은 실제 수면에만 전달한다. 도착한 물줄기 끝은 충돌면까지의 거리만큼 굵기를 확보해 늘어나거나 표면이 일렁일 때 뜨는 틈을 줄였다.
- 울퉁불퉁한 지면에서는 충돌면 하나로만 물줄기의 끝과 물막을 자르면 옆으로 높아지는 지형에 일부가 묻혔다. `GroundPatch`는 같은 충돌체의 여덟 방향을 1m, 2m 거리에서 읽고 그 사이의 경사를 보간한다. 충돌점이 5cm 미만으로 움직이고 면의 방향이 거의 그대로면 측정값을 재사용한다. 새 물막마다 해당 시점의 지형을 보존한다.
- Unity 6000.7.0f1의 `InGameScene`을 복제해 Play Mode에서 검사했다. 코스 좌표 (37, −135)에서 남서쪽으로 분사하면 물줄기의 발사점부터 충돌 순간의 물줄기 중심까지 평균 수평 거리가 2.31m에서 9.01m로 늘어났다. 21,008개 궤적 중 목적지가 3m 넘게 높아지는 4,973건에서 −9m를 참조한 횟수는 4,730회에서 0회로 줄었다. 점프 높이와 가장자리를 포함한 추가 검사에서 목표 지점의 지면을 확인한 130,858건도 모두 지형이나 구조물에 맞았다. 목표 지면을 확인할 수 없는 38건은 제외했다.
- 가상 키보드의 `2`와 `NumPad 2`로 비탈 9곳, 벽과 물을 검사했다. 마른 경사면에서 물막이 나온 프레임은 수정 전 0/450, 수정 후 410/410이었다. 착탄 시간이 달라져 충돌 프레임 수가 달라진다. 마른 착탄점에 생긴 파동은 0회다. 왼쪽 벽 정면에는 기존과 같은 7.16m에서 맞았고, 벽을 타고 하천으로 내려간 물과 직접 수면에 맞은 물은 각각 물 위에서만 파동을 냈다.
- 비탈 9곳에서 물줄기 끝의 표본과 실제 지면 사이의 최대 간격은 끝 굵기 보정 전 8.6cm에서 최종 2.3cm로 줄었다. 약 56°인 비탈에 연속 분사한 932개 충돌 프레임에서 지면과 대조한 물줄기 정점 223,785개, 별도 검사에서 충돌점 90cm 이내 물막 표본 39,052개는 지면 아래로 내려가지 않았다. 이 수치는 검사한 위치의 결과다. 인접 충돌체와 모든 물방울의 접촉까지 전수 검사하지는 않았다.
- 15·30·60·120fps 간격으로 이동과 점프, 대시, 회전을 섞어 1,470프레임을 재생했다. 1,037개 충돌 프레임 모두 물막이 나왔고 마른 산길의 수면 파동, 종료 후 남은 물방울, 비정상 좌표가 없었다. [VerifyValley](../Tools/Level/VerifyValley.cs)에서 수면 12,969셀의 연결, 흐르는 16구간, 박스 622개를 확인했다.
- 이 Mac에서 정지 충돌 44프레임 중 43회는 지형을 재사용했다. 새 물막 생성을 제외하고 `JetSurface.Strike`를 각 1,500회 호출한 평균은 재사용 시 0.43µs, 매번 재측정 시 6.02µs였다. 물막 7갈래, 정점 10,429개에서 `Draw` 50회 중앙값은 0.63ms였다. 세 검사 모두 호출 스레드의 관리 힙 할당은 0바이트였다. 전체 게임 프레임 시간은 측정하지 않았다.
- Unity에서 컴파일과 플레이를 마친 시점의 콘솔 오류·경고는 0건이었다. 시작할 때는 콘솔 오류 0건, 프로파일러 경고 1건이었다. 외부 검사 코드의 변수명 중복과 선언 누락은 검사 코드에서 수정해 재실행했다. 원본 씬을 다시 열고 임시 씬을 삭제했다. 원본 씬, 지형 모델, 바닥 재질과 빌드 중 자동 저장된 설정 6개의 해시가 작업 전과 같다.
- `JJudy-Jet.app`은 원본 씬만 포함하는 macOS 범용 빌드다. 빌드 오류 0건, `com.unity.ai.inference` 셰이더 경고 145건과 Intel Mac 지원 종료 예정 경고 1건이 있었다. 빌드 후 에디터 콘솔은 오류 0건, 묶어서 표시한 경고 31건이었다. 앱 서명 및 수정된 어셈블리 포함을 확인했다. 조작 검사는 Unity Play Mode에서 했고 별도 앱에서 반복하지 않았다.
- Unity 6000.7의 [Physics.Raycast](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/physics/raycast), [Collider.Raycast](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/collider/raycast), [Physics.SphereCast](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/physics/spherecast), [Physics.SphereCastNonAlloc](https://docs.unity.com/en-us/engine/6000.7/script-reference/unityengine/physics/spherecastnonalloc), [Mesh Collider](https://docs.unity.com/en-us/engine/6000.7/manual/physics-section/physics-overview/collision-section/collider-shapes/mesh-colliders/class-mesh-collider)를 참고했다. 검증 과정에서는 `raycast-checklist.md`, `collision-checklist.md`, `playmode-verification-loop.md`와 Unity Pipeline 1.0.1의 `scripts.md`, `scenes.md`, `runtime.md`, `build-and-compilation.md`를 확인했다.

## 2026-12-29 프로토타입 격자 지형과 연속된 여울

### 플레이와 현재 씬

- [InGameScene](../Assets/Game/Scenes/InGameScene.unity)에 맵과 하천이 저장되어 있다. 초기 시점에서 `W`로 앞쪽 여울을 따라 올라가고 `S`로 하류를 따라간다. `A + Shift`를 누르면 왼쪽 벽에 대시한다. 오른쪽은 `D`로 이동하면서 `Space`로 뛰어 0.91, 1.73, 1.24, 2.36m 높이의 박스를 차례로 건넌다.
- [PrototypeFloor](../Assets/Game/Shaders/PrototypeFloor.shader)는 지면과 모든 박스에 기존 [g1630.png](../Assets/iPoly3D/Prototype%20Textures/Textures/Grey/g1630.png) 하나를 사용한다. 바닥과 경사는 코스의 수평 좌표를 공유하고 벽면은 수직으로 펼친다. 격자 한 칸은 2.6m이고 십자는 원본에 포함되어 있다. 다른 표식은 없다. 쭈디와 물의 전용 셰이더, 젖은 흔적, 윤곽선과 경사 정렬은 유지했다.
- [BuildTideCourt](../Tools/Level/BuildTideCourt.cs)가 48개 지면 조각, 바위 박스 374개와 나무 박스 248개를 묶은 21개 메시, 수면 하나를 [TideCourt](../Assets/Game/Models/TideCourt.asset)에 저장한다. 69개 지형 충돌체 모두 화면과 같은 메시를 쓴다. 이전 식생 인스턴스, 나무줄기 충돌체, 각진 바위와 폭포용 하위 메시를 정리했다. 프로젝트의 원본 모델 라이브러리는 보존했다.
- 약 265.6 × 297.6m 플레이 영역에서 물가와 둔덕을 구분하고 능선으로 오르는 길만 더 완만하게 다듬었다. 지면 표본 139,435곳에서 해당 지점과 3m 떨어진 동서남북 네 지점 평균 사이의 절대 높이 차를 비교했다. 박스는 제외했다. 이전 평균은 0.417m, 첫 시도는 0.821m였다. 첫 시도는 급경사로 정상 접근이 어려워 물이 있는 바닥은 고정하고 육지만 다듬었다. 최종 0.621m로 처음 맵에 비해 약 49% 증가했다.

### 물의 동작

- 폭포 다섯 곳의 수직 물막, 낙하 입자, 별도 소리 증폭과 낙차 전용 유량 처리를 제거했다. 북쪽 본류와 동서 지류는 여러 짧은 경사와 완만한 구간을 거쳐 출발 호수에서 만나 남쪽으로 빠진다. 강바닥과 수면은 같은 격자 대각선을 공유한다. 수면 삼각형의 가장 큰 높이 차는 0.207m다.
- [RiverFlow](../Assets/Game/Scripts/RiverFlow.cs)는 전체 하천에 30Hz 천수방정식 계산을 적용한다. 수심, 지형에 따른 압력, 유속과 거품을 계산하며 경사와 굽이에 따라 목표 유속과 공기 혼입량이 달라진다. 얕은 상태 유지를 위해 유입량과 항력을 조절하는 개방형 모델이다. [ShallowBasin](../Assets/Game/Shaders/ShallowBasin.shader)은 하천의 기울기에 국소 파동을 더해 반사와 굴절에 사용한다.
- [RiverFoam](../Assets/Game/Scripts/RiverFoam.cs)은 1,920개 표본에서 유속을 따라 이동한다. 가까운 거품은 흐름을 거슬러 네 구간을 추적해 굽이와 수위에 맞추며 마른 셀에서 끊긴다. [거품 셰이더](../Assets/Game/Shaders/RiverFoam.shader)는 기존 폭포 에셋 GUID를 유지한 수면 전용 패스다. [WaterTerrain](../Assets/Game/Scripts/WaterTerrain.cs)의 10cm 마스크와 [WaterWake](../Assets/Game/Scripts/WaterWake.cs)의 60Hz 접촉 파동 처리도 유지했다.

### 재현 및 확인

- Unity 6000.7.0f1, URP 17.7.0 PC 품질, Input System 6.7.0 및 Unity Pipeline 1.0.1을 사용했다. Unity 프로젝트 루트에서 `cd -P .`를 실행한 뒤, 아래 첫 명령은 저장된 InGameScene 하나만 연 편집 모드에서 재생성할 때 사용한다. 두 번째 명령은 사본에서 플레이한 지 1초 이상 지난 다음 실행한다. [VerifyValley](../Tools/Level/VerifyValley.cs)는 렌더링용 물 데이터, 격자 재질, 박스, 충돌면, 수면 연결과 보행 경로를 검사한다.

```sh
unity command --project-path "$PWD" --caller plugin --skill unity-pipeline --json script run --file Tools/Level/BuildTideCourt.cs --entry BuildTideCourt.Main
unity command --project-path "$PWD" --caller plugin --skill unity-pipeline --json script run --file Tools/Level/VerifyValley.cs --entry VerifyValley.Main
```

- 16,115개 수면 정점 중 실제 유동을 계산하는 12,969개가 하나로 연결됐다. 남북 9개와 동서 7개 단면에서 하류 방향 순유량과 접근 경로를 확인했다. 시작점 반경 10m 내 평균 수심은 16.9cm, 평균 유속은 0.37m/s였다. 전체 하천 평균 유속은 1.10m/s였다.
- 쭈디를 비활성화하고 물속 10개 위치를 번갈아 교란하며 18,000단계를 계산했다. 60단계마다 점검한 결과 사라진 물칸과 비정상 수치는 0개였다. 최대 수심 23.6cm, 최대 유속 2.61m/s, 초기 대비 전체 물의 양 변화는 최대 약 0.00032%였다. 측정 반복문에서 현재 스레드의 관리 힙 할당은 0바이트였다. 별도 120초 정수 시험의 수심 변화는 0이었으며, 30·60·120Hz에서 평면파의 속력은 2.094m/s였다. 마른 둑으로의 누수는 관찰되지 않았다.
- 1m 간격 78,705곳에서 지면이 빠진 곳은 없었다. 경사 5도 미만은 9,011곳, 45도 이상은 24,002곳이었다. 출발점과 이어진 보행 후보는 이전 32,324곳에서 37,039곳으로 늘었다. 격자 표본만으로는 좁은 비탈과 박스 윗면을 오판할 수 있다. 실제 컨트롤러가 처음에 멈춘 두 곳은 점프로 넘었고, 보행 검사는 박스 윗면과 급경사 경계를 피하도록 경로를 고쳤다. 최종 물길·산길 14개에서 30·60·120Hz로 모두 끝까지 이동했다. 카메라 61,155프레임에서 카메라 위치와 근평면 네 모서리의 지형 관통은 0건이었다.
- 가림이 없는 경우와 벽 뒤에서 윤곽선 패스를 켜고 끈 결과를 각각 비교했다. 벽 뒤에서만 윤곽선이 나타났다. 10.91도 경사에서 정면과 측면 모두 몸의 기울기가 경사와 일치했고 충돌체는 수직을 유지했다. 왼쪽 대시는 로컬 X −7.64m에서 충돌했다. Input System으로 2,160프레임을 재생해 네 발판 연속 점프, 마른 사면에서의 물 파편, 물속 점프의 이륙·착지 파동과 소리를 확인했다.
- Apple M3 Pro에서 Metal과 Burst를 켠 검사용 macOS 플레이어로 1,920 × 1,080 화면에 두 차례, 각 3,120프레임을 렌더링했다. 첫 600프레임은 동작 검증에 썼다. 측정한 각 2,520프레임 중 점프·대시·분사 혼합 720프레임 구간은 중앙값 7.87ms와 7.30ms, 95백분위 10.01ms와 8.51ms였다. 창 없는 렌더 텍스처 기준이며 화면 출력 지연은 포함하지 않는다. 두 번 모두 오류 0건과 종료 코드 0을 확인했다. Unity Mono 종료 로그에는 이전처럼 일부 스레드가 일찍 정리됐을 수 있다는 메시지가 있었다.

### 최종 상태

- 처음 연 에디터에는 현재 오류와 경고가 없었다. Pipeline의 과거 기록에는 오류 5건과 경고 151건이 있었다. 도중에 발생한 임시 지면 측정식의 문법 오류와 거품 메시용 배열 쓰기 오류 CS1654를 수정했다. 컴파일 실패 상태에서 거절된 플레이 진입은 재컴파일 후 성공했다. 기존 콘솔 기록은 지우지 않았다.
- 검증 앱의 빌드 경고는 기존 Unity 추론 패키지의 셰이더 145건과 Intel 지원 종료 예고 1건이었다. 임시 코드와 씬을 정리한 뒤 만든 `JJudy-Brook.app`은 오류 없이 빌드됐으며 Intel 지원 종료 예고 1건만 남았다. 최종 앱은 로컬 임시 서명 검사에 통과했다. 검증판과 비교한 결과 `level0` 및 공유 에셋 세 파일이 바이트 단위로 일치하고, 최종 어셈블리에는 테스트 진입점이 없다. 최종 앱의 일반 창에서의 수동 조작과 모바일 기기 테스트는 수행하지 않았다.
- Unity 자체 빌드 보고서와 별개로 에디터 로그에 Unity Cloud Diagnostics가 `GameAssembly.dSYM`을 찾지 못해 심볼을 업로드하지 못한 기록이 있다. 로컬 플레이어의 생성과 서명 검사는 성공했다. 소스 및 문서의 공백 검사는 통과했다. 씬의 직렬화된 빈 `m_Name`, `m_EditorClassIdentifier`, `value` 항목 11줄에서 검출된 공백은 Unity가 저장한 형식을 보존했다.
- 36초 플레이 영상은 Unity에서 키 입력과 렌더링을 함께 기록했다. macOS 미디어 판독기가 샌드박스에서 실패해 로컬 디코더로 확인했다. 비어 있는 종료 항목을 제외하고 1,920 × 1,080 영상 2,160프레임과 48kHz 스테레오 36초를 확인했다.
- 빌드 과정에서 생긴 Unity 프로젝트 설정 3개와 URP 설정 3개의 변경만 되돌려 시작 시점의 파일 해시와 대조했다. `RiverCheck`와 `BrookPlayerTrial` 및 각 메타 파일을 제거했다. 기존 활성 씬 하나만 저장된 편집 모드로 복원했다. 미사용 생성 메시, 누락된 스크립트, 기존 숲·폭포 참조는 발견되지 않았다. 작업 시작 시 변경 중이던 파일 기록은 `/private/tmp/wwb-boxbrook-1229/before`에 있다.

## 2026-12-29 숲 계곡과 물에 남는 파동 (이전 버전)

아래는 프로토타입 격자 지형으로 교체하기 전의 기록이다. 당시의 폭포와 식생은 현재 씬에서 제거했다.

### 이전 코스

- [InGameScene](../Assets/Game/Scenes/InGameScene.unity)의 호수에서 시작한다. 초기 카메라 기준으로 앞쪽 `W`가 중앙 폭포 방향이다. 제자리에서 `Space`를 누르면 도약점과 착지점에 남는 두 파동을 비교할 수 있다. 이동하면서 뛰면 처음 물을 밀어낸 곳의 물결이 계속 퍼진다.
- 왼쪽 `A + Shift`는 약 7.6m 앞 화강암 벽에 부딪히는 대시다. 오른쪽 `D`를 누른 채 착지마다 `Space`로 다시 뛰면 높이가 약 0.91, 1.73, 1.24, 2.36m인 징검바위 네 개를 건넌다. 물에서 돌로, 돌에서 물로 옮겨갈 때 물방울과 물소리가 달라진다.
- 산에서 내려오는 북쪽 물길과 서쪽·동쪽 지류가 호수에서 만나 남쪽으로 흐른다. 폭포의 낙차는 중앙 5.70m, 북쪽 7.65m, 서쪽 4.80m, 동쪽 8.10m, 남쪽 4.35m다. 각각 위와 아래에 걸어갈 수 있는 길이 있다. 중앙 폭포 위에서는 아래쪽 호수로 뛰어내릴 수 있다.

### 지형과 수면

- [BuildTideCourt](../Tools/Level/BuildTideCourt.cs)가 [TideCourt](../Assets/Game/Models/TideCourt.asset)와 씬을 갱신한다. 기존 외벽과 건물형 터널, 독립 기둥을 걷어내고 높이가 다른 강변, 숲길, 섬, 바위와 절벽을 만들었다. 이동 영역은 약 265.6 × 297.6m이고 외곽 풍경은 더 멀리 이어진다. 0.75m 간격의 지형과 바위를 먼저 만들고, 물길에만 물을 채운다. 바닥과 벽에 안내 표식은 없다. 가려지면 쭈디의 윤곽만 나타나고 몸은 경사를 따라 기운다.
- `ValleyGrove`는 나무 1,800그루를 포함한 식생과 자갈 55,618개를 727개 묶음으로 나눠 거리와 시야를 검사하고 인스턴싱으로 그린다. 직접 생성한 침엽수, 풀과 자갈, 프로젝트에 있던 polyperfect 활엽수 메시를 사용한다.
- [ValleyRiver](../Assets/Game/Scripts/ValleyRiver.cs)가 쭈디와 독립적으로 [RiverFlow](../Assets/Game/Scripts/RiverFlow.cs)를 진행한다. 30Hz의 유한체적법으로 수심, 두 방향의 운동량, 거품의 이동을 계산한다. 경사진 하상은 [Audusse 외의 정수압 재구성](https://perso.math.u-pem.fr/bouchut.francois/publications/hydroproj.pdf)을 참고했다. 일반 구간에서 Rusanov 수치 유속을 사용하고, 바위 경계는 흐름을 반사하며, 낙차가 큰 면은 아래쪽으로만 물을 보낸다.
- 같은 수면으로 위아래를 동시에 표현하기 어려운 폭포는 `ValleyFalls`가 상단의 수위와 유속을 읽어 낙하하는 물막을 그린다. `CascadeSpray`는 튄 입자가 다시 물에 닿을 때 운동량과 기포를 되돌린다. [Chentanez와 Müller의 수면·입자 결합 연구](https://matthias-research.github.io/pages/publications/hfFluid.pdf)를 참고했다. [RiverFoam](../Assets/Game/Scripts/RiverFoam.cs)의 거품 입자와 [ShallowBasin](../Assets/Game/Shaders/ShallowBasin.shader)의 미세 물결이 같은 유속을 따른다. 두 시점의 텍스처를 번갈아 혼합하는 데 [Valve의 물 흐름 렌더링 발표](https://www.realtimerendering.com/advances/s2010/index.html)를 참고했다.
- [WaterTerrain](../Assets/Game/Scripts/WaterTerrain.cs)은 10cm 간격으로 물이 있는 곳만 기록하고 물 위로 솟은 충돌 지형을 뺀다. [WaterWake](../Assets/Game/Scripts/WaterWake.cs)는 접촉점 주변의 고정된 월드 좌표에서 선형화한 천수파와 흐름에 따른 이동을 60Hz로 계산한다. 256 × 256칸 버퍼는 재사용하며 잦아든 구간은 계산을 멈춘다. 352 × 352칸의 GPU 전송 범위가 플레이어를 따라간다. 유속장과 파동은 지형에 남는다.
- 걷기, 지상 대시, 이륙, 물에 재진입하는 착지, 벽에 부딪힌 물, 분사와 방울의 재접촉이 같은 수면을 밀어낸다. 수심과 충격에 따라 진폭이 달라진다. 마른 표면에서는 무작위 크기와 방향으로 물 파편을 뿌린다. 주변 호수에 이미 남은 물결과 마른 바닥에서 흩어진 물방울이 물에 떨어져 만드는 반응은 유지한다. 기존 접촉 음원 세 개와 새로 만든 계곡 환경음 [ValleyCreek](../Assets/Game/Audio/ValleyCreek.wav)을 사용한다.
- 게임의 중력 26m/s²와 시작 호수의 기준 수심 0.17m에 맞췄다. 유속과 수위를 설계값 쪽으로 보정하며 물을 공급하고 내보내는 개방형 모형이다. 닫힌 수조의 총 질량 보존이나 지형 침식, 3차원 전체 유체 해석은 범위에 포함되지 않는다. 공개 연구를 참고해 이 프로젝트에 맞게 작성했으며 외부 엔진 코드와 새 패키지는 추가하지 않았다.

### 확인 방법

- Unity 6000.7.0f1, URP 17.7.0의 PC 품질, Input System 6.7.0을 사용했다. 이미 저장된 씬에서 바로 플레이할 수 있다. 생성기를 다시 돌리면 씬과 생성 메시·재질을 다시 저장한다. 재생성이 필요할 때만 저장된 InGameScene 하나를 편집 모드로 열고 첫 명령을 쓴다.
- 두 번째 명령은 별도 복사 씬에서 플레이를 시작하고 1초가 지난 뒤 실행한다. [VerifyValley](../Tools/Level/VerifyValley.cs)가 렌더러에 전달된 유속과 수심, 물길의 연결, 폭포 다섯 곳의 흐름과 도보 접근성을 읽어 검사한다. 플레이어나 에셋을 수정하지 않는다. 아래 명령의 작업 폴더는 Unity 프로젝트 루트다.

```sh
unity command --project-path "$PWD" --caller plugin --skill unity-pipeline --json script run --file Tools/Level/BuildTideCourt.cs --entry BuildTideCourt.Main
unity command --project-path "$PWD" --caller plugin --skill unity-pipeline --json script run --file Tools/Level/VerifyValley.cs --entry VerifyValley.Main
```

### 검증 결과

- 임시 RiverCheck 씬에서 서쪽 낙차의 연결이 빠지는 현상을 발견했다. 낙차 경계의 반올림 오차는 같은 정점에 배정된 주변 수심만 조회해 해결했고, 지류의 굽은 부분과 세 번째 징검바위 옆 물길을 넓혔다. 최종 물 메시 정점 16,176개 중 활성 물칸 12,650개가 모두 네 방향 이웃을 통해 연결됐다. 하류로 흐르는 경계 면은 중앙·북·남·서·동 순으로 10, 10, 9, 14, 14개다. 안정화 후 전체 평균 수심은 15.3cm, 시작 호수 구역 평균은 16.8cm, 평균 유속은 각각 약 0.97m/s와 0.37m/s였다.
- 경사진 바닥 위에 수면을 수평으로 놓은 120초 정수 시험에서 최대 수심 변화는 0, 최대 속력은 3.34 × 10⁻⁸m/s 미만이었다. 원형 파동은 감쇠와 반사로 최고점이 바뀌어 별도 진행 평면파로 속도를 확인했다. 17cm 수심에서 30·60·120Hz 입력 모두 2.094m/s로 이론값 2.102m/s와 약 0.4% 차이였다. 마른 둑과 반대편 수역으로 새는 파동은 관측되지 않았다. 실제 바위 근처의 혼합 접촉 시험에서 파동과 거품이 남은 8,381개 표본 중 마른 칸은 0개였다.
- 쭈디를 비활성화한 상태에서 호수와 폭포 아래에 간헐적으로 압력을 가하며 하천을 18,000단계 진행했다. 시뮬레이션 시간으로 약 10분이다. 60단계마다 점검했을 때 비정상 수치와 사라진 물칸은 0개였다. 최대 수심 23.8cm, 최대 유속 약 2.32m/s, 전체 수량의 초기값 대비 최대 상대 변화는 약 0.00095%였다. 종료 후 연결성 검사도 통과했다. 반복 계산 구간에서 현재 스레드의 관리 힙 할당은 0바이트였다. 초기화, 계측 코드와 게임 전체는 이 측정에서 제외했다.
- 플레이 영역을 1m 간격으로 검사한 78,705개 지점에서 지형이 빠진 곳은 없었다. 높이는 −5.91~54.27m였고 경사 5° 미만 9,068곳, 18~42° 31,445곳, 45° 이상 17,694곳이었다. 쭈디의 실제 이동 코드를 30·60·120Hz로 실행해 호수에서 폭포 상하단으로 가는 10개 경로를 각각 걸었다. 총 30회 모두 점프 없이 도착했고, 왼쪽 대시도 세 주기 모두 같은 벽에 닿았다.
- 23.04° 경사에서 몸의 기울기가 지면과 일치했다. 옆으로 돌아선 경우에도 오차는 0.11° 이내였고 충돌체는 수직이었다. 시점과 확대율을 바꾼 26,062프레임에서 카메라 중심과 근평면 네 모서리의 지형 관통은 0건이었다. 윤곽선 패스를 켜고 끈 동일 프레임을 비교했다. 시작 호수의 탁 트인 시점에서는 차이가 없었고 바위 뒤에서는 쭈디의 외곽 4,635픽셀에 차이가 났다.
- Input System으로 제자리 점프, 달리면서 뛰기, 대시 충돌, 네 바위 연속 점프, 물가 양방향 이동, 경사와 폭포 도약을 재생했다. 물에 착지한 네 번은 물기둥과 소리가, 마른 곳에 착지한 여섯 번은 물기둥과 착수음 없이 물 파편이 관측됐다. 영상 `JJudy-Valley.mp4`는 시험 구간 사이에 시작점과 카메라를 맞춰 프로젝트 밖에 저장했다. 1,920 × 1,080, 60fps, 36초 녹화본의 2,160프레임을 전부 디코딩했다. 빈 화면, 프레임 누락, 시간 불연속과 오디오 클리핑은 없었다. 녹화 프레임률은 재생 시간 설정이다.
- Apple M3 Pro의 에디터에서 1,091 × 611로 매회 2,520프레임씩 세 번 측정했다. 점프·대시·분사 혼합 구간의 프레임 시간 중앙값은 20.31, 13.13, 12.32ms, 95백분위는 35.56, 19.38, 14.38ms였다. 별도 반복 측정에서 전역 하천 1단계와 텍스처 전송은 0.68~0.87ms, 바위와 물이 섞인 곳의 파동 처리는 0.48~0.51ms였다. 일부 프레임은 60fps에 해당하는 16.7ms를 넘었다.
- macOS에서 별도 임시 스크립트로 같은 입력을 재생했다. 첫 배치 실행은 자동 렌더가 없어 161번째 입력에서 종료됐고 성능 표본에서 제외했다. 이후 `Camera.Render`로 1,920 × 1,080 렌더 텍스처에 그렸다. Metal과 Burst, 인스턴싱이 켜진 M3 Pro에서 매회 3,120프레임을 두 번 그렸다. 두 실행 모두 12,650칸과 폭포 5개가 확인됐고, 대시 99회, 충돌 10회, 물 착지 12회, 마른 곳 착지 5회, 수치 오류와 실행 예외 0건이었다.
- 첫 600프레임은 동작과 화면을 검증하는 데 사용했다. 이후 측정한 2,520프레임씩 두 번 중 혼합 동작 720프레임씩의 중앙값은 8.04·8.26ms, 95백분위는 8.95·9.69ms였다. 전체 측정 5,040프레임 중 5프레임이 16.7ms를 넘었다. 입력 간격은 1/60초로 고정했고 프레임 처리 시간은 실제 시계로 쟀다. 화면 표시와 수직 동기화를 제외한 측정이다. 창을 연 상태의 성능이나 모바일 실기기 성능은 검증하지 않았다.

### 빌드와 정리

- 프로젝트에 설치된 Unity CLI 1.0.1은 `--wait`를 지원하지 않아 `script recompile_status`와 `build status`로 완료를 확인했다. 임시 점검 파일은 일반 진입점이 없는 문장 형태라 `script run`에서 실패한 뒤 `script eval --file`로 정상 실행했다. 컴파일 도중 잠시 끊긴 연결은 `unity status --until-ready` 후 동일한 에디터에서 복구됐다.
- 첫 macOS 빌드의 경고는 기존 `com.unity.ai.inference` 셰이더 145건과 Unity의 Intel 지원 종료 예고 1건이었다. 임시 측정 스크립트와 메타 파일을 제거하고 다시 만든 `JJudy-Valley.app`은 오류 0건, Intel 관련 경고 1건이었다. 최종 어셈블리에서 측정용 클래스가 없고 게임 클래스와 Burst 라이브러리가 포함됐는지 확인했다. 로컬 테스트용 범용 앱으로, macOS의 기본 인증서 저장소에서 `codesign --verify --deep --strict`를 통과했다. 배포용 공증은 하지 않았다.
- 최종 앱의 실행 기록에 Metal 1,024 × 576 화면 생성, 입력 시스템 초기화와 종료가 남았다. 앱 창을 확인하는 동안 화면 도구 연결이 끊겨 이 실행본의 직접 키 입력은 확인하지 못했다. 종료 시 Mono 스레드의 조기 정리 가능성을 알리는 메시지가 있었고, 게임 코드 예외는 기록되지 않았다.
- 빌드가 자동 생성한 프로젝트 설정과 URP 설정의 차이만 원복했다. 임시 씬과 스크립트 및 해당 메타 파일은 제거했다. 원본 InGameScene 하나만 저장된 상태로 편집 모드에 두고 프로파일러, 선택과 백그라운드 재생 설정을 복원했다. 에셋 새로고침 후 메시·충돌체·스크립트 누락과 셰이더 5개의 진단은 0건이다. 컴파일은 완료됐다.
- 작업 시작 당시 Pipeline 이력에는 이전 녹음 관련 오류 3건과 경고 1건이 있었다. 구현 도중 발생한 임시 배열 쓰기 오류 CS1654와 없어진 참조 CS0103을 고쳤다. 과거 기록은 지우지 않았다. 최종 빌드 직후 Unity 콘솔의 현재 오류는 0건, 경고는 Intel 지원 관련 1건이다. 코드와 문서의 공백 검사는 통과했다. 전체 `git diff --check`가 표시한 12줄은 Unity가 씬의 빈 직렬화 필드 뒤에 쓴 공백이다.
- 이후 에디터 재확인 시 현재 오류는 0건, 경고는 1건이었다. 이때의 경고는 Profiler 전송이 밀려 512MiB 기록 버퍼 상한을 넘고 기록이 정지됐다는 내용이다. 위 플레이어 프레임 시간은 이 경고가 나기 전 두 차례의 독립 실행에서 측정했다. 프로파일러 버퍼 크기와 프레임 제한 설정은 변경하지 않았다. 변경한 에셋 32개와 메타 파일을 대조했고, 씬에서 참조하는 메시 76개 모두 파일 안에 존재했다.
- Unity CLI의 `build-run-test.md`, `playmode-verification-loop.md`와 Unity Pipeline 1.0.1의 `connectivity.md`, `runtime-setup.md`, `commands/` 아래 `editor-lifecycle-and-observability.md`, `scripts.md`, `build-and-compilation.md`, `scenes.md`, `runtime.md`, `capture.md`, `assets-and-files.md`, `materials.md`, `wait.md`를 참고했다.

## 2026-12-29 가려진 쭈디의 윤곽선과 경사 자세

- [PrototypeFloor](../Assets/Game/Shaders/PrototypeFloor.shader)의 색상과 깊이 패스에서 카메라 앞을 잘라내던 처리를 제거했다. 기존 [WaterOutline](../Assets/Game/Scripts/WaterOutline.cs)과 [SuspendedWater](../Assets/Game/Shaders/SuspendedWater.shader)의 `PlayerMask`·`PlayerOutline` 패스가 가려진 쭈디의 외곽만 그린다. 벽과 지붕은 계속 불투명하다.
- 벽의 표적, 바닥 유도선, 도약 화살표와 띠, 산의 등고선, 아치 안쪽의 줄무늬를 제거했다. 원본 `g1630.png`의 격자와 십자 무늬, 모서리 조명, 접지 그림자와 접촉 시의 물 자국은 유지했다. [BuildTideCourt](../Tools/Level/BuildTideCourt.cs)에서 장식용 UV4를 없애고 [TideCourt](../Assets/Game/Models/TideCourt.asset)를 재생성했다.
- [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)는 쭈디를 받치는 충돌체에서 발밑의 보행 가능한 면을 찾는다. [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)는 캐릭터 충돌체의 아래쪽 구 중심을 축으로 몸 전체를 기울이고 [WaterContact](../Assets/Game/Scripts/WaterContact.cs)는 그 방향에 맞춰 발바닥과 수면 접촉을 계산한다. 방향을 틀어도 기울기는 지면을 따르며, 평지와 공중에서는 서서히 수직으로 돌아온다. 카메라 추적과 점프는 수직인 이동 기준을 사용한다.
- 카메라는 시야를 가리는 물체를 피하려고 회전하지 않는다. 가장 낮은 시점으로 확대했을 때 카메라가 산과 구조물 안으로 들어가는 경우만 주변의 저장된 지형 높이에 맞춰 들어 올린다. 사용자가 정한 방향과 배율은 따로 유지한다.

### 검증

- Unity 6000.7.0f1에서 `script run --file Tools/Level/BuildTideCourt.cs --entry BuildTideCourt.Main`을 실행했다. 원본 InGameScene 파일은 그대로다. 메시 72개 중 UV4가 있던 22개의 정점 94,607개에서 해당 속성을 제거했다. 메시 ID, 위치, 법선, UV3와 삼각형 인덱스가 모두 이전과 일치했다. 충돌체 35개의 월드 좌표 정점과 삼각형 63,752개도 변경 전과 같았다.
- 임시 씬 StanceCheck에서 같은 프레임의 윤곽선 유무를 비교했다. 완전히 보이는 6개 시점에서는 차이가 없었다. 지붕에 일부 또는 전부 가릴 때, 벽 뒤와 산 너머에서는 가려진 외곽에만 차이가 났다.
- `editor.playmode`와 `script eval`로 30·60·120Hz에서 이동, 방향 전환, 점프와 착지, 대시 충돌을 검사했다. 경사로 17.41°와 북쪽 산 35.39°에서 자세가 지면에 맞았고 충돌체는 0°였다. 같은 경사로에서 90° 방향을 바꿔도 기울기는 유지됐다. 계단의 수평면과 터널에서는 0°였다. 연속 점프 일곱 번, 공중 대시와 터널 통과 결과는 수정 전과 같았다.
- 낮은 시점까지 포함한 북쪽 산 시험 25,024프레임에서 카메라가 지면 아래에 있던 경우가 1,921건에서 0건으로 줄었다. 별도로 산, 남쪽 경사로, 서쪽 아치와 긴 터널에서 대시와 카메라 회전을 조합한 41,992프레임 중 카메라 중심과 근평면 네 꼭짓점의 지형 관통은 0건이었다. 지면 방향과 카메라 높이 계산을 함께 2만 번 호출한 구간에서 관리 힙 할당은 0바이트였다.
- 프로젝트 외부에 구간별로 시작 위치와 시점을 맞춘 플레이 영상 `JJudy-Stance.mp4`를 저장했다. 1,920 × 1,080, 60fps, 24초다. 1,440프레임을 모두 디코딩했고 시간 간격 이상이나 빈 화면, 오디오 클리핑이 없었다. 카메라 관통 보정 후 동일한 입력을 다시 재생해 영상 속 구간에서는 보정량이 0임을 확인했다.
- 검증 중 Unity 녹음 출력 전환에서 FMOD 오류 3건과 오디오 장치 변경 경고 1건이 발생했다. 일반 재생에서 오디오 처리 시간이 멈춰 임시 씬에서 `AudioSettings.Reset(AudioSettings.GetConfiguration())`을 한 번 실행했다. 다시 플레이를 종료했다가 시작한 뒤 546프레임을 녹음 없이 재생했다. 마른 길 176프레임에서는 물소리와 물결이 없었다. 물길 176프레임에서 소리 117프레임, 물결 150프레임을 검출했다. 프로젝트 오디오 설정과 게임 코드는 이 복구 과정에서 변경하지 않았다.
- 컴파일 중 잠시 연결이 끊겨 `unity status --until-ready` 후 재접속했다. 임시 씬과 메타 파일을 제거하고 InGameScene 편집 모드와 Profiler 기록 설정을 복원했다. `script recompile_status`는 완료, 셰이더 3개의 진단과 원본 씬의 누락 스크립트는 0건이다. `console get --level warn --tail 20`에서 앞서 발생한 녹음 관련 이력을 확인했고 최종 `console status`의 현재 오류와 경고는 0건이다. 별도 기기 빌드는 실행하지 않았다.
- Unity CLI의 `playmode-verification-loop.md`와 Unity Pipeline 1.0.1의 `connectivity.md`, `commands/` 아래 `editor-lifecycle-and-observability.md`, `scripts.md`, `build-and-compilation.md`, `scenes.md`, `runtime.md`, `capture.md`, `wait.md`를 참고했다.

## 2026-12-29 쭈디 이동 코스 확장과 발목 아래의 얕은 물

- [InGameScene](../Assets/Game/Scenes/InGameScene.unity)과 [TideCourt](../Assets/Game/Models/TideCourt.asset)를 [BuildTideCourt](../Tools/Level/BuildTideCourt.cs)로 다시 만들었다. 외벽 안쪽 기준 가로와 세로를 각각 128.8 × 144.8에서 257.6 × 289.6유닛으로 늘렸다. 면적은 약 4배다. 바닥은 높이 0, 수면은 0.17이다. 기본 시점의 W가 코스 앞쪽이다. 이동 속도, 점프 높이, 대시 거리와 조작은 유지했다.
- 출발점에서 W와 Shift를 함께 누르면 9.4유닛 앞의 정면 벽에 닿는다. 왼쪽과 뒤쪽에는 서로 다른 방향으로 휜 벽이 있다. A로 왼쪽 아치에 맞춰 W로 진입하면 기둥 없이 통과해 북쪽 산으로 갈 수 있다. 정면 두 통로의 폭은 각각 16.2유닛, 남동쪽 긴 터널은 18유닛이다.
- D로 달리며 각 단과 다리의 끝에서 Space를 눌러 일곱 번 점프하면 1.35유닛짜리 단 세 개, 떨어진 다리 세 개, 마지막 착지대를 건넌다. 틈은 순서대로 3, 3.8, 4.4, 4유닛이다. 떨어지면 아래의 물길이나 옆 계단으로 돌아갈 수 있다. 남동쪽 도약대 끝에서는 오른쪽으로 점프한 뒤 공중에서 대시해 9유닛 간격을 건넌다. 평지에서 물결만 보려면 출발점에서 S로 달리고 점프한 뒤 멈춘다.
- [WaterTerrain](../Assets/Game/Scripts/WaterTerrain.cs)이 고정 충돌 메시를 32 × 32셀 단위로 투영해 물길, 경사면과 상부 보행면을 구분한다. [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)의 `BasinDepth`가 수심의 기준이다. 수심이나 코스를 변경할 때는 저장된 InGameScene을 편집 모드로 열고 Unity Pipeline의 `script run --file Tools/Level/BuildTideCourt.cs --entry BuildTideCourt.Main`으로 메시와 수면 높이를 함께 갱신한다.
- [WaterContact](../Assets/Game/Scripts/WaterContact.cs)는 [천수방정식](https://www.clawpack.org/riemann_book/html/Shallow_water.html)을 정지 수면 주위에서 선형화한 높이 방정식 `ηₜₜ = g ∇·(D ∇η)`을 쓴다. 게임 중력 26, 최대 수심 0.17, 셀 간격 0.1, 초당 90회 고정 적분이다. 수심이 작아지는 경계에서는 이웃 두 셀 중 얕은 쪽 수심으로 유량을 제한한다. 벽은 통과 유량을 0으로 둔다. 파동의 중첩과 감쇠를 계산하며 수위가 영구적으로 바뀌는 범람이나 유체가 캐릭터를 밀어내는 현상은 모델링하지 않는다.
- [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)가 갱신한 발 관절과 실제 이동 경로를 따라 수면을 누르고 양옆으로 물을 밀어낸다. [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)와 [JetSurface](../Assets/Game/Scripts/JetSurface.cs)에서 이륙, 착지, 큰 방울, 대시 충돌과 분사에 맞춰 물보라와 파문을 연결했다. 발 디딤, 대시·이륙과 착지에 [물소리 세 가지](../Assets/Game/Audio/)를 사용한다.
- [ShallowBasin](../Assets/Game/Scripts/ShallowBasin.cs)은 움직이는 영역만 월드 좌표에서 계산하고 플레이어 주변 352 × 352 높이·거품 표본만 RGHalf 텍스처로 전달한다. [수면 셰이더](../Assets/Game/Shaders/ShallowBasin.shader)는 변위와 경사, 굴절, 하늘과 화면 공간 반사, 거품을 합성한다. 파동이 잦아들거나 영역을 벗어나면 수면은 삼각형 두 개로 돌아간다. 화면 공간 반사는 모바일에서 생략한다.
- 초기 내리막 시점 보정은 같은 날 위에 기록한 윤곽선과 카메라 관통 방지 처리로 교체했다.

### 검증

- Unity 6000.7.0f1에서 InGameScene 복제본으로 검사했다. 코스의 메시 충돌체 35개, 충돌 삼각형 63,752개와 메시 에셋 72개의 연결, 최고 높이 19.485유닛, 산의 최대 경사 43.793°를 확인했다. 30·60·120Hz에서 캐릭터 이동 함수를 실행해 일곱 번의 연속 점프, 정면과 사선 벽 충돌, 터널과 경사로 통과를 검사했다. 출발점에서 남동쪽 계단을 올라 도약대까지 걸어갈 수 있다. 첫 단은 달리기만 하면 막혔다. 9유닛 간격에서는 점프만 하면 물에 떨어지고 공중 대시를 더하면 건너편에 착지했다.
- 열린 수면, 터널 아래와 벽 앞에서 충격을 한 번씩 주고 높이·거품 3,345,408쌍을 확인했다. 비정상 수치와 정면 벽 너머 파고는 0건이었다. 열린 수면에서 파동 에너지가 가장 큰 고리는 1초에 약 3, 2초에 4.6, 3초에 6.6유닛까지 이동했다. 약 6.6~7.2초 뒤에는 수면이 정지 상태로 돌아왔다.
- 높이 2.2, 반지름 0.84인 쭈디의 충돌체로 정면 두 아치와 긴 터널, 서쪽 곡면 벽 옆 통로를 검사했다. 네 경로의 4,004개 지점 모두 높이 0.044는 물속이고 0.21은 물 밖이었다. 출발 자세의 좌우 발 관절 높이는 각각 0.203, 0.202였다. 저장한 충돌 메시로 별도 계산한 8곳의 파동도 모두 감쇠했다.
- 같은 속도로 마른 상부와 얕은 물을 각각 15유닛 달렸다. 마른 곳에서는 176프레임 동안 물보라, 수면 변위와 물소리가 없었다. 물길에서는 150프레임 동안 수면이 움직였고 발 디딤 소리와 물보라가 발생했다. 시작 시 물소리 세 가지가 미리 로드됨을 확인했다.
- 최초 녹화에서 산을 내려가는 쭈디 뒤로 산이 뚫려 보여 카메라 보정과 지형 표시를 분리했다. 북쪽 산을 대시로 넘으며 30·60·120Hz, 25·27·36·55°와 확대 배율 0.52·1.73을 조합했다. 12,512프레임에서 쭈디의 몸과 발목에서 카메라로 향하는 선을 산이 가린 경우는 모두 0건이었다.
- 가상 키보드로 60Hz에서 터널 왕복, 벽 대시 연타, 점프·대시·회전·분사와 정지를 2,520프레임 재생했다. 대시 268회와 벽 충돌 204회가 발생했다. 높이·거품 표본 14,744,576쌍에서 비정상 수치가 없었고 오디오 클리핑이 없었다. 다른 시험에서는 물결이 남아 있을 때 쭈디를 비활성화하고 다시 켜면 수면을 재사용했다. 그대로 비활성화해 물결이 소멸하면 동적 메시와 텍스처가 해제됐고 재개할 때 각각 하나씩 생성됐다.
- Apple M3 Pro 에디터의 1,024 × 611 게임 뷰에서 녹음과 수면 표본 추출을 끄고 같은 조작을 반복했다. 카메라 렌더링 종료 사이 실제 시간의 중앙값과 95백분위는 터널 왕복 10.63·14.14ms, 벽 대시 연타 10.78·15.31ms, 복합 동작 11.17·13.39ms였다. 코스 높이와 경계 표본은 5,382,144개로 개당 4바이트다. 건드린 물결이 잦아들면 수면의 정점 수가 62,001개에서 4개로 돌아왔다.
- 프로젝트 외부에 실제 입력을 재생한 게임 카메라 영상 `JJudy-Tide-Court.mp4`와 코스 안내도를 저장했다. 영상은 구간별로 시작 위치와 시점을 맞췄다. 1,920 × 1,080, 60fps로 녹화한 2,224프레임을 모두 디코딩했다. 시간 간격 이상, 누락된 프레임과 빈 화면은 없었다.
- 작업 전부터 Profiler 메모리 한도 경고 2건이 있었다. 두 번째 플레이를 종료할 때 같은 경고 후 씬 복원 중 에디터가 응답하지 않았다. 사용자의 승인을 받아 해당 프로젝트의 에디터만 강제 종료했다. CLI로 연 에디터가 종료돼 Hub에서 같은 버전으로 열었다. 저장된 씬과 에셋을 확인하고 검증 중 Profiler 기록을 잠시 껐다. 이후 세 차례 모두 정상적으로 플레이를 종료했다. 임시 복제본을 제거하고 InGameScene 편집 모드와 Profiler 설정을 복원했다. 최종 컴파일이 완료됐고 셰이더 3개의 진단 메시지와 에디터 콘솔의 오류·경고는 0건이었다. 기기 빌드는 실행하지 않았다.
- Unity CLI에서 `editor.playmode`와 `script eval`로 동작을 확인했다. 임시 참조 검사에서 `using var` 구문이 해석되지 않아 명시적으로 해제하도록 바꿔 재검사했다. 원본 씬의 누락 스크립트는 0개였고 수면과 소리 연결이 모두 유지됐다. `script recompile_status`, `console status`와 `console get --level warn --tail 20`으로 최종 상태를 확인했다.
- Unity CLI의 일반 작업, 플레이 검증, 연결 진단과 프로젝트 열기 문서를 참고했다. Unity Pipeline 1.0.1에서 참조한 문서는 `connectivity.md`와 `commands/`의 `editor-lifecycle-and-observability.md`, `scripts.md`, `build-and-compilation.md`, `runtime.md`, `capture.md`, `wait.md`다.

## 2026-12-28 쭈디의 물방울과 파편이 벽에 닿을 때 흘러내리는 효과

- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)와 [WaterSplash.Contacts](../Assets/Game/Scripts/WaterSplash.Contacts.cs)에서 방울, 갈라진 파편과 미세 물보라의 실제 궤적을 짧은 구간으로 나눠 함께 검사한다. 첫 프레임에는 몸과 손끝, 물막과 방울 사이도 확인한다. 트리거와 캐릭터 컨트롤러는 제외한다. 현재 코스의 고정된 충돌체를 기준으로 막히지 않은 구간은 일반 방울 0.068초, 분사 포물선 0.029초 단위로 재사용한다. 방울의 중심이 해당 면에 도달할 때 접촉을 처리한다. 그전에는 길게 늘어난 방울의 앞뒤와 양옆, 물막·실처럼 늘어진 물줄기와 바닥 파문이 벽을 넘어가는 부분만 잘라낸다.
- 벽면에서는 진행 방향으로 살짝 밀리며 납작해진 방울 아래에 물이 맺힌다. 중력 방향을 표면에 투영해 아래로 가속하고 가는 꼬리가 남았다가 옅어진다. 턱과 아치 아래에서는 실제로 벽이 이어지는 길이까지만 그린다. 벽 접촉은 파문을 만들지 않는다. 바닥에 떨어질 때의 반응과 쭈디가 직접 부딪힐 때의 대시 파동은 유지했다. 벽에 남는 물자국은 동시 320개까지다. 한도에 이르면 작거나 사라져 가는 자국부터 교체하고, 메시 공간이 부족하면 잔방울 버퍼에 그린다.
- [WaterContact](../Assets/Game/Scripts/WaterContact.cs)의 이동 중 잔물방울과 [WaterJet](../Assets/Game/Scripts/WaterJet.cs)의 입가 물보라도 방출 위치를 전달한다. [JetFlight](../Assets/Game/Scripts/JetFlight.cs)의 분사 단면이 벽에 걸치면 화면에 보이는 쪽을 기준으로 방울과 분사 종료 시 파편을 내보낸다.

- 임시로 복제한 InGameScene에서 15·30·60·120Hz별로 큰 방울과 잔방울, 파편, 포물선 분사, 지연 방출, 벽을 가로질러 생기는 방울, 벽에서 멀어지는 방울, 바닥과 모서리를 나눠 36가지 조건을 확인했다. 무거운 방울은 벽에서 가속하며 내려오고 소멸했다. 트리거 뒤 두께 0.014유닛의 얇은 벽을 향해 속도와 거리를 바꾸며 240Hz까지 1,010회 검사했다. 이른 충돌과 놓친 충돌은 없었다. 실제 코스 충돌체 108개의 노출된 벽면 432곳에서 물자국이 생겼고 아래로 흐르는 동안 표본 정점이 벽에서 떨어지거나 바닥 파문·대시 파동이 생기는 사례가 없었다. 지면에 묻힌 면은 검사에서 제외했다.
- 초기 시험에서 공기 저항이 있는 궤적의 이동 비율을 시간 비율로 계산해 얇은 벽을 늦게 감지했고, 가까이서 분사할 때는 일부 입자가 벽 안에서 시작했다. 실제 위치와 분사 단면을 기준으로 고쳤다. 이어 30Hz 복합 동작에서 잔방울 하나가 벽 뒤에 잡혀 모서리를 따로 검사했다. 바닥 위를 스치는 궤적을 직선으로 근사하면 바닥이 먼저 감지됐다. 이때 실제 높이를 복원해 나머지 구간을 다시 검사한다. 같은 750건에서 벽 통과는 42건에서 0건, 잘못 생긴 바닥 파문은 56건에서 0건으로 줄었다. 미세 물보라 550건과 바닥에서 다시 튀는 파편을 낳은 192건도 통과했다.
- 옆 벽 너머로 퍼진 대시 물막에서 방울이 생성되는 경우가 있어 최초 충돌 지점부터 물막 가장자리까지도 검사한다. 평평한 벽과 둥근 기둥 각각에 얇은 벽을 직각으로 붙여 15·30·60·120Hz에서 두 번씩 시험했다. 처음에는 높이 11유닛 위로 넘어간 방울도 통과로 집계해, 벽을 궤적보다 높여 분리했다. 이후 기둥과 벽이 맞닿는 안쪽에서 물자국이 옆으로 흐를 때도 인접한 면에 막히도록 보완했다.
- 입자 중심이 닿기 전에 큰 방울 끝과 바닥 파문, 변신 물막이 얇은 벽 밖으로 나와 가장자리를 따로 검사했다. 대시 물막에는 최초 충돌면도 적용했다. 보정 후 두 벽이 만나는 시험 988프레임에서 벽을 넘어간 방울 중심과 물자국은 없었다. 별도의 60Hz 조작 시험 1,360프레임에서도 두께 0.02유닛인 벽의 뒷면을 0.001유닛 넘긴 물보라 메시 정점이 없었다.
- Unity 6000.7.0f1에서 형태 전환과 점프·회전·분사·대시를 개별 및 복합 입력으로 재생했다. 60Hz에서 형태 10개를 전부, 15·30·120Hz에서는 대표 3개를 전환했다. 총 5,822프레임의 잔방울 중심 3,847,209개와 880개 표본 프레임의 방울·파편 중심 427,850개가 벽 안쪽 판정선(앞면에서 0.015유닛)을 넘지 않았다. 물보라 메시 정점 14,889,748개와 인덱스에 비정상 값이 없었고 모든 구간을 마친 뒤 방울·파편·물자국과 메시가 비었다.
- 방울 2,400개와 파편 2,048개가 동시에 존재하는 경우와 320개 물자국이 남는 경우도 정상적으로 소멸했다. 잠시 비활성화했다가 복귀할 때는 효과를 재사용했고, 완전히 사라진 뒤에는 새로 생성됐다. 별도로 장애물이 없는 구간에서 방울 2,400개와 파편 1,800개의 검사 시점을 분산해 180번 측정했다. `ResolveContacts`의 중앙값은 0.514ms, 95백분위는 0.918ms였다. 해당 스레드의 관리 힙 할당은 0바이트였다. 조작과 메시 수치로 확인했으며 화면 녹화와 기기 빌드 성능 측정은 하지 않았다.
- 초기 `RaycastCommand.ScheduleBatch` 인자 순서 오류 2건과 임시 검사 코드의 변수명 충돌을 수정했다. 재컴파일 중 에디터 연결이 잠시 끊겨 준비 완료 후 다시 확인했다. 작업 전 Pipeline 기록에는 오류 2건과 경고 6건이 있었다. 작업 중 기존과 같은 프로파일러 버퍼 경고 9건이 추가됐다. 설정과 이전 기록은 그대로 두었다. 최종 `script recompile_status`는 완료, `console status`의 에디터 오류와 경고는 모두 0건이다. 임시 씬과 검사 스크립트를 정리한 뒤 InGameScene 편집 모드를 복원하고 원본 씬 파일 해시와 새 스크립트의 임포트를 확인했다.
- Unity CLI의 `integration-advanced.md`, `diagnostics-maintenance.md`, `playmode-verification-loop.md`와 Unity Pipeline 1.0.1의 `connectivity.md`, `commands/` 아래 `scripts.md`, `build-and-compilation.md`, `scenes.md`, `assets-and-files.md`, `runtime.md`, `editor-lifecycle-and-observability.md`를 참고했다.

## 2026-12-28 쭈디 연속 대시와 복합 동작의 프레임 시간 단축

- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)와 [FineSpray](../Assets/Game/Scripts/FineSpray.cs)가 물방울과 물막을 같은 Burst 작업에서 그릴 수 있도록 정점과 인덱스 버퍼를 재사용한다. 바닥 물결에서 방출하는 방울까지 확정한 뒤 살아 있는 항목만 복사한다. 물줄기나 바닥 물결을 그리는 동안 물보라 메시를 계산하고 같은 프레임에 완료한 뒤 업로드한다. 이동 판정과 대시의 거리·시간, 방울 2,400개와 벽 파동 12회분 한도, 입자 밀도와 셰이더는 그대로다.
- [LiquidSurface](../Assets/Game/Scripts/LiquidSurface.cs)가 32,642개 정점의 변형과 부피 보정을 Burst로 계산한다. [WaterWaves](../Assets/Game/Scripts/WaterWaves.cs)는 몸체 정점 버퍼를 빌려 제자리에서 파동을 적용하고 [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)는 비활성화할 때 몸체와 변형용 버퍼를 함께 해제한다. [JetSurface](../Assets/Game/Scripts/JetSurface.cs)가 물줄기와 충돌 물보라의 메시를 계산할 때 물막이 갈라지는 시점에 영향을 주는 파형은 원래 연산 순서를 쓴다.
- [WaterContact](../Assets/Game/Scripts/WaterContact.cs)의 바닥 물결은 각 행에서 파동이 전파될 수 있는 범위와 현재 화면에 그릴 범위를 구분한다. 이웃 행과 새로 유입된 물방울을 포함해 계산한다. 초당 90회의 물리 계산 간격, 격자 크기와 표시 기준을 유지했다.
- Apple M3 Pro, Unity 6000.7.0f1, 게임 뷰 1,092×658에서 InGameScene 복제본으로 측정했다. 키보드 입력은 60Hz로 재생했고, 연속된 Input System 동적 업데이트 사이의 실제 경과 시간을 쟀다. 대기 2초, 이동·점프 4초, 대시 키 유지 4초, 방향 반전 대시 6초, 대시·점프·회전·분사 6초, 분사 5초, 변신 4초, 벽 접근 3초, 벽 연타 5초, 초당 20회 벽 대시 4초, 벽 앞 복합 동작 5초, 정리 4초를 두 바퀴 돌았다. 구간 시작 위치를 맞춘 6,240프레임을 수정 전 1회와 최종 3회 비교했다. 회당 대시 438회, 벽 충돌 326회, 점프 32회였고, 매 프레임의 대시·충돌·점프 발생 여부와 회전·분사·형태 상태가 모두 원본과 일치했다.
- 전체 프레임 간격의 중앙값은 17.35ms에서 7.60ms, 95백분위는 24.042ms에서 11.145ms로 줄었다. 60fps 기준인 1/60초를 넘긴 프레임은 3,447/6,240개에서 80/18,720개로 줄었다. 최종 세 번의 초과 횟수는 53회, 12회, 15회였다. 방향 반전 대시 중 초과한 비율은 63.89%에서 0.32%, 초당 20회 벽 대시는 97.50%에서 0.21%, 벽 앞에서 점프·회전·분사를 섞은 대시는 100%에서 0.50%였다. WaterMorph와 WaterSplash의 Update 및 LateUpdate를 합한 메인 스레드 시간의 95백분위는 19.01ms에서 6.10ms로 줄었다.
- 120Hz 간격으로 초당 20회 벽 대시를 30초간 입력했다. 실제 충돌은 599회였고, 3,600프레임 중 1개가 1/60초를 넘었다. 이 구간을 5초씩 나눈 여섯 구간에서 네 콜백의 합은 95백분위 기준 3.90~3.96ms였다. 이어서 15초간 점프·회전·분사를 섞어 벽에 300회 더 충돌했다. 별도로 위치를 초기화하지 않고 실제 시간에 맞춰 93초간 이동부터 변신·대시·연타까지 이어서 실행했다. 대시 1,065회, 벽 충돌 1,021회, 점프 43회 중 물보라 정점은 최대 64,900개였다. 14,041프레임 중 59개가 1/60초, 13개가 1/30초를 넘었다. 입력 종료 후 물방울·파편·벽 파동·물줄기·물보라 정점은 모두 0개였다.
- 원본과 최종 3회 모두 연속된 프레임 번호를 확인했다. 원본의 두 바퀴 사이에도 벽에서 캐릭터 위치가 최대 약 0.91유닛 달랐다. 원본과 비교하면 최종 2회는 기록한 좌표가 같고 1회는 벽에서 비슷한 크기의 편차가 있었다. 연출 비교에는 같은 시점의 같은 입력 상태를 원본 계산과 최적화 계산에 함께 사용했다.
- 원본 계산과 같은 상태를 대조했다. 첫 변형 시 몸체의 기준 형태를 갱신하는 순서가 달라지면서 생긴 차이를 고쳤다. 120가지 자세에서 최대 정점 차이는 0.0000033유닛 이내였다. 바닥 물결은 572단계에서 격자 37,486,592칸을 비교했다. 높이와 거품의 최대 차이는 0.00000021 이내였고 95개의 메시 인덱스가 일치했다.
- 물줄기 단면은 초기 Burst 변환에서 임계값 근처의 정점 8개가 달라질 때가 있었다. 분사 시계를 7,200초 앞당기자 차이가 커져 물막의 위상과 굴곡을 따로 계산했다. 수정 후 평소와 7,200초 경과 조건에서 각각 964개의 물줄기 메시를 원본과 비교했다. 정점 수와 삼각형 인덱스가 모두 같았고 최대 정점 차이는 각각 0.000060유닛, 0.0112유닛 이내였다. 물보라 49개와 미세 방울 48개 표본도 정점 수가 같았고 최대 위치 차이는 0.000049유닛 이내였다.
- 성능 측정과 별도로 15·30·60·120Hz 입력 간격에서 11,700프레임을 재생해 대시 808회, 벽 충돌 579회, 점프 64회를 확인했다. 매 프레임 버퍼 한도를 확인하고 약 0.2~0.25초 간격으로 몸체와 물보라·잔방울·물줄기·착지·바닥 물결 메시를 검사했다. 표본 정점 84,261,313개와 인덱스 461,944,290개에서 비정상 좌표나 범위 초과가 없었다. 별도로 화면 버튼, 카메라 회전·확대, 10가지 형태 전환을 실행했다. 잠시 비활성화했다가 재개한 4회는 물보라를 재사용했고 완전히 소멸한 뒤 1회는 새로 생성됐다. 실제 표시 화면 6장도 확인했다.
- 드문 지연이 남아 있다. 최종 3회 중 9프레임은 1/30초를 넘었다. 최장 664ms는 입력이 끝난 구간으로, 해당 프레임에서 네 콜백의 합은 0.97ms였다. 원본에서도 1,358ms 지연이 있었다. 에디터와 게임 루프 등을 별도 기록한 추가 93초 시험에서는 15,351프레임 중 20개가 1/60초를 넘었고 1/30초를 넘긴 프레임은 없었다. 이때 첫 벽 충돌에서 네 콜백이 24.14ms 걸렸다. 별도 측정한 첫 충돌은 8.19ms였다. 첫 호출에 비용이 더 드는 경향은 확인했으나 최장 지연의 원인은 특정하지 못했다. 에디터에서 입력 갱신 간격을 측정했으므로 실제 기기 빌드에서의 표시 프레임 수는 확인하지 않았다.
- 초기에 정적 방향표와 bool 필드 때문에 발생한 Burst 컴파일 오류를 해결했다. 임시 도구의 ProfilerRecorder 호출과 착지 메시 검사도 고쳤다. 생성 직후 화면에 보이지 않는 착지 메시에는 아직 법선이 없어 실제로 활성화된 동안 검사했다. 재컴파일 중 연결이 잠시 끊겨 준비 완료 후 다시 확인했다. 작업 전 Pipeline 기록에는 오류 2건과 프로파일러 경고 5건이 있었다. 프로파일러 설정을 바꾸거나 기존 기록을 덮어쓰지 않았다. 임시 검증 스크립트에는 사용하지 않는 필드와 이전 버전 조회 API에 대한 진단이 있었다. 프로젝트는 컴파일 완료, 최종 에디터 콘솔 오류·경고 0건, 작업 중 Pipeline에 추가된 오류·경고 0건이었다. 임시 씬과 검사 자료를 정리하고 InGameScene 편집 모드를 복원했다. 원본 씬 파일 해시도 같았다.
- Unity CLI의 `integration-advanced.md`, `diagnostics-maintenance.md`, `playmode-verification-loop.md`, 프로파일러 분석의 `pipeline-backend.md`, Unity Pipeline 1.0.1의 `connectivity.md`와 `commands/` 아래 `editor-lifecycle-and-observability.md`, `runtime.md`, `scenes.md`, `assets-and-files.md`, `scripts.md`, `build-and-compilation.md`, `profiling-and-memory.md`, `capture.md`를 참고했다.

## 2026-12-28 점프 중 쭈디의 팔 길이 조정

- [WaterContact](../Assets/Game/Scripts/WaterContact.cs)의 `ArmStroke.Point`에서 어깨 바깥으로 뻗는 길이를 70%로 줄였다. 손목의 위상과 물방울 분리 시점은 그대로 두고, 관절과 물방울이 같은 손끝 위치를 쓰도록 유지했다. 착지하면 기존 복귀 시간에 맞춰 기본 자세로 돌아온다.
- Unity 6000.7.0f1 임시 씬에서 15·30·60·120fps별로 제자리와 방향 전환 점프를 검사했다. 점프 진행률 14% 이후부터 착지 전까지 양팔 680개 표본에서 어깨와 손끝의 수평 거리가 수정 전 계산값의 70%였다. 60fps에서 평균 0.750에서 0.525유닛으로 줄었고 점프 높이는 2.47488유닛이었다. 정면 윤곽에서 팔이 끊긴 프레임은 없었다. 8회 모두 양손에서 각 3번씩 물방울이 위로 떨어져 나왔고 착지 후 점프 자세의 가중치가 0으로 돌아왔다.
- 컴파일 완료, 셰이더 메시지와 새 콘솔 오류·경고 0건을 확인했다. 작업 전에는 프로파일러 버퍼 경고 1건이 있었다. 임시 검증 자료를 정리하고 InGameScene 편집 모드를 복원했다. 별도 기기 빌드는 실행하지 않았다. Unity CLI와 Pipeline은 아래 점프 작업과 같은 문서를 참고했다.

## 2026-12-28 쭈디의 점프 높이와 팔에서 흩어지는 물방울

- [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs) 기본값과 [InGameScene](../Assets/Game/Scenes/InGameScene.unity)의 JJudy 점프 높이를 1.65에서 2.475유닛으로 올렸다. 중력 26과 이동 속도, 충돌체, 카메라 설정은 유지했다. [WaterBounce](../Assets/Game/Scripts/WaterBounce.cs)에서 이륙 시 압축과 반동을 키웠다. 정점에서 몸이 옆으로 퍼지고 하강하면서 다시 세로로 길어진다.
- [WaterContact](../Assets/Game/Scripts/WaterContact.cs)가 양팔의 기존 관절을 따라 손끝까지 시차를 두고 위아래로 흔든다. [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)와 [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)는 몸통이 물방울이 된 동안에도 팔을 남긴다. 대시와 회전에는 해당 동작을 우선한다. [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)는 손이 위로 튀다 느려질 때 가는 물줄기를 끊어 파편으로 흩뿌린다. 손마다 분리 시점을 달리하고 물방울의 수와 크기, 속도, 방향을 바꾼다. 정점 부근에서 몸통의 방울이 떨어지는 시점도 점프마다 달라진다.
- Unity 6000.7.0f1에서 InGameScene 복제본에 가상 키보드 입력을 넣었다. 첫 검증에서 손끝의 로컬 좌표를 월드 좌표로 사용한 문제와 착지 때 손이 바닥 아래로 내려가는 문제를 고쳤다. 15·30·60·120fps 간격으로 제자리와 방향 전환 점프 8회를 검사했다. 60fps에서 캐릭터의 최대 상승량은 1.64949에서 2.47488유닛, 120fps에서는 1.64995에서 2.47489유닛이었다. 점프 진행률 14% 이후 착지 전까지 정면 PlayerMask의 양팔과 몸 사이에 빈 열이 없었고, 손끝과 물방울 방출에 쓴 관절 좌표의 차이는 0.000003유닛 이하였다. 양손에서 각각 3회씩 나온 큰 방울 총 48개의 발사값으로 궤적을 계산했다. 분리 후 0.08초가 지난 첫 프레임에 모두 해당 손끝보다 0.30유닛 이상 높았다.
- 60fps에서 착지 직전 예약한 재점프, 공중 회전·대시·분사·변신, 도약과 동시 대시, 회전과 분사 조합을 확인했다. 공중에서 0번을 약 0.38초 간격으로 두 번 누르면 기존 물방울 한도 2,400개에 8프레임 동안 도달했다. 이때 새 방울이 일부 생략될 수 있다. 공용 한도는 유지했다. 입력 종료 3초 후 일반 방울·파편·물줄기는 모두 0개였다.
- 프로젝트에 고정된 CLI 1.0.1에서는 재컴파일의 `--wait`와 필드 조회의 `--type`을 지원하지 않아 각각 `script recompile_status`와 `component get_fields --component`로 확인했다. 도메인 재로드 도중 콘솔 조회가 중단돼 준비 완료 후 다시 확인했다. 컴파일 완료, 물 셰이더 메시지 0건, 새 콘솔 오류·경고 0건이었다. 작업 전 Pipeline 기록에는 오류 2건과 경고 4건이 있었다. 원본 씬을 편집 모드로 복원하고 임시 검증 자료를 정리했다. 기기 빌드는 실행하지 않았다.
- Unity CLI의 `integration-advanced.md`, `diagnostics-maintenance.md`, `playmode-verification-loop.md`와 Unity Pipeline 1.0.1의 `connectivity.md`, `commands/`의 `editor-lifecycle-and-observability.md`, `runtime.md`, `scenes.md`, `gameobjects-and-components.md`, `assets-and-files.md`, `scripts.md`, `build-and-compilation.md`, `wait.md`를 참고했다.

## 2026-12-28 벽에서 떨어져 방울로 갈라지는 쭈디의 충돌 파동

- [CourseContact](../Assets/Game/Shaders/CourseContact.hlsl)에서 벽에 동그랗게 그리던 밝은 띠 두 겹과 테두리 반짝임을 지웠다. 젖은 자국만 아래로 흘러 옅어진다. [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)의 입체 물결이 충돌 파동의 윤곽과 반사를 모두 만든다.
- 큰 물결과 뒤따르는 물결을 각각 128개 구간으로 나눴다. 부딪힐 때 정한 난수에 따라 인접 구간이 서로 어울리면서도 굴곡, 두께, 벽을 떠나는 시점과 속도, 끊어지는 시간이 달라진다. 물결은 벽에서 들리기 시작한 뒤에도 접선 방향으로 퍼진다. 물방울은 해당 시각의 입체 물결 끝에서 그 부분의 속도를 이어받아 중력과 공기 저항을 받는다. 각 구간은 두께와 포말이 0까지 줄어든다. 주 파동은 최대 0.66초, 후속 파동은 시작 후 최대 0.50초 동안 이어진다. 대시 거리 계산과 출발 물결, 이동 중 잔방울 2배 설정은 유지했다.
- Unity 6000.7.0f1에서 `InGameScene` 복제본을 열고 실제 코스의 `Encircling walk`에 대시했다. 같은 벽과 거리, 카메라 방향에서 변경 전후 화면을 비교했고, 옆에서 떨어지는 모습과 짧은 대시 및 긴 대시를 추가로 확인했다. 코스의 같은 지점에서 6.5유닛씩 8회 대시했을 때 윤곽이 모두 달랐다. 별도로 충돌 8회의 물결 2,048개 구간을 추적해 중간에 끊기는 두께 변화가 없는지 살폈다. 각 구간의 마지막 두께는 모두 0이었다.
- 15·30·60·120fps 시간 간격에서 거리 5종의 평면 충돌 20회를 재현했다. 거리와 함께 평균 반경과 초기 확산 속도가 모두 커졌다. 60fps에서 2.6유닛과 10.33유닛을 비교했을 때 0.28초의 펼친 반경은 4.87과 6.82유닛, 0.025~0.09초의 평균 속도는 초당 25.15와 37.22유닛이었다. 물결 안쪽 끝이 기둥을 파고드는 현상을 발견해 곡면의 접평면을 따라 위로 접었다. 보정 후 평면 20회와 점프 및 비스듬한 접근을 포함한 기둥 12회에서 벽과 바닥을 통과한 물결 정점은 없었다.
- 연타 검사에서 먼저 생긴 물결이 최대 개수에 걸려 사라질 수 있었다. 바깥쪽 물결의 해상도를 유지하고 오래된 안쪽 물막만 64방향 3줄로 줄여 최대 12회분을 수용한다. 12회분이 동시에 남아 있으면 기존 물결을 지우지 않고 새 충돌의 물보라와 방울만 추가한다. 정점 예약량이 부족할 때는 아직 나오지 않은 방울과 별도 메시를 쓰는 미세 물보라의 몫을 회수한다. 물보라 메시의 16비트 인덱스 한도는 그대로다.
- 벽 앞 연타, 먼 거리 충돌, 방향 반전, 점프·회전·분사를 섞은 대시 356회 중 220회가 벽에 부딪혔다. 7,915프레임에서 물결이 일찍 정리된 경우는 없었다. 각 조합을 멈추고 4초 뒤 방울과 물보라 메시가 남지 않았다. 초당 20회 연타를 별도로 시험했을 때는 살아 있는 물결이 일부 프레임에서 그려지지 않아 위의 정점 예약을 보정했다.
- 마지막 검사는 120fps 간격에서 초당 8~20회 입력으로 벽 충돌 300회를 재현했다. 3,696프레임에서 물결의 조기 종료가 없었고 각 프레임의 `LateUpdate`가 만든 메시를 다음 프레임에 읽어 활성 물결 수와 일치하는지 확인했다. 초당 20회 입력에서 12회분이 차서 새 파동 없이 물보라만 더해진 경우가 15회 있었다. 물보라 메시 정점은 최대 59,094개였고 표본에서 잘못된 좌표나 인덱스는 없었다.
- 도메인 재로딩 중 한 번 상태 조회가 중단되어 준비 완료 후 다시 연결했다. 최종 컴파일 성공, 관련 셰이더 3개의 메시지 0건, 에디터 콘솔 오류·경고 0건을 확인했다. Pipeline의 작업 전 기록에는 CLI 조회 오류 2건과 프로파일러 경고 3건이 있었다. 이번 검사에서는 프로파일러의 스레드별 기록 순서 때문에 일부 데이터가 누락될 수 있다는 경고 1건이 추가됐다. 측정은 프레임별 게임 상태와 메시를 직접 읽었다. 프로파일러 설정은 변경하지 않았다. 원본 씬과 편집 모드를 복원하고 파일 해시 일치와 임시 검증 자료 삭제를 확인했다. 기기 빌드는 실행하지 않았다.
- Unity CLI의 `integration-advanced.md`, `playmode-verification-loop.md`, Unity Pipeline 1.0.1의 `connectivity.md`와 `commands/`의 `editor-lifecycle-and-observability.md`, `runtime.md`, `scripts.md`, `scenes.md`, `assets-and-files.md`, `build-and-compilation.md`, `capture.md`, `wait.md`를 참고했다. 화면 확인에는 `craft-game-floors`의 `vfx.md`와 `visual-scorecard.md`를 참고했다.

## 2026-12-28 쭈디의 대시 물결과 벽 충돌

- [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)는 출발점에서 처음 닿은 면까지 캡슐 중심이 나아간 수평 거리를 구해 4칸으로 나눈다. 점프 높이와 충돌 뒤에 벽을 따라 미끄러진 거리는 제외한다. 몸의 반동에는 기존의 충돌 속도를 쓴다. 이동 시간 0.26초와 최대 거리 10.4유닛은 유지했다.
- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)의 큰 물결과 뒤따르는 물결은 이동 거리가 길수록 더 빠르고 멀리 퍼진다. 부딪힐 때마다 큰 굴곡을 3~5개로 정하고 말리는 방향과 속도, 두 번째 물결의 시차를 바꾼다. [CourseContact](../Assets/Game/Shaders/CourseContact.hlsl)의 빛도 같은 거리와 시간에 맞춘다. 낮게 퍼지는 물보라와 뒤늦게 솟는 방울을 각 물결에서 떼어 내고, 큰 방울 일부는 실제 바닥에 닿으면 한 번 더 잘게 튄다.
- [DashWave](../Assets/Game/Scripts/DashWave.cs)는 출발점에 두 겹의 물결을 남긴다. 큰 물결이 뒤로 뻗는 기본 길이를 2.36에서 3.16유닛으로, 지속 시간을 0.37초에서 0.41초로 늘렸다. 안쪽에서 떨어진 물줄기는 쭈디가 이미 지나간 길을 향한다. 몸통에서의 방출 빈도, 몸에서 떨어지는 물줄기와 잔방울 수, [WaterContact](../Assets/Game/Scripts/WaterContact.cs)의 발밑 잔방울 수를 대시 중에만 2배로 조정했다.
- Unity 6000.7.0f1의 `InGameScene` 복제본에서 가상 키보드로 15·30·60·120fps 간격을 재현했다. 처음에는 9도 기울여 기둥을 스칠 때 미끄러짐을 포함해 7.57~8.75유닛이 나왔다. 접촉면까지의 거리로 고쳐 네 간격 모두 7.478유닛이었다. 평면과 기둥 16건에서 예상 거리와의 차이는 0.0012유닛 미만이었다.
- 5개 거리에서 각 4회씩 재현한 평면 충돌 20건 모두에서 대시 거리가 길어질수록 주 파동의 평균 반경과 초기 속도가 커졌다. 60fps 간격에서 2.6유닛과 10.33유닛을 비교하면 충돌 0.28초 뒤 반경은 5.04와 7.09유닛, 0.025~0.09초의 평균 속도는 초당 26.08과 38.59유닛이었다. 20건 모두 바닥 파문과 방울의 재도약을 확인했다. 지상·점프·기둥 충돌 등 20건에서 출발점은 움직이지 않았다. 코스 외곽 벽의 같은 지점에 6.5유닛 거리에서 8번 충돌했을 때 파동 모양이 모두 달랐고 여덟 방향에 방울이 나타났다.
- 50·100·150fps 간격으로 평지에서 0.26초 동안 대시했다. 기존 식에 같은 시간 간격을 넣어 계산한 몸통 방출 횟수는 69회, 변경 후 실제 횟수는 세 조건 모두 138회였다. 멈춘 뒤에는 모두 49회였다. 출발 0.2초 뒤 물결 위쪽 절반이 뒤로 뻗은 평균 거리는 같은 모양을 만드는 난수로 비교했을 때 2.26~2.28에서 2.72~2.74유닛으로 늘었다.
- 연타 중 미세 잔해 1,024개와 물줄기 144개가 모두 차는 경우가 있어 각각 2,048개와 208개로 늘렸다. 마지막 7,915프레임에서 벽 앞 연타, 먼 거리 충돌, 방향 반전, 점프·회전·분사를 섞은 대시 356회를 확인했다. 일반 방울 최대 2,223개, 미세 잔해 1,762개, 물줄기 166개, 물보라 메시 정점 55,728개였다. 표본 1,615프레임에서 비정상 좌표나 잘못된 인덱스가 없었고 각 조합의 마지막 입력 4초 뒤에는 물보라 메시와 방울이 남지 않았다.
- Unity CLI의 `script recompile_status`, `editor status`, `scene list_open`, `console status`, `console get --level warn`으로 확인했다. CLI 명령 목록을 조회할 때 잘못 조합한 `script --detail` 2건이 Pipeline 기록에 남았다. 장시간 검사 중 프로파일러 버퍼가 가득 차 기록을 중지했다는 경고 3건이 있었다. 프로파일러 설정은 변경하지 않았다. 최종 컴파일 성공, 관련 셰이더 메시지 0건, 에디터 콘솔 오류·경고 0건을 확인했다. 임시 씬과 검사 코드를 정리하고 원본 씬의 파일 해시가 같은지 확인했다. 기기 빌드와 화면에서의 체감은 검증하지 않았다.
- Unity CLI의 `integration-advanced.md`, `diagnostics-maintenance.md`, `playmode-verification-loop.md`와 Unity Pipeline 1.0.1의 `connectivity.md`, `commands/`의 `editor-lifecycle-and-observability.md`, `runtime.md`, `scripts.md`, `scenes.md`, `assets-and-files.md`, `build-and-compilation.md`를 참고했다.

## 2026-12-28 쭈디의 2번 물줄기가 닿을 때 퍼지는 물보라

- [JetFlight](../Assets/Game/Scripts/JetFlight.cs)는 물이 실제로 도착한 곳의 충돌 정보와 입사 방향, 물살의 굵기 변화를 전달한다. [WaterJet](../Assets/Game/Scripts/WaterJet.cs)은 바닥과 벽의 개별 처리를 없애고 충돌체가 있으면 한 번만 `JetSurface.Strike`를 호출한다. 플레이어의 몸으로 벽에 부딪힐 때의 연출은 별개로 유지했다.
- [JetSurface](../Assets/Game/Scripts/JetSurface.cs)는 맞은 면에 평행하게 3~5갈래의 물막을 펼친다. 약 0.11~0.19초 간격으로 갈래 수와 각도, 폭, 비틀림, 가장자리가 말리는 정도를 다시 정한다. 들어온 방향으로 물살이 더 멀리 뻗는다. 수면에는 기존 파문이 남고 기울어진 면에서는 중력 방향으로 물이 흐른다.
- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)의 `ImpactJet`은 물막이 말려 올라가는 위치를 공유한다. 물막의 폭과 두께, 물방울의 반지름에 기존 벽 충돌 연출 기준으로 1~2배를 적용한다. 튀어 오른 뒤에는 뽑은 배율을 유지한다. 첫 시연에서 물막 끝이 뾰족하게 오래 남아 굴곡과 말림을 바꿨다. 커진 잔방울이 어두운 구슬처럼 보이던 부분은 크기와 무관하게 미세 물보라의 반사를 적용해 개선했다.
- Unity 6000.7.0f1의 `InGameScene` 복제본에서 바닥과 벽에 5회씩 쐈다. 첫 물보라의 방향과 폭 조합이 10회 모두 달랐고 잔방울 14,656개의 배율은 1~2였다. 매회 종료 2.15초 뒤에는 물막, 물방울과 파편이 남지 않았다. 수평면, 수직면, 경사면, 천장과 비스듬한 아랫면 등 7가지 방향의 임시 충돌체에서 물막 460갈래를 확인했다. 각 면에서 여덟 방향 모두로 퍼졌고 해당 면을 뚫은 물막 정점은 없었다.
- 15·30·60·120fps 간격으로 3,270프레임을 검사했다. 2번과 숫자패드 2번 전환 64회에 누락이 없었고 평지 사거리는 4칸(10.4유닛)이었다. 벽 앞 점프, 보행, 대시와 회전 뒤 분사 복귀를 확인했다. 벽까지의 거리와 각도 6가지에서 수평 밀림은 0이었다. 이 Mac에서 물막 8갈래와 파문 1개가 있을 때 `JetSurface.Draw` 120회 중앙값은 2.85ms, 호출 스레드 관리 힙 할당은 0바이트였다. 전체 렌더링 성능과 기기 빌드는 검사하지 않았다.
- 맵의 다리가 전환 장면을 가려 촬영 위치를 옮겼다. 저장소 밖의 `JJudy-Impact.mp4`는 6.5초부터 바닥과 벽의 변경 전후, 11.5초부터 ¼배속 물보라, 16.5초부터 이동 중 바닥에서 벽으로 이어지는 충돌을 보여 준다. 1600×900 60fps 영상 1,260프레임에 누락과 중복이 없었다.
- Unity CLI의 `script recompile_status`에서 컴파일 성공, `console status`와 `console get --level warn`에서 오류·경고 0건을 확인했다. 원본 씬을 다시 열고 해시가 같은지 확인한 뒤 임시 씬을 정리했다. CLI의 `integration-advanced.md`, `playmode-verification-loop.md`와 Unity Pipeline 1.0.1의 `connectivity.md`, `commands/`의 `editor-lifecycle-and-observability.md`, `scenes.md`, `assets-and-files.md`, `scripts.md`, `build-and-compilation.md`, `runtime.md`, `capture.md`를 참고했다.

## 2026-12-28 쭈디의 2번 물줄기 모양과 중간 물보라

- [JetFlight](../Assets/Game/Scripts/JetFlight.cs)는 입에서 나오는 물의 굵기와 쏠리는 방향을 0.035~0.079초마다 새로 정하고 그 사이를 부드럽게 잇는다. 물이 입을 떠날 때의 값을 기억해 굴곡이 물과 함께 흘러간다. [JetSurface](../Assets/Game/Scripts/JetSurface.cs)는 이 값으로 물막이 솟는 쪽과 높이를 바꾼다. 입과 착수점에서 벗어나지 않도록 양 끝에서는 흔들림을 줄였다. [WaterJet](../Assets/Game/Scripts/WaterJet.cs)의 잔물방울도 보이는 물줄기 가장자리에서 떨어져 나온다.
- 회전이나 급격한 방향 전환으로 끊기지 않은 4유닛 초과 물줄기에서 실제 비행 거리의 29~71% 지점에 가끔 물보라가 생긴다. 한 번 물보라를 낼 물을 고르면 0.43~1.07초를 기다린 뒤 다음에 굵어진 부분을 고른다. 처음에는 큰 방울이 갑자기 떨어져 보였다. [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)에서 물살 한쪽이 짧게 늘어난 뒤 2~3조각으로 갈라지게 하고 작은 방울은 시차를 두고 흩어지게 했다. 기존 물방울과 파편 배열을 사용한다.
- Unity 6000.7.0f1에서 `InGameScene` 복제본으로 검사했다. 같은 자리에서 60fps 간격으로 10번 쏴서 같은 시점과 위치의 단면 반지름 12,800개를 기록했다. 같은 모양이 반복된 분사는 없었다. 변경 전후 평지 영상에서 각각 215프레임의 단면 73곳을 비교했다. 7프레임 간격의 반지름 자기상관은 이 표본에서 0.452에서 −0.046으로 줄었고 반지름 표준편차는 0.119와 0.122유닛으로 비슷했다.
- 15·30·60·120fps 간격으로 각각 6초간 분사했을 때 중간 물보라는 8·6·6·8회였다. 28회 모두 물살이 갈라졌고 분사 종료 2초 뒤에는 물방울과 파편이 남지 않았다. 별도 3,270프레임에서 2번과 숫자패드 2번 전환 64회, 벽 앞 점프와 보행, 대시, 회전 후 복귀를 확인했다. 평지 사거리는 4칸(10.4유닛)으로 최대 오차가 0.000006유닛 미만이었다. 거리와 각도를 달리한 벽 충돌 6가지에서 수평 밀림은 0이었다.
- 이 Mac에서 평지 분사 중 `JetSurface.Draw`를 120회 호출한 중앙값은 1.95ms였고 호출 스레드의 관리 힙 할당은 0바이트였다. 전체 프레임 성능과 기기 빌드는 검사하지 않았다. 저장소 밖의 `JJudy-JetFlow.mp4`는 5초부터 변경 전후, 8.5초부터 ¼배속 물보라, 14초부터 게임 시점을 보여 준다. 1600×900 60fps 영상 1,080프레임에 누락과 중복이 없었다.
- Unity CLI에서 컴파일 성공과 콘솔 오류·경고 0건을 확인했다. 원본 씬을 다시 열고 파일 해시가 그대로인 것을 확인한 뒤 임시 씬을 정리했다. Unity Pipeline 1.0.1의 `connectivity.md`와 `commands/`의 `editor-lifecycle-and-observability.md`, `scenes.md`, `assets-and-files.md`, `scripts.md`, `build-and-compilation.md`, `runtime.md`, `capture.md`를 참고했다.

## 2026-12-28 쭈디의 2번 물줄기 사거리와 벽 반동

- [WaterJet](../Assets/Game/Scripts/WaterJet.cs)에서 바닥 타일 크기를 [JetFlight](../Assets/Game/Scripts/JetFlight.cs)에 전달한다. 장애물이 없는 평지에서 입부터 착수점까지 수평 거리를 3칸에서 4칸으로 늘렸다. 현재 타일은 한 칸에 2.6유닛이다. 발사 각도는 45도로 유지하고 초기 속도는 초당 40.5유닛에서 54유닛으로 높였다. 2번 입력 후 첫 착수까지 약 0.4초가 걸린다. 중간에 벽이나 단차가 있으면 물이 먼저 닿는 곳에서 터진다.
- [JetSurface](../Assets/Game/Scripts/JetSurface.cs)와 [SuspendedWater](../Assets/Game/Shaders/SuspendedWater.shader)에서 표면을 따라가는 반사광보다 안쪽의 흰 물살이 29% 빠르게 흐르게 했다. 입에서 나온 굵기 변화는 발사 방향을 따라 이동한다. 바깥쪽은 속도가 다른 얇은 물막으로 갈라지며 [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)에서 그 지점의 속도와 중력으로 물방울이 떨어져 나온다. 착수 파문의 반경은 기존 2.13~2.73칸을 유지했다.
- [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)와 [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)에서 물줄기 충돌을 이동에 반영하던 경로를 없앴다. 벽에 부딪힌 물보라와 흘러내리는 물막, 몸으로 벽에 부딪히는 동작은 유지했다.
- Unity 6000.7.0f1의 `InGameScene` 복제본에서 가상 키보드로 15·30·60·120fps 간격을 검사했다. 총 3,270프레임에서 숫자 2와 숫자패드 2를 64회 전환했고 누락은 없었다. 평지 사거리는 10.4유닛으로 최대 오차가 0.000006유닛 미만이었다. 정지 분사와 점프 중 벽 반동으로 인한 수평 이동은 0이었다. 벽을 향한 보행, 4칸 대시, 1번 회전과 분사 복귀, 종료 후 잔류도 검사했다. 별도 6개 거리·각도에서 벽을 향해 쏴도 밀리지 않았다.
- 루프 안에서 물줄기와 충돌 메시의 정점 18,272,163개를 검사해 비정상 좌표가 없었다. 평지 분사와 파문 2개가 보일 때 이 Mac에서 `JetSurface.Draw` 120회 중앙값은 1.99ms였고 해당 스레드의 관리 힙 할당은 0바이트였다. 렌더링 전체나 기기 빌드 성능은 측정하지 않았다.
- 촬영용 코드가 분사 전의 빈 발사 기록을 읽다 중단돼 검사 코드를 고쳤다. 확대 화면에서 물막 가장자리가 네모나게 보이는 문제는 단면과 텍스처 좌표를 수정하고 다시 확인했다. 저장소 밖의 `JJudy-WaterJet.mp4`는 3초부터 평지 전후, 5.5초부터 ¼배속 물살, 9.5초부터 벽 충돌 전후, 12초부터 이동과 회전을 보여 준다. 1600×900 60fps 960프레임의 누락과 중복이 없었다.
- Unity CLI의 `script recompile_status`와 `console status`로 컴파일 성공과 오류·경고 0건을 확인했다. 물 셰이더 컴파일 메시지도 없었다. 원본 씬을 복원하고 임시 씬을 삭제했다. Unity Pipeline 1.0.1의 `connectivity.md`, `commands/`의 `editor-lifecycle-and-observability.md`, `scenes.md`, `assets-and-files.md`, `scripts.md`, `build-and-compilation.md`, `runtime.md`, `capture.md`를 참고했다.

## 2026-12-23 쭈디의 기본 이동속도

- [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)의 기본값과 [InGameScene](../Assets/Game/Scenes/InGameScene.unity)의 쭈디 이동속도를 초당 3.6유닛에서 7.2유닛으로 높였다. 대시 거리와 시간, 회전 속도는 유지했다.
- Unity 6000.7.0f1의 임시 프리뷰 씬에서 `WalkTowards`가 1초 동안 반환하는 직진 이동량을 합산했다. 30·60·120fps 모두 약 3.6유닛에서 7.2유닛으로 늘었다. 컴파일에 성공했고 새 콘솔 오류와 경고는 없었다. Play Mode에서 충돌과 조작감은 확인하지 않았다.
- Unity Pipeline 1.0.1의 `connectivity.md`와 `commands/`의 `editor-lifecycle-and-observability.md`, `scenes.md`, `scripts.md`, `build-and-compilation.md`, `runtime.md`를 참고했다.

## 2026-12-22 쭈디의 4칸 대시와 몸통에서 퍼지는 물파동

- [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)에서 대시 거리를 바닥 타일 2칸에서 4칸으로 늘렸다. `InGameScene`에서는 5.2유닛에서 10.4유닛으로 바뀐다. 0.26초의 이동 시간과 키를 길게 누를 때의 반복 대기 0.105초를 유지했다. 벽과 필드 끝에서는 일찍 멈추며, 멈춘 시점을 기준으로 몸과 물보라의 반동을 함께 시작한다.
- [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)는 이동 직전 쭈디의 몸통 위치를 기억한다. [DashWave](../Assets/Game/Scripts/DashWave.cs)는 이 지점에서 진행 방향 뒤쪽으로 큰 물결을 내보내고 0.047초 뒤에 작은 물결을 더한다. 아래쪽은 수면을 따라 말리고 가까운 벽에서는 물결이 벽을 따라 퍼진다. 0.37초 동안 물결이 부서지면서 물줄기와 방울이 떨어져 나온다.
- [WaterContact](../Assets/Game/Scripts/WaterContact.cs)와 [LiquidSurface](../Assets/Game/Scripts/LiquidSurface.cs)에서 출발할 때 몸을 낮추고 얼굴이 앞서가도록 몸통과 꼬리를 길게 뽑는다. 멈출 때 위로 솟았다가 납작하게 눌리고 0.382초에 걸쳐 작은 반동을 거치며 복원된다. [WaterBounce](../Assets/Game/Scripts/WaterBounce.cs)에서 공중 물방울의 모양에도 이 동작을 반영한다. 점프 궤적과 충돌 캡슐은 유지했다.
- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)는 몸통이 지나간 두 지점 사이에서 시간에 맞춰 물살과 방울을 내보낸다. 출발할 때는 뒤로 길게 뻗고 제동할 때는 옆으로 부채처럼 퍼진다. 회전과 물대포를 섞은 연속 대시에서 처음에는 물방울 2,400개 한도에 닿았다. 파동이 있는 동안 1,600개부터 보조 방울 생성을 줄여 몸통과 충돌 지점에서 나올 물방울을 위한 공간을 남겼다.

- 원본 씬을 복제하고 Unity 6000.7.0f1의 Play Mode에서 Input System 가상 키보드와 마우스로 검사했다. 수정 전후 같은 방향과 카메라로 기록한 평지 대시에서 최대 속도가 초당 31.43유닛에서 62.86유닛으로 올랐다. 180fps 간격의 176프레임 전체에서 이동 거리는 기존의 두 배와 0.000005유닛 미만의 차이를 보였다. 여기서 fps는 재현에 쓴 시간 간격이다.
- 처음에는 15fps 공중 대시에서 낙하 자세가 일찍 섞여 반동할 때 높이가 1.914유닛으로 남았다. 낙하 자세를 최대 0.064초 늦춰 약 1.74유닛까지 눌리는 것을 확인했다. 15·30·60·120·240fps에서 지상과 공중 각 5회씩 방울의 생성 위치와 속도를 대조했다. 출발부터 복원까지 여섯 구간 모두 몸통 가까이에서 양옆으로 새 물방울이 나왔다. 마지막 분출은 시작 약 0.635초 뒤였다.
- 2.57도 돌아간 바닥의 월드 경계 상자에는 실제 바닥 밖의 빈 공간도 포함된다. 네 방향으로 대시할 때 이 틈으로 떨어지는 현상을 재현하고 바닥의 로컬 축으로 여백을 계산하도록 고쳤다. 4.17~80ms로 프레임 간격을 바꿔 검사한 화면 버튼 12방향, 공중 12방향, 가장자리와 모서리 28건, 대시 중 변신 4건이 모두 통과했다. 가장자리에서는 충돌면에서 예상한 정지 거리와 실제 거리의 최대 차이가 0.000029유닛 미만이었다. 가장자리에서 옆으로 걷고 안쪽으로 다시 대시한 12건에서도 바닥을 벗어나지 않았다.
- 최종 코드에서 15·24·30·50·60·90·120·144·240fps 간격으로 14가지씩 126건을 통과했다. 좌우 Shift, 점프, 벽, 계단, 방향 전환, 연속 입력, 회전·분사·변신을 포함해 19,459프레임에서 대시 269회를 확인했다. 막히지 않은 대시의 거리 오차는 최대 0.000014유닛 미만이었다. 새 파동의 중심을 7,280번 대조해 출발 후 위치가 변하지 않았고 물보라 메시에도 잘못된 정점이나 인덱스가 없었다. 물방울은 최대 2,273개였다. 기존 물줄기 72개가 모두 쓰이면 새 물은 방울로 나온다.
- 저장소 밖에 `JJudy-Dash.mp4`와 `JJudy-Dash-Comparison.png`를 저장했다. 영상은 3초부터 ⅓배속으로 거리를 비교하고 약 6초부터 ¼배속으로 뒤쪽 물결과 지상 반동을 보여 준다. 약 12초부터 공중 대시, 15.5초부터 실제 속도의 계단 이동과 기본 카메라 시점이 이어진다. 1920×1080 60fps의 1,200프레임을 디코딩해 시간 간격, 중복과 빈 화면을 검사했다.
- Unity CLI의 `editor status`, `scene list_open`, `script eval`, `script run`, `job wait`, `script recompile_status`, `console status`, `console get --level error`, `console get --level warn --tail 20`으로 확인했다. 도메인 리로드 중 연결이 잠시 끊겨 `unity status --until-ready`로 재접속했다. 작업 전부터 있던 콘솔 이력은 유지했다. 현재 컴파일 오류와 게임 셰이더 5개의 메시지는 0건이다.
- `build run`과 `build status`에서 원본 씬의 macOS 범용 빌드가 성공했다. 오류 0건과 경고 147건으로, 기존과 같은 AI 추론 셰이더 145건, Intel 지원 종료 예정 1건, 인증 토큰이 없어 심벌 업로드 생략 1건이다. 서명 검증을 통과했고 배치 모드에서 Metal과 입력 시스템이 초기화됐다. 앱이 `-quit`으로 자동 종료되지 않아 13초 뒤 종료 신호를 보냈다. 반환 코드는 0이었고 종료 로그에 스레드 조기 정리 가능성 메시지 6줄이 있었다. 실제 조작 검사는 에디터에서 했다. 복제 씬과 임시 빌드를 정리하고 빌드가 바꾼 설정 6개, 원본 씬과 쭈디 선택, 자동 틱, 백그라운드 실행 설정을 복원했다.
- 참고한 Unity CLI 문서는 `common-workflows.md`, `playmode-verification-loop.md`, `diagnostics-maintenance.md`, `integration-advanced.md`다. Pipeline 1.0.1에서 `connectivity.md`, `runtime-setup.md`와 `commands/`의 `editor-lifecycle-and-observability.md`, `scripts.md`, `build-and-compilation.md`, `wait.md`, `runtime.md`, `capture.md`, `assets-and-files.md`, `scenes.md`를 참조했다.

## 2026-12-22 회전 분사의 물방울 분포와 바닥 잔물결

- [JetFlight](../Assets/Game/Scripts/JetFlight.cs)에서 회전으로 분리되는 물을 구분한다. [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)는 이 물의 전진 속도, 옆으로 흐르는 속도, 방울 크기를 2~5개 조각마다 바꾸고 조각별로 높이와 세기를 달리한다. 방울은 떨어져 나온 뒤 쭈디를 따라가지 않는다. 중심 방울만 충돌을 추적하고 같은 조각의 물안개는 착지할 때까지 희미해진다.
- 회전 중 방울마다 바닥 격자에 힘을 더해 밝은 원이 생기던 처리를 바꿨다. [WaterJet](../Assets/Game/Scripts/WaterJet.cs)을 거쳐 [JetSurface](../Assets/Game/Scripts/JetSurface.cs)에서 일반 분사와 같은 셰이더로 잔물결을 그린다. 큰 착지점에서만 방울 3~5개가 낮게 튀고 새 파동은 만들지 않는다.
- 잔물결은 실제 착수점에서 0.28초간 퍼진다. 0.14초 안에 1.1유닛 이내로 떨어지는 방울은 한 파동으로 묶는다. 일반 분사와 분리해 최대 18개를 재사용하며 한 파동에 최대 150개 정점을 쓴다. 파동 단면은 미리 계산하고 벽과 발판 끝은 지형을 따라 잘라 낸다.
- Unity 6000.7.0f1에서 원본 씬 복제본과 Input System 가상 키보드로 검사했다. 60fps에서 2번으로 1초간 분사한 뒤 1번을 11프레임마다 5초간 눌렀다. 첫 회전 0.8초 뒤부터 평지에 착지할 물줄기 파편을 집계했다. 7~10유닛 구간에 몰린 비율이 2,713개 중 2,205개(81.3%)에서 1,313개 중 400개(30.5%)로 줄었다. 5.5유닛 안쪽은 0개에서 471개로 늘었다. 15·30·60·120·144fps에서 12방향 모두에 가까운 착지와 먼 착지, 잔물결을 확인했다.
- 회전 중에는 물줄기가 끊어질 지점에서 충돌 반경만큼 여유를 두고 원래 궤적 검사를 중단한다. 평지와 벽, 계단, 경사로 등 10곳의 일반·회전 궤적 21,600개를 비교해 분리 위치와 충돌 결과가 일치했다. 평지의 회전 분사 경로 한 개를 계산하는 중앙값은 7.93μs에서 4.24μs로 줄었다.
- 같은 Mac 에디터에서 60fps 간격으로 11프레임마다 연타했을 때 물줄기·바닥 물결·물보라 메시 정점 수 합계는 258프레임 평균 121,825개에서 41,123개로 줄었다. 물줄기와 바닥 물결의 메시 갱신만 3회씩 80번 재어 구한 1회 중앙값은 3.40ms에서 0.63ms였다. 두 경우 모두 측정한 스레드의 관리 힙 할당은 0바이트였다. 이 측정은 에디터에서 해당 메시 갱신에만 걸린 시간이다.
- 1번 단독 회전과 2번 일반 분사에서는 회전 전용 파동이 생기지 않았다. 일반 파동 6개와 회전 파동 18개를 동시에 채우고 320회 갱신해 중복 억제, 상한, 만료와 재사용을 확인했다. 7곳의 계단·경사로·발판에서 317,306개 삼각형을 검사해 잘못된 정점과 지형 단차를 넘는 연결이 없었다.
- 가변 프레임 간격에서 바닥과 벽에 각각 78번 연타해 처음 조준했던 위치에 별도 충돌이 생기지 않았다. 이동·점프·대시와 분사 전환 96회 시험에서도 입력 누락과 종료 후 메시 잔류가 없었다. 일반 벽 분사는 170프레임 동안 바닥 파동이 없었고 4.29유닛 밀려났다. 분사를 끈 직후 물줄기 본체가 사라지고 높은 방울은 실제 착지할 때까지 잠깐 잔물결을 남긴다.
- 촬영 중 다음 장면에 이전 입력이 남아 임시 촬영 코드에서 각 장면의 입력을 초기화한 뒤 다시 찍었다. 저장소 밖의 `JJudy-SpinSpray.mp4`는 4초부터 실시간 비교, 10초부터 ⅓배속 착지 비교, 14초부터 이동과 분사 복귀를 보여 준다. 1920×1080 60fps의 1,200프레임을 검사해 누락과 중복이 없었다.
- Unity CLI의 `editor status`, `scene list_open`, `script eval`, `job wait`, `script recompile_status`, `console status`, `console get --level error`, `console get --level warn --tail 20`으로 확인했다. 기존 `WaterJet`의 `cooldown` 오류는 과거 기록이고 현재 오류와 게임 셰이더 5개의 컴파일 메시지는 0건이다. 검사 중 프로파일러 전송 속도 경고가 한 번 있었다. 위 시간은 `Stopwatch`로 직접 측정했다.
- `build run`과 `build status`로 원본 씬의 macOS 범용 빌드 성공을 확인했다. 오류 0건, 경고 147건으로 AI 추론 패키지 셰이더 145건, Intel 지원 종료 예정과 네이티브 심벌 업로드 토큰 부재 각 1건이다. 빌드가 자동으로 바꾼 설정 6개를 복구하고 원본 씬, 선택과 빌드 설정을 대조했다. 조작은 에디터에서 확인했으며 독립 실행 앱과 모바일 기기에서는 시험하지 않았다.
- Unity Pipeline 1.0.1에서 참고한 문서는 `connectivity.md`와 `commands/`의 `editor-lifecycle-and-observability.md`, `scripts.md`, `wait.md`, `runtime.md`, `capture.md`, `assets-and-files.md`, `build-and-compilation.md`다.

## 2026-12-22 쭈디 물줄기의 바닥 파동과 연속 회전

- [JetSurface](../Assets/Game/Scripts/JetSurface.cs)에서 한 번 닿을 때마다 가느다란 물결 하나가 퍼진다. 수명은 0.84초에서 0.51초로 줄였다. 제자리에서는 다음 파동까지 0.14~0.41초를 두고, 착수점이 옮겨 가면 최소 0.1초 간격을 둔다. 반경은 2.13~2.73타일이다. 각 파동의 중심, 기본 폭, 세기, 감속 정도, 굴곡의 시작 각도와 흐르는 방향은 생성할 때 정해 둔다. [SuspendedWater](../Assets/Game/Shaders/SuspendedWater.shader)에서 뒤따르던 두 번째 선을 없애고 굴절과 거품의 밝기를 줄였다. 작은 물방울의 파문과 벽의 물보라는 별도로 동작한다.
- [JetFlight](../Assets/Game/Scripts/JetFlight.cs)에서 회전 첫 표본에도 실제 회전 속도를 반영한다. 2번으로 분사한 뒤 1번을 연타하면 회전 사이의 짧은 정면 분사가 덩어리로 남아 원래 착수점에 별도의 충돌을 만들었다. 새 회전이 시작될 때 아직 날아가는 물줄기를 짧은 시간에 걸쳐 끊고, 기존 속도와 중력을 유지하는 물방울로 흩뜨린다. 처음에는 바닥에 닿을 물에만 적용해 벽에서도 같은 문제가 재현됐다. 최종적으로 목적지와 관계없이 처리한다. 회전 입력 시점, 사거리, 반동은 유지했다.
- Unity 6000.7.0f1에서 `InGameScene` 복제본과 Input System 가상 키보드로 검사했다. 60fps에서 1초간 분사한 뒤 1번을 11프레임마다 2초간 누르면 처음 바라본 쪽에 잘못된 충돌이 3번 생겼다. 13·14프레임 간격으로도 재현됐다. 같은 간격으로 벽을 향한 3초 시험에서도 각각 5·2·1번 재현했다. 수정 후 바닥과 벽 모두 잘못된 충돌이 0회였다.
- 최종 코드에서 15~144fps 11가지 프레임률로 일정한 간격 세 가지와 무작위 간격을 시험했다. 1번 키를 총 712회 누른 44개 구간에서 첫 회전 0.33초 후부터 마지막 연타까지 잘못된 바닥 충돌은 0회였다. 마지막 회전이 끝난 뒤 44번 모두 약 0.28~0.33초 만에 정상 착수했다.
- 30·60·120fps에서 이동, 점프, 대시, 분사 전환을 섞은 회전에서도 원래 방향에 별도의 충돌이 없었다. 수정 과정에서 숫자 키와 숫자 패드로 연속 전환한 96회도 입력 누락이나 메시 잔류가 없었다. 프레임별 시간을 약 6~80ms로 바꾸며 바닥과 벽에 각각 78회 더 연타했다. 회전 중 1,107프레임에서 잘못된 충돌과 분리된 원기둥이 모두 0건이었다.
- 60fps로 9초간 분사한 두 시험에서 바닥에 닿은 첫 프레임부터 각각 35개와 30개의 파동이 시간차를 두고 퍼졌다. 파동이 퍼지는 동안 중심과 생성 시 정한 값들을 1,889번 재확인했고 그대로 유지됐다. 벽에 닿은 340프레임에서는 바닥 파동 0개였고 두 번 모두 약 4.29유닛 밀려났다.
- 계단, 경사로, 발판 7곳에 각각 12가지 위상과 최대 폭을 적용해 지형 경계를 넘는 긴 삼각형과 잘못된 정점이 없는지 확인했다. 파동을 0.1초 간격으로 240번 추가해 최대 6개가 유지되고 종료 시 모두 사라지는지 확인했다. 이 Mac 에디터에서 물줄기 전체 메시를 갱신하는 `JetSurface.Draw`를 조건별로 180회 호출했다. 중앙값은 파동 1개에서 0.98ms, 6개에서 1.84ms였고 두 경우 모두 해당 스레드의 관리 힙 할당은 0바이트였다.
- 저장소 밖에 `JJudy-Ripples.mp4`, `JJudy-Ripples-Landing.png`, `JJudy-Ripples-Comparison.png`를 저장했다. 영상은 4초부터 바닥 파동, 8초부터 ¼배속 회전 비교, 14초부터 연타와 복귀다. 1920×1080 60fps 영상의 1,200프레임을 디코딩해 시간 간격과 중복, 빈 프레임을 확인했다. 비교 화면에서 첫 착수 후 11~16프레임 사이에 양쪽 모두 밝은 선이 관측된 550개 표본을 측정했다. 배경을 뺀 밝기가 정점의 절반 이상인 선의 폭은 중앙값으로 약 0.45에서 0.09유닛으로 줄었다. 같은 시점에 배경과의 최대 밝기 차이는 기존의 약 42%, 반경은 약 139%였다. 무작위 파동 한 장면을 측정한 결과다.
- Unity CLI의 `editor status`, `scene list_open`, `script eval`, `job wait`, `script recompile_status`, `console status`, `console get --level error`, `console get --level warn --tail 20`으로 확인했다. 작업 전 `WaterJet`의 `cooldown` 오류는 과거 기록에만 남아 있다. 새 오류와 게임 셰이더 5개의 컴파일 메시지는 0건이다.
- `build run`과 `build status`로 원본 씬의 macOS 범용 빌드 성공을 확인했다. 오류 0건과 경고 147건이 보고됐다. AI 추론 패키지 셰이더 145건, Intel 아키텍처 지원 종료 예정 1건, 클라우드 토큰 부재로 네이티브 심벌 업로드 생략 1건이다. 자동 변경된 설정 파일 6개는 빌드 전과 같은 내용으로 복구했다. 복제 씬을 삭제하고 `InGameScene`과 `Tide Court` 선택, 편집 모드, 자동 틱과 빌드 설정을 확인했다. 실제 조작은 에디터에서 검사했고 독립 실행 앱과 모바일 기기에서는 실행하지 않았다.
- Unity Pipeline 1.0.1에서 참고한 문서는 `connectivity.md`와 `commands/`의 `editor-lifecycle-and-observability.md`, `scripts.md`, `wait.md`, `runtime.md`, `capture.md`, `assets-and-files.md`, `build-and-compilation.md`다.

## 2026-12-22 쭈디의 분사 자세와 몸통 물결

- [WaterContact](../Assets/Game/Scripts/WaterContact.cs)에서 물줄기를 쏘는 동안 윗몸과 머리를 평균 21도 뒤로 젖힌다. 처음에는 머리만 돌려서 얼굴 아래쪽이 늘어났다. 얼굴 정점 1,101개 중 297개가 머리와 윗몸에 함께 연결된 것을 확인해 두 부위의 공통 관절인 `mixamorigSpine2`부터 돌렸다. 팔은 양쪽 어깨에서 뒤로 호를 그리며 펼쳐지고 손목은 수압 변화를 조금 늦게 따라간다. 다음 프레임에 애니메이션을 읽기 전에 변경한 관절을 복구한다.
- [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)에서 입이 열린 정도와 화면에 남은 캐릭터의 비중에 맞춰 분사 자세를 섞는다. 점프와 대시로 몸을 접을 때는 이 자세를 줄이고 1번 회전이 시작되면 팔을 회전 동작에 넘긴다.
- [SuspendedWater](../Assets/Game/Shaders/SuspendedWater.shader)에서 입을 완전히 벌린 기본 자세의 얼굴 중심을 입보다 뒤로 약 0.98유닛 옮겨 붙였다. 이전 간격은 약 0.74유닛이었다. 얼굴과 물 표면의 간극도 줄였다. 턱 아래로 내려가는 물결과 반대로 올라오는 물결, 좌우 흔들림과 굴절광이 함께 움직인다. 손끝이 납작해지고 머리 뒤가 뾰족해지던 초기 시안을 고쳐, 몸통의 큰 변형은 손목과 머리 끝으로 갈수록 줄어든다.
- 원본 `InGameScene`을 복제해 Unity 6000.7.0f1의 Play Mode에서 Input System 가상 키보드로 검사했다. 15·30·60·120fps 간격에서 분사가 안정된 578프레임 모두 양손과 머리 끝이 몸 뒤쪽에 있었다. 윗몸이 뒤로 기운 각도는 17.52~24.44도였다. 분사 중 입과 첫 물줄기 단면을 652프레임 대조했다. 발사점 오차는 0이었고 발사 각도는 45도, 평균 수평 사거리는 7.80유닛으로 타일 3칸이었다. 벽을 향해 쏘면 X 좌표가 59.8에서 55.51까지 밀렸다.
- 두 셰이더에 동일한 정지 자세를 주고 3초 동안 60fps로 181번 몸통 정점 1,340개를 측정했다. 정점별 제곱평균제곱근 속도의 평균은 초당 0.609에서 1.598유닛으로 약 2.6배가 됐다. 각 정점의 평균 위치를 기준으로 측정한 움직임의 폭은 0.116에서 0.141유닛으로 약 22% 커졌다. 발사체 물리나 전체 캐릭터의 이동 속도는 이 측정에 포함하지 않았다.
- 이동·점프·대시·회전·벽 반동을 섞어 숫자 2번과 숫자 패드 2번을 총 192회 전환했다. 입력 누락, 발사점 이탈, 관절 이상, 종료 후 자세 잔류는 없었다. 물줄기 메시 정점 12,438,384개에서 유효하지 않은 좌표는 없었다. 회전이 완전히 펼쳐진 444프레임에서 손끝과 회전 궤도의 최대 오차는 0.000004유닛 미만이었다. 분사 중 0번으로 물방울이 됐다가 복귀하는 동작도 확인했다. 시간 경과 없이 자세를 풀고 다시 적용한 240회에서 관절의 위치·회전·크기 오차는 0이었다.
- 저장소 밖에 `JJudy-JetPose.mp4`와 `JJudy-JetPose-Comparison.png`를 저장했다. 4.5초부터 실시간, 8.1초부터 ¼배속으로 수정 전후를 비교한다. 같은 카메라 각도와 배율로 맞추고 길게 뻗은 손까지 보이도록 수정 후 화면을 넓혔다. 13.3초부터 벽 반동, 16초부터 이동과 연속 동작을 보여 준다. 1920×1080 60fps 영상의 1,260프레임을 디코딩해 시간 간격, 중복, 빈 프레임을 확인했다.
- Unity CLI의 `editor status`, `scene list_open`, `script eval`, `job wait`, `script recompile_status`, `console status`, `console get --level error`, `console get --level warn --tail 20`으로 확인했다. 임시 검사 코드에서 지원되지 않는 메시 접근 함수를 호출한 오류는 읽기 전용 버텍스 버퍼를 사용해 해결했다. 촬영 중 프로파일러 전송 속도 경고가 한 번 있었다. 기존 `WaterJet`의 컴파일 오류 기록은 지우지 않았으며 현재 콘솔 오류는 0건이고 게임 셰이더 5개의 컴파일 메시지도 0건이다.
- `build run`과 `build status`로 원본 씬의 macOS 범용 빌드 성공을 확인했다. 오류 0건과 경고 147건이 보고됐다. AI 추론 패키지 셰이더 145건, Intel 지원 종료 예정 1건, 클라우드 인증 토큰 부재로 네이티브 심벌 업로드 생략 1건이다. 빌드가 자동 변경한 설정 6개는 원래 내용과 대조해 복구했다. 복제 씬과 임시 빌드를 정리하고 `InGameScene`, `Tide Court` 선택, 편집 모드, 자동 틱과 빌드 설정을 복원했다. 독립 실행 앱과 모바일 기기에서의 조작은 시험하지 않았다.
- Unity Pipeline 1.0.1의 참고 문서는 `connectivity.md`와 `commands/`의 `editor-lifecycle-and-observability.md`, `scripts.md`, `wait.md`, `runtime.md`, `capture.md`, `assets-and-files.md`, `build-and-compilation.md`다.

## 2026-12-22 쭈디 물줄기의 착수 파동과 벽 물보라

- [WaterJet](../Assets/Game/Scripts/WaterJet.cs)에서 바닥과 벽으로 도착한 물을 분리한다. 입을 떠난 물이 실제로 닿은 좌표와 법선을 사용한다. 기존 2번 키 전환, 45도 발사, 수평 3칸 사거리, 회전 관성, 벽에 닿을 때의 반동은 유지했다.
- [JetSurface](../Assets/Game/Scripts/JetSurface.cs)에서 바닥에 닿는 순간 앞선 물결과 뒤쪽의 작은 마루가 한 쌍으로 퍼진다. 첫 파동의 목표 반경은 타일 약 2.5칸이고, 0.84초에 걸쳐 속도와 높이가 줄어든다. 제자리에서 계속 쏘면 0.32~0.44초 간격으로 힘이 다른 파동을 더한다. 착수점이 빠르게 움직이면 최소 0.13초 간격으로 새 위치에 만들고, 이미 생긴 파동은 그 자리에 남긴다. 기존의 작은 물방울 파문과 보행 물결은 계속 계산한다.
- [WaterTerrain](../Assets/Game/Scripts/WaterTerrain.cs)에서 지형 높이와 교각 아래 통로를 따라 파동이 진행할 수 있는 거리를 120방향으로 구한다. 경사로와 계단, 낮은 발판에서 인접한 두 방향의 끝을 같은 거리로 이었을 때 파동이 아래층으로 늘어지는 문제가 있었다. 양쪽에 모두 물이 있는 구간만 잇고 한 칸의 지형 표본 간격을 남겼다.
- 벽에는 첨부 이미지의 높게 솟은 중앙과 갈라지는 양쪽 물살을 참고해 굽은 물막을 만든다. [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)에서 가느다란 물보라와 둥근 방울이 물살을 따라 흩어진다. 나머지 물은 벽을 타고 아래로 흘러내린다. 물줄기가 벽에 닿을 때 큰 파동, 벽의 원형 충격파, 동심원 형태의 빛은 생기지 않는다. 쭈디가 몸으로 벽에 직접 부딪힐 때의 동작은 그대로다.
- [SuspendedWater](../Assets/Game/Shaders/SuspendedWater.shader)는 물결이 지나가는 격자를 굴절시키고 마루에 반사광을 더한다., 벽에 맞은 물막의 얇은 끝부터 거품이 끊어지게 그린다. 두 효과 모두 기존 물줄기 메시와 재질을 사용한다. 사용자 이미지는 시각 참고용으로만 사용했다.
- Unity 6000.7.0f1에서 원본 씬을 복사하고 Input System 가상 키보드로 15·30·60·120fps 간격을 검사했다. 평지에서 810프레임, 벽에서 847프레임 동안 충돌을 관찰했다. 모두 첫 접촉과 같은 프레임에 해당 효과가 시작됐고 충돌 중에 빠진 프레임은 없었다. 네 가지 간격 모두 첫 착수 0.2초 후 앞 물결의 평균 반경이 2.979유닛이었다. 벽만 맞힐 때 큰 파동과 몸통 충돌용 물막은 0개였다. 바깥 벽을 향해 분사하면 X 좌표가 59.8에서 55.51까지 밀렸다.
- 이동·방향 전환·점프·대시·1번 회전을 섞어 바닥과 벽을 번갈아 쐈다. 파동 31개와 물막 198개가 충돌점에서 시작했고, 이들을 재확인한 5,309회 모두 출발점이 유지됐다. 숫자 2번과 숫자 패드 2번을 약 0.31초와 0.54초 간격으로 192회와 96회 전환했다. 입력 누락이 없었고, 물줄기 메시 정점 10,828,277개에서 유효하지 않은 좌표는 없었다. 마지막 종료 1초 뒤 새 효과의 잔류도 없었다.
- 계단 위쪽 길의 안쪽 모서리에서 개별 물결이 사선으로 가로지르는 작은 틈을 추가로 발견했다. 경계에 인접한 지형 표본도 고려해 물결의 폭만큼 여유를 뒀다. 계단 두 지점, 경사로, 발판에 8개 초기 위상을 적용하고 50프레임씩 검사했다. 강도 0.015 이상인 삼각형 중심 2,296,251곳에서 아래층까지 내려간 측정값이 0개였다. 수정 전에는 위쪽 계단 모서리에서 63개였다. 실제 코스 여덟 지점에서도 바닥 205프레임과 벽 161프레임을 확인했다.
- 이 Mac 에디터에서 `JetSurface.Draw`를 바닥과 벽에서 각 240회 호출했다. 전체 물줄기 메시 갱신 시간의 중앙값은 바닥 1.36ms, 벽 1.59ms였다. 두 경우 모두 해당 스레드의 관리 힙 할당은 0바이트였다. 실제 프레임 렌더링과 물리 연산은 포함하지 않았다.
- 저장소 밖에 1920×1080 60fps 영상 `JJudy-LakeWall.mp4`와 `JJudy-Lake.png`, `JJudy-WallCrown.png`를 저장했다. 바닥은 0초와 3.6초, 벽은 6.8초와 10.6초부터 실시간과 ⅓배속 순이다. 13.6초부터 이동과 회전을 보여 준다. 20초 분량의 1,200프레임을 디코딩해 시간 간격, 중복 및 빈 프레임을 검사했다. 영상은 평지와 외곽 벽에서 촬영했다.
- Unity CLI `editor status`, `scene list_open`, `script eval`, `job wait`로 상태와 프레임 진행을 확인했다. 변경 중 삭제한 타이머의 참조가 남아 컴파일 오류가 발생해 함께 제거했다. 한 번은 플레이 모드로 들어갈 때 Unity Pipeline 연결이 일시 중단됐다. 같은 에디터로 다시 연결하고 프레임 진행을 확인한 후 검사를 마쳤다. 이후 플레이 검사에서 `script recompile_status`가 성공했고 게임 셰이더 5개에 컴파일 메시지가 없었다. `console status`, `console get --level error`, `console get --level warn --tail 20`으로 확인했다. 기존의 계정 연결과 AI 패키지 관련 기록을 포함해 콘솔은 지우지 않았다.
- 원본 `InGameScene`으로 `build run`과 `build status`를 실행해 macOS 빌드 성공을 확인했다. 오류 0건, 경고 147건으로 AI 추론 패키지 셰이더 145건, Intel 지원 종료 예정 1건, 클라우드 인증 토큰 부재로 인한 네이티브 심벌 업로드 생략 1건이다. 빌드가 자동 변경한 설정 파일 6개만 대조해 되돌렸다. 에디터의 현재 콘솔 오류는 0건이다. 검사 씬과 임시 빌드는 정리했다. 사용자가 이미 바꾼 `InGameScene`의 회전값을 그대로 보존했고 원본 씬과 `Tide Court` 선택, 편집 모드와 빌드 설정을 복원했다. 독립 실행 앱과 실물 키보드, 모바일 기기는 시험하지 않았다.
- Unity Pipeline 1.0.1에서 참고한 문서는 `connectivity.md`와 `commands/`의 `editor-lifecycle-and-observability.md`, `scripts.md`, `build-and-compilation.md`, `wait.md`, `runtime.md`, `capture.md`, `assets-and-files.md`다.

## 2026-12-22 쭈디의 입가 물보라와 물기둥 안쪽 흐름

- 미국 지질조사국이 공개한 [글렌캐니언 댐 방류 영상](https://www.usgs.gov/media/videos/experimental-flow-glen-canyon-dam)의 초반부를 참고했다. 출구에서 앞으로 길게 뻗는 흰 물살과 바깥으로 퍼지는 잔물보라를 구분했다. 영상은 시각 참고용으로만 사용했다.
- [WaterJet](../Assets/Game/Scripts/WaterJet.cs)과 [JetFlight](../Assets/Game/Scripts/JetFlight.cs)에서 처음 물이 나올 때 입 둘레에 물막 18개를 동시에 만들고, 이후에는 발사 기록에서 위치와 방향을 가져와 한 프레임 안에서도 시차를 두고 분사한다. [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)와 [FineSpray](../Assets/Game/Scripts/FineSpray.cs)에서 물막 가장자리가 먼저 튀는 미세한 물보라와 뒤늦게 떨어지는 큰 방울로 갈라진다. 눈 쪽은 퍼지는 각도를 줄였다. 기존의 물막과 물방울 버퍼 안에서 처리한다.
- [JetSurface](../Assets/Game/Scripts/JetSurface.cs)의 `FlowDistance`는 수평 사거리의 50%까지 물결 좌표의 증가량을 절반으로 줄이고 66%까지 서서히 원래 비율로 돌린다. [SuspendedWater](../Assets/Game/Shaders/SuspendedWater.shader)에서 이 좌표를 따라 흰 기포와 반사광이 입에서 1.5칸까지 두 배 빠르게 흐른다. 발사체의 운동, 벽 반동, 폭포와 착수 파문의 시간은 그대로다.
- Unity 6000.7.0f1에서 `InGameScene` 복사본과 가상 키보드로 검사했다. 15·24·30·60·90·120·144·240fps 간격에서 발사각은 45도였고 평지 착수점은 입에서 7.8유닛으로 오차가 0.000002유닛 이하였다. 60fps에서 2번을 누른 뒤 7번째 프레임에 물보라와 함께 분사가 시작됐고 25번째 프레임에 착수했다. 분사 중 930프레임 모두 입가 물막이 있었고, 앞쪽 단면 39,039개에서 물결 좌표는 발사 거리의 절반이었다.
- 물줄기 자체의 이동과 굵기 변화를 분리해 보기 위해 같은 셰이더를 평면에 펼쳐 30·60·120fps 간격으로 무늬의 이동량을 비교했다. 60fps에서 같은 너비의 구간을 기준으로 기존 좌표는 프레임당 평균 63.0픽셀, 새 앞쪽 좌표는 127.3픽셀 이동했다. 초당 거리로 환산하면 각각 16.34와 33.02유닛이고 감속 구간을 지난 뒤는 16.38유닛이었다.
- 회전과 대시 중에 15·30·60·120fps 간격으로 입가 물막 954개의 발사 위치를 검사했다. 발사 뒤 같은 물막을 다시 관찰한 6,829회 모두 월드 좌표의 출발점이 유지됐다. 벽에 바짝 붙거나 나란히 쏠 때 빠른 방울이 벽을 넘던 현상은 물막마다 충돌면을 구하고 옆으로 벗어나는 방울의 경로도 검사해 수정했다. 외곽 벽 앞 6개 위치, 5도 간격의 발사각 72개, 입 둘레 방향 48개에서 시험한 입가 방울 225,517개의 예측 종점이 모두 벽을 넘지 않았다. 이 검사는 고정된 벽을 기준으로 한다.
- 이 Mac의 에디터에서 입가 물막 18개와 그 가장자리 물방울을 생성하는 `OutletFan` 호출을 한 묶음으로 측정했다. 준비 구간 뒤 300번씩 반복한 평균은 평지 0.358ms, 벽 근처 0.326ms였고 해당 스레드의 관리 힙 할당은 0바이트였다. 메시 갱신과 화면 렌더링은 포함하지 않은 값이다.
- 15·30·60·120fps 간격으로 이동과 회전, 점프, 대시를 섞어 2번 키와 숫자 패드 2번 키를 총 192회 눌렀다. 입력 누락은 없었다. 분사 중 1,128프레임 모두 물기둥과 입가 물보라가 보였고 메시 정점 1,008,388개의 좌표가 모두 유한했다. 종료 후 4초 안에 물방울과 잔해가 모두 사라졌다. 별도로 0번 변신과 벽 반동도 확인했다. 벽을 향해 D를 누른 채 분사하면 X 좌표가 61에서 55.65까지 밀렸고 분사를 끄자 58.11까지 전진했다.
- Unity CLI의 `editor status`, `scene list_open`, `script eval`, `script recompile_status`로 새로고침과 컴파일 완료를 확인했다. 게임 셰이더 5개 모두 컴파일 메시지가 없었다. `console status`, `console get --level error`, `console get --level warn --tail 20`에서 새 오류는 없었다. 작업 전부터 계정 연결과 AI 패키지 관련 경고가 있었고 플레이 검사 중 프로파일러 전송 경고가 있었다. 콘솔 기록은 지우지 않았다.
- 원본 `InGameScene`으로 `build run`과 `build status`를 실행해 macOS 빌드 성공을 확인했다. 오류 0건, 경고 147건으로 AI 추론 패키지 셰이더 145건, Intel 지원 종료 예정 1건, 클라우드 인증 토큰 부재로 인한 네이티브 심벌 업로드 생략 1건이다. 빌드가 자동 변경한 설정 파일 6개는 변경분을 대조해 되돌렸다. 검사 씬과 임시 빌드를 정리하고 원본 씬을 편집 모드로 복원했다. 독립 실행 앱, 실물 키보드와 모바일 기기는 시험하지 않았다.
- 저장소 밖에 1920×1080, 60fps 비교 영상 `JJudy-DamJet.mp4`와 `JJudy-DamJet-Comparison.png`를 저장했다. 영상은 게임 화면, 4.5초부터 실시간 비교, 8.1초부터 ¼배속 비교, 13.3초부터 회전과 점프, 벽 충돌을 보여 준다. 21초 분량의 1,260프레임을 디코딩해 시간 간격과 빈 프레임 여부를 검사했다.
- Unity Pipeline 1.0.1에서 참고한 문서는 `connectivity.md`와 `commands/`의 `editor-lifecycle-and-observability.md`, `scripts.md`, `build-and-compilation.md`, `wait.md`, `runtime.md`, `capture.md`, `assets-and-files.md`다.

## 2026-12-21 쭈디의 45도 분사와 물줄기의 관성

- [WaterJet](../Assets/Game/Scripts/WaterJet.cs)과 [SuspendedWater](../Assets/Game/Shaders/SuspendedWater.shader)에서 얼굴, 눈, 입 안이 같은 방향으로 약 45도 들린다. 입을 열며 눌렸다 늘어나는 동작과 첫 물보라를 유지했다. 2번으로 시작하고 다시 2번으로 끈다.
- [JetFlight](../Assets/Game/Scripts/JetFlight.cs)에서 입을 떠나는 물을 약 3밀리초 간격으로 기록한다. 각 구간은 발사 순간의 월드 좌표와 방향을 유지한다. 처음 속력은 초당 40.5유닛이고 수평 속력은 약 28.64유닛이다. 발사 시점에 3칸 앞 바닥 높이로 낙하 가속도를 정하고, 그 전에 벽이나 지형에 닿으면 거기서 멈춘다. 현재 코스의 지형이 고정돼 있어 물의 각 구간이 입을 떠날 때 경로를 한 번씩 검사한다. 움직이는 장애물을 추가할 때는 비행 중에도 충돌을 다시 검사해야 한다.
- [JetSurface](../Assets/Game/Scripts/JetSurface.cs)는 발사 순서대로 물을 잇고, 압력에 따라 굵어졌다 가늘어지는 마디를 물과 함께 흘려보낸다. 물이 늘어나는 구간은 가늘어지고 앞으로 대시해 몰리는 구간은 굵어진다. 급히 방향을 바꿀 때 생기던 모서리는 물줄기를 따라 잰 거리를 기준으로 겉면만 부드럽게 이었다. 끊어진 구간을 가로질러 잇지 않는다.
- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)에서 1번 고속 회전으로 찢어지는 물과 반대 방향 대시 때 떨어진 물줄기의 뒷부분에 원래 속도와 낙하 가속도를 이어받는 물방울을 더했다. 물보라와 파문은 도착한 자리에 생긴다. 쭈디와 연결된 물줄기가 벽에 닿을 때만 반동이 걸린다.

- Unity 6000.7.0f1의 `InGameScene` 복사본과 Input System 가상 입력으로 검사했다. 15~240fps에 해당하는 14가지 시간 간격에서 분사각은 45도였고, 평지의 착수점은 입에서 수평 7.8유닛으로 오차가 0.000002유닛 미만이었다. 단면 76,332개를 검사했고, 정지 분사 중 물줄기의 지름은 기본 1.54유닛에서 약 1.14~2.07유닛 사이로 달라졌다. 60fps에서는 2번 입력 후 7번째 프레임에 물이 나오고 25번째 프레임에 평지에 닿았다.
- 30·60·120fps에서 전진, 90도 전환, 뒤돌기, 1번 회전, 앞뒤 대시, 점프 직전에 나온 물을 추적했다. 21개 조합에서 343회 모두 남아 있었고 발사 당시의 포물선과 시뮬레이션 위치 차이가 0.000003유닛 미만이었다. 60fps에서 전방 대시 중 입에서 진행 방향으로 잰 물줄기의 길이는 최대로 약 5.04유닛 줄었다. 반대로 대시하자 먼저 나온 물은 옛 방향의 벽에 9프레임 더 닿았고, 반동은 즉시 풀려 대시 거리 5.2유닛을 유지했다. 평지에서 분사 유무를 비교한 840프레임은 캐릭터 위치와 방향이 같았다.
- 15·30·60·120·240fps에서 1번을 연장해 2초간 돌았다. 회전이 이어지는 중간 구간에서 이어진 물의 발사 방향 거리는 최대 약 3.81유닛이었고 분리된 물방울은 수평 15도 간격의 24개 구역에 모두 퍼졌다. 같은 평지에서 분사 후 25프레임에 끄는 검사를 12번 반복했다. 큰 조각 234개가 모두 착수하면서 물보라를 냈고, 매번 11~19개 프레임에 나뉘어 다른 위치와 순서로 떨어졌다.
- 실제 코스의 9개 위치에서 5도 간격으로 총 648회 쏘는 검사를 했다. 처음에는 구형 충돌 검사에 정규화하지 않은 방향을 넘겨 Unity의 물리 단언 오류가 반복됐다. 방향을 정규화한 뒤에는 벽에 비스듬히 붙은 2개 표본이 벽을 놓쳐, 입 안쪽에서 발사 방향으로도 검사하도록 수정했다. 재검사에서 바닥 560회, 벽 88회였고 중심선이 벽을 통과하거나 지형을 놓친 경우가 없었다.
- 외곽 벽의 정면, 사선, 근거리, 전진, 점프, 대시 등 13가지 조건에서 모두 지속 접촉했다. 1번 회전을 포함한 14가지 검사에서 비교한 물줄기 정점 6,191,330개 중 벽을 넘은 정점은 없었다. 전진 키를 누른 채 코스 X 61에서 55.71까지 밀렸고, 끈 뒤 59프레임 동안 다시 3.54유닛 걸었다.
- 윗줄 2, 숫자 패드 2, 화면 버튼과 물방울 상태에서 시작하는 경우를 합쳐 8회 전환을 확인했다. 60·120fps에서 점프와 회전, 대시를 섞어 3,216프레임 동안 96회 전환했고 입력 누락, 빈 분사 메시, 잘못된 정점 좌표가 없었다. 일반 물방울은 최대 1,708개, 미세한 물방울은 최대 700개였다. 입력 종료 4초 뒤 잔여 정점과 물 조각은 없었다.
- 첫 검사에서 점프해 몸이 눌리는 순간에 눈과 물줄기가 몸에서 떨어졌다. 고개가 기울어도 입을 받치는 볼은 수직으로 눌리도록 고쳤다. 이어서 물방울 변신 중에 바깥 물결이 얼굴을 당기던 문제도 확인했다. 두 몸체가 교대하는 동안 볼의 부피를 유지하고, 일반 변신 때 입이 바깥 물결을 따라가는 거리를 0.22유닛 이내로 제한했다. 입 안쪽의 열린 끝은 좁혀 묻고, 입 밖으로 나오는 곳부터 원래 굵기를 적용한다.
- 입 안쪽 첫 구간을 제거하기 전후의 화면을 비교했다. 점프 수정 후 15~240fps에 해당하는 8가지 시간 간격에서 2,850개 화면을 확인했다. 최종 수정 후 점프, 대시, 회전, 변신 등 1,411개 화면과 회전에서 물방울로 넘어갔다 돌아오는 9개 조합의 2,232개 화면에서 안쪽이 드러나지 않았다. 비교 해상도는 448×252이고 초록 채널의 8비트 값이 6보다 크게 차이 나는 픽셀을 셌다.
- 이 Mac의 에디터에서 물줄기 비행 계산만 따로 측정했다. 60fps 간격으로 준비 구간 뒤 각 720회 호출했을 때 정지 시 평균 약 0.115ms, 방향을 좌우로 바꿀 때 약 0.121ms가 걸렸다. 두 구간 모두 해당 스레드의 관리 힙 할당은 0바이트였다. 메시 그리기, 셰이더, 바닥 파문이나 기기별 전체 프레임 성능은 이 측정에 포함하지 않았다.
- `script recompile_status`는 `completed`였고 게임 셰이더 5개에 컴파일 메시지가 없었다. 작업 전 Pipeline 이력에는 Unity AI 인증, FMOD 장치 변경, CLI 도움말 등 오류 3건과 프로파일러 버퍼, Intel 지원 종료, 패키지 셰이더 등 경고 150건이 있었고, 당시 에디터의 현재 오류와 경고는 0건이었다. 검사 중 에디터 연결이 끊겨 끝나지 않은 검사는 다시 실행했다. 프로파일러 버퍼와 계정 API 경고도 있었다. `console status`, `console get --level error`, `console get --level warn --tail 20`으로 확인한 마지막 오류 이력은 앞에서 수정한 방향 정규화 오류였다. 수정 뒤 새 오류는 없으며 이력을 지우지 않았다.
- 원본 씬에서 `build run`과 `build status`로 확인한 macOS 빌드는 `Succeeded`였다. 오류는 0건, 경고는 147건이었다. `com.unity.ai.inference` 셰이더 145건과 Intel 지원 종료 예고 1건, Unity Cloud 인증 정보 부재로 디버그 심볼을 올리지 않는다는 경고 1건이다. 빌드에 arm64·x86_64 실행 파일, 씬, 물줄기 코드가 들어간 게임 어셈블리가 포함됐다. 독립 앱 실행, 실물 키보드와 모바일 기기 검증은 하지 않았다. 빌드가 자동 저장한 설정 파일 6개와 빌드 옵션을 원래 상태로 복원했다. `InGameScene`만 편집 모드로 열려 있고 미저장 변경은 없다. 임시 씬, 검사 도구와 검사용 빌드를 정리했다.
- 저장소 밖에 둔 `JJudy-JetFlight.mp4`는 1080p 60fps, 30초 분량이다. 처음 13.15초는 실제 속도다. 이어서 입, 방향 전환, 반대 방향 대시, 회전을 ⅓배속으로 보여 주고 마지막에는 다시 실제 속도로 돌아온다. 카메라 구도와 재생 속도는 촬영할 때만 조정했다. 1,800프레임을 디코딩해 시간 간격 누락, 빈 화면, 중복 프레임이 없음을 확인했다.
- Unity Pipeline 1.0.1에서 참고한 문서는 `connectivity.md`와 `commands/`의 `editor-lifecycle-and-observability.md`, `scripts.md`, `build-and-compilation.md`, `wait.md`, `runtime.md`, `capture.md`다.

## 2026-12-21 쭈디 물기둥의 곡선 분사와 착수

- [WaterJet](../Assets/Game/Scripts/WaterJet.cs)에서 입을 여는 0.11초는 유지하고 물이 뻗는 속도를 초당 27에서 40.5유닛으로 올렸다. 3칸인 7.8유닛까지 걸리는 시간은 `2`를 누른 뒤 약 0.303초다. 첫 물줄기부터 입가 둘레에서 앞뒤와 위아래, 옆으로 물이 튄다. 분사 중에도 입가, 줄기, 충돌점에서 각각 물보라를 낸다.
- [SuspendedWater](../Assets/Game/Shaders/SuspendedWater.shader)에서 얼굴을 늘려 그리던 입술 무늬와 테두리를 지웠다. 몸과 얼굴이 먼저 눌리고 첫 물줄기 때 늘어난 다음 탄력 있게 돌아온다. 원래 얼굴과 두 눈은 함께 위로 올라가고 그 아래 물 표면이 안으로 파인다. 점프 착지와 대시 초입에 눈이 몸에서 떨어지고 물기둥 뒷면이 드러나던 문제를 확인해, 몸이 납작해져도 입 아래와 이마를 받치는 부피를 남겼다.
- [JetSurface](../Assets/Game/Scripts/JetSurface.cs)에서 물결의 이동 속도와 셰이더의 줄기 흐름을 모두 2배로 높였다. 벽을 타고 내려오는 물과 다른 동작의 시간은 유지한다. 61개 단면은 휘어진 경로에 직각으로 지름 1.54유닛을 유지한다. 입 안쪽 끝면은 없애고 진행 방향 끝만 반구로 닫았다. 이 둥근 부분도 사거리 안에 포함한다. 분사 도중에는 도달한 구간까지만 그린다. 바닥 높이와 기울기를 따라 휘어지며, 벽이 사거리 안에 있으면 기존 벽 반동과 폭포를 유지한다.
- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)와 물기둥 메시가 바닥에 부딪힌 지점에서 거품과 물막, 물방울, 파문을 만든다. 분사를 끄거나 반대 방향으로 대시하면 직전 물줄기를 여러 방향으로 터지는 조각으로 바꾼다. 각 조각에는 중력과 공기 저항을 적용한다. 큰 조각은 비행 경로를 짧게 나눠 지형을 검사하고, 닿는 순간의 위치와 진행 방향에 맞춰 물보라와 파동을 더한다. 고정된 세 지점에서 내던 동시 파동은 제거했다.

- Unity 6000.7.0f1에서 `InGameScene` 복사본과 Input System 가상 키보드·마우스를 썼다. 윗줄 2, 숫자 패드 2, 화면 버튼을 길게 눌렀을 때와 물방울 상태에서 시작하는 경우를 합쳐 전환 8회가 의도한 프레임에 일어났다. 15~240fps에 해당하는 시간 간격 14가지에서 사거리 계산 최대 오차는 0.000011유닛 미만이었다. 60fps에서는 7번째 프레임에 분사, 18번째에 평지 접촉, 19번째에 사거리 도달을 확인했다. 지름 표본 474,336개의 최대 오차는 0.000005유닛 미만이었다.
- 점프, 착지, 대시, 걷기, 회전, 물방울 변신 중 물기둥의 입 안쪽 첫 구간만 빼고 그린 화면과 원래 화면을 비교했다. 수정 전에는 33개 자세 중 12개에서 안쪽 단면이 드러났다. 수정 후 396개 화면과 전환 구간을 촘촘히 검사한 1,015개 화면 모두에서 차이를 검출하지 못했다. 비교 해상도는 448×252, 기준은 초록 채널 8비트 값의 차이가 6을 넘는 픽셀이다.
- 분사 전 취소, 부분 분사, 평지, 내리막, 공중, 벽, 반대 방향 대시에서 분사를 끄는 검사 14가지를 실행했다. 평지에서 25프레임 후 끈 표본은 물 조각 111개가 3차원 공간의 여덟 방향 구역 모두로 흩어졌다. 큰 조각 17개의 착수 시점은 약 0.054~0.550초에 걸쳐 14개 프레임에 분산됐다.
- 같은 평지에서 25프레임씩 12번 반복해 착수하면서 생기는 물보라를 직접 집계했다. 큰 조각 193개가 모두 물보라를 만들었다. 한 번 끌 때마다 11~16개 프레임에 나뉘어 수평 방향 8개 구역 중 6~8개로 퍼졌다. 착수 위치와 발생 프레임의 조합은 12번 모두 달랐다.
- 첫 연속 입력 검사에서 미세한 물방울이 1,024개 한도에 닿았다. 대시가 쓸 자리를 남기도록 물기둥의 추가 분열을 제한했다. 60·120fps에 해당하는 총 3,216프레임에서 점프, 회전, 대시와 96회 전환을 다시 검사했다. 전환 누락은 0회였고 마지막 검사에서 미세한 물방울은 최대 701개, 일반 물방울은 최대 2,021개였다. 물기둥과 물보라 메시의 최대 정점 수는 각각 3,674개와 51,684개였다. 입력 종료 4초 뒤 잔여 정점과 물방울은 0개였다.
- 실제 코스의 7개 위치에서 5도씩 돌려 504개 방향 표본을 확인했다. 바닥에 닿은 경우는 380개, 벽에 닿은 경우는 109개, 장애물에서 벗어나 다시 뻗는 중인 경우는 15개였다. 사거리까지 다 뻗은 물이 바닥과 벽 모두를 놓친 표본은 없었다. 착수점과 바로 아래 표면의 높이 차이는 최대 0.014유닛 미만이었다.
- 동쪽 경사로 옆을 회전하며 지날 때 둥근 끝이 벽에 닿기도 전에 반동이 생겨, 비스듬한 벽에서는 끝의 반지름과 벽의 각도를 함께 반영했다. 외곽 벽에서 정면·사선·근거리·전진·점프·연속 대시 등 13가지 조건 모두 접촉이 유지됐다. 회전까지 포함한 14가지 검사에서 정점 5,380,735개를 비교했을 때 벽을 통과한 정점은 0개였다. 정면으로 전진을 유지하면 코스 X 61에서 55.67까지 밀리고, 분사를 끄면 59프레임 동안 3.54유닛을 다시 걸었다. 장애물이 없는 평지에서 30·60·120fps에 해당하는 840프레임을 비교한 결과 분사 유무에 따른 위치와 방향 차이는 모두 0이었다.
- `script recompile_status`는 `completed`였고 게임 셰이더 5개에 컴파일 메시지가 없었다. 도메인 리로드 도중 연결이 끊긴 검사는 에디터가 준비된 뒤 다시 실행했다. 임시 검사 코드가 사용한 폐기된 API와 미사용 지역 변수는 제거했다. `console status`와 `console get --level warn --tail 20`을 확인하고 전체 경고 이력도 대조했다. 작업 전 Unity AI 인증, FMOD 장치 전환, 프로파일러 버퍼, CLI 도움말 관련 오류 3건과 경고 4건이 있었다. 이번 편집과 플레이 검사에서 추가된 오류와 경고는 없었다.
- 원본 `InGameScene`에서 `build run`과 `build status`로 확인한 macOS 빌드는 `Succeeded`였다. 오류 0건에 경고 146건으로, 145건은 `com.unity.ai.inference` 셰이더, 1건은 macOS Intel 지원 종료 예고였다. 앱에서 arm64·x86_64 실행 파일과 게임 어셈블리, 씬을 확인했다. 플레이 검사는 에디터에서만 했으며 별도 앱 실행과 실물 키보드는 검사하지 않았다. 빌드 직전과 비교해 Unity가 자동으로 기록한 설정 파일 6개를 복원하고 새로고침했다. 원본 씬은 미저장 변경 없이 편집 모드로 복원했다. 임시 씬과 검사 스크립트, 검사용 빌드는 정리했다.
- 미리보기 `JJudy-WaterArc.mp4`는 게임 카메라의 구도와 재생 속도를 촬영할 때만 조정했다. 실제 속도 13.6초 뒤에 입가를 ¼배속으로, 물이 휘어지고 흩어지는 장면을 ⅓배속으로 담았다. 1080p 60fps 22.1초 분량의 1,326프레임을 모두 디코딩해 시간 간격 누락과 빈 화면이 없음을 확인했다. 영상과 정지 화면은 저장소 밖에 두었다.
- Unity Pipeline 1.0.1에서 참고한 문서는 `connectivity.md`와 `commands/`의 `editor-lifecycle-and-observability.md`, `scripts.md`, `build-and-compilation.md`, `wait.md`, `runtime.md`, `capture.md`다.

## 2026-12-21 쭈디의 2번 물기둥과 벽 반동

- [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs), [Hints](../Assets/Game/Shaders/Hints.shader), [KeyHints](../Assets/Game/Shaders/KeyHints.hlsl)에서 윗줄 `2`, 숫자 패드 `2`, 화면의 `2` 버튼을 같은 조작으로 연결했다. 한 번 누르면 계속 분사하고 다시 누르면 멈춘다. 버튼은 분사 중에 켜져 있다. 물방울 상태에서 시작하면 쭈디로 돌아오고, 분사 중 `0`으로 물방울이 되면 물을 끌 때까지 눈과 입을 남긴다.
- [WaterJet](../Assets/Game/Scripts/WaterJet.cs)과 [SuspendedWater](../Assets/Game/Shaders/SuspendedWater.shader)가 같은 입 위치를 쓴다. 0.11초 동안 입을 크게 벌린 뒤 초당 27유닛씩 뻗어 약 0.4초에 3칸에 이른다. 현재 한 칸은 2.6유닛이고 입부터 자유 분사 끝까지 7.8유닛이다. [JetSurface](../Assets/Game/Scripts/JetSurface.cs)의 61개 단면은 분사가 시작될 때부터 전부 지름 1.54유닛이다. 입 쪽과 끝이 좁아지던 모양을 없앴다. 끝면에는 별도의 좌표를 써서 줄무늬를 없애고 물결과 거품을 입혔다.
- [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)와 [WaterSpin](../Assets/Game/Scripts/WaterSpin.cs)에서 조향과 회전이 반영된 방향으로 물기둥 중앙과 가장자리, 전진할 거리까지 검사한다. 벽에 닿으면 점프 궤적을 유지하며 반동을 이동에 반영한다. 정면에서 밀려나는 속도는 전진 입력이 없을 때 초당 3.7유닛, 입력이 있을 때 2.35유닛이다. 점프와 대시로 입이 앞뒤로 움직여도 벽 접촉이 끊어지지 않도록 이미 닿은 경우에만 몸을 기준으로 최대 0.42유닛의 여유를 뒀다.
- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)의 물방울과 물막을 발사 순간, 줄기와 끝, 벽 충돌에 쓴다. 벽에서는 충격파 뒤로 물이 부채꼴로 솟고 벽을 따라 내려와 바닥으로 퍼진다. 분사를 끄면 직전 단면을 월드 좌표에 보존해 물보라와 같은 중력 가속도 18로 떨어뜨린다. 단면마다 바닥과 닿는 시점에 맞춰 납작해지고 물방울과 파문을 낸다. 반대 방향 대시 때도 기존 물은 그 자리에 놓고 새 방향으로 다시 뻗는다.
- Unity 6000.7.0f1에서 `InGameScene` 복사본과 Input System 가상 키보드·마우스로 검사했다. 백그라운드에서 입력이 누락된 첫 검사와 에디터 창 크기로 클릭 좌표를 잡은 검사는 동적 입력 갱신 시점에 게임 화면 기준으로 다시 실행했다. 15~240fps에 해당하는 14개 시간 간격에서 사거리 오차는 0.000011유닛 미만이었다. 60fps에서 10가지 시점에 끊어 발사 전 취소와 0.18~7.8유닛의 부분·전체 낙하를 확인했다. 점프 중 끈 뒤 반대로 대시하는 동안 정점 표본 598,030개의 수평 이동은 0, 낙하 위치의 최대 오차는 0.000002유닛 미만이었다.
- 처음에는 비스듬한 벽에서 끝이 눌리고 회전할 때 끝이 벽을 통과했다. 벽에 닿은 쪽만 분사 축을 따라 길이를 줄이고, 양 끝 사이에서 물이 휘도록 고쳤다. 정지와 회전 각각 8개 벽 각도에서 2,536프레임을 다시 검사했다. 벽을 통과한 정점이 없었고 지름 표본 1,856,352개의 최대 오차는 0.000002유닛 미만이었다. 장애물이 없는 평지에서 걷기·방향 전환·점프·회전·대시를 조합해 분사 유무를 비교했을 때 위치 차이는 0.000002유닛 미만이었고 방향과 카메라 차이는 0이었다.
- 실제 코스 외곽 벽에서 정면·사선·근거리·전진·점프·연속 대시 등 서로 다른 14가지 조건을 검사했다. 코스 좌표 (61, −2.37, −6)에서 +X로 쏜 경우 60fps 기준 정지 시 X 55.47, 전진키를 누른 경우 X 55.61에서 멈췄다. 착지 때 물보라가 끊기던 문제를 고친 뒤 모든 경우에서 접촉 후 앞쪽으로 더 이동하지 않았고 마지막 1초의 위치 변화는 0.000008유닛 미만이었다. 전진을 유지한 채 분사를 끄면 1초에 3.6유닛을 다시 걸었다.
- 60·120fps 연속 입력 총 3,600프레임에서 80번의 전환이 모두 반영됐다. 물기둥 메시의 최대 정점 수는 7,481개, 기존 물보라 메시는 48,158개였다. 동작이 겹칠 때 분사 중 잔물방울 수를 줄인다. 극단적인 연타에서는 기존 물방울 한도 2,400개에 도달했다. 입력 종료 4초 뒤 두 메시와 물방울이 모두 비었다.
- `script recompile_status`는 `up_to_date`였고 게임 셰이더 5개에 컴파일 메시지가 없었다. `console status`와 `console get --level warn --tail 20`을 대조했다. 작업 전 기록에 Unity AI 인증과 FMOD 장치 전환 관련 메시지가 있었다. 검증 중 프로파일러가 버퍼 한도에서 멈춘 경고 1건과 정리 중 CLI 도움말 인자 순서를 잘못 쓴 오류 2건이 추가됐다. 도움말은 `unity command asset`과 `unity command gameobject`로 다시 확인했다. 플레이 중 게임 코드 오류는 없었고 실물 입력 장치와 별도 플레이어 빌드는 검사하지 않았다.
- 미리보기 `JJudy-WaterJet.mp4`는 실제 속도 11.4초와 ⅓배속 7초를 담았다. 1080p 60fps 1,104프레임을 끝까지 디코딩했다. 영상과 정지 화면은 저장소 밖에 두었다. 가상 입력 장치와 임시 씬을 정리하고 원본 씬과 `Main Camera` 선택을 복원했다.
- Unity Pipeline 1.0.1에서 참고한 문서는 `connectivity.md`와 `commands/`의 `editor-lifecycle-and-observability.md`, `scripts.md`, `build-and-compilation.md`, `wait.md`, `runtime.md`, `capture.md`다.

## 2026-12-21 쭈디의 회전 중 손끝에서 날아가는 물

- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs#L690)에서 손을 따라 매 프레임 그리던 나선과 방출 후에도 물을 돌리던 `Vortex`를 제거했다. [회전 원판의 물방울 실험](https://www.phys.nthu.edu.tw/classnews/95-1/DVD/Disc%2005.pdf#page=38)과 [회전 분무 연구](https://bpb-us-e1.wpmucdn.com/sites.mit.edu/dist/7/1484/files/2020/04/PhysRevFluids.5.033601.pdf)를 참고해 손끝 접선 속도에 작은 바깥 방향 성분과 쭈디의 이동 속도 일부를 더한다. 기본 카메라 안에서 낙하가 보이도록 접선 속도의 26%를 기준으로 분사 강도를 조절했다. 1번 키의 0.5초 3회전과 이동 조작은 그대로다.
- 물줄기의 앞뒤가 함께 손을 떠난다. 뒤쪽이 더 느려 가닥이 늘다가 가늘어지고, 물막 가장자리에서 갈라진 방울과 잔물보라도 각자 방출된 위치에서 중력과 공기 저항을 받는다. 큰 방울의 착수와 잔물결도 같은 궤적에서 계산한다.
- Unity 6000.7.0f1 복사 씬에서 가상 키보드로 제자리 회전을 13~480fps에 해당하는 시간 간격 19가지로 검사했다. 매번 양손의 방출 지점 114곳이 10도 간격 36개 구역을 모두 채웠다. 손끝에서 직접 나온 방울 4,073개의 수평 진행 방향과 접선의 평균 차이는 6.9도였다. 13·15fps의 첫 검사에서 마지막 10곳을 놓쳐 회전 종료 프레임의 높이 변화까지 보간해 재검사했다.
- 제자리·연속 회전, 점프, 반대 방향 대시, 변신을 조합한 36회에서 메시로 그린 방울 중심 1,223,797개와 물줄기 양 끝 37,470개의 계산 위치 대비 최대 오차는 0.000005유닛 미만이었다. 대시 직전에 떠 있던 방울 403개도 방향을 유지했다. 연속 변신 때 2.32초에 남아 있던 물보라는 관찰 시간을 3.5초로 늘려 모두 사라지는 것을 확인했다.
- 60·120fps 연속 입력 2,340프레임에서 벽 충돌 14회를 확인했다. 물방울은 기존 한도인 2,400개에 도달했고 물보라 메시의 최대 정점 수는 47,774개였다. C# 컴파일과 게임 셰이더 5개에 오류가 없었고 새 콘솔 오류와 경고는 없었다. 기존 기록에는 Unity AI 인증과 오디오 장치 전환 관련 메시지가 있었다. 임시 씬과 검사 스크립트를 삭제하고 원본 씬과 선택을 복원했다. 실물 키보드와 별도 플레이어 빌드는 검사하지 않았다.

## 2026-12-20 쭈디의 대시 물줄기 끊김과 공중 분해

- [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)가 대시 진행률을 [LiquidSurface](../Assets/Game/Scripts/LiquidSurface.cs)에 전달한다. 몸에서 늘어지는 줄기마다 대시 진행률 31~59% 사이에 끊어지는 시점을 정한다. 가장 긴 줄기는 충분히 뻗게 두고 각 줄기의 연결부를 가늘게 조인다. 떨어져 나간 끝은 계속 날아가고 몸 쪽은 약 0.03초 동안 오므라든다.
- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)가 그 순간의 끝과 연결부를 따라 분리된 물줄기를 만들고 연결부에서 잔방울을 튀긴다. 대시로 떨어져 나온 줄기는 수명의 34~51%에 두세 조각으로 갈라진다. 끊긴 자리에서 먼저 퍼지고 뒤이어 조각마다 다른 시점에 잔방울이 흩어진다. 첫 근접 촬영에서 짧은 조각의 끝이 각져 보였다. 조각 길이에 맞춰 굵기를 제한하고 양 끝을 둥글게 다듬었다.
- 대시 전용 잔방울은 최대 1,024개까지 별도로 관리하고 기존 잔물보라 메시로 그린다. 줄기 512개의 분리 지점 778곳에서 양쪽이 떨어지고 틈을 가로지르는 삼각형이 없음을 확인했다. 9,467개 잔방울의 초기 속도가 3차원 공간의 여덟 방향 구역에 모두 분포했다. 대시 외의 줄기 32개에는 추가 분리와 잔방울이 없었다.
- 120fps에서 같은 난수 시드로 지상 대시 48회를 전후 비교했다. 대시 시작 0.2~0.5초 사이 바닥에서 0.09유닛 이상 떠 있는 잔방울이 프레임당 평균 107.5개에서 352.6개로 늘었고, 진행축에서 좌우로 1.5유닛 넘게 벗어난 잔방울은 56.3개에서 177.7개로 늘었다. 등 뒤 최대 길이의 평균은 1.29에서 1.26으로 바뀌었다. 이동 거리 5.2유닛과 지속 시간 0.26초는 유지했다.
- 15~144fps에 해당하는 6가지 시간 간격에서 대시 768회, 몸에서 끊어지는 지점 3,410곳을 포함한 분리 예약 28,952건을 모두 처리했다. Unity 6000.7.0f1 복사 씬에서 15~240fps 가상 입력 검사 63개와 연속 입력 검사 10개를 통과했다. 반대 방향 대시 중 잔방울 중심 12,809개를 포함한 위치 검사의 최대 오차는 0.000001 미만이었다. 연속 입력 1,350프레임에서 대시 전용 잔방울은 예약분을 포함해 동시에 최대 742개였고 화면에 그린 전체 잔방울은 최대 3,075개였다. 실물 키보드와 마우스 입력은 검사하지 않았다.
- C# 컴파일과 게임 셰이더 5개에 오류가 없다. Windows 빌드 `Windows-JJudy-DashBreak`의 오류는 0건이고 Unity AI Inference 경고 210건은 직전 빌드와 동일했다. 배포 파일 217개의 SHA-256이 일치했다. Direct3D 11·12에서 각각 씬을 불러오고 종료 코드 0을 확인했다. 12의 기존 정보 큐 조회 실패 로그는 남아 있다. 임시 씬을 삭제하고 원본 씬, 선택 상태, 빌드 전 설정과 실행 창 설정을 확인했다.
- `JJudy-DashBreak.mp4`에 실제 속도 7초, 0.2배속 지상·공중 대시 전후 비교 9초와 근접 촬영 5초를 담았다. 1080p 60fps 영상 1,260프레임을 모두 디코딩했다. `JJudy-DashBreak.png`는 지상 대시 0.15초와 공중 대시 0.26초의 전후 비교다.

## 2026-12-20 쭈디의 짧은 대시 물줄기와 넓게 퍼지는 물보라

- [LiquidSurface](../Assets/Game/Scripts/LiquidSurface.cs)에서 등과 옆구리의 물줄기가 뒤로 뻗는 길이와 앞뒤 흔들림을 줄였다. 줄기의 시작 위치, 굵기, 갈라지는 깊이와 뻗기 시작하는 시점은 더 다양해졌다. 대시 거리 5.2와 지속 시간 0.26초는 유지했다.
- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)는 대시를 시작할 때 분사 강도, 각도, 한꺼번에 떨어질 시점을 정한다. 물줄기마다 방향과 속도에 차이를 두고 굵은 줄기는 낮게 퍼지며 잔방울은 더 높이 튈 수 있게 했다. 분리된 줄기 양 끝의 속도 차이를 절반으로 줄여 짧은 줄기 전체가 옆으로 날아간다. 대시당 굵은 줄기는 6~19개, 잔방울은 13~37개까지 예약한다. 여기서 갈라지는 방울은 별도다.
- 60fps에서 같은 난수 시드 64개로 지상 대시를 비교했다. 몸 뒤로 나온 최대 길이의 평균은 2.65에서 1.27로 줄었다. 대시가 완전히 펼쳐졌을 때 둥근 몸통 뒤쪽 기준점에서 가장 먼 정점까지의 진행축 거리다. 줄기 수명의 60% 시점에서 분리된 양 끝의 평균 거리는 2.20에서 1.09로 줄었다. 1.6초 동안 잔물보라가 차지한 좌우 폭은 평균 6.72에서 11.74로, 최고 높이는 3.06에서 4.04로 늘었다.
- 첫 측정에서 높이 튄 물이 다음 표본에 남거나 에디터가 포커스를 잃어 가상 입력이 누락됐다. 물보라가 모두 사라진 뒤 다음 회차를 시작하고 동적 입력 단계에 키를 전달해 재검사했다. 대시 64회 모두 5.2유닛 이동했고 물보라가 남지 않았다. 15·24·30·60·120·144fps에 해당하는 시간 간격으로 별도 검사한 768회에서 분리 예약 28,856건을 모두 처리했다. 같은 시점의 표면을 반복 계산했을 때 정점 위치 차이는 0이었다.
- Unity 6000.7.0f1의 복사 씬에서 가상 키보드와 마우스로 63개 검사를 통과했다. 15~240fps 구간의 5,928프레임에 대시 70회, 공중 대시 16회와 벽 충돌 6회가 포함됐다. 반대 방향으로 대시할 때 방울 중심 4,738개를 계산 위치와 대조한 최대 오차는 0.000001 미만이었다. 점프·회전·변신을 포함한 연속 입력 검사 10개도 통과했고, 부하 검사 1,350프레임에서 물보라 메시의 최대 정점 수는 45,720개였다. 실물 입력 장치는 검사하지 않았다.
- C#과 게임 셰이더 5개에 오류가 없다. 원본 씬만 담은 `Windows-JJudy-DashSpray` 빌드에서 오류 0건, 이전과 같은 Unity AI Inference 경고 210건을 확인했다. 배포 파일 217개의 SHA-256이 일치했다. Direct3D 11·12 모두 씬을 불러오고 종료 코드 0으로 끝났다. 12에서는 기존 정보 큐 조회 실패 로그가 남았다.
- `JJudy-DashSpray.mp4`는 1080p 60fps로 실제 속도 7초, 0.2배속 지상·공중 대시 비교 9초와 근접 촬영 5초를 담았다. 1,260프레임을 모두 디코딩했다. `JJudy-DashSpray.png`는 같은 시점의 지상 대시 비교다. 임시 씬을 삭제하고 원본 씬, 선택한 오브젝트, 빌드 전 프로젝트 설정과 실행 창 설정을 복구했다.

## 2026-12-20 쭈디의 3회전과 소용돌이 물보라

- [WaterSpin](../Assets/Game/Scripts/WaterSpin.cs)에서 1을 한 번 누르면 0.5초에 3바퀴를 돈다. 이번 조정에서는 회전 시간을 유지하고 속도를 초당 6바퀴로 바꿨다. 60fps로 제자리 회전을 8회씩 비교했을 때 어깨부터 손끝까지 평균 길이가 0.850에서 0.595로 약 30% 줄었다. [WaterContact](../Assets/Game/Scripts/WaterContact.cs)는 위팔과 아래팔의 굵기를 유지하고 손 관절만 원래 크기의 80%까지 줄인다.
- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)는 손끝에서 물이 나올 때 회전 중심과 이동 속도를 기록한다. 물은 쭈디의 각속도로 출발해 바깥으로 갈수록 천천히 돌며, 물막의 바깥쪽이 늦게 따라와 둥글게 휜다. 뒤늦게 떨어진 방울과 잔물보라도 같은 회전 궤적을 이어받는다. 바닥 충돌과 잔물결의 위치도 휘어진 궤적에서 계산한다.
- 가상 입력으로 복사 씬에서 121개 검사를 통과했다. 24~480fps의 고정 시간 간격 13가지에서 0.5초에 3바퀴를 돌았다. 점프·대시·벽 충돌·착지 등 8개 조합에서 회전 유무에 따른 위치·방향·카메라 차이는 0이었다. 회전 중 벽에 부딪혀도 벽 충돌과 착지의 물보라는 독립적으로 움직였다. 연속 입력 1,350프레임에서 최대 정점 수는 44,588개였다. 실물 입력 장치는 검사하지 않았다.
- 120fps에서 메시로 그려진 큰 물방울과 작은 물방울의 위치 표본 10,836개를 대조한 최대 오차는 0.00001 미만이었다. 손에서 나온 물방울 198개가 ⅙초 뒤 평균 181도 회전하고, 반경이 평균 1.65 늘었다. 60fps에서 8회씩 표본 측정한 물보라의 평균 최대 반경은 11.01에서 11.95로 바뀌었다.
- C#과 게임 셰이더 5개에 오류가 없다. 원본 씬만 담은 `Windows-JJudy-SpinVortex` 빌드는 오류 0건, 기존 Unity AI Inference 경고 210건이었다. 배포 파일 217개의 SHA-256을 대조했다. Direct3D 11과 12에서 각각 씬을 불러온 뒤 정상 종료했다. Direct3D 12에서는 기존 정보 큐 조회 실패 로그가 남았다.
- `JJudy-SpinVortex.mp4`는 1080p 60fps로 실제 속도 9초와 ⅙배속 7초를 담았다. 960프레임을 끝까지 디코딩했다. 임시 씬을 삭제하고 원본 씬과 선택한 오브젝트, 빌드 전 설정, 실행 창 설정을 복원했다.

## 2026-12-20 쭈디의 0.5초 회전과 손끝 물보라

- [WaterSpin](../Assets/Game/Scripts/WaterSpin.cs)에서 1을 한 번 누르면 0.5초에 5바퀴를 돈다. 각속도는 초당 10바퀴로 유지하고, 팔이 펴지는 시간을 0.085초로 줄였다. 어깨를 기준으로 손끝까지의 거리를 절반으로 줄여 팔과 물보라의 출발점이 함께 움직인다. 회전 뒤 눌렸다가 늘어나는 약 0.46초의 복귀 동작과 마지막 0.12초의 연속 입력은 유지한다.
- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)는 벽 충돌에 쓰던 물줄기와 물막을 양손에서 날리고, 빠른 잔물방울을 더 멀리 뿌린다. 회전마다 양손의 분사 강도가 달라지고, 물이 갈라질 때마다 방향·굵기·속도·높이를 따로 정한다. 착지나 벽 충돌이 겹치면 물보라의 양을 조절해 다른 효과가 쓸 공간을 남긴다.
- 60fps에서 변경 전후로 제자리 회전을 8회씩 비교했다. 팔을 다 폈을 때 어깨에서 손끝까지의 평균 길이는 1.704에서 0.850으로 줄었다. 물보라 메시를 표본 측정한 평균 최대 반경은 7.38에서 11.01로, 평균 최고 높이는 1.82에서 3.32로 늘었다. 동시에 처리한 물방울 수의 최댓값은 평균 216개에서 509개로 늘었다.
- 복사 씬에서 가상 키보드와 마우스로 검사 106개를 통과했다. 24~480fps에 해당하는 13개 시간 간격에서 모두 5회전했고, 손끝 방출점은 10도 간격의 36개 방향에 모두 닿았다. 점프·대시·벽 충돌·착지 등 8가지 조합에서 회전 유무에 따른 위치 차이는 0.000001 미만이었고 방향 및 카메라 위치 차이는 없었다. 연속 입력 1,350프레임에서 최대 정점 수는 45,762개였고 종료 후 모두 사라졌다. 실물 입력 장치는 검사하지 않았다.
- C#과 게임 셰이더 5개에 오류가 없다. 원본 씬만 포함한 `Windows-JJudy-SpinBurst` 빌드는 오류 0건, 기존 Unity AI Inference 경고 210건이었다. 배포 파일 217개의 SHA-256이 일치했다. Direct3D 11과 12에서 씬 로드와 정상 종료를 확인했다. 3.5초 실행 후 종료할 때 보인 Curl 42 로그는 14초 재검사에서 재현되지 않았다. Direct3D 12에서는 기존 정보 큐 조회 실패 로그가 남았다.
- `JJudy-SpinBurst.mp4`는 1080p 60fps로 실제 속도 9초와 ⅙배속 7초를 담았다. 960프레임을 모두 디코딩했다. 임시 씬을 삭제하고 원본 씬과 선택한 오브젝트, 빌드 전 프로젝트 설정과 실행 창 설정을 복구했다.

## 2026-12-20 쭈디의 1번 회전과 동작 연계

- 상단 1, 숫자패드 1 또는 왼쪽 아래 회전 버튼을 한 번 누르면 1초 동안 10바퀴 돈다. 누르고 있어도 한 번만 돌며, 마지막 0.12초에 새로 누르면 한 번 더 이어진다. 0으로 물방울이 된 상태에서도 1로 돌아와 회전할 수 있다.
- [WaterSpin](../Assets/Game/Scripts/WaterSpin.cs)과 [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)가 회전과 복귀를 제어한다. 이동, 점프, 대시, 충돌과 카메라는 기존 방향과 시간을 유지한다. [WaterContact](../Assets/Game/Scripts/WaterContact.cs)가 원래 팔 관절을 가늘게 뻗고 [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)가 몸통을 완만하게 비틀어 얼굴과 함께 돌린다. 종료 후 약 0.46초간 기본 탄성에 맞춰 몸을 눌렀다가 늘리며 복귀한다.
- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)는 프레임 사이의 양손 위치도 계산해 휘어지는 물살, 갈라지는 물줄기와 물방울을 내보낸다. 떨어져 나온 물은 독립적으로 움직인다. 점프와 대시에서는 팔이 펼쳐진 뒤 기존 물방울을 줄여 전환 중에 몸이 작아지는 문제를 고쳤다.
- 복사 씬에서 가상 키보드와 마우스 검사 106개를 통과했다. 144fps에서 종료가 한 프레임 늦던 문제와 빠른 1·0·1 입력 누락을 수정했다. 24~480fps의 고정 시간 간격 13가지에서 1초에 10회전했고 손끝 방출점이 10도 간격의 36개 구간을 모두 채웠다. 점프·대시 순서 변경, 동시 입력, 벽 충돌, 착지와 재점프 등 8개 시나리오에서 회전 유무에 따른 위치·방향·카메라 차이는 0이었다. 연속 입력 1,350프레임에서 물보라 메시의 최대 정점 수는 46,348개였다. 실물 키보드와 마우스는 검사하지 않았다.
- C# 컴파일과 게임 셰이더 5개에 오류가 없다. 원본 씬만 포함한 `Windows-JJudy-Spin` 빌드에서 오류 0건, 기존 Unity AI Inference 경고 210건이었다. 배포 파일 217개의 SHA-256을 대조했다. Direct3D 11·12에서 씬 로드와 정상 종료를 확인했다. 12에서는 기존 정보 큐 조회 실패 로그가 있었다. `JJudy-Spin.mp4`는 1080p 60fps로 실제 속도 9초, ¼배속 7초를 담았고 960프레임을 디코딩했다. 검증 씬을 삭제하고 원본 씬, 빌드 전 설정과 실행 창 설정을 복원했다. 씬 전환 때 별도로 저장된 전역 볼륨의 블룸 임계값 0.65를 유지했다.

## 2026-12-20 오른쪽 위 시점 초기화 아이콘 제거

- [조작 안내](../Assets/Game/Shaders/KeyHints.hlsl)에서 원형 아이콘을, [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)에서 해당 위치의 마우스 판정을 제거했다. 시점 초기화는 R키로 할 수 있다. H는 왼쪽 아래 이동 키 패널만 숨기며 F3은 FPS 표시를 전환한다.
- 복사 씬에서 가상 키보드와 마우스 검사 25개를 통과했다. 회전 후 예전 버튼 위치를 클릭해도 시점이 유지됐고 R을 누르면 초기화됐다. 같은 프레임에서 패널을 켜고 끈 1920×1080 화면을 비교하니 오른쪽 위 200×200 영역에서 바뀐 픽셀은 0개였다. 실물 입력 장치는 검사하지 않았다.
- C#과 안내 셰이더에 오류가 없었다. `Windows-JJudy-CleanHUD` 빌드는 오류 0건, 기존 Unity AI Inference 경고 210건이었다. 배포 파일 217개를 대조하고 Direct3D 11과 12에서 씬 로드 및 정상 종료를 확인했다. 12에서는 기존 정보 큐 조회 실패가 기록됐다. 원본 씬과 빌드 전 설정을 복구했다.

## 2026-12-20 왼쪽 아래 이동 키 표시

- [조작 안내](../Assets/Game/Shaders/KeyHints.hlsl)를 FPS 표시와 같은 왼쪽 여백, 글자 배율의 반투명 패널로 바꿨다. 위에 W, 아래에 A·S·D를 표시한다. 오른쪽에는 클릭할 수 있는 Space 점프와 Shift 대시가 있다. 이동 키는 실제 입력을 개별 표시하며, Space와 Shift는 키를 누르거나 해당 동작이 진행 중일 때 밝아진다.
- [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)가 [안내 셰이더](../Assets/Game/Shaders/Hints.shader)에 입력 상태와 클릭 영역을 전달한다. 기존 중앙 버튼과 0번 물방울의 그림·클릭 영역을 제거했다. 키보드 상단 0과 숫자패드 0의 변신은 유지했다. H는 조작 안내와 카메라 초기화 버튼을, F3은 FPS 표시를 독립적으로 켜고 끈다. R은 시점을 초기화한다.
- 복사 씬에서 가상 키보드와 마우스로 24개 검사를 통과했다. 대각선과 반대 방향 동시 입력, 양쪽 Shift, 점프 중 대시, 버튼 클릭, 숨긴 상태와 제거한 위치의 클릭 무시, 변신, 시점 초기화, H와 F3을 확인했다. 800×450부터 2560×1440까지 다섯 해상도에서 렌더링했고 1522×934 게임 뷰에서 FPS와 함께 캡처했다. 실물 키보드와 마우스는 검사하지 않았다.
- 처음에 보인 셰이더 줄바꿈과 초기화 경고를 수정했다. 최종 C# 컴파일과 조작 안내 셰이더에 오류가 없다. 작업 중 별도로 변경된 블룸 설정은 보존했다. 원본 씬만 포함한 `Windows-JJudy-MovementHUD` 빌드는 오류 0건, 기존 Unity AI Inference 패키지 경고 210건이었다. 배포 파일 217개의 SHA-256을 대조하고 Direct3D 11과 12에서 씬 로드와 정상 종료를 확인했다. 12에서는 기존 정보 큐 조회 실패가 기록됐다. 검사용 씬을 삭제하고 원본 씬과 빌드 전 설정을 복구했다.

## 2026-12-20 밝은 물과 확장한 Tide Court

- [전역 볼륨](../Assets/Game/Settings/SampleSceneProfile.asset)의 기존 블룸 임계값을 1에서 0.76으로 낮추고 강도를 0.25에서 0.32로, 산란을 0.5에서 0.54로 조정했다. 같은 시점의 1080p 정지 화면에서 블룸을 끄고 켰을 때 색 채널의 평균 차이는 255단계 중 0.64였고, 최댓값으로 포화된 픽셀은 없었다.
- [물 재질](../Assets/Game/Materials/SuspendedWater.mat)과 [셰이더](../Assets/Game/Shaders/SuspendedWater.shader)의 투명도 계수를 0.98, 거품 강도를 0.78로 맞췄다. 열린 에디터에서 셰이더 기본값만 고쳤을 때 이전 값이 남아 재질에도 저장했다. [물의 흡수와 산란](../Assets/Game/Shaders/SkyLighting.hlsl)을 줄이고, 몸에서 떨어지는 물방울, 대시 물줄기, 착지 물막과 [표면 물자국](../Assets/Game/Shaders/CourseContact.hlsl)을 통해 바닥 무늬가 더 잘 보이게 했다. 얼굴과 가려진 부분의 윤곽선 처리는 유지했다.
- [바닥 재질](../Assets/Game/Materials/PrototypeFloor.mat)을 밝은 하늘색으로 바꾸고 [바닥 셰이더](../Assets/Game/Shaders/PrototypeFloor.shader)의 높이별 밝기를 새 정상까지 분배했다. 격자 간격과 출발 위치, 속도 3.6, 점프 1.65, 대시 5.2는 유지했다.
- [맵 생성 코드](../Tools/Level/BuildTideCourt.cs)로 [씬](../Assets/Game/Scenes/InGameScene.unity)과 [지형](../Assets/Game/Models/TideCourt.asset)을 다시 저장했다. 외벽 안쪽은 로컬 X −64.4~64.4, Z −60.4~84.4로 가로·세로가 64.4×72.4에서 128.8×144.8로 늘어났다. 바닥은 −2.4, 새 정상은 +12로 플레이 높이 차는 7.2에서 14.4가 됐다. 맵의 45도 회전을 고려해 아래층 바닥을 256×256으로 넓혔다. 10개 구역에 지형 109개가 있으며 각자 표시용 메시와 충돌 메시를 갖는다.

### 새 경로

- 기본 카메라에서 **W**로 기존 정상 너머의 다리를 건너면 갈림길이 나온다. 좌우 곡선 오르막은 걸어서 새 정상까지 이어진다. 중앙의 다섯 발판을 거쳐 정상까지 오르는 지름길에는 점프 여섯 번이 필요하다.
- 동서 회랑이 양쪽 아치와 외곽을 잇는다. 동쪽 전망대에서는 돌기둥 두 개를 점프와 공중 대시로 건널 수 있다. 북쪽 양 끝의 나선형 오르막은 아래층에서 외곽으로 돌아가는 길이다. **S** 방향의 부채꼴 계단 너머에는 남쪽 광장, 이중 곡선 길과 다리 아래 통로가 있다.

### 검증 결과

- Unity 6000.7.0f1 복사 씬의 0.2유닛 간격 지형 검사에서 보행 표본 479,392개 중 473,856개가 출발점에서 걸어서 연결됐다. 분리된 곳은 점프 발판 11개였다. 겹친 상층과 높이가 부족한 아치 통로는 0건이었다. 물결 높이와 물리 충돌을 비교한 115,482곳 중 경계의 6곳은 수평으로 0.001유닛 이내에서 일치했고 나머지의 최대 오차는 0.00001유닛이었다.
- 처음에는 북쪽 두 오르막이 첫 계단과 맞닿아 이동이 막혔다. 각각 1.6유닛의 평지를 넣었다. 둔덕 검사 종점도 인접 계단에 걸치지 않게 조정했다. 최종 60Hz 이동 검사에서 54개 경로가 모두 통과했다. 실제 이동 코드 59,730회로 지형 109개와 바닥을 밟았고 일반 보행에서 접지를 놓친 프레임은 0개였다. 가상 키보드로 점프·착지·대시·변신을 확인했다. 실물 키보드와 모바일 기기는 검사하지 않았다.
- 원본 씬과 메시를 재생성해 파일 해시가 같음을 확인했다. C#과 게임 셰이더 5개에 오류가 없었다. Windows x64 배포본 `Windows-JJudy-ClearTide`는 빌드 오류 0건, 기존 Unity AI Inference 셰이더 경고 210건이었다. 배포 파일 217개의 SHA-256을 대조했다. Direct3D 11과 12 모두 씬을 불러온 뒤 종료 코드 0으로 닫혔다. Direct3D 12에서는 기존 정보 큐 조회 실패가 기록됐다. 빌드로 바뀐 설정 7개와 게임 창 설정을 복구했고 원본 씬을 편집 모드로 열어 뒀다.
- `JJudy-ClearTide.png`는 착지 물보라, `JJudy-ClearTide-Map.png`는 전경이다. `JJudy-ClearTide.mp4`는 1080p 60fps, 16.93초의 편집된 플레이 영상이다. 정상 장면은 위치를 옮겨 촬영했고 마지막 전경은 검사용 카메라를 사용했다. 원본 녹화 파일의 색 공간 정보가 비어 있어 BT.709를 지정한 뒤 1,016프레임 모두 디코딩했다.
- 수동으로 편집한 소스와 문서의 공백 검사를 통과했다. `git diff --check`가 지적한 씬과 메시의 줄 끝 공백은 Unity가 저장한 빈 YAML 필드에 한정됐다.

## 2026-12-20 가려진 쭈디의 윤곽선

- 바닥과 장애물 셰이더에서 쭈디 주변을 비우던 `RevealPlayer`를 제거했다. 벽과 다리의 격자, 바닥 그림자, 충돌 후 물자국은 유지한다. [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)가 게임 카메라에 [WaterOutline](../Assets/Game/Scripts/WaterOutline.cs)을 등록한다.
- [SuspendedWater](../Assets/Game/Shaders/SuspendedWater.shader)의 `PlayerMask`는 본체와 얼굴, 변신하는 물 표면에 원래 정점 변형을 적용한다. 화면의 각 픽셀에 배경 0, 가려진 몸 0.5, 보이는 몸 1 중 최댓값을 기록한다. `PlayerOutline`은 몸 전체의 경계를 구하고 가려진 픽셀에만 청록색 선과 어두운 안쪽 테두리를 그린다. 별도로 튀는 물보라와 바닥 물결은 제외한다.
- 첫 시험에서 일반 물체 뒤에는 선이 보였지만 서쪽 아치 밑에서는 보이지 않았다. 지형 셰이더가 초기 깊이 계산에서 빠지므로 불투명 물체를 모두 그린 시점의 깊이 버퍼를 읽도록 수정했다. 발이 지면에 살짝 잠길 때는 카메라 방향으로 0.08유닛까지 허용한다. 깊이를 기록하지 않는 반투명 물체는 가림 판정에서 제외된다.

### 검증 결과

- Unity 6000.7.0f1 에디터와 Windows x64 Direct3D 11·12에서 복사 씬을 1920×1080으로 렌더링했다. 환경별로 같은 프레임에서 윤곽선을 켜고 끈 35쌍을 비교했다. 가림이 없는 17쌍은 모든 픽셀이 같았고 부분·전체 가림 18쌍에서는 윤곽선이 나타났다. 원근·직교 카메라, 회전과 줌, 물방울 변신, 점프·착지·대시, 서쪽 아치 통과를 포함했다.
- Windows 검사용 큐브의 기본 재질이 분홍색으로 표시된 경우가 있어 에디터에서 `BlockGrid`, `JumpGrid`, `PrototypeFloor`를 지정해 본체와 물방울의 부분·전체 가림 12건을 다시 확인했다. 실제 아치 아래에서도 변신, 점프, 대시를 확인했다. 검사용 큐브와 스크립트는 배포본에 없다. 모바일 기기와 실물 키 입력은 검사하지 않았다.
- 원본 씬만 포함한 `Windows-JJudy-Outline`의 빌드 오류는 0건이고 경고 210건은 모두 기존 Unity AI Inference 패키지에서 나왔다. C#과 게임 셰이더 5개에서 오류가 없었고 배포 파일 217개의 SHA-256을 대조했다. 처음에는 숨긴 게임 창이 자동으로 닫히지 않아 실행 검사를 다시 했다. 두 그래픽 모드 모두 씬을 불러온 뒤 창 닫기 요청으로 정상 종료했다. Direct3D 12에서 기존 정보 큐 조회 실패가 기록됐다. 빌드가 바꾼 설정 파일 7개와 게임 창 설정을 복원했다.
- `JJudy-Outline-Partial.png`와 `JJudy-Outline.png`는 각각 서쪽 다리에 쭈디가 일부 가려진 모습과 전부 가려진 모습이다.

## 2026-12-20 쭈디 지형 플레이 테스트 맵

[InGameScene](../Assets/Game/Scenes/InGameScene.unity)에서 `Splash Course`의 임시 장애물 28개를 제거하고 `Tide Court` 아래 6개 구역을 배치했다. 쭈디의 출발점과 초기 카메라, 이동 속도 3.6, 점프 높이 1.65, 대시 거리 5.2는 유지했다. 출발 광장을 0으로 놓고 아래층 바닥을 −2.4, 다리를 +2.4, 정상을 +4.8로 정했다.

### 기본 시점에서 가볼 길

- **W**로 12단 계단과 중간참을 지나면 두 아치 사이에 도착한다. 직진하면 경사로를 거쳐 정상에 오른다. 오른쪽 전망대까지 3.6유닛 간격이 있어 달리다가 Space로 점프하고 공중에서 Shift로 건널 수 있다. 사이로 떨어지면 다리 밑으로 돌아올 수 있다.
- **A** 쪽은 완만한 오르막이다. 위쪽으로 꺾으면 폭 3.2의 좁은 다리와 두 번째 계단이 있고, 아래쪽으로 꺾으면 굽은 내리막과 복귀 계단이 이어진다. **D** 쪽은 아래층을 지나 오른쪽 아치로 돌아오는 경사로다.
- **S** 쪽의 짧고 가파른 내리막을 내려가면 부채꼴 계단과 외곽 순환로가 나온다. 왼쪽에 두 개의 둔덕, 오른쪽에 높이가 다른 연속 점프 발판이 있다. 외곽 길은 세 군데에서 아래층과 이어진다.
- **W+D** 방향의 두 곡선 발판은 한 번씩 점프해 오른 뒤 점프와 공중 대시로 다리까지 올라가는 경로다. 마우스 오른쪽 드래그로 카메라를 돌린 뒤 **R**로 기본 시점을 복원할 수 있다.

### 편집과 동작

- 32개 지형이 원래 바닥의 [PrototypeFloor](../Assets/Game/Materials/PrototypeFloor.mat)와 `g1630.png`를 공유한다. [바닥 셰이더](../Assets/Game/Shaders/PrototypeFloor.shader)는 윗면의 격자를 월드 좌표에 맞추고 옆면에서는 벽을 따라 잰 거리를 쓴다. 높이와 표면 방향, 모서리의 작은 빗면으로 단차를 구분한다.
- [TideCourt.asset](../Assets/Game/Models/TideCourt.asset)에 표시용 메시 32개와 충돌 메시 32개를 저장했다. 실제 디딤판과 아치 천장까지 충돌에 포함하고 가장자리 장식은 제외했다. 각 구역의 물체는 씬에서 개별 편집할 수 있다. [생성 코드](../Tools/Level/BuildTideCourt.cs)를 고친 뒤에는 저장된 원본 씬을 편집 모드로 열고 프로젝트 루트의 PowerShell에서 `unity command --project-path "$($PWD.Path)" --caller plugin --skill unity-pipeline script run --file Tools/Level/BuildTideCourt.cs`로 재생성한다. 생성 대상의 위치와 메시, 재질은 코드 값으로 돌아간다. 동일한 이름의 오브젝트와 메시 참조, 별도로 추가한 자식은 유지한다. Unity가 주 메시를 파일 이름으로 바꾸는 점을 반영해 중복을 제거했다. 연속 재생성 시 씬과 메시 파일의 해시가 같았다.
- [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)는 빠른 이동을 한 단 이내로 나눠 처리한다. 내리막에서는 발밑의 둥근 캡을 아래로 검사하고, 모서리에서는 조금 안쪽 디딤판의 실제 경사도 확인한다. [카메라](../Assets/Game/Scripts/WaterMorph.cs)는 지면 높이와 낙하를 따라가고 점프는 화면 안에서 위로 솟는다.
- [WaterTerrain](../Assets/Game/Scripts/WaterTerrain.cs)이 재생을 시작할 때 읽기 가능한 고정 MeshCollider를 0.1유닛 간격으로 투영한다. 같은 수평 위치에서 아래층과 다리 위의 [물결](../Assets/Game/Scripts/WaterContact.cs)을 구분한다. [착지 물막](../Assets/Game/Scripts/LiquidSurface.cs)과 [물보라](../Assets/Game/Scripts/WaterSplash.cs)는 계단과 비탈을 따라가며 낭떠러지에서 흘러내린다. 현재 높이 데이터는 아래층과 그 위 한 겹을 지원한다. 실행 도중 옮기는 지형과 세 층 이상 겹치는 통로는 지원 범위에 없다.

### 검증 결과

- 초기 검사에서 낮은 프레임 속도의 계단 대시가 막히고 하강할 때 단마다 착지가 반복됐다. 중앙선 수정 후에도 남쪽 계단 옆에 걸쳐 내려가면 착지가 열 번 더 발생해 캡 검사와 모서리 보정을 추가했다. Burst에서 구조체의 bool 필드 관련 오류가 발생해 층 구분을 byte로 바꿨다. 첫 빌드의 삼각형 충돌 사전 계산 경고는 충돌 메시 32개에 사전 계산을 켜서 해소했다.
- Unity 6000.7.0f1의 복사 씬에서 15·30·60·120fps로 중앙 계단을 양방향으로 걷고 대시했다. 별도로 모서리, 사선, 굴곡 구간을 포함한 92개 이동 시험 11,634프레임에서 접지 누락과 의도치 않은 착지는 모두 0회였다. 7.2유닛 낙하는 속도별로 각 한 번 착지했고, 벽을 향해 대시를 유지할 때 충돌은 각 한 번이었다.
- 145,524곳의 통행 가능 범위를 조사했다. 외벽과 바깥 바닥을 제외하면 보행로는 하나로 연결되며 점프로 올라가는 발판 네 개가 따로 있다. 물결 높이를 물리 충돌과 대조한 207,936곳에서 0.005유닛을 넘는 오차가 없었다. 아치 밑 4,337곳의 아래층 통로도 모두 열려 있었다.
- 에디터와 Windows x64의 Direct3D 11·12에서 가상 키보드로 26개 구간을 각각 10,418프레임씩 플레이했다. 지형 32개를 모두 밟았고 점프 15회, 대시 18회, 착지 16회, 벽 충돌 3회의 시점과 접지 상태가 일치했다. 두 실행본 모두 둔덕과 평지가 만나는 한 프레임에서 에디터와 접촉 물체가 달랐다. 기록한 높이 차이는 최대 0.0005유닛이었다. 첫 일괄 실행에서 검은 화면이 저장돼 카메라를 직접 렌더링하는 방식으로 다시 검사하고 모드별로 303장을 캡처했다. 실물 키보드와 마우스 조작은 검사하지 않았다.
- 검증용 에셋을 삭제하고 원본 씬 하나만 빌드했다. C# 컴파일과 게임 셰이더 5개에 오류가 없었고 빌드 오류 0건, 기존 Unity AI Inference 패키지의 셰이더 경고 210건이었다. `Windows-JJudy-TideCourt` 배포 파일 217개를 SHA-256으로 대조했다. 배포본은 두 그래픽 모드에서 모두 씬 로드 후 정상 종료됐다. Direct3D 12에서 기존 정보 큐 조회 실패가 한 번 기록됐다. 빌드가 바꾼 설정 파일 7개와 게임 창 위치를 복구했다.
- `JJudy-TideCourt.png`는 맵 전경이다. `JJudy-TideCourt.mp4`는 1080p 60fps로 녹화한 37.98초 분량의 실제 플레이 모음이다. 시작 전경은 검증용 카메라 연출이다. 2,279프레임을 모두 디코딩했다.
- `git diff --check`가 씬의 빈 필드 7곳에서 줄 끝 공백을 보고했다. Unity 파일 ID로 대조한 결과 해당 필드를 포함한 기존 오브젝트 네 개의 직렬화 내용이 이전 커밋과 일치해 그대로 두었다. 스크립트, 셰이더, 문서의 공백 검사는 통과했다.

## 2026-12-20 쭈디의 거품·물보라와 물결 처리 비용

- HK RealTime VFX의 [Water Slash 채널 구성](https://www.youtube.com/watch?v=sWmOa9It3bs&t=28s)과 [물결·거품·집광 표현](https://www.youtube.com/watch?v=sWmOa9It3bs&t=43s)을 참고했다. 움직일 때마다 높이와 방향이 달라지는 쭈디의 물은 기존 시뮬레이션에서 계속 계산한다. 영상의 소스나 고정된 물보라 애니메이션은 사용하지 않았다.
- [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)는 한 장의 [512×512 반복 텍스처](../Assets/Game/Textures/WaterDetail.png)에서 수면 기울기(RG), 굴절된 빛의 집중도(B), 거품 분포(A)를 읽는다. [SuspendedWater](../Assets/Game/Materials/SuspendedWater.mat)의 `Breaking foam`과 `Caustic light`로 각각의 강도를 0~2에서 조절한다. 기본값은 둘 다 1이다. 값을 조절한 뒤 재생을 다시 시작하면 분리된 물의 복제 재질에도 반영된다. [재생성 도구](../Tools/Water/bake_detail.py)로 같은 PNG가 생성되는 것을 SHA-256으로 확인했다. 게임 실행에 Python은 필요 없다.
- 착지 물막의 둘레와 대시 꼬리, 벽에 부딪힌 물의 가장자리, 변신 중 접히는 마루에 거품이 모였다가 흩어진다. [물보라](../Assets/Game/Scripts/WaterSplash.cs)는 큰 방울의 굵기에 맞춰 배경을 굴절시킨다. 분리 당시 반지름이 0.065 이하인 작은 방울 중 목이 붙은 방울을 제외하고 [삼각형 두 개에 타원체를 투영](../Assets/Game/Scripts/FineSpray.cs)한다. 작은 방울의 깊이는 기울어진 면으로 근사한다. 빠른 방울 주변에 생기는 잔방울은 최대 두 개로 0.25초 안에 사라진다. 후속 충돌이나 난수 순서에 영향을 주지 않는다. 작은 물보라가 보일 때 렌더러 하나를 추가로 쓴다.
- [바닥 물결](../Assets/Game/Scripts/WaterContact.cs)은 90Hz 계산과 보이는 부분의 메시 생성을, [변신 물결](../Assets/Game/Scripts/WaterWaves.cs)은 표면 변형을 Burst에서 동기 실행한다. 매 프레임 같은 시점의 물결에서 방울이 분리된다. 벽의 굴곡은 각도별로 한 번 계산하고 물보라 인덱스는 16비트 버퍼를 재사용한다. 변신 도중 비활성화하면 표면 버퍼가 해제된다. 잠깐 껐다 켰을 때 물보라 재사용과 완전히 마른 뒤 두 번의 오브젝트 정리를 확인했다.

### 검증 결과

- Unity 6000.7.0f1의 InGameScene 복사본에서 15·30·60·120fps로 변경 전후 각 10,020프레임을 비교했다. 대시 162회, 점프 50회, 착지 60회, 벽 충돌 90회의 위치·시점과 원래 물방울·물막 수가 일치했다. 처음 120fps 검사에서 에디터가 포커스를 잃은 뒤 가상 키 입력이 누락돼 해당 회차를 제외했다. 임시 도구에서 게임의 동적 입력 단계로 직접 전달하고 실제 키 상태까지 확인해 다시 통과했다. 실물 키보드는 검사하지 않았다.
- 변신 50회(진행 중 전환 24회)에서 정점 14,231,912개를 비교했다. 최대 위치 차이는 0.0000032유닛이고 유효하지 않은 값은 없었다. 별도로 바닥을 220단계 계산한 시험에서 기존 방식과 높이 및 거품 값의 최대 차이는 0.00000051이었다. 작은 값이 표시 기준을 지나는 시점이 달라 Windows 검사 5,040프레임 중 179프레임에서 바닥 물결의 정점 수가 최대 82개 달랐다. 마지막에는 두 방식 모두 물보라와 물결이 사라졌다.
- Windows x64 비교 빌드에서 RTX 5070 Ti로 1920×1080 화면을 렌더 텍스처에 그렸다. 각 회차는 60Hz 가상 입력과 같은 난수 시드로 실행했다. 준비 960프레임과 종료 대기 240프레임을 제외한 3,840프레임에 대시 64회, 점프 20회, 착지 24회, 벽 충돌 36회가 포함됐다. 표는 물보라와 바닥 물결의 Update·LateUpdate 전후에 측정한 CPU 경과 시간이다. 전체 게임 FPS나 GPU 시간은 측정하지 않았다.

| 그래픽 모드 | 프레임당 평균 | 95백분위 |
| --- | --- | --- |
| Direct3D 11 | 2.897 → 1.295ms | 6.745 → 3.800ms |
| Direct3D 12 | 2.872 → 1.295ms | 6.745 → 3.809ms |

- 같은 구간의 물보라 삼각형 합계는 112,849,336개에서 78,049,222개로 30.8% 줄었다. 해당 구간에서 물보라와 바닥 물결 처리 중 메인 스레드의 관리 힙 할당은 0바이트였다. 대기 시 변경 전후 화면이 일치했고, 적용 후 두 그래픽 모드의 캡처 8쌍도 같았다. 착지와 대시에서는 물보라를 껐다 켜며 두 눈이 가려지지 않는 것을 확인했다.
- 첫 비교 빌드가 임시 측정 구조체의 필드 차이로 중단돼 측정 코드를 분리하고 다시 빌드했다. 최종 빌드는 검증 자산을 삭제하고 원본 씬 하나만 사용했다. C# 컴파일과 게임 셰이더 5개에 문제가 없었다. 빌드 오류는 0건, 경고 210건은 모두 기존 Unity AI Inference 패키지에서 발생했다. `Windows-JJudy-Water`의 배포 파일 217개를 SHA-256으로 대조하고 Direct3D 11·12에서 기동했다. 12에서 기존 정보 큐 조회 실패가 기록됐으나 장치 초기화와 씬 로드가 완료됐다. 빌드가 변경한 설정 7개를 복구하고 원본 씬과 Main Camera 선택, 재생 시작 씬 설정을 유지했다.
- `JJudy-Water-Comparison.mp4`는 1080p 60fps로 적용 후 실제 속도와 ¼속도 전후 비교를 담았다. 23.05초 분량의 1,383프레임을 모두 디코딩했다. 영상의 근접 카메라는 검증용 씬에서만 사용했다. `JJudy-Water-Comparison.png`는 같은 시점의 대시 비교다.

## 2026-12-20 쭈디 대시의 몸통과 물줄기

- [LiquidSurface](../Assets/Game/Scripts/LiquidSurface.cs)에서 대시 중에도 볼과 배가 둥글게 남도록 앞부분의 폭과 높이를 조정했다. [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)는 대시 때만 얼굴의 흰 반사를 줄여 주변 물빛이 어우러지게 한다. 눈의 크기와 눈빛은 유지했다.
- 대시를 시작할 때 등과 옆구리, 아래쪽을 따라 3~6곳에서 물을 당긴다. 가장 길게 당길 부위와 물의 양, 줄기 수는 직전 대시와 달라지며, 각 줄기의 굵기·길이·휘어짐·갈라짐·시차를 한 번씩 정한다. 처음에는 이웃한 두 줄기가 겹쳐 과하게 길어지는 경우가 있어 시작점 사이 간격에 따라 폭을 제한했다. [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)가 이륙 지점과의 높이 차이를 전달해 공중에서는 아래쪽 물줄기도 늘어진다.
- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)는 기존의 실처럼 끊어지는 물줄기와 작은 물방울을 유지한다. 대시 한 번에 분리할 굵은 줄기 6~19개와 작은 방울 11~37개의 분리 시점을 정하고, 실제로 늘어나는 표면에서 떨어져 나오게 했다. 줄기 끝에 맺히는 방울과 주변에 튀는 잔방울은 별도다. 한 프레임에 여러 개가 분리되면 각 시점의 위치와 경과 시간을 보간한다. 벽에 막히면 남은 분리는 중단하고 이미 떨어진 물은 원래 궤적을 따른다.
- 640개 대시 모양을 따로 검사했다. 가장 긴 줄기로 지정된 부위는 둘레 네 구역에 각각 159·159·166·156회 분포했다. 이전 대시와 줄기 수가 같은 경우는 없었고 같은 시점의 표면을 두 번 계산했을 때 정점 위치 차이는 0이었다. 15·30·60·120fps에서 각각 160회씩 분리 과정을 검사해 예정된 물줄기와 방울이 모두 나왔다.
- Unity 6000.7.0f1의 InGameScene 복사본에서 가상 키보드로 4개 프레임 속도별 32가지 상황을 검사했다. 총 14,400프레임에 대시 182회(공중 36회), 점프와 착지 각 44회, 벽 충돌 16회를 포함했다. 평지 단독 대시 거리는 모두 5.2였다. 쭈디의 방향을 돌려 분리된 물의 정점 11,920,180개를 비교했을 때 월드 위치의 최대 오차는 0이었다.
- 첫 얼굴 검사에서는 스킨이 그려지기 전에 표면을 읽고 진단 색상 판정 기준도 높게 잡아 일부 눈을 놓쳤다. 렌더링이 끝난 뒤 검사하고 기준을 실제 출력 색상에 맞췄다. 최종 대시 표본 중 정면 1,464프레임과 대각선 앞쪽 424프레임 모두 두 눈이 보였고, 뒤쪽 420프레임에서는 얼굴과 눈이 보이지 않았다. 지형이 시야를 가릴 수 있는 충돌·경계 검사는 이 표본에서 제외했다.
- C# 재컴파일에 성공했고 게임 셰이더 5개에 오류와 경고가 없었다. Windows x64 빌드 오류는 0건이고 경고 210건은 모두 Unity AI Inference 패키지에서 발생했다. `Windows-JJudy`의 파일 217개를 새 빌드와 SHA-256으로 대조했다. Direct3D 11과 12에서 기동했다. 12에서 기존 정보 큐 조회 실패 로그가 있었으나 장치 초기화와 씬 로드가 완료됐다. 실물 키보드 조작은 검사하지 않았다. `JJudy-WaterDash.mp4`는 일반 속도와 느린 화면을 담은 1080p 60fps 영상이며 18.4초 분량의 1,104프레임을 모두 디코딩했다. 빌드가 변경한 설정 7개를 복원하고 임시 검증 파일을 삭제했다. 원본 씬과 Main Camera 선택을 유지하고 재생 시작 씬 설정을 원래대로 돌렸다.

## 2026-12-20 이동과 물방울 점프 중 쭈디의 얼굴 유지

- [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)에서 몸이 전부 물방울로 바뀌어도 RollIceBody의 얼굴과 두 눈은 계속 그린다. [WaterContact](../Assets/Game/Scripts/WaterContact.cs)와 [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)가 애니메이션을 적용한 머리의 위치와 방향을 읽고 얼굴과 두 눈에 전달되던 늘림과 눌림을 제거한다. 가만히 있을 때의 눈 깜빡임을 남기고, 착지와 충돌 때 강제로 눈을 감던 처리는 뺐다. 0번으로 직접 선택한 물방울은 기존 모습 그대로다. 쭈디로 돌아올 때는 [변신 물결](../Assets/Game/Scripts/WaterWaves.cs)이 양 볼을 돌아가고 이동 가능한 첫 프레임부터 얼굴이 붙는다.
- [LiquidSurface](../Assets/Game/Scripts/LiquidSurface.cs)에서 쭈디가 보는 방향의 물방울 표면을 보간하고, 공중 대시 중에는 눈높이에서 앞쪽 단면을 찾는다. 방향을 바꾸면 얼굴도 몸과 함께 돌아간다. 옆에서는 원근과 몸의 가림이 적용되며 뒤쪽에서는 높은 시점에서도 얼굴이 보이지 않는다. 얼굴이 지형과 몸의 깊이 검사를 통과한 픽셀에만 스텐실 비트 하나를 기록하고 [물보라](../Assets/Game/Scripts/WaterSplash.cs)가 그 영역을 건너뛴다. 물방울과 물막의 궤적은 그대로다.
- 첫 셰이더 검사 때 정점 출력 초기화 오류를 고쳤다. 처음에는 점프와 대시 중 몸과 물방울이 겹치는 순간 눈이 가려졌고, 높은 후면 시점에서 얼굴이 일부 보였다. 두 표면이 동일한 머리 자세를 사용하게 하고 뒷면을 가렸다. 120fps로 검사하던 중 0번 물방울 상태에서 대시를 입력하면 쭈디의 얼굴이 한 프레임 늦게 나타나는 문제도 고쳤다. 에디터 포커스가 바뀌면서 누락된 입력 검사는 임시 씬의 가상 키보드 상태를 매 프레임 전달해 다시 실행했다.
- Unity 6000.7.0f1에서 InGameScene 복사본을 사용했다. 임시 진단 셰이더로 얼굴과 각 눈을 구분하여 15·30·60·120fps에서 각각 30가지 상황을 검사했다. 총 9,414프레임 중 이동·점프·착지·대시를 정면에서 본 5,357프레임과 대각선 앞쪽 249프레임 모두 두 눈이 보였다. 뒤쪽 1,409프레임에서 얼굴과 눈이 표시된 픽셀은 0개였다. 정면과 뒤쪽은 쭈디의 전방과 카메라 쪽 수평 단위 벡터의 내적이 각각 0.9 초과, −0.5 미만인 표본이다. 네 차례 비활성화와 재활성화, 두 차례 수동 변신과 복귀 후에 얼굴용·물보라용 머티리얼이 하나씩만 남았다.
- 0번에서 쭈디로 돌아올 때 얼굴 표시가 늦어진 45프레임을 발견해 수정했다. 별도로 60·120fps에서 0번 변신과 복귀 등 13가지 상황 2,786프레임을 확인했다. 정면 동작 911프레임에서 양쪽 눈이 확인됐고, 뒤쪽 385프레임과 0번 상태 293프레임에는 얼굴이 보이지 않았다. 15·30fps에서도 추가로 정면 동작 214프레임과 뒷모습 98프레임을 확인했다. 240fps에서 복귀 직후의 걷기·대시·방향 전환을 다시 검사한 결과 정면 397프레임 모두 두 눈이 보였고 뒷모습 237프레임 모두 얼굴이 가려졌다. 씬에 저장된 원근 카메라(시야각 25도, 초기 거리 40)로도 정면 이동·점프·대시와 반대 방향 이동을 확인했다.
- 최종 동작 검사는 15·30·60·120fps에서 각각 27가지 상황, 총 15,625프레임이다. 쭈디 상태의 15,522프레임 모두 얼굴에 머리 본의 위치와 방향이 전달됐다. 여기에는 몸의 스킨이 완전히 사라진 3,302프레임도 들어 있다. 점프 123회, 착지 128회, 대시 128회(공중 62회), 벽 충돌 57회를 실행했다. 캐릭터로 착지한 124회 모두 물방울이 수평 8방향으로 퍼졌다. 120fps에서 평지 점프 높이는 1.6499, 단독 대시 거리는 5.2였다. 분리된 물의 월드 정점 4,010,170회 비교에서 최대 위치 오차는 0이었다.
- C# 재컴파일에 성공했고 게임 셰이더 5개에서 오류나 경고가 없었다. Windows x64 빌드 오류 0건, Unity AI Inference 패키지 경고 210건이다. `Windows-JJudy`를 갱신하고 배포 파일 217개의 해시를 새 빌드와 대조했다. Direct3D 12 기동 때 기존 정보 큐 조회 실패 로그가 있었으나 그래픽 장치 초기화 후 실행됐다. Direct3D 11에서도 기동했다. 입력은 에디터에서 가상 키보드로 검사했고 실제 키보드로는 검사하지 않았다. `JJudy-WaterJump.mp4`를 다시 녹화해 1080p 60fps 16초 분량의 960프레임을 모두 디코딩했다. 빌드 과정에서 변경된 설정 7개를 복원하고 임시 씬을 삭제했다. 재생을 정지하고 InGameScene 파일과 Main Camera 선택, 원근 카메라와 FPS 표시 설정을 유지했다.

## 2026-12-20 착지 물막의 흰 줄무늬 제거

- [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)의 착지 물막에서 일정한 간격의 줄을 그리던 `veins`와 색·포말·반짝임에 더하던 값을 제거했다. 기존 비교 화면의 ‘물막 무늬 끔’과 같은 설정이다. 하늘과 햇빛의 반사, 잔물결, 바깥 파동의 포말, 튀는 물과 쭈디의 동작은 유지했다.
- Unity 6000.7.0f1에서 InGameScene 복사본으로 점프했다. 착지 약 0.079초, 0.146초, 0.221초, 0.321초의 각 프레임에서 수정한 셰이더로 그린 PNG와 이전 셰이더의 `veins`만 0으로 둔 PNG의 해시가 모두 일치했다. 마지막 시점에는 원래 셰이더와도 같았다. 검사용 씬을 지우고 재생 정지, InGameScene과 JJudy 선택, 카메라 크기 7을 복원했다.
- Windows x64 빌드 오류 0건, Unity AI Inference 패키지 경고 210건이다. 게임 셰이더 5개에는 메시지가 없었다. `Windows-JJudy`의 배포 파일 217개를 새 빌드와 대조하고 `JJudy-WaterJump.mp4`를 다시 녹화해 1080p 60fps 960프레임을 디코딩했다. Direct3D 12 기동 시 기존 정보 큐 조회 실패 로그가 있었고 그래픽 장치 초기화 후 실행됐다. 실제 키보드 입력은 검사하지 않았다. 빌드가 변경한 설정 7개를 원래 파일과 대조해 복원했다.

## 2026-12-20 쭈디의 물방울 점프와 착지 반동

- [WaterBounce](../Assets/Game/Scripts/WaterBounce.cs)가 이륙부터 착지까지 높이 변형과 변형 속도를 이어서 계산한다. 표면장력은 원형으로 돌아가는 힘, 점도는 진동 감쇠와 물보라 크기, 공기·증기막은 아랫면이 닿기 직전 생기는 압력으로 근사했다. 인스펙터의 `JJudy > Floating water > Water Morph > Bounce`에서 Surface Tension, Viscosity, Air Cushion을 조절한다. 기본값은 모두 1이다. 실제 증발이나 열전달은 계산하지 않는다.
- [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)는 캡슐 아랫면과 바닥 사이의 거리, 실제 이동 거리에서 얻은 충돌 속도와 접촉 후 남은 시간을 넘긴다. [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)와 [WaterContact](../Assets/Game/Scripts/WaterContact.cs)가 같은 변형값을 스킨과 물방울에 적용한다. [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)는 발끝부터 손과 머리끝까지 시차를 두고 몸으로 접고 착지 반동 때 다시 편다. 조작, 충돌체, 점프 궤적과 대시 거리를 유지했다.
- [LiquidSurface](../Assets/Game/Scripts/LiquidSurface.cs)는 정점에서 둥글게 모인 몸의 부피를 유지하며 낙하 때 위쪽을 길게 뽑는다. 바닥 가까이에서 가운데가 오목해지고 둘레부터 닿는다. 착지할 때 몸은 쭈디와 함께 움직이고, [물보라](../Assets/Game/Scripts/WaterSplash.cs)는 충돌 지점에서 사방으로 번진다. 물막 테두리가 말리면서 솟은 지점에서 방울이 떨어져 나온다. 발판을 넘어가는 물은 가장자리에서 아래로 흐른다.
- 첫 검사에서 스킨과 물방울이 겹칠 때 색이 순간적으로 밝아지고 연속 점프 시 바닥에서 뜨던 현상을 고쳤다. 공중에서 방향을 바꾸면 눌린 상태에서 새 방향으로 돌아선다. 0번 물방울에서 이륙할 때 바닥까지의 간격도 서서히 줄인다. 원형 발판 가장자리를 스칠 때 쿠션이 몸 전체를 누르던 문제는 접촉 범위를 반영해 수정했다.
- Unity 6000.7.0f1에서 InGameScene의 임시 복사본과 가상 키보드로 목표 15·30·60·120fps 각각 27가지 상황을 검사했다. 최종 15,625프레임에 점프 123회, 충돌 착지 128회, 대시 128회(공중 62회), 벽 충돌 57회가 포함됐다. 캐릭터 상태 착지 124회 모두 방울 속도가 수평 8방향에 분포했다. 나머지 4회는 착지 전 0번으로 변신한 경우다. 몸과 물방울이 함께 사라진 프레임은 없었다. 최대 물보라 정점 수는 63,128개였다. 눈 중심 12,254회와 쭈디 이동·회전 전후 분리된 물의 월드 정점 3,986,055회 비교에서 최대 오차는 0이었다. 대시와 전환 구간을 제외한 물방울 메시 3,264개의 부피 상대 오차는 최대 0.000023%였다.
- 120fps 평지 점프의 측정 높이는 1.6499, 단독 대시 거리는 5.2였다. 착지 약 0.071초에 세로 변형값이 −54%까지 내려갔다가 약 0.238초에 +37%까지 반동했다. 낮은 발판 위로 뛰어오를 때와 높은 원형 발판에서 내려올 때의 최대 압축은 각각 46%, 56%였다. 제어값을 바꾼 60fps 추가 검사 1,162프레임에서 점도 1.6의 첫 반동은 +14%였고 쿠션 0의 압력은 0이었다. 프레임 수는 고정 시간 간격으로 실행한 검증 표본이다.
- C# 재컴파일 성공, 게임 셰이더 5개 메시지 0건, 빌드 전 콘솔 오류·경고 0건이다. Windows x64 빌드는 오류 0건이며 경고 210건은 전부 Unity AI Inference 패키지에서 나왔다. 첫 기동 검사에서 실행 중인 로그를 읽지 못해 수집 방식을 바꿔 재실행했다. Direct3D 12에서 정보 큐 조회 실패 로그가 있었지만 장치 초기화 후 실행됐고 Direct3D 11도 기동했다. 두 실행에서 게임 예외는 없었다. 실물 키보드로 플레이하는 검사는 하지 않았다.
- 작업 폴더에 `Windows-JJudy/WhatWaterBecomes.exe`와 `JJudy-WaterJump.mp4`(1080p, 60fps, 16초)를 별도 저장했다. 빌드의 배포 파일 217개를 해시로 대조하고 영상 960프레임을 디코딩했다. 빌드로 자동 변경된 설정을 복원하고 임시 씬을 삭제했다. 열린 씬은 미저장 변경 없는 InGameScene 하나이며 JJudy 선택, 카메라 크기 7, 재생 정지 상태다.

## 2026-12-20 쭈디의 스퀴시 앤 스트레치와 물 색감 통일

- [동작](../Assets/Game/Scripts/WaterContact.cs)과 [물 형태](../Assets/Game/Scripts/LiquidSurface.cs)가 점프 타이밍을 공유한다. 이륙 준비, 상승, 정점, 낙하에 맞춰 세로로 눌렀다 늘리고 단면적을 반대로 조절한다. 착지하면 충격 속도에 비례해 납작해지고 크게 튀어 올랐다가 두 차례 약하게 출렁인다. 대시할 때는 진행 방향으로 길어지고 멈출 때는 앞쪽부터 눌린다. 머리끝·손·발은 서로 다른 시간차로 따라온다. 조작, 점프 궤적, 대시 거리와 충돌체는 기존 값을 유지했다.
- [변신](../Assets/Game/Scripts/WaterMorph.cs)에서 스킨과 물 메시를 겹쳐 넘긴다. 머리 본의 최종 자세로 눈 중심을 매 프레임 계산해 눈과 얼굴이 함께 늘어나고 깜빡이게 했다. [물보라](../Assets/Game/Scripts/WaterSplash.cs)는 대시 꼬리가 줄어들수록 어깨 가까이에서 순차적으로 분리된다. 이미 떨어진 물과 착지 물기둥은 월드 좌표에서 계속 움직인다.
- [공통 광학 계산](../Assets/Game/Shaders/SkyLighting.hlsl)에 0번 물방울의 흡수·산란 계수, 투과색과 하이라이트 색을 모았다. [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)는 몸, 변신, 점프, 대시, 좌우 물살, 물줄기, 방울과 벽 물막에 같은 기준을 쓴다. [장애물](../Assets/Game/Shaders/PrototypeObstacle.shader)의 젖은 자국에도 이 값을 쓴다. 표정은 명암으로 구분하며 배경과 입사각, 거품에 따른 차이는 유지한다.
- 같은 바닥과 조명에서 에디터 게임 뷰의 물 영역을 분리해 비교했다. 최종 표본의 평균 RGB는 0번 물방울 (98, 123, 142), 기본 몸 (107, 129, 144), 변신 중 대시 (110, 132, 148), 그때 흩어지는 물 (103, 126, 141)이었다. 0번 물방울, 기본 몸, 다른 변신 8종을 확인했다. 주황색 벽 앞에서는 기준 물방울과 몸에 같은 벽색이 투과됐다. 불투명한 색상으로 고정하거나 기준 물방울의 원래 색을 바꾸지 않았다.
- 첫 검사에서 늘어난 얼굴의 눈 깜빡임이 어긋나고, 물방울 상태나 착지 직후의 점프에서 몸이 공중에서 눌리며, 착지 직후 대시에서 둥근 몸이 따로 나타나는 문제가 있었다. 머리 본 기준과 이륙 접점, 착지·대시 인계를 고쳤다. 변신 도중 대시할 때 이전 거품이 새 표면을 하얗게 만드는 문제도 고치고 해당 동작을 다시 검사했다.
- Unity 6000.7.0f1의 InGameScene에서 목표 15~120fps로 12차례 가상 입력을 실행했다. 총 11,868프레임에 점프 60회, 착지 62회, 대시 117회(공중 60회), 벽 충돌 22회, 형태 전환 84회가 포함됐다. 몸과 착지 물기둥이 동시에 사라진 프레임은 0개였다. 스킨을 그리는 9,858프레임에서 머리 본과 눈 중심 셰이더 값의 위치 오차가 없었다. 단독 점프 높이 1.65와 단독 대시 거리 5.2를 확인했다.
- 착지·반대 방향 대시·벽 충돌 뒤 쭈디만 회전·이동시켜 월드 정점 위치를 537,624회 비교했고 최대 변위는 0이었다. 제자리 180도 회전 후 약 0.37초 동안 포말 표본 496개가 원래 위치에서 감쇠했다. 12차례 모두 마지막에 물살과 물보라 메시가 비었다. 좌클릭·드래그에 의한 이동 거리 0, 비활성 포함 AudioSource 0개를 확인했다.
- 열린 Unity 에디터에서만 실행·종료했다. C# 재컴파일 완료, 게임 셰이더 5개 메시지 0건, 현재 콘솔 오류·경고 0건이다. 기존 기록의 과거 오류와 경고는 지우지 않았다. 미저장 InGameScene, JJudy 선택과 카메라 크기 7을 유지했다. 물리 키보드 검사, 빌드, 영상 녹화, 새 파일 생성은 하지 않았다.

## 2026-12-20 쭈디의 실시간 수면과 독립적인 물보라

- [접지와 물살](../Assets/Game/Scripts/WaterContact.cs)은 쭈디가 실제로 지면을 따라간 거리만큼 좌우에 물을 밀어낸다. 월드 좌표에서 10cm 간격으로 수면 높이와 포말을 기록하고, 수심 27cm의 선형 천수파 방정식을 초당 90회 계산한다. 이륙·착지·충돌과 굵은 방울의 파문이 기존 물결에 겹치고 고정된 벽과 기둥에 반사된다. 발판별로 수면 높이를 구분한다. 정지·공중에서는 새 좌우 물살을 만들지 않으며 이전 물은 그 자리에 남아 옅어진다.
- [조작과 접촉 판정](../Assets/Game/Scripts/WaterPlayer.cs), [변신](../Assets/Game/Scripts/WaterMorph.cs), [착지](../Assets/Game/Scripts/LiquidSurface.cs), [물보라](../Assets/Game/Scripts/WaterSplash.cs)를 점검했다. 몸에서 떨어지는 시점에 위치·방향·초기 속도를 확정한다. 물방울과 물줄기는 개별 궤적을 갖고 그릴 때 메시를 공유한다. 착지 물기둥과 벽 물막은 발생한 자리에서 마무리되며 벽마다 최근 여섯 자국이 따로 마른다. 방향 전환, 대시 재입력, 변신, 캐릭터 비활성화로 이미 나온 물을 돌리거나 삭제하지 않는다.
- [수면 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)는 파면의 기울기로 바닥을 굴절시키고 포말과 반사광을 표현한다. [바닥](../Assets/Game/Shaders/PrototypeFloor.shader)의 별도 원형 파문은 제거했다. [장애물](../Assets/Game/Shaders/PrototypeObstacle.shader)의 젖은 자국은 충돌한 오브젝트에만 적용한다. 현재 코스의 고정된 볼록 장애물을 전제로 지면 경계를 처음 사용할 때 한 번 계산한다. 동적 지형이나 3차원 유체 전체의 해석은 포함하지 않는다.
- Unity 6000.7.0f1 에디터의 InGameScene에서 가상 입력으로 목표 15~120fps, 8개 시나리오, 총 5,593프레임을 검사했다. 점프 24회, 대시 72회(공중 29회), 변신 전환 38회, 벽 충돌 22회를 포함했다. 접지 이동 976프레임은 모두 물살이 생성됐고 공중 800프레임과 정지 3,785프레임에는 새 좌우 물살이 없었다. 착지 순간은 별도 충격으로 처리했다. 8개 검사 모두 끝에 수면과 비산 메시의 정점이 0개였다. 벽 연타 20회는 난수 시드가 모두 달랐고 비산 메시 최대 정점은 62,658개였다. 별도 마우스 좌클릭·드래그 검사에서 이동 거리 0, 비활성 오브젝트를 포함한 AudioSource 0개를 확인했다.
- 회전·역방향 대시 전후에 시간 진행을 멈추고 쭈디만 네 방향으로 회전·이동했다. 물살, 착지, 대시, 벽 충돌의 월드 정점 위치 비교 419,148건에서 최대 오차 0이었다. 실제 진행 중에도 궤적과 방향 등 생성 시 고정한 속성을 66,681회 대조해 변화가 없었고, 제자리 180도 회전 뒤 0.38초 동안 포말 496개 표본이 원래 좌표에서 감쇠했다.
- 검사에서 공중 재활성화 시 이륙 효과 중복, 공중에서 지면으로 직접 재배치 시 점프 지속, 원형 발판 끝에서 1프레임의 접점 누락을 찾아 수정하고 재검사했다. 코스 28개 장애물의 지면 경계를 충돌체 판정 53,145곳과 대조해 차이 0건을 확인했다. 겹친 파문의 골이 수심보다 깊을 때 굴절이 반대로 걸리지 않도록 보정하고 같은 위치에 충격 6개를 겹쳐 확인했다.
- Unity Pipeline을 통해 열린 에디터에서만 실행·종료했다. 검사 과정에서 도메인 재로드 중 연결 종료 2건과 게임 뷰 범위를 벗어난 픽셀 읽기 1건이 기록되어 재연결과 범위 보정 후 다시 확인했다. 임시 메모리 검사에 쓴 구형 식별자 API도 참조 비교로 교체했다. 작업 전부터 로그에 있던 과거 컴파일 오류와 ConvGeneric 경고를 보존했다. 최종 C# 컴파일 성공, 게임 셰이더 5개 메시지 0건, 현재 콘솔 오류·경고 0건이다. 기존 미저장 씬과 카메라 크기 7을 유지했다. 물리 키보드 검사, 빌드, 영상 녹화, 신규 파일 생성은 하지 않았다.

## 2026-12-19 쭈디의 좌우 물살과 벽 충격파

- [발밑 물막](../Assets/Game/Scripts/WaterContact.cs)과 [바닥](../Assets/Game/Shaders/PrototypeFloor.shader)의 정지 파문, 보행 자국을 제거했다. [플레이어](../Assets/Game/Scripts/WaterPlayer.cs)가 지면에서 실제로 이동할 때만 두 줄의 작은 물살과 포말이 진행 방향을 따라 벌어진다. 레일, 원형 발판, 맵 경계에서는 끝이 아래로 말린다. 물살은 정지·이륙 즉시 사라지며 점프와 착지 때 한 번 터지는 물보라는 유지했다.
- [벽 충돌](../Assets/Game/Scripts/WaterSplash.cs) 때 두 차례 충격파가 벽과 바닥을 따라 퍼진다. 수면이 갈라지는 위치와 속도를 따라 물줄기와 방울이 분리되며, 매번 방향과 굵기, 시점이 달라진다. [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)와 [장애물 셰이더](../Assets/Game/Shaders/PrototypeObstacle.shader)에서 파도 끝의 포말과 충돌면의 반사광을 조정했다.
- Unity 6000.7.0f1의 InGameScene에서 가상 입력으로 목표 30·60·120fps에 걸쳐 마지막 1,772프레임을 검사했다. 지면 이동 772프레임은 모두 좌우 물살이 쌍으로 나타났고, 정지 706프레임과 공중 294프레임에는 물살과 포말이 남지 않았다. 발판 낙하, 벽을 따라 미끄러지는 동작, 변신 중 대시, 마우스 클릭·드래그 시 이동 없음, 무음도 확인했다.
- 초기 연타 검사에서 방울 수가 한도에 도달해 효과가 겹치면 작은 방울부터 줄이도록 수정했다. 마지막 벽 대시 연타 20회에서 충돌 모양은 모두 달랐고, 동시 방울 최대 1,552개, 물보라 메시 최대 정점 61,760개로 제한 이내였다. 평면 벽과 둥근 기둥 모두 충돌면 기준 여덟 방향으로 방울이 튀었다.
- 최종 컴파일 성공, 게임 셰이더 5개 메시지 0건, 현재 콘솔 오류·경고 0건. 이전 로그의 수정된 오류와 ConvGeneric 경고는 그대로다. 에디터에서만 실행·종료했고 실물 키보드 테스트, 영상 녹화, 빌드, 신규 파일 생성은 하지 않았다. 작업 중 확인한 메인 카메라 크기 7과 씬의 미저장 상태는 유지했다.

## 2026-12-19 쭈디 발밑에서 퍼지는 물

- [발밑 물막](../Assets/Game/Scripts/WaterContact.cs)을 몸통 아래에서 바닥까지 이어지는 곡면으로 바꿨다. 가만히 있어도 방향·폭·세기가 다른 물결이 몸에서 시작해 가장자리로 이동한다. 걸을 때 바깥쪽 물은 발보다 늦게 따라오며, 방향을 바꾸면 흘러내리는 부분부터 휜다. [물보라](../Assets/Game/Scripts/WaterSplash.cs)는 물막 끝에서 분리된 낮은 물결과 방울을 원래 바닥 위치에서 계속 움직인다.
- [플레이어가 밟은 지형](../Assets/Game/Scripts/WaterPlayer.cs)의 경계를 따라 발판 밖의 물을 아래로 흘려보낸다. [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)는 몸통과 흐르는 물의 반사·굴절을 연결하고, 바닥에 얇게 퍼지는 물과 발판 아래로 떨어지는 물의 밝기를 구분한다. 초기 시안에서 물결이 겹칠 때 생긴 접힘과 발판 밖에 뜨던 물막을 수정했다.
- Unity 6000.7.0f1의 InGameScene에서 가상 입력으로 정지·보행·방향 전환·멈춤을 목표 30·60·120fps로 반복했다. 합계 1,730프레임에서 바깥으로 흐르던 물결이 역행하거나 분리된 물결의 시작점이 따라가는 현상은 없었다. 기본 시점, 좁은 발판, 둥근 발판, 발판 낙하, 점프 중 대시, 벽 충돌, 연속 변신과 착지도 확인했다.
- 최종 컴파일 성공, 게임 셰이더 5개 메시지 0건, 현재 콘솔 오류·경고 0건. 기존 로그에는 이전 작업의 수정된 오류와 ConvGeneric 경고가 남아 있다. 에디터에서만 실행·종료했고 녹화, 빌드, 신규 파일 생성, 실물 키보드 테스트는 하지 않았다.

## 2026-12-19 쭈디의 물결과 물보라

- [몸의 움직임](../Assets/Game/Scripts/WaterContact.cs)은 기존 리그의 머리 물결 5개, 양팔 각 3개, 양발 각 1개 관절에 서로 다른 지연과 복원력을 적용한다. [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)는 눈 주변의 잔물결을 줄이고 몸통·발끝의 출렁임과 내부의 기포를 표현한다. 점프나 대시 중 몸이 가려져도 자세를 계속 계산해 다시 나타나는 첫 프레임에 관절이 튀던 문제를 해결했다.
- [물 표면](../Assets/Game/Scripts/LiquidSurface.cs)과 [물보라](../Assets/Game/Scripts/WaterSplash.cs)는 동작마다 물결의 모양과 방울의 수·방향·굵기·분리 시점을 새로 정한다. 발과 손의 실제 높이로 방출 시점을 잡고 점프 정점의 물방울, 낙하 물줄기, 착지 물막, 대시와 벽 충돌을 이어 준다. 큰 방울은 발판 밖에서도 아래 바닥까지 낙하한다. [착지 힘](../Assets/Game/Scripts/WaterPlayer.cs)은 접촉 지점까지 내려간 거리로 계산한다.
- Unity 6000.7.0f1의 InGameScene에서 Input System 가상 입력으로 확인했다. 목표 30·60·120fps 합계 1,835프레임에서 점프 중 대시 시점을 바꿔 가며 점프·대시·착지를 각각 18회 확인했다. 같은 높이에서 착지 속도는 모두 초당 9.26유닛이었다. 제자리 점프 6회에서 물보라 구성이 달라졌고, 변신·점프·연속 대시를 섞은 검사에서 물보라 메시의 최대 정점은 41,448개였다. 방향 전환, 발판 낙하, 평면 벽과 둥근 기둥 충돌, 필드 클릭·드래그 시 이동 없음, 무음도 확인했다.
- 작업 중 잘못된 렌더러 활성 상태 검사와 셰이더 예약어 오류를 수정했다. 최종 스크립트 컴파일 성공, 게임 셰이더 5개 메시지 0건, 현재 콘솔 오류·경고 0건. 이전 ConvGeneric 경고는 로그 이력에 남아 있다. 플레이 종료 후 원본 씬과 카메라 선택을 확인했다. 기존 파일만 수정했고 별도 리깅·녹화·빌드·실물 키보드 테스트는 하지 않았다.

## 2026-12-19 쭈디 WASD 이동 복원

- [입력 처리](../Assets/Game/Scripts/WaterMorph.cs)에서 화면 기준 WASD 이동을 복원했다. 필드를 클릭하거나 드래그해도 이동하거나 형태가 바뀌지 않는다. 클릭한 목적지를 찾는 코드와 바닥·장애물의 목적지 파문을 제거했다. 우클릭 카메라 회전, 휠 줌, 화면 버튼, Space 점프, 0 전환, 효과음 없는 상태는 유지했다.
- [이동과 대시](../Assets/Game/Scripts/WaterPlayer.cs)는 대각선을 포함한 여덟 방향의 이동 속도를 맞추고 키를 놓으면 걷기를 멈춘다. Shift는 누른 순간의 WASD 방향으로 대시한다. 방향 입력이 없으면 바라보는 쪽으로 나간다. 한 번의 대시 중에는 방향을 유지하고, Shift를 계속 누르면 다음 대시를 시작할 때 방향을 다시 읽는다. 같은 벽이나 필드 경계를 향해 연속 대시하지 않는다.
- Unity 6000.7.0f1의 임시 씬에서 Input System으로 30·60·120Hz 각 40가지 상황, 총 16,920프레임을 검사했다. 정면을 입력에 맞춘 1초 이동은 여덟 방향 모두 3.600유닛, 클릭·드래그만 할 때는 0유닛이었다. 카메라 회전과 두 투영 방식, 반대 키 상쇄, 키를 놓은 직후 정지, 지상과 공중 대시, 물방울 전환, 벽 물보라와 경계에서 방향 전환, 화면 버튼을 확인했다. 무음 미리보기는 새 입력으로 녹화해 645프레임 전체를 디코딩했다.
- 컴파일 중 Walk 애니메이션 식별자와 메서드 이름 충돌을 수정하고, 셰이더 변경 시간 경고가 있던 두 파일을 다시 임포트했다. 최종 컴파일 성공, 게임 셰이더 5개 메시지 0건. Windows x64 빌드 오류 0건, 기존 AI Inference 셰이더 경고 210건. 독립 실행 파일의 백그라운드 실행에서 기존 Direct3D 12 정보 큐 조회 메시지 뒤 입력과 물리 초기화를 확인했다. 실제 키보드로 독립 빌드를 직접 플레이하거나 다른 플랫폼용 빌드를 하지는 않았다. 임시 에셋을 삭제하고 원본 씬·선택·Play 시작 씬과 빌드 전 설정을 복원했다.

## 2026-12-19 게임 효과음 제거

- 점프·대시·벽 충돌·착지·형태 전환과 평소의 물소리를 합성하던 `LakeAudio.cs`를 제거했다. 별도 배경음악이 없어 현재 게임은 무음이다. [쭈디 조작](../Assets/Game/Scripts/WaterMorph.cs)에서 M키와 음소거 설정 연동을 제거하고 [화면 표시](../Assets/Game/Shaders/KeyHints.hlsl) 오른쪽 위에 카메라 초기화 버튼만 남겼다. 카메라의 AudioListener와 공용 PCGameKit 설정 기능은 유지했다.
- Unity 6000.7.0f1에서 임시 씬으로 60Hz 입력 5종, 총 1,129프레임을 검사했다. 이동·점프·지상과 공중 대시·벽 충돌·변신·화면 버튼 조작 중 AudioSource가 감지된 프레임은 0개였다. 벽 충돌 2회와 물막·물방울을 확인했다. 초기화 버튼을 누른 뒤 시점이 원래 각도로 돌아왔고 캐릭터는 움직이지 않았다. 미리보기는 다시 녹화해 10.75초 영상 645프레임 전체를 디코딩하고 오디오 트랙이 없음을 확인했다.
- 컴파일과 게임 셰이더 5개 검사에서 오류가 없었다. [저장된 인게임 씬](../Assets/Game/Scenes/InGameScene.unity)으로 Windows x64 빌드 성공, 오류 0건. 기존 AI Inference 패키지 셰이더 경고 210건이 발생했다. 빌드 보고서에 AudioClip과 AudioSource가 없고 게임 어셈블리에 음원 합성 코드와 검사 코드가 없음을 확인했다. 임시 에셋을 지우고 빌드가 변경한 설정과 에디터 선택을 복원했다. 사용자가 편집 중이던 카메라의 직교 투영은 미저장 상태로 유지했다.
- Windows 플레이어를 백그라운드에서 두 번 실행해 Direct3D 12와 11의 기동을 확인했다. 기존 Direct3D 12 정보 큐 인터페이스 조회 실패 메시지 뒤에도 장치, 입력, 물리 초기화는 완료됐다. Direct3D 11 기동 로그에는 같은 메시지가 없었다. 독립 빌드의 수동 플레이와 스피커 청취, 다른 플랫폼 빌드는 하지 않았다.

## 2026-12-19 쭈디 클릭 이동과 공중 대시, 벽에 퍼지는 물

- [조작](../Assets/Game/Scripts/WaterMorph.cs)과 [화면 버튼](../Assets/Game/Shaders/KeyHints.hlsl)을 바꿨다. 좌클릭은 한 지점까지 이동하고 누른 채 움직이면 커서를 따라간다. 우클릭 드래그는 카메라 회전, 짧은 우클릭은 기존 각도 이동이다. Space는 점프, 양쪽 Shift는 누르는 즉시 대시하고 유지하면 약 0.105초의 회복 간격을 두고 반복한다. 0은 물방울 전환이다. WASD와 숫자 1은 더 이상 쭈디를 움직이지 않는다. 화면 버튼을 눌러도 캐릭터의 이동 목적지는 바뀌지 않는다.
- [이동](../Assets/Game/Scripts/WaterPlayer.cs)은 클릭한 면을 광선으로 찾고 `CourseWater.hlsl`로 목적지 파문을 표시했다. 대시는 목표 방향 또는 마지막으로 바라본 방향을 고정한다. 0.26초 동안 최대 두 칸(5.2유닛)을 이동하고 가까운 목표나 장애물에서 멈춘다. 상승·낙하 속도는 유지하고 변신과 착지 복원 중에도 바로 출발한다. 대시 중 새 입력은 하나까지 이어받는다. 벽 앞에서 Shift를 계속 누르면 재충돌을 막고, 방향을 바꾸거나 허들을 뛰어넘으면 풀린다.
- [몸의 변형](../Assets/Game/Shaders/SuspendedWater.shader)은 시선과 보폭, 뒤늦게 쏠리는 머리와 팔, 도약과 벽 충돌의 압축을 함께 반영한다. [점프 표면](../Assets/Game/Scripts/LiquidSurface.cs)이 이동하는 물줄기에 이어진다. [물보라](../Assets/Game/Scripts/WaterSplash.cs)는 접점의 법선, 진입 속도와 양옆의 곡률로 벽을 따라 퍼지는 물막과 물방울을 만든다. [장애물](../Assets/Game/Shaders/PrototypeObstacle.shader)에 물이 흘러내린 흔적을 남긴다. 당시 `LakeAudio.cs`의 효과음은 기존 음소거 설정을 따랐다.
- Windows의 Unity 6000.7.0f1, CLI·Pipeline 1.0.1, Input System 6.7.0, URP 17.7.0에서 확인했다. 임시 인게임 씬 사본에 입력을 재현해 30·60·120Hz 각 39가지 상황을 확인했다. 총 16,497프레임에서 외형 누락 0건, 열린 공간 대시 5.2유닛, 점프 높이 1.649~1.650유닛, 두 번 이어 누르면 10.4유닛이었다. 정지·이동·회전·물방울·변신·점프 전 구간·발판 이탈, 벽·기둥·허들·필드 경계, Shift 유지와 재조준, 화면 버튼 및 두 카메라 투영을 검사했다.
- 임시 녹화 코드의 네임스페이스·배열 할당 컴파일 오류를 수정했다. Unity 오디오 캡처가 빈 버퍼를 반환해 미리보기에는 게임이 생성한 클립을 동작 프레임에 맞춰 넣었다. 오디오 조회와 미리보기 색상 정보 경고는 검사 중 발생했다. 미리보기에는 색상 정보를 명시했고 영상 645프레임과 스테레오 신호를 확인했다. 임시 에셋을 삭제하고 원본 씬·선택·Play 시작 씬과 프로젝트 설정을 복원했다.
- 최종 스크립트 컴파일과 게임 셰이더 5개 검사에서 오류와 셰이더 메시지 0건. CLI가 빌드 사전 검사에서 StrictMode 옵션을 지원하지 않아 기본 옵션으로 [InGameScene](../Assets/Game/Scenes/InGameScene.unity)을 Windows x64로 빌드했다. 성공, 오류 0건, AI Inference의 Sentis 계열 경고 210건이다. 독립 실행 파일의 백그라운드 기동과 Direct3D 12·Input System·PhysX 초기화를 확인했다. 시작 로그에 Direct3D 12 정보 큐 인터페이스 조회 실패가 있었지만 장치 초기화는 계속됐다. 실제 마우스와 키보드로 Windows 빌드를 직접 플레이하는 검사와 다른 플랫폼 빌드는 하지 않았다.

## 2026-12-18 쭈디 대시 중 물줄기 변형

- [이동](../Assets/Game/Scripts/WaterPlayer.cs)의 대시 진행률을 [외형 전환](../Assets/Game/Scripts/WaterMorph.cs)에서 읽는다. 0.26초 중 처음 35%에 몸을 낮춰 물줄기로 바꾸고 마지막 40%에 복원한다. 벽에 막혀도 최대 0.1초에 걸쳐 돌아온다. 입력·이동·충돌·애니메이터와 기존 기울기, 출발 물보라, 양옆 물결, 발밑 물막·파문은 그대로 유지한다.
- [물 표면](../Assets/Game/Scripts/LiquidSurface.cs)의 기존 점프용 임시 버퍼로 둥근 앞부분과 뒤로 휘어지는 얇은 물결을 만든다. [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)는 팔다리와 표정을 물속으로 모으고 뒤쪽 주름에 반짝임을 더한다. [물보라](../Assets/Game/Scripts/WaterSplash.cs)는 물결 끝에서 독립적으로 떨어지는 물방울을 추가한다. 참고 사진 자체는 게임에 넣지 않았다.
- Unity 6000.7.0f1 임시 씬에서 직교·원근 화면을 프레임별로 비교해 복귀 중 물덩이가 머리 위로 돌출되던 부분을 낮췄다. 최종 Play 모드에서 30·60·120Hz 모두 거리 5.2유닛(두 칸), 외형 누락 0프레임, 발밑 물막·물보라·바닥 흔적과 캐릭터 복원을 확인했다. 연속 대시(10.4유닛), 벽 차단(3.336유닛), 직후 점프(높이 약 1.65), 착지 중 대시, 물방울 전환과 대시 중 0 입력도 확인했다.
- 도메인 리로드 중 일시적으로 끊긴 CLI 연결은 재연결해 확인했다. 컴파일 성공, 관련 셰이더 메시지와 새 콘솔 경고·오류 0건. [인게임 씬](../Assets/Game/Scenes/InGameScene.unity)의 미저장 직교 카메라 변경과 선택을 보존하고 임시 씬·검사 파일을 제거하고 시작 씬 설정·빌드 설정을 복원했다. 독립 실행 빌드와 실기기 테스트는 하지 않았다.

## 2026-12-18 쭈디 점프 이륙과 구체 전환

- [점프 연출](../Assets/Game/Scripts/WaterMorph.cs)과 [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)에서 캐릭터 전체를 먼저 줄이는 대신 발, 양팔, 머리 끝을 순서대로 안쪽으로 끌어당긴다. 얼굴이 물에 녹아들면서 둥글어진 몸과 안쪽 구체의 표면이 이어진다. [구체](../Assets/Game/Scripts/LiquidSurface.cs)의 상승 중 세로 늘어짐을 줄였다. 기존 점프 높이와 낙하·착지 흐름은 유지했다.
- [물보라 참고 이미지](https://kr.pinterest.com/pin/188447565653571686/)처럼 [발밑 물막](../Assets/Game/Scripts/WaterContact.cs)이 이륙 지점에 남아 가장자리부터 솟고, [물줄기](../Assets/Game/Scripts/WaterSplash.cs)가 옆으로 휘며 끝에서 물방울이 떨어진다. 이미지 자체는 게임에 넣지 않았다.
- Unity 6000.7.0f1 임시 씬에서 정지·이동 점프를 프레임별로 확인하고 구체가 얼굴을 먼저 가리던 구간의 크기와 색 전환을 조정했다. 60Hz에서 이륙 후 0.1초까지 구체 크기 0%, 0.2초 약 61%, 0.3초 100%였다. 30·60·120Hz에서 높이 1.65 유지, 외형 누락 0프레임, 지면 복귀를 확인했다. 0.84 높이 발판으로 이동 점프와 착지 0.1초 후 재점프, 직교·원근 화면도 확인했다.
- 첫 컴파일의 지역 변수명 충돌(CS0136)을 수정한 뒤 컴파일 성공, 셰이더 메시지와 현재 콘솔 오류·경고 0건(로그 버퍼에는 앞선 오디오 장치 오류·경고와 수정 전 컴파일 오류가 남아 있다). [인게임 씬](../Assets/Game/Scenes/InGameScene.unity)의 미저장 직교 카메라 변경을 보존하고 임시 파일·시작 씬 설정·카메라 선택·빌드 설정을 정리하거나 복원했다. 독립 실행 빌드 및 실기기 테스트는 하지 않았다.

## 2026-12-18 쭈디 전방 대시

- [입력](../Assets/Game/Scripts/WaterMorph.cs)과 [화면 버튼](../Assets/Game/Shaders/KeyHints.hlsl)에서 일반·숫자패드 2~9 무기 변신을 제거했다. 무기 형태 데이터는 보존했다. 1은 전방 대시, 0은 쭈디와 물방울 사이의 전환이다. 물방울 상태에서 1을 누르면 쭈디가 다시 모인 뒤 대시한다.
- [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)는 지상에서 발동 시 바라보는 방향을 고정하고 0.26초간 감속한다. [바닥 머티리얼](../Assets/Game/Materials/PrototypeFloor.mat)의 텍스처 한 주기가 두 칸(현재 2.6 × 2 = 5.2유닛)이다. 벽과 필드 경계에 닿으면 멈춘다. [물 접촉](../Assets/Game/Scripts/WaterContact.cs)·[물보라](../Assets/Game/Scripts/WaterSplash.cs)·[물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)는 몸과 눈을 유지하면서 살짝 앞으로 기울이고 뒤쪽 양옆으로 높이가 다른 물보라를 낸다.
- Unity 6000.7.0f1에서 임시 씬으로 Play 모드 검증. 30·60·120Hz에서 각각 5.2유닛, 방향 편차 0°, 캐릭터 숨김 0프레임이었다. 키 유지·중복 입력, 이동 중 발동과 재사용, 허들·벽·필드 끝 차단, 발판 이탈, 걷기·점프 복귀, 공중 입력 무시, 기존 무기 키 16개 무반응과 물방울 전환을 확인했다. 첫 클릭 검사는 에디터 크기와 실행 해상도가 달라 빗나갔고 동적 입력 프레임의 화면 크기를 사용해 대시 버튼 클릭과 정면·측면 물보라를 확인했다.
- 컴파일 성공, 관련 셰이더 메시지 및 새 콘솔 경고·오류 0건(기존 오디오 장치 오류·경고 각 1건). 작업 전부터 열린 [인게임 씬](../Assets/Game/Scenes/InGameScene.unity)의 미저장 직교 카메라 변경은 저장하거나 되돌리지 않았다. 임시 사본과 검사 파일을 정리하고 시작 씬 설정·카메라 선택·빌드 설정을 복원했다. 독립 실행 빌드와 실기기 테스트는 하지 않았다.

## 2026-12-18 인게임 원근 투영

- [InGameScene](../Assets/Game/Scenes/InGameScene.unity)의 메인 카메라에서 직교 투영만 해제했다. 저장 전후 씬 차이는 한 줄이다. Unity 편집 모드에서 원근 투영 행렬, 기존 위치와 회전(36°, 45°, 0°), 수직 시야각 26°, 쭈디를 따라가는 기준점의 화면 좌표 (0.5, 0.5)를 확인했다. [기존 카메라 제어](../Assets/Game/Scripts/WaterMorph.cs)는 원근 모드의 거리 줌을 이미 지원하므로 수정하지 않았다.
- 컴파일 성공 상태, 새 콘솔 오류·경고 0건(기존 오디오 장치 오류·경고 각 1건). 씬 저장 시 자동 기록된 빌드 설정의 경로 차이만 원복했다. 카메라 속성 한 건의 변경이라 Play 모드와 별도 빌드는 실행하지 않았다.

## 2026-12-18 쭈디 물보라 테스트 코스

- [InGameScene](../Assets/Game/Scenes/InGameScene.unity)의 `Splash Course` 아래에 Unity 기본 큐브 18개와 원기둥 10개를 저장했다. 기본 시점에서 앞은 3단 허들과 회차 벽, 왼쪽은 지그재그 구간, 오른쪽은 착지 발판, 뒤는 복귀 구간이다. [청록색](../Assets/Game/Materials/JumpGrid.mat) 15개(높이 0.72~1.30)는 점프로 통과하고, [주황색](../Assets/Game/Materials/BlockGrid.mat) 13개(2.45~3.35)는 우회한다. 원기둥은 윗면과 일치하는 메시 충돌체를 사용한다. 이동 속도 3.6과 점프 높이 1.65는 그대로다.
- [장애물](../Assets/Game/Shaders/PrototypeObstacle.shader)은 바닥과 같은 프로토타입 격자 텍스처를 사용한다. 카메라를 가리는 부분은 쭈디 주변만 투명하게 처리하고 [바닥](../Assets/Game/Shaders/PrototypeFloor.shader)에 그림자를 받는다. [이동](../Assets/Game/Scripts/WaterPlayer.cs)·[접촉](../Assets/Game/Scripts/WaterContact.cs)·[변신](../Assets/Game/Scripts/WaterMorph.cs)에서 발밑 물막과 이륙·착지 물보라가 발판 높이를 따르도록 했다. 발판 위에서 바닥에 파문을 만들거나 걸어 내려올 때 직전 착지 효과를 반복하지 않는다.
- Unity 6000.7.0f1 임시 씬의 Play 모드에서 앞 두 허들을 한 번씩 뛰어넘기 쉽게 두께를 줄이고, 컨트롤러의 접촉 여유 폭 때문에 간혹 바닥 착지 높이가 0.024로 잡히던 문제를 보정했다. 30·60·120Hz 간격에서 두 가지 도약 거리로 각각 28개 전부 보행 차단, 점프 통과 15개·차단 13개를 확인했다. 실제 60Hz 게임 루프에서는 연속 허들, 회차 벽, 발판 착지와 재도약(물보라 높이 0.84), 걸어 내려오기와 바닥 파문을 확인했다. 처음에는 검증 코드가 다음 구간의 점프를 미리 입력해 구간 조건을 고친 뒤 재검사했다. 기본 시점·벽 뒤·발판 위 화면도 확인했다.
- 도메인 리로드 중 끊긴 CLI는 같은 에디터에 재연결했다. 컴파일 성공, 셰이더 3종 메시지 0건, 새 콘솔 경고·오류 0건(기존 오디오 장치 오류·경고 각 1건). 원본과 검증용 코스의 구성이 같고 기존 씬 오브젝트가 유지됨을 확인했다. 임시 씬과 검증 파일을 제거하고 원래 씬, JJudy 선택, 편집 모드와 빌드 설정을 복원했다. 독립 실행 빌드 및 실기기 체감 평가는 하지 않았다.

## 2026-12-18 캐릭터 이름 JJudy

- [InGameScene](../Assets/Game/Scenes/InGameScene.unity)의 캐릭터 루트 이름을 `Player`에서 `JJudy`로 바꾸고 저장했다. Unity 편집 모드에서 `Player` 태그, 오브젝트 ID, 이동·변신·애니메이터 참조와 선택 상태가 유지됨을 확인했다. 기존 로그 버퍼에 오디오 장치 관련 오류와 경고가 1건씩 있었고 새 오류·경고는 없었다. 씬에서 이름 한 줄만 바뀌어 Play 모드와 별도 빌드는 실행하지 않았다.

## 2026-12-18 인게임 기본 스카이박스

- [InGameScene](../Assets/Game/Scenes/InGameScene.unity)의 하늘을 Unity 내장 `Default-Skybox`(`Skybox/Procedural`)로 바꿨다. [기존 OpenSky 머티리얼](../Assets/Game/Materials/OpenSky.mat)은 보존했다. [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)와 [하늘 조명](../Assets/Game/Shaders/SkyLighting.hlsl)에서 물과 물방울의 반사·굴절에 별도로 그리던 구름만 빼고 기존 맑은 하늘 색과 햇빛 계산을 유지했다. 씬 저장 시 이전 작업의 회전 속도 450°/초도 기록됐다.
- Unity 6000.7.0f1에서 처음에는 카메라에 없는 Skybox 컴포넌트의 속성을 조회해 실패했고, 존재 여부를 먼저 검사해 카메라 재정의가 없음을 확인했다. 임시 씬 사본으로 Play 모드에서 내장 머티리얼 일치, 기존 구름 머티리얼 참조 제거, 하늘·수평선 렌더링과 물 캐릭터 셰이더를 확인했다. 원래 씬을 다시 열어 설정이 유지되고 셰이더와 콘솔에 오류·경고가 없음을 확인했다. 임시 씬과 검증 코드는 삭제했다. 독립 실행 빌드는 검사하지 않았다.

## 2026-12-18 인게임 캐릭터 방향 전환

- [InGameScene](../Assets/Game/Scenes/InGameScene.unity)의 JJudy → Water Player → **Turn Speed**에서 초당 회전 각도를 조절한다. [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)는 기본 450°/초로 카메라 기준 입력 방향을 향해 짧은 쪽으로 돈다. 몸이 향하는 쪽으로만 걷고, 입력과 반대쪽을 보는 동안은 제자리에서 돈다. 키를 놓으면 이동과 회전이 멈춘다. 직진 속도 3.6과 다른 형태로 변할 때의 복귀 속도 900°/초는 유지했다.
- Unity 6000.7.0f1에서 임시 씬 사본으로 검증했다. 첫 가상 키 입력은 에디터 갱신 시점에 전달되지 않아 게임의 동적 입력 갱신 시점에 주입했다. 초기 회전 방식은 120Hz에서 90° 전환 직후 약 0.11°가 남아 수평 각도를 직접 갱신하도록 바꿨다. 재검사에서 30·60·120Hz 모두 90°는 0.2초, 180°는 0.4초에 도달했다. 대각선 이동, 회전 중 정지·재입력, 점프 중 회전과 착지, 변신 시 방향 복귀, 회전 속도 절반 설정도 통과했다. 60Hz 실제 게임 루프에서 카메라를 60° 돌린 뒤에도 이동 방향이 맞았고 반전 중 역방향 이동은 없었다.
- 스크립트 컴파일 성공, 콘솔 경고·오류 0건. 임시 씬과 검증 코드를 제거하고 원래 씬·선택·편집 모드·프레임 및 백그라운드 설정을 복원했다. 기존 씬과 메타 파일은 그대로이며, 에디터가 씬 이름 변경에 따라 자동 기록한 빌드 설정 차이만 작업 전으로 되돌리고 같은 GUID가 인게임 씬을 가리키는지 확인했다. 독립 실행 빌드는 검사하지 않았다.

## 2026-12-18 FPS UI 씬 배치 및 Hierarchy 토글

- [SampleScene](../Assets/Game/Scenes/SampleScene.unity) 루트에 `FPS UI` 오브젝트를 하나 저장했다. [FpsOverlay](../../PCGameKit/Runtime/FpsOverlay.cs)는 자동 생성하지 않고 씬에 배치한 컴포넌트만 사용한다. [Hierarchy 행 오른쪽 체크박스](../../PCGameKit/Editor/FpsOverlayHierarchy.cs), Inspector의 컴포넌트 체크와 실행 중 F3가 같은 표시 상태를 바꾼다. 기본은 숨김이다. F3를 쓰려면 오브젝트 자체는 활성 상태로 둔다.
- Unity 6000.7.0f1의 임시 씬 사본에서 체크박스 클릭, Undo·Redo, 숨김·표시 두 초기값으로 Play 진입, F3와 체크박스 동기화, 숨김 중 측정 정지와 시간 배율 0에서 표시 중 갱신을 확인했다. 컴파일 성공, 새 콘솔 오류 0건이다. Play 중 Profiler 버퍼 한도 경고 1건이 있었다. 임시 씬을 제거하고 SampleScene·Main Camera 선택·자동 틱·백그라운드 설정을 복원했다. 이 변경분의 Windows 플레이어 빌드 및 실기기 검사는 하지 않았다.

## 2026-12-18 Windows PC 서브모듈 4종 통합 · 89c6aec1

- [서브모듈 계획](SUBMODULE_PLAN.md)에 따라 [PCGameKit](../../PCGameKit/README.md) `a552db5f`, [SteamBridge](../../SteamBridge/README.md) `a6ec8ad6`, [SaveKit](../../SaveKit/README.md) `cb6598af`, [BuildToolkit](../../BuildToolkit/README.md) `6e21926f`을 개인 비공개 원격에 게시하고 상위 게임 커밋으로 고정했다. 총괄 아래 동명의 전담 대화 4개에서 각 패키지를 관리한다. SourceTree 서브모듈 목록, 별도 재귀 복제, Unity 6000.7.0f1의 로컬 패키지·어셈블리 4개 로드를 확인했다.
- 당시 `LakeAudio.cs`에 음소거 저장을 연결했다. Play 모드에서 M으로 두 오디오 소스를 음소거하고 Play를 다시 시작해 복원과 해제를 확인했다. 통합 시점의 F3 표시·숨김도 확인했다. 테스트 파일을 지우고 기존 씬과 선택, 자동 틱, 백그라운드 실행 설정을 복구했다. 도메인 리로드 중 끊긴 CLI는 같은 에디터로 재연결했고, 컴파일 성공·새 콘솔 경고 및 오류 0건을 확인했다.
- 독립 프로젝트 EditMode 110건 전부 통과(PCGameKit 22, SteamBridge 19, SaveKit 30, BuildToolkit 39). Windows x64 Development·Release에서 에디터·테스트 DLL 제외를 확인하고 Release에서만 로컬 미리보기 VDF를 생성했다. 처음에 Unity가 쓰지 않은 옵션까지 기록한 문제를 수정하고, 두 빌드의 실제 옵션 문자열과 회귀 테스트를 재검증했다.
- 새 복제본의 첫 빌드는 macOS 임시 경로가 Bee 소켓 길이 제한을 초과해 중단됐다. 해당 배치 프로세스에만 짧은 `TMPDIR`을 지정해 복구했다. 초기 임포트 때 기존 Polyperfect 에셋의 구버전 경고와 URP SpeedTree9 셰이더 컴파일러 연결 오류(로그 3건)가 있었고 컴파일러가 재시작했다. 플레이어 빌드 중 Sentis 계열 셰이더 경고가 있었지만 C#·셰이더 오류 없이 **Windows x64 Release 빌드 성공**(Mono, StrictMode, 종료 0). 실행 파일의 AMD64 헤더, 런타임 DLL 3개, 에디터·테스트 DLL 및 개발용 App ID 파일 제외, 게임과 하위 커밋 4개 빌드 기록을 확인했다. 이 검증은 위 커밋 기준으로, 이후 별도 진행 중인 FPS 씬 배치 변경은 포함하지 않는다.
- Windows 실기기 실행, 모니터 설정 변경, 실제 Steam SDK·App ID를 사용한 업적과 오버레이, 게임 체크포인트와 Steam Cloud, SteamPipe 실행·업로드·설치 및 업데이트는 미검증이다. 화면 설정 UI와 진행 데이터, 업적 조건은 게임이 결정한다.

## 2026-12-18 PCGameKit 이름 변경 및 Steam 출시 계획

- 기존 비공개 저장소 이름을 `pc-game-kit`으로 변경했다. 이전 주소와 새 주소의 `main`은 모두 `be6501f`다. SourceTree의 서브모듈 항목에서 [PCGameKit](../../PCGameKit/README.md)이 열린다. 로컬 패키지 ID는 `com.pcgamekit.utilities`, 어셈블리와 네임스페이스는 `PCGameKit`이다. 모든 메타 파일과 FPS 측정 로직을 유지했다.
- Unity 6000.7.0f1에서 패키지를 교체했다. 도메인 리로드 중 상태 조회가 일시적으로 끊겼으나 같은 에디터에 재연결해 컴파일 성공과 새 어셈블리 로드를 확인했다. Play 모드에서 오버레이는 하나였고 F3으로 표시·숨김이 전환됐다. 시간 배율 0에서도 수치가 갱신됐다. 새 콘솔 오류·경고 0건이며 기존 씬·선택·자동 틱·백그라운드 설정을 복원했다.
- 이번 변경은 코드와 상위 연결을 아직 게시하지 않아 새 커밋의 재귀 복제와 Windows 빌드는 검사하지 않았다. 하위 커밋을 먼저 게시한 뒤 상위 연결을 함께 반영한다. SteamBridge·SaveKit·BuildToolkit은 [서브모듈 계획](SUBMODULE_PLAN.md)에만 정의했다.

## 2026-12-18 트윈 패키지 연결 해제

- 독립 트윈 패키지의 서브모듈 등록과 UPM 연결을 제거했다. GameDevelopmentKit은 유지했으며 DOTween은 설치하지 않았다. Unity 6000.7.0f1에서 도메인 리로드 후 컴파일 성공, 새 콘솔 오류·경고 0건을 확인했다. 열린 씬은 변경하지 않았다. 이번 제거 후 별도 빌드·실행 검증은 하지 않았다.

## 2026-12-18 쭈디의 이동 물줄기 축소

- 달릴 때 촉수처럼 보이던 여섯 줄기를 그리는 `BodyCurrents.cs`와 전용 셰이더 분기를 제거했다. [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)는 등 쪽을 짧고 넓게 늘이고, [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)는 이동 거리에 맞춰 등과 어깨 부근에서 크기와 방향이 다른 물방울을 떨어뜨린다. [WaterContact](../Assets/Game/Scripts/WaterContact.cs)는 착지 후 몸이 78% 복원된 시점부터 방출량을 늘린다. 발밑 물살과 점프 및 무기 변신의 물보라는 유지했다.
- Unity 6000.7.0f1에서 SampleScene 사본으로 30·60·120fps 간격의 직진, 반전, 급정지, 이동 점프, 공중 중복 점프 방지, 검 변신과 복귀를 확인했다. 양방향 이동 중 몸 높이에서 떨어지는 방울이 보였고 정지 1초 뒤 검사에서 이동 물살이 남지 않았다. 경계에서 정지하고 재활성화한 뒤에도 기존 줄기 메시는 0개, 발밑 물막은 1개였다. 확대 화면과 기본 카메라 거리에서 8초간 촬영한 1920×1080 영상 480프레임을 확인했다.
- 시작 시 로그 버퍼에 이전 오류와 경고가 있었다. 자동 틱을 확인할 때 지원되지 않는 조회 명령으로 Pipeline 오류 1건이 발생해 SessionState로 확인했다. 리로드 중 끊긴 진단 연결은 완료 후 재시도했다. 스크립트 컴파일 성공, 물·바닥 셰이더 메시지와 이후 추가된 콘솔 경고·오류는 0건이다. 임시 씬을 삭제하고 원래 씬, 카메라 선택, 프레임 설정과 백그라운드 실행·자동 틱을 복원했다. 모바일 기기와 독립 실행 빌드는 검사하지 않았다.

## 2026-12-17 전신에서 흘러나오는 물줄기와 점프 전환

- [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)가 얼굴 주변의 변형은 줄이고 몸 뒤쪽을 길게 늘인다. 당시 `BodyCurrents.cs`는 이동 경로를 초당 72회 기록해 등과 머리 끝, 양쪽 어깨와 손목에서 뻗는 여섯 줄기를 하나의 메시로 그렸다. [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)와 낙하·저항 계산을 공유해 캐릭터가 회전하거나 멈춘 뒤에도 분리된 방울은 원래 궤적을 따른다.
- 첫 녹화에서 급회전과 점프 직후에 두꺼운 물줄기가 공중에 남았다. 끊긴 끝을 방울로 분리하고 0.22초에 걸쳐 가늘어지게 했다. 이동 착지 중 어깨가 드러나기도 전에 물줄기가 생기는 장면을 확인해 [WaterContact](../Assets/Game/Scripts/WaterContact.cs)에서 몸이 78% 복원된 뒤부터 새 줄기의 굵기를 키운다.
- [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)와 [LiquidSurface](../Assets/Game/Scripts/LiquidSurface.cs)는 팔이 접히는 동안 물방울을 채우고, 정점을 지나면 아래쪽 끝을 가속해 물기둥으로 늘인다. 착지와 함께 기둥이 낮아지고 그 안에서 몸이 올라온다. 복귀 시간을 0.52초에서 0.345초로 줄였다. 이동 속도와 점프 물리, 조작 및 씬 카메라 설정은 유지했다.

- Unity 6000.7.0f1에서 SampleScene 임시 사본으로 30·60·120fps 간격의 이동, 급회전, 정지, 이동 점프, 공중 중복 점프 방지, 착지 직후 재점프, 공중 무기 전환과 연속 변신 후 복귀를 확인했다. 직진 시 지면에서 0.7유닛 이상인 물줄기는 캐릭터 중심 뒤로 최대 3.24~3.32유닛, 분리된 방울은 최대 4.59~4.79유닛까지 닿았다. 달리면서 착지한 후 0.27초 전후에 물줄기가 다시 이어졌다. 경계에서 멈췄을 때 물살이 잦아들고 재활성화 후 전신 물줄기와 발밑 물막 메시가 하나씩 남았다.
- 60fps에서 도약 후 0.18초에 물방울, 0.40~0.63초에 물기둥으로 변하고 착지 후 0.35초에 몸이 복원됐다. Unity Recorder로 실제 속도의 점프와 착지를 네 번 녹화했다. 앞부분만 확대하고 후반은 씬의 직교 크기 8로 돌렸다. 1920×1080 영상의 660프레임이 모두 1/60초 간격이다.
- 스크립트 컴파일을 통과했다. 물·바닥 셰이더 메시지와 작업 시작 이후 추가된 콘솔 경고·오류는 0건이다. 기존 로그 버퍼에는 오류와 경고가 남아 있었다. 선택 상태 확인용 임시 코드에서 지원이 끝난 API를 사용해 한 번 실패한 뒤 새 API로 재확인했다. 임시 씬을 삭제하고 원래 씬과 카메라 선택, 프레임 설정, 백그라운드 실행과 자동 틱을 복원했다. 모바일 기기와 독립 실행 빌드는 검사하지 않았다.

## 2026-12-17 씬 카메라 설정으로 플레이 시작

- [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)는 게임 시작 시 연결된 카메라의 위치와 회전, 직교 크기를 읽는다. 화면 비율에 따른 최소 크기를 없앴다. 이동과 변신 중에는 처음 구도를 기준으로 플레이어를 추적하고, R과 초기화 버튼은 현재 플레이어 위치에서 처음 구도로 돌아간다. 원근 카메라는 시야각을 유지하고 거리로 줌을 조절한다. [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)는 카메라를 기울인 상태에서도 이동 방향을 지면에 맞춘다.
- Unity 6000.7.0f1에서 SampleScene의 임시 사본으로 시작 위치와 회전, 직교 크기 8 유지, 회전·줌 후 이동과 R 초기화, 점프 중 카메라 높이 유지, 플레이어 재활성화를 확인했다. 화면 비율 0.5에서 직교 크기 3.75와 원근 시야각 53.2도도 검사했다. 첫 세로 화면 검사에서 휠 입력이 한 번 반영되지 않아 가상 마우스를 입력 직전에 선택하고 재검사했다. 두 투영 방식 모두 통과했고 직교 모드에서 연속 6회 입력과 확대를 확인했다.
- 스크립트 컴파일 성공, 새 콘솔 오류·경고 0건이다. 기존 로그에는 프로파일러 경고와 Pipeline 응답 스트림 오류가 있었다. 임시 씬을 삭제하고 원래 씬과 카메라 선택, 프레임 설정과 자동 틱을 복원했다. 독립 실행 빌드는 검사하지 않았다.

## 2026-12-17 물 캐릭터의 관성과 물보라

- [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)가 충돌 처리 후의 수평 이동량을 측정한다. [WaterContact](../Assets/Game/Scripts/WaterContact.cs)는 속도가 바뀔 때 생긴 출렁임을 감쇠시키고 발밑 물막의 모양을 매 프레임 갱신한다. 가만히 있을 때는 머리 끝과 손에서 방울이 맺혀 떨어진다. [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)는 몸과 얼굴, 눈을 같은 흐름으로 변형하고 휘어진 표면에 맞춰 빛을 반사한다. [바닥 셰이더](../Assets/Game/Shaders/PrototypeFloor.shader)는 이동 경로의 네 지점과 도약·착지 위치에 파문과 굴절을 남긴다.
- [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)는 이동 거리마다 좌우로 번갈아 물살을 내고 급정지·방향 전환 때 관성 방향으로 더 큰 물막을 흩뿌린다. 도약할 때 솟구친 물줄기와 정점에서 떨어져 나간 방울, 착지 때 두 차례 퍼지는 물보라는 분리된 뒤 월드 좌표에서 움직인다. [LiquidSurface](../Assets/Game/Scripts/LiquidSurface.cs)는 상승·정점·하강에 따라 물방울의 높이와 굵기를 바꾸고 달리면서 점프할 때 물기둥의 끝을 뒤로 휜다. [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)는 착지 직후 재점프하면 남아 있던 물의 모양에서 다음 점프를 시작한다.
- 캐릭터의 이동 속도, 점프 높이, 충돌체와 기존 조작을 유지했다. 메시 변형과 물방울 궤적으로 구현해 별도의 유체 시뮬레이션 패키지나 씬 설정이 필요 없다.
- Unity 6000.7.0f1 PC 품질의 임시 씬에서 30·60·120fps 간격으로 이동, 반전, 공중 중복 점프 방지, 착지 직후 재점프, 공중 무기 전환, 8→0→9→1 연속 선택과 복귀를 확인했다. 첫 검사에서 재점프 순간 물막이 끊겨 직전 웅덩이의 위치와 형태를 이어받게 고쳤다. 60fps에서 재점프 전후 물의 폭은 4.05→1.70에서 4.05→3.93유닛으로 바뀌었다. 이전 검사의 착지를 한 번 더 센 검사 코드도 고쳤고 세 간격 모두 재검사를 통과했다. 바닥 경계에서 물살이 잦아들고 플레이어 재활성화 후 물막 메시가 하나만 남았다.
- Unity Recorder로 12초간 촬영했다. 세 번째 점프에만 촬영용 감속을 적용했다. H.264 1920×1080 영상의 720프레임이 모두 1/60초 간격이고 점프와 착지 세 번, 검 변신과 복귀를 확인했다. 첫 컴파일 중 도메인 리로드로 진단 연결이 끊겨 완료 후 다시 검사했다. 스크립트 컴파일 성공, 물·바닥 셰이더 메시지와 새 콘솔 경고·오류는 0건이다. 임시 씬을 삭제하고 SampleScene 편집 모드, 프레임 설정, 백그라운드 실행과 자동 틱을 복원했다. 모바일과 독립 실행 빌드는 검사하지 않았다.

## 2026-12-17 플레이어 내부 기포 제거

- [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)에서 1번 캐릭터의 큰 공기주머니와 잔기포를 제거했다. [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)가 점프 중인 플레이어를 구분해 공중에서도 기포를 숨긴다. 0번으로 직접 선택한 물방울과 착지 물보라는 기존 표현을 유지한다.
- Unity 6000.7.0f1 임시 씬에서 Trapped air를 0.92와 0으로 전환해 비교했다. 캐릭터와 점프 화면은 각각 완전히 일치했고 0번 물방울에서만 기포가 달라졌다. 바닥 투과와 굴절, 착지 물보라와 캐릭터 복귀도 확인했다. 스크립트 컴파일과 셰이더 검사를 통과했다. 독립 실행 빌드는 하지 않았다.

## 2026-12-17 물의 투과와 내부 공기층

- [SampleScene](../Assets/Game/Scenes/SampleScene.unity) 메인 카메라의 Opaque Texture를 On으로 저장했다. [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)는 불투명 물체를 그린 뒤 화면 색을 굴절시켜 바닥 무늬와 그림자, 착지 파문이 비치게 한다. 물의 앞면에 깊이를 기록해 눈과 얼굴의 가시성을 유지한다. 다른 투명 물체는 이 배경에 포함되지 않는다.
- 캐릭터와 물방울에 크기와 위치가 조금씩 변하는 타원체 4개를 배치하고 광선이 가장 먼저 만난 공기층의 길이와 반사 경계를 계산한다. 실제 유체 시뮬레이션을 생략한 셰이더 표현이다. [SuspendedWater](../Assets/Game/Materials/SuspendedWater.mat)의 Water clarity 기본값은 0.91, Trapped air는 0.92다. 물기둥과 무기로 변할 때는 큰 공기층이 사라진다.
- Unity 6000.7.0f1 PC 품질의 임시 씬에서 바닥색과 공기층 설정을 각각 바꿔 같은 시점의 렌더링을 비교했다. 초기 화면에서 밝은 반사가 내부를 가리고 큰 기포가 얼굴과 겹쳐 반사 강도와 위치를 조정했다. 네 방향, 이동과 점프·착지, 물방울 및 무기 3종을 확인했다. 1920×1080 60fps 영상 480프레임을 검사했다. 셰이더 진단과 새 콘솔 오류·경고는 0건이고 이전 로그 버퍼에는 임포터 경고와 Pipeline 통신 오류가 있었다. 원래 씬의 편집 모드와 프레임 설정을 복원했다. 모바일과 독립 실행 빌드는 검사하지 않았다.

## 2026-12-17 점프 물기둥과 착지 물보라

- 1번에서 스페이스바를 누르면 공중에서 물방울로 모였다가 하강하며 가늘고 긴 물기둥으로 변한다. [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)의 수직 속도와 실제 바닥 접촉에 맞춰 [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)가 연출을 진행한다. 착지 후 약 0.52초에 원래 모습이 된다. 이동과 지상 재점프는 계속 가능하고 숫자로 직접 선택한 형태가 우선한다.
- [LiquidSurface](../Assets/Game/Scripts/LiquidSurface.cs)는 높이 4.25유닛의 물기둥을 만들고 접촉 후 0.18초 동안 반경 약 1.9유닛까지 물을 펼친다. [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)는 옆면의 물줄기와 착지 지점에서 퍼지는 물막·방울을 그린다. 달리면 고인 물은 발밑으로 모이고 물보라와 파문은 착지 위치에 남는다. [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)에서 물결이 아래로 흐르고 캐릭터가 바닥에서 올라온다.
- Unity 6000.7.0f1 임시 씬에서 30·60·120fps 간격을 적용해 점프당 한 번의 착지, 공중 중복 점프 방지, 이동 중 착지, 회복 중 재점프, 0·1·2번 전환을 확인했다. 첫 검사에서는 0번으로 직접 바꿀 때 기존 변신 물보라가 사라지기 전에 검사해 실패했고, 물보라 수명이 지난 뒤 재검사해 통과했다. 1920×1080 60fps 영상 480프레임의 간격과 각 단계의 화면을 확인했다. 마지막 점프에만 촬영용 0.5배속을 적용했다.
- 컴파일 성공, 물·바닥·아이콘 셰이더 진단 0건이다. 기존 로그 버퍼에 모델 임포터·프로파일러 경고가 있었다. Play 모드 전환 중 Unity Pipeline에서 응답 스트림 종료 관련 오류 2건이 기록됐다. 재연결 후 최종 녹화와 입력 검사에서 추가 오류·경고는 없었다. 프레임 제한·시간 배율·자동 틱과 SampleScene 편집 모드를 복원하고 임시 파일을 정리했다. 독립 실행 빌드는 하지 않았다.

## 2026-12-17 기본 플레이어와 직교 쿼터뷰

- [SampleScene](../Assets/Game/Scenes/SampleScene.unity)은 1번 물 캐릭터로 시작한다. 0번은 물방울이고 2~9번은 기존 무기다. 숫자키, 숫자패드, 하단 아이콘이 같은 번호를 사용한다. 1번에서 WASD로 화면 기준 이동, 스페이스바로 지상 점프를 한다. 다른 형태는 그 자리에서 변신하고 공중에서 바꿔도 착지한다.
- [WaterPlayer](../Assets/Game/Scripts/WaterPlayer.cs)는 CharacterController로 초당 3.6유닛 이동하고 점프 높이는 1.65유닛이다. [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)는 플레이어 위치를 기준으로 물의 형태를 바꾸고, 점프 중 카메라 높이를 유지한다. 기본 직교 카메라는 수평 45도, 내려다보는 각도 36도, 크기 5.8이다. 드래그·우클릭 시점 이동과 휠 확대, R 초기화를 유지한다.
- [기존 애니메이터](../Assets/Game/Animations/RollIceIdle.controller)에 Walk와 Jump를 추가했다. [원본 FBX](../Assets/Game/Models/RollIcePlayer.fbx)의 Run에 [양팔 마스크](../Assets/Game/Animations/RollIceArms.mask)로 Idle의 팔 동작을 입혀 스쿱을 잡는 자세를 뺐다. Jump는 Hang의 38~80프레임을 사용하며 실제 높이는 컨트롤러가 계산한다.
- 128×128 바닥은 Prototype Textures의 Grey/g1630.png를 [전용 머티리얼](../Assets/Game/Materials/PrototypeFloor.mat)로 반복한다. [바닥 셰이더](../Assets/Game/Shaders/PrototypeFloor.shader)가 발밑 그림자와 착지 물결을 그린다. [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)는 직교투영의 평행한 시선을 사용한다. 조명 각도와 세기를 조정해 윗면 반사를 줄였다.
- Unity 6000.7.0f1 임시 씬의 가상 입력으로 네 방향과 대각선 속도, 카메라 90도 회전 후 이동, R 초기화, 이동 중·제자리 점프, 중복 점프 방지, 공중 변신, 바닥 경계, 플레이어 재활성화를 확인했다. 처음에 활 끝이 바닥 아래로 내려가 무기 기울기를 고쳤다. 0번과 2~9번 완성 형태의 모든 정점이 기본 시점의 화면과 바닥 위에 들어왔다. 한 차례 에디터 창 크기로 클릭 좌표를 계산해 빗나갔고, 실제 Game 뷰 1920×1080의 좌표로 0·1번 클릭을 재검증했다.
- 첫 검사에서 Unity Profiler의 512MiB 전송 버퍼 경고가 있었다. 재검사 시 임시로 60fps를 지정했고 새 콘솔 오류·경고 없이 통과했다. `script recompile_status` 성공, 물·바닥·아이콘 셰이더 메시지 0건이다. 녹화 프리셋의 메모리 사본으로 8.5초를 녹화해 H.264 영상 510프레임과 60fps 간격을 검증했다. 프레임 제한과 자동 틱을 복원하고 임시 씬과 파일을 정리했다. 독립 실행 빌드는 하지 않았다. `git diff --check`는 Unity가 생성한 컨트롤러와 씬의 빈 필드에서 줄 끝 공백을 보고한다.

## 2026-12-17 Unity Recorder 16:9 촬영

- Recorder 5.1.8에 설정돼 있던 Movie 녹화 구성을 [Movie_1080p60](../Assets/Game/Settings/Movie_1080p60.asset)으로 저장했다. Game 뷰도 1920×1080으로 맞췄다. 고정 60fps, Cap FPS 켜짐, 매 프레임 캡처, H.264 MP4 고화질, 게임 오디오 포함이다.
- Recorder 창에서 **Start Recording**과 **Stop Recording**으로 촬영하면 프로젝트의 `Recordings` 폴더에 `Movie_001.mp4`부터 저장된다. 다른 환경에서는 **Load Recorder List → Movie_1080p60**으로 불러온다. 프리셋을 다시 불러오면 Take가 1로 돌아가므로 기존 파일이 있으면 번호를 확인한다.
- Unity 6000.7.0f1에서 임시 씬과 프리셋 사본으로 120프레임을 녹화했다. `avmediainfo`와 AVFoundation으로 1920×1080 영상의 2초 구간에서 서로 다른 120프레임과 1/60초 간격을 확인했다. 백그라운드 녹화에는 약 4.7초가 걸렸다. 임시 파일을 정리하고 원래 씬의 편집 모드로 복귀했다. 새 콘솔 오류와 경고는 없었다. 플레이어 빌드는 실행하지 않았다.

## 2026-12-17 0번 물 캐릭터

- [SampleScene](../Assets/Game/Scenes/SampleScene.unity)에서 키보드 상단 0, 숫자패드 0, 하단 맨 오른쪽 캐릭터 아이콘으로 RollIce를 선택한다. 시작 형태는 1번 구체이고 기존 1~9번 조작은 그대로다. [WaterMorph](../Assets/Game/Scripts/WaterMorph.cs)와 [KeyHints](../Assets/Game/Shaders/KeyHints.hlsl)에서 버튼 위치와 포인터 판정을 맞췄다.
- 제공된 [RollIcePlayer.fbx](../Assets/Game/Models/RollIcePlayer.fbx)를 원본 그대로 저장하고 임포트 설정에서 대기 동작만 사용했다. [RollIceIdle](../Assets/Game/Animations/RollIceIdle.controller)이 제자리에서 반복 재생된다. 스쿱은 숨겼다. [물 셰이더](../Assets/Game/Shaders/SuspendedWater.shader)는 몸과 얼굴, 눈에 같은 물결을 적용하고 빛의 흡수와 반사량을 달리한다.
- [WaterForms](../Assets/Game/Scripts/WaterForms.cs)에서 0번은 별도의 스킨 메시다. [LiquidSurface](../Assets/Game/Scripts/LiquidSurface.cs)의 구체를 기준으로 파도와 물보라를 계산하고, 0.7초 동안 파도 중심에서 캐릭터가 펼쳐지도록 렌더링한다. 중간에 다른 번호를 선택할 수 있도록 파도의 원본 좌표를 보존한다. 캐릭터가 완성되면 구체의 렌더링과 정점 갱신을 멈춘다.
- Unity 6000.7.0f1 Play 모드에서 임시 씬에 가상 키보드와 마우스 입력을 보냈다. 0번 두 키, 1~9번 복귀, 하단 10개 버튼, H로 숨긴 상태의 클릭 무시, 8→0→9→0 연속 전환, 대기 동작 반복을 확인했다. 가로 16:9와 세로 9:16에서 각각 8방향으로 전신 정점을 검사했다. 첫 검사에서 모델 배율을 두 번 적용해 화면 밖으로 계산한 부분은 배율 중복을 제거해 재검사했다. 모든 표본이 기본 배율의 화면 안에 있었다.
- `script recompile_status`가 컴파일 성공을 보고했다. 아이콘 셰이더의 초기 경고 2건을 수정했고 최종 물·아이콘 셰이더 메시지와 새 콘솔 오류·경고는 0건이다. 기존 콘솔 버퍼에는 Unity AI Inference 셰이더 경고가 있었다. 임시 씬과 검사 파일을 정리하고 자동 틱을 끈 뒤 원래 씬의 편집 모드로 복귀했다. 독립 실행 빌드는 하지 않았다. `git diff --check`는 Unity가 씬에 저장한 애니메이터 참조의 빈 `value` 필드에서 줄 끝 공백 한 곳을 보고한다.

## 2026-12-16 Game Development Kit 이름 변경 (이전 구성)

- 독립 저장소 이름은 `game-development-kit`, Git 서브모듈과 C# 어셈블리·네임스페이스는 `GameDevelopmentKit`, Unity 표시명은 **Game Development Kit**이다. [패키지](../../PCGameKit/README.md)의 새 ID는 `com.gamedevelopmentkit.utilities`이고 게임은 `file:../../GameDevelopmentKit`로 참조한다.
- 기존 에셋 GUID와 FPS 측정·F3 입력 코드는 그대로다. 이전 로컬 저장소 URL도 같은 이력에 연결된다.
- Unity 6000.7.0f1에서 새 로컬 패키지와 어셈블리가 로드되고 이전 형식이 남지 않았음을 확인했다. Play 모드에서 F3 표시·숨김, 일시 정지 중 측정, 씬 전환 후 오버레이 한 개 유지가 동작했다. 이번 이름 변경 후 Windows 빌드는 다시 실행하지 않았다.

## 2026-12-16 ReleaseCore 독립 패키지 (이전 구성)

- [ReleaseCore](../../PCGameKit/README.md)는 게임의 Unity 프로젝트 밖에 있으며 저장소 최상위의 Git 서브모듈이다. 게임은 [패키지 목록](../Packages/manifest.json)에서 `com.releasecore.utilities`를 `file:../../ReleaseCore`로 참조한다. ReleaseCore 자체는 게임 코드, 씬, 에셋을 참조하지 않는다.
- 독립 저장소의 커밋 `b2bf255`를 게임에서 고정했다. 서브모듈을 포함해 새로 복제하면 최상위에 `ReleaseCore`가 복원된다. 다른 프로젝트에서는 ReleaseCore 저장소만 복제해 패키지로 설치할 수 있다.
- SourceTree에서 **SUBMODULES → ReleaseCore**를 확인했다. 게임 에디터에서는 F3으로 FPS를 켜고 끄는 동작을 확인했고 새 콘솔 오류·경고는 없었다. 게임 에셋이 없는 별도 Unity 6000.7.0f1 프로젝트에서도 모듈만 복제해 설치하고 FPS 어셈블리 컴파일과 런타임 초기화 메서드를 확인했다. 이번 이동으로 플레이어 빌드는 다시 실행하지 않았다.

## 2026-12-15 ReleaseCore 서브모듈 (이전 구성)

- [ReleaseCore](../../PCGameKit/README.md)를 당시 임베디드 Unity 패키지이자 Git 서브모듈로 등록했다. FPS 표시는 기본적으로 숨겨져 있고, Game 뷰 또는 데스크톱 플레이어에서 F3으로 켜고 끈다. 기존 씬과 게임 입력 매핑은 바꾸지 않았다.
- SourceTree에서 **SUBMODULES → WhatWaterBecomes → Packages → ReleaseCore** 항목을 직접 확인했다. 이 Mac의 모듈 원본은 게임 저장소 옆의 `release-core.git`이다. 영문 이름 변경 커밋 `85ac3d0`은 최초 커밋 `86ddfe7`부터의 이력을 유지한다. 임시 상위 저장소의 재귀 클론으로 `85ac3d0`과 FPS 소스가 복원되는 것을 확인했다. 다른 PC에서 GitHub로 복제하려면 먼저 모듈 커밋을 공유 원격에 게시하고 [서브모듈 URL](../../.gitmodules)을 그 위치에 맞춰야 한다.
- Unity 6000.7.0f1에서 임포트와 컴파일을 확인했다. 임시 씬에서 F3 입력으로 표시·숨김을 확인했고, 시간 배율 0에서도 측정값이 갱신됐다. 게임 씬으로 전환한 뒤에도 동일한 오버레이 하나만 남았고 화면 왼쪽 위에 표시됐다.
- 영문 이름은 `ReleaseCore`이고 당시 Unity 패키지 ID에는 게임 이름이 포함돼 있었다. 표시명과 물리 폴더명만 영문으로 맞췄고 어셈블리, 에셋 GUID, F3 입력과 측정 로직은 그대로다. Unity에서 새 경로와 표시명을 확인했고 컴파일 오류는 없었다. 폴더명과 패키지 ID가 달라 당시 UPM은 이름 일치를 권고했다. 이번 표기 수정 후 Play 모드와 빌드는 재실행하지 않았다.
- 이름 변경 전 Windows x86-64 비개발 빌드는 오류 0건으로 성공했다. 플레이어에 모듈 DLL과 시작 시 호출되는 FPS 초기화 메서드가 모두 포함됐다. 빌드 경고 218건은 모두 기존 Unity AI Inference 패키지에서 나왔다. Windows 기기 실행과 Steam 배포는 하지 않았다.

## 2026-12-15 로컬 채팅과 Unity, SourceTree 연결

- 이 Mac의 Codex 프로젝트 경로를 SourceTree가 여는 Git 저장소에 심볼릭 링크로 연결했다. 새 로컬 채팅은 저장소 안의 `WhatWaterBecomes/`를 사용한다. 별도 워크트리는 독립된 작업 폴더다.
- 연결 전 `Assets`, `Packages`, `ProjectSettings`의 파일 100개가 모두 일치했다. 채팅 경로로 만든 임시 텍스트 에셋을 Unity 6000.7.0f1에서 새로고침한 후 내용을 읽었고, SourceTree의 스테이징 전 목록에서 에셋과 Unity가 만든 `.meta`를 확인했다. 검증용 두 파일을 정리했다.
- Unity CLI 1.0.1과 Pipeline 1.0.1로 에디터와 콘솔을 확인했다. 새 오류와 경고는 없었다. 게임 동작은 바꾸지 않아 Play 모드와 빌드는 실행하지 않았다.

## 2026-12-15 물보라 강화와 분리된 물의 독립 동작

- 앞으로 이 프로젝트를 수정할 때는 열린 Unity 에디터의 프로젝트 경로와 Git 저장소 안의 `WhatWaterBecomes/` 경로가 같은지 확인한다. 이 작업에서는 해당 프로젝트에서만 파일을 갱신했다.
- 전환 때 48갈래의 물살에서 큰 방울과 잔방울을 합쳐 최대 1,536개를 방출한다. `WaterSplash`는 씬 최상위의 `Breaking water`에서 물막과 방울마다 분리 시점의 월드 좌표, 속도와 수명을 따로 관리한다. 본체가 꺼지거나 삭제되어도 남은 입자가 모두 사라질 때까지 움직인 후 메시와 오브젝트를 정리한다.
- Unity 6000.7.0f1 Play 모드의 임시 씬에서 본체와 상위 오브젝트를 이동·회전하고 축별 크기를 바꿨다. 두 검사에서 물보라 정점의 같은 시각 기준 이동량은 모두 0이었다. 본체를 끄거나 삭제한 뒤에도 입자가 계속 움직였고 마지막 입자 소멸 후 정리됐다.
- 첫 검사에서 테스트용 카메라가 본체의 부모여서 구도를 바꿀 때 본체도 이동했다. 실제 씬처럼 카메라를 별도로 두고, 관찰 도중 수명이 끝난 표본은 남은 수명이 충분한 방울로 교체해 재검사했다. 30·60·120Hz에서 총 604프레임과 재선택 8회를 검사했다. 입력 순간 물보라와 카메라의 위치 변화는 0이었다.
- `script recompile_status`에서 컴파일 성공을 확인했다. 물 셰이더 메시지와 새 콘솔 오류·경고는 0건이다. 기존 기록에는 계정 API 지연, 렌더 파이프라인 셰이더와 빈 문서 폴더에 관한 경고가 있었다. 임시 씬을 정리하고 `SampleScene`의 편집 상태로 복귀했다. 이 프로젝트에서는 별도 앱 빌드나 영상 출력을 실행하지 않았다.

## 2026-12-15 전환 중 파도가 갈라지고 물보라가 독립적으로 떨어지는 효과

- `WaterWaves.cs`에서 전환마다 교차하는 물살의 힘과 방향, 파도가 접히는 정도와 시점을 바꾼다. `WaterSplash.cs`는 위아래 파도의 끝을 보간한 위치에서 물살 32갈래를 키운다. 그중 무작위로 고른 10~16갈래는 넓게 말아 올리고 나머지는 가늘게 늘인다. 각 갈래의 방울 16개 중 5개는 분리된 물막 위에서 뒤늦게 떨어져 나온다.
- 분리 이후에는 진행률 대신 경과 시간과 월드 좌표를 사용한다. 선형 공기 저항과 중력으로 낙하 궤적을 계산한다. 새 입력이 들어오면 붙어 있던 부분은 그 위치에서 분리하고 공중에 있는 물은 계속 움직인다. 물보라 메시 하나를 재사용하고 날아가는 물막과 물줄기 합계는 최대 96개, 방울은 최대 1,500개로 제한한다.
- `WaterMorph.cs`와 `LiquidSurface.cs`에서 본체와 물보라의 좌표를 분리하고 구도를 본체 중심으로 유지한다. `SuspendedWater.shader`는 떨어진 물막에도 움직이는 반사광을 적용한다. 본체 부피만 보정하며 별도의 물보라가 차지하는 부피는 빼지 않는다. 씬, +Y 조명과 음향은 그대로 유지했다.
- 60Hz 전환 5회에서 넓은 물막은 동시에 최대 11~16개, 방울은 500~512개였다. 전환 종료 뒤에도 물보라가 46~54프레임 동안 화면에 남았다. 물보라 831프레임에서 잘못된 정점이나 삼각형은 발견되지 않았다. 15회 연속 전환 시 물보라 메시 정점은 최대 27,086개였다. 본체의 최대 부피 상대 오차는 0.00000032 미만이었다.
- 1번은 여섯 시점에서 모든 정점의 위치와 자세가 직전 버전과 일치했습니다. 2~9번은 60Hz에서 총 600프레임을 검사했습니다. 양 끝과 자세가 고정된 상태에서 겉면은 계속 움직였습니다.
- 정면과 양쪽 측면에서 전환 5회를 확인했습니다. 매번 0.70초에 본체가 완성된 뒤에도 떨어진 물막과 방울이 계속 날아갔습니다. 0.46초에 다른 번호를 누른 순간에도 물막 11개, 물방울 419개와 카메라 위치가 그대로 이어졌습니다. 15번 연속 전환한 뒤 마지막 입력으로부터 1.8초가 되었을 때 남은 물보라는 없었습니다.
- 같은 전환을 10회 반복해 중간 윤곽을 비교했습니다. 45쌍이 모두 달랐고 마지막에는 같은 형태가 됐습니다.
- Unity Play 모드에서 30·60·120Hz로 총 1,968프레임을 검사했습니다. 전환 30회가 모두 0.70초에 끝났습니다. 도중에 18번 다른 형태를 선택했고, 본체에서 열린 모서리나 면적이 0인 삼각형은 발견되지 않았습니다.
- macOS Universal 앱을 빌드하고 서명을 검증했습니다. Apple M3 Pro에서 1번 구체, 2번 전환 후 물보라, 5·8·9번 연속 입력 후 최종 형태, 드래그와 우클릭 시점 이동, 4번 선택, R 초기화, 1번 복귀와 Esc 종료를 확인했습니다. Intel Mac, Windows와 모바일에서는 실행하지 않았습니다.
- Unity의 `script recompile_status`, `script eval`, `build status`, `console status`로 확인했습니다. 빌드와 에디터 콘솔 오류는 0건입니다. 게임 코드의 빌드 경고는 없고 기존 Unity 패키지 ConvGeneric과 Sentis의 셰이더 빌드 경고 345건이 남았습니다. 앱 로그에는 오류나 예외가 없었고 종료 시 스레드 정리 메시지가 11건 기록됐습니다.
- 영상 5개의 3,780프레임을 디코딩했습니다. 물소리가 있는 두 영상의 스테레오 오디오는 각각 300,000샘플을 확인했습니다. 빌드 중 자동으로 바뀐 프로젝트 설정을 복원하고 Play 모드와 자동 틱을 껐습니다.

## 2026-12-15 구체의 움직임 유지, 형태별 표면 파도와 전환 물보라

- [사용자가 보낸 영상](https://kr.pinterest.com/pin/1013098878650605752/)에서 구체가 유동적으로 휘는 모습과 각진 형태에서 윤곽을 유지하며 물결이 생기는 모습을 확인했다. 영상이나 이미지를 프로젝트에 넣지 않았다.
- `WaterMorph.cs`에서 위치 변화와 회전 흔들림에 구체의 가중치를 적용한다. `LiquidSurface.cs`는 1번의 기존 파도를 유지한다. 2~9번은 기준 정점을 한 번 계산해 두고 매 프레임 단면의 마주 보는 점을 반대 방향으로 움직인다. 길이 방향 좌표와 자세는 고정하고 깊이 축으로만 부피를 보정한다. 전환이 끝나면 카메라도 기준 윤곽을 사용한다.
- `WaterWaves.cs`에서 위아래 파도 끝을 둘레 128방향으로 추적한다. `WaterSplash.cs`는 이 위치에서 32개 물줄기를 늘리고 줄기마다 최대 16개 방울을 방출한다. 기울기, 크기, 시작과 회수 시점을 전환마다 한 번씩 정한다. 월드 아래쪽으로 휘는 궤적이 끝나면 방울이 물 본체에 다시 합류한다. 도중 재선택 시 이전 메시를 해당 표면에 먼저 합친다. 게임 오브젝트 하나와 메시 하나를 재사용하고 전환이 끝나면 빈 메시의 렌더러를 끈다.
- `SuspendedWater.shader`에서 물방울의 표면 법선을 사용해 굴절광과 반사광을 구한다. 2~9번에서 잔물결의 명암을 강화했다. 물 본체만 부피를 보정하고 별도 물보라의 부피는 계산에 포함하지 않는다. 기존 씬과 조명 설정, 0.70초 전환 곡선, 음향은 유지했다.
- 기준 버전과 같은 여섯 시점에서 1번의 정점 배열 SHA-256과 월드 자세가 전부 일치했다. 2~9번은 전환이 끝난 뒤 각각 75프레임씩 60Hz로 검사했다. 이전 버전은 600프레임 모두 자세가 변했고 수정본은 0프레임이었다. 양 끝의 위치 변화는 0이고 단면 중심 변위 최댓값은 0.00000054 미만이었다. 중심 이동을 제외하고도 표면은 600프레임 모두 움직였다.
- 첫 물보라 검사에서 측면의 방울 일부가 두 프레임 동안 화면을 벗어났다. 전환 중에 미리 카메라 여백을 늘리고 방울의 색과 크기, 퍼지는 폭을 조정했다. 16:9 기본 배율에서 정면 3회와 양쪽 측면 각 1회의 전환을 다시 검사했다. 본체와 물보라 모두 화면을 이탈한 프레임은 0이었다. 물보라는 전환당 42프레임 중 30~32프레임에 보였다. 정점 수가 가장 많은 프레임에 물줄기와 방울을 합쳐 531~537개의 분리된 부분이 확인됐다. 0.39초에 새 형태를 선택했을 때 기존 물보라 정점 12,838개의 위치와 연결 관계, 카메라 위치가 입력 순간 그대로였다.
- 전환 10회의 중간 윤곽 45쌍이 모두 달랐다. 30·60·120Hz에서 1,968프레임을 검사했다. 30회 모두 700ms에 완료됐고 도중 재선택 18회를 포함한 정점 위치 차이는 입력 순간 최대 0.00000069 미만이었다. 물 본체 부피 상대 오차는 0.00000027 미만이었고 열린 모서리는 0개였다. 물과 하늘 셰이더의 컴파일 메시지는 모두 0건이었다.
- macOS Universal 앱의 빌드와 서명 검증을 통과했습니다. Apple M3 Pro에서 구체, 2번 선택, 5·8·9번 연속 입력 후 최종 형태, 우클릭과 드래그 시점 이동, R 초기화, 1번 복귀와 Esc 종료를 확인했습니다. Intel Mac, Windows와 모바일에서는 실행하지 않았습니다.
- Unity의 `script recompile_status`, `script eval`, `build status`, `console status`로 확인했습니다. 빌드와 에디터 콘솔의 오류는 0건입니다. 게임 코드의 빌드 경고는 없고 기존 Unity 패키지 ConvGeneric과 Sentis의 셰이더 빌드 경고가 345건 남았습니다. 앱 로그에 오류나 예외는 없었고 종료 시 스레드 정리 메시지 11건이 기록됐습니다.
- 영상 5개의 3,660프레임을 디코딩했습니다. 물소리가 있는 영상 2개의 스테레오 오디오는 각각 300,000샘플을 확인했습니다. 빌드 시 자동으로 변경된 프로젝트 설정을 복원하고 Play 모드와 자동 틱을 껐습니다.

## 2026-12-15 위에서 내려오는 빛과 전환 후에도 이어지는 물결

- [사용자가 첨부한 장면](https://kr.pinterest.com/pin/1013098878650605752/)에서 물결을 따라 갈라지는 흰 반짝임과 안쪽으로 번지는 빛을 참고했다. 참고 이미지는 게임에 포함하지 않았다.
- `SampleScene.unity`의 기존 `Directional Light`를 주광으로 지정했다. 회전 (90°, 0°, 0°), 밝기 2, 색온도 6500 K로 월드 위쪽에서 수직 아래를 비춘다. `SkyLighting.hlsl`과 `SuspendedWater.shader`가 URP 주광의 방향과 색을 읽는다. `sunScatter`에서 잔물결의 반사광과 굴절 경로에 따른 밝은 띠, 깊이에 따라 번지는 빛을 근사한다. 밝은 부분은 기존 HDR 블룸을 사용한다.
- `LiquidSurface.cs`의 `Current`가 절대 시뮬레이션 시간을 기준으로 서로 반대 방향으로 진행하는 파도와 둘레 방향의 잔물결을 겹친다. 형태별 세부 윤곽을 만든 다음 단면과 양 끝을 움직이고 부피를 보정한다. `WaterMorph.cs`에서 기존 `Motion` 값을 전달한다. 전환 시 새 물살이 일어나는 방식과 0.70초 S자 곡선은 유지했다.
- 1024×576 고정 화면에서 구체의 모든 RGB 채널이 238 이상인 픽셀은 위쪽 조명에서 1,361개, 측면에서 319개, 주광을 껐을 때 0개였다. 밝은 영역의 중심은 위쪽 조명에서 (509, 194), 측면에서 (577, 270)였다. 물과 하늘 셰이더의 컴파일 메시지는 0건이었다.
- 아홉 형태를 각각 전환 완료 뒤 1.5초씩 60Hz로 측정했다. 총 810프레임에서 표면이 정지한 프레임은 없었다. 오브젝트 변환을 제외한 로컬 XY 평면에서 0.25초마다 32방향 윤곽 변화량의 RMS를 구해 평균을 냈다. 직전 버전 0.00400에서 0.08598로 증가했다. 마주 보는 점 사이의 폭으로 측정해도 0.00581에서 0.11517로 증가했다. 부피 상대 오차는 0.00000019 미만이었다.
- 같은 시각에 1 → 2 전환을 10회 반복해 0.35초의 윤곽이 45쌍 모두 다르고 완료 시점의 정점 위치는 같은 것을 확인했다. 30·60·120Hz로 1,968프레임을 추가 검사했다. 전환 30회가 700ms에 완료됐다. 도중 재선택 18회를 포함해 21번의 입력 전후 정점 위치 차이는 최대 0.00000069 미만이었다. 단일 메시의 열린 모서리, 면적이 0인 삼각형과 기본 배율에서의 화면 이탈은 0건이다. 부피 상대 오차는 0.00000031 미만이었다.
- macOS Universal 앱 빌드와 서명 검증을 통과했습니다. Apple M3 Pro에서 2번으로 바뀐 후의 물결, 5·8·9번 연속 입력 후의 최종 형태, 마우스 드래그, R 시점 초기화, 1번 구체 복귀와 Esc 종료를 확인했습니다. Intel Mac, Windows와 모바일에서는 실행하지 않았습니다.
- Unity의 `script recompile_status`, `script eval`, `build status`, `console status`로 확인했습니다. 빌드와 에디터 콘솔의 오류는 0건입니다. 게임 코드의 빌드 경고는 없으며 기존 Unity 패키지 ConvGeneric과 Sentis의 셰이더 빌드 경고 345건이 남았습니다. 앱 로그에 오류나 예외는 없었고 종료 시 스레드 정리 메시지 11건이 기록됐습니다.
- 영상 4개의 2,820프레임과 실제 속도 영상 2개의 스테레오 오디오를 각각 300,000샘플씩 디코딩했습니다. 빌드가 바꾼 프로젝트 설정을 복원했고 Play 모드와 자동 틱을 껐습니다.

## 2026-12-15 매번 다르게 흐르는 물살과 합류하는 파도

- [참고 영상](https://kr.pinterest.com/pin/261631059596905082/)의 양쪽 물막이 모이며 솟고 가장자리가 말려드는 동작을 참고했다. 영상이나 외부 에셋은 프로젝트에 넣지 않았다.
- `WaterWaves.cs`의 `Begin`에서 인스턴스별 `System.Random`으로 큰 물결과 잔물결의 각도, 회전 방향과 세기, 파도가 커지는 시점, 되돌아오는 물살의 세기와 합류 시점을 선택한다. 입력마다 한 번만 뽑으며 Unity의 전역 난수 상태는 사용하지 않는다. 전환 도중 새 형태를 선택하면 표면과 함께 셰이더의 잔물결 위치도 이어받는다.
- `SampleCurrents`가 둘레 128개 방향에서 들어오는 물결과 나가는 물결 사이의 간격, 세기, 합류 강도와 말림 방향을 계산한다. `Deform`은 물막이 얇아지며 퍼지도록 세로축을 압축하고 파도 끝을 휘게 한다. `SuspendedWater.shader`에서 합류 부위에 빛이 잘게 산란하고 잔물결이 강해진다. 0.70초 전환 곡선, 형태 프리셋과 카메라 조작은 유지했다.
- 초기 버전은 일부 각도에서 파도 높이 때문에 자동 카메라 거리가 급변했다. 높이와 마루의 최대 돌출을 부드럽게 제한한 뒤, 물막의 두께와 축 방향 압축을 조정했다. 60Hz에서 구체 → 8개 형태 및 칼 → 구체의 카메라 거리 2차 차분 절댓값을 프레임별로 평균한 최댓값이 초기 0.557에서 0.053으로 줄었다. 직전 버전에서는 0.044였다. 중앙부 폭을 12방향으로 측정한 8개 형태의 최대 폭 평균은 직전 4.47에서 이번 표본 4.78로 달라졌다. 무작위 표본이므로 개별 전환에서 폭과 시점은 달라진다.
- `script eval`로 시뮬레이션 0.48초의 같은 구체에서 2번으로 10회 전환했다. 0.35초에 32방향으로 투영한 윤곽의 차이가 0.0001을 넘은 쌍은 기존 0/45, 변경 후 45/45였다. 시작 시점, 중간에 시간을 정지한 상태, 0.70초 완료 시점에서 각각 기준 정점과의 최대 위치 차이는 0이었다. 본체 메시와 오브젝트 수는 바뀌지 않았다.
- 추가로 30·60·120Hz에서 1,968프레임을 검증했다. 30번 모두 700ms에 전환을 마쳤다. 중간 재선택 18회를 포함해 입력 순간을 21번 비교했다. 정점 위치 차이는 최대 0.00000050 미만, 카메라 및 형태 가중치 차이는 0이었다. 부피 상대 오차는 0.00000029 미만이었다. 단일 표면에서 열린 모서리, 면적이 0인 삼각형, 기본 배율 화면 이탈을 발견하지 못했다.
- macOS Universal 앱 빌드와 서명 검증을 통과했습니다. Apple M3 Pro에서 2번 키 전환, 연속 선택 후 9번 전환과 마우스 드래그 결과, R 시점 초기화, 1번 구체 복귀와 Esc 종료를 확인했습니다. Intel Mac, Windows와 모바일에서는 실행하지 않았습니다.
- Unity의 `script recompile_status`, `script eval`, `build status`, `console status`로 확인했습니다. 빌드·에디터 콘솔 오류와 게임 코드의 빌드 경고는 0건입니다. 기존 Unity 패키지 ConvGeneric과 Sentis의 셰이더 빌드 경고 345건이 남았습니다. 독립 앱 로그에 오류나 예외는 없었고 종료 시 스레드 정리 메시지 11건이 기록됐습니다.
- 세 영상의 2,070프레임과 실제 속도 영상의 스테레오 오디오 300,000샘플을 디코딩했습니다. 빌드가 바꾼 프로젝트 설정을 복원했고 Play 모드와 자동 틱을 껐습니다.

## 2026-12-15 형태 전환의 시작과 끝을 부드럽게 연결

- `WaterMorph.cs` 기본값과 `SampleScene.unity`에 0.70초 S자 곡선을 적용했다. `Progress`의 키는 (0, 0), (0.55, 0.5), (1, 1)이고 접선 기울기는 각각 0, 1.53, 0이다. 곡선을 통과한 값을 `Mathf.Lerp`와 `Vector3.Lerp`에 전달한다. 시작 후 0.175초, 0.350초, 0.525초에 각각 12.1%, 42.5%, 80.3% 진행한다. 속도는 전체 시간의 약 60% 지점에서 가장 빠르다.
- `WaterWaves.cs`에서 형태 변화와 파도 마루의 이동 거리를 구분했다. 마루는 표면 좌표 0.125~0.585 구간을 지나며 가장자리에 닿을 때 기울기와 곡률이 0으로 이어진다. 파도 세기는 진행률 42%에서 최대가 된다. 이전 물결과 표면을 이어받고 셰이더의 잔물결 방향도 마루에 맞췄다. 자동 카메라 거리는 프레임 간격을 반영한 지수 보간으로 추적하며 화면 밖으로 나가지 않도록 최소 거리를 둔다.
- 1440×810, 60Hz로 표면 정점을 11개마다 하나씩 화면에 투영하여 이동량의 RMS를 계산했다. 구체 → 칼에서 42번째와 43번째 프레임의 이동량은 10.60 → 0.06픽셀에서 0.48 → 0.35픽셀로 바뀌었다. 구체에서 나머지 여덟 형태로 가는 전환과 칼에서 구체로 돌아오는 전환의 평균을 비교했다. 43번째 프레임에 화면상 이동 벡터 변화량의 RMS는 6.958에서 0.412픽셀로 감소했다. 이전과 같은 조건에서 측정한 파도 최대 폭의 평균은 4.669에서 4.471로 4.2% 줄었다.
- 30·60·120Hz로 Play 모드 1,968프레임을 검사했다. 30번 모두 첫 프레임부터 목표 가중치가 증가했고 700ms에 정확히 완료됐다. 각 전환의 처음 10% 구간에서 진행량은 최대 2.12%, 끝 10% 구간에서는 최대 3.73%였다. 18번의 연속 재선택을 포함해 21회 입력 전후를 같은 시각에 비교했다. 정점 위치 변화는 최대 0.00000069 미만, 카메라 위치와 가중치 변화는 0이었다. 표면은 하나로 연결되어 있고 부피 상대 오차는 0.00000027 미만이었다. 열린 모서리, 퇴화 삼각형, 기본 배율 화면 이탈은 0건이었다.
- macOS Universal 빌드와 서명 검증을 통과했습니다. Apple M3 Pro에서 2번 키 전환, 3·5·9번 연속 입력, 마우스 드래그, R 시점 초기화, 1번 키로 구체 복귀와 Esc 종료를 확인했습니다. Intel Mac, Windows와 모바일에서는 실행하지 않았습니다.
- 빌드 오류와 에디터 콘솔 오류는 0건입니다. 기존 Unity 패키지의 ConvGeneric과 Sentis 셰이더에서 빌드 경고 345건이 발생했습니다. `Assets/Game`에서 발생한 빌드 경고는 없습니다. 독립 앱 로그에 오류나 예외가 없었고, 종료 시 스레드 정리 관련 메시지 11건이 기록됐습니다.
- 미리보기 두 편에서 총 1,650프레임과 실제 속도 영상의 스테레오 오디오 300,000샘플을 디코딩했습니다. 빌드가 자동으로 바꾼 프로젝트 설정을 복원했고 Play 모드와 자동 틱을 껐습니다.

## 2026-12-15 넓게 퍼진 파도가 다시 모이는 0.7초 가속 전환

- `SampleScene.unity`의 `WaterMorph`에 전환 시간 `Duration`과 Unity의 `AnimationCurve`인 `Progress`를 저장했다. 기본 0.7초 동안 정규화한 시간 t에 대해 진행률은 0.25t + 0.75t²이다. 시작과 끝의 기울기는 각각 0.25와 1.75다. 첫 프레임부터 새 형태로 향하며 0.35초에 목표 형태가 31.25% 반영된다. `WaterMorph.cs`가 이 값을 모양과 기울기, 카메라, 물결과 셰이더에 함께 적용한다.
- `WaterWaves.cs`에서 각 단면의 물을 얇은 파도로 내보내고 마루 끝을 접선 방향으로 휘게 했다. 마루가 접혀 들어오면서 뒤쪽에서부터 두께가 회복된다. 초안에서는 얇은 끝이 날카롭게 보여 마루 폭을 키우고 잔진동을 줄였으며 접히는 곡률을 조정했다. `SuspendedWater.shader`에서 잔물결 속도를 맞추고 `LakeAudio.cs`에서 약 0.35초와 0.62초에 두 물소리가 강조되도록 바꿨다.
- 동일한 시작 시점(시뮬레이션 0.48초)의 구체에서 여덟 목적 형태별로 60Hz 전환을 측정했다. 본체의 256단 중 중앙부 49~207단에서 각 둘레의 정점을 하나씩 건너뛰며, 15도 간격의 열두 방향으로 투영한 폭을 프레임별로 평균했다. 각 전환에서 이 평균이 가장 큰 순간의 값을 비교했다. 기존 빌드에서는 여덟 전환의 평균이 3.531, 새 빌드에서는 4.669로 약 32.2% 넓어졌다. 개별 폭은 모두 증가했으며 칼 전환은 3.344에서 4.505로 커졌다. 카메라 확대율과 무관한 물체 좌표 기준이다.
- Unity Play 모드에서 30·60·120Hz, 1,968프레임을 측정했다. 30번의 전환 모두 첫 프레임부터 움직이고 700ms에 완료됐다. 4등분한 시간별 진행량이 모두 증가했다. 전환 중 18번 형태를 바꾸며 21번의 입력 전후 상태를 비교했다. 같은 시각의 정점 위치 차이는 최대 0.00000048 미만, 카메라와 가중치 변화는 0이었다. 본체 부피는 4.1887893~4.1887914였다. 열린 모서리, 퇴화 삼각형, 기본 배율 화면 이탈은 0건이다. 실시간 표면 애니메이션으로 물의 부피를 보정하며 압력과 점성을 푸는 방식은 사용하지 않는다.
- Unity Play 모드에서 30·60·120Hz로 1,968프레임을 검사했습니다. 30번의 전환이 모두 첫 프레임부터 시작해 0.7초에 완료됐습니다. 전환 도중 18번의 재선택과 기본 배율에서 가로 및 세로 화면의 표시 범위를 확인했습니다. 화면 이탈, 열린 모서리, 면적이 0인 삼각형은 발견되지 않았습니다.
- macOS Universal 빌드와 서명 검증을 통과했습니다. Apple M3 Pro에서 2번 키 전환, 3·8·5·9번 연속 입력, 마우스 드래그, R 시점 초기화, 1번 아이콘으로 구체 복귀와 Esc 종료를 확인했습니다. Intel Mac, Windows와 모바일에서는 실행하지 않았습니다.
- `script recompile_status`, `script eval`, `build status`, `console status`로 검증했습니다. 게임 셰이더 컴파일 메시지, 빌드 오류, 에디터 콘솔 오류는 0건입니다. 기존 ConvGeneric과 Sentis 셰이더의 빌드 경고 345건이 남았습니다. 독립 앱 로그에는 오류나 예외가 없었고, 종료 시 스레드 정리 관련 메시지 11건이 기록됐습니다.
- 미리보기 두 편에서 총 1,650프레임과 실제 속도 영상의 스테레오 오디오 300,000샘플을 디코딩했습니다. 자동으로 바뀐 프로젝트 설정을 복원했고 Play 모드와 자동 틱을 껐습니다.

## 2026-12-15 원하는 형태로 즉시 뻗으며 파도가 차오르는 전환

- 기존 세로 낙하와 52% 대기 구간을 없앴다. `WaterMorph.cs`와 `LiquidSurface.cs`가 입력 직후부터 선택된 형상, 기울기, 화면 구도를 적용한다. `WaterColumn.cs`의 GUID를 유지해 `WaterWaves.cs`로 교체했다. 기본 길이는 `1.9 × Response`로 약 0.367초다. 60Hz 첫 프레임에 목표 가중치가 16.16%이며 120Hz에서 8.35%다.
- 하나의 연결된 메시에서 둘레 방향으로 마루가 불규칙하게 휘고 중앙에서 양끝으로 퍼진다. 마루 앞의 단면 두께를 얇게 조절하고 뒤에서는 파도가 접히면서 복원한다. 전체 부피는 매 프레임 보정하며 정밀한 점성·압력 계산은 하지 않는다. 중간에 다시 누르면 현재 정점과 파도를 보존한다.
- `SuspendedWater.shader`는 UV2에 전달한 마루와 물결 뒤의 세기로 반사광과 기포 밀도를 조절한다. 1차 검토에서 복귀 시 중앙 기포가 수평으로 늘어지는 현상을 발견하고 기포 좌표를 잔물결 이동과 분리했다. `LakeAudio.cs`의 전환음은 0.46초이며 가장 큰 물살을 0.115초 근처로 앞당겼다.
- Play 모드에서 1,232프레임, 개별 전환 21회, 재선택 36회를 측정했다. 60Hz에서 여덟 목적 형태 모두 첫 프레임의 정점 변위가 목적 형태 쪽을 향했다. 같은 시각의 재선택 전후 월드 정점 차이는 최대 0.00000069 미만이었다. 정점 32,642개와 삼각형 65,280개를 가진 본체의 연결 성분은 하나, 부피는 4.1887894~4.1887914였다. 열린 모서리, 퇴화 삼각형, 기본 배율의 화면 이탈과 잘못된 선택은 0건이다.
- 임시 촬영 스크립트는 첫 시도에 using 선언 순서 오류가 있어 수정하고 다시 검증했다. 이 스크립트는 프로젝트 소스에 포함되지 않는다. 게임 카메라로 실제 속도 750프레임과 ¼배속 720프레임을 촬영했다.
- macOS Universal 빌드와 코드 서명 검증을 통과했습니다. Apple M3 Pro에서 구체로 시작해 2번을 누르고 5·6·4·8·9번 키를 연속으로 눌러 9번으로 전환되는 것을 확인했습니다. 마우스 드래그, R 시점 초기화, 1번 아이콘으로 구체 복귀와 Esc 종료도 확인했습니다. Intel Mac, Windows와 모바일에서는 실행하지 않았습니다.
- Unity CLI의 `script recompile_status`, `script eval`, `build status`, `console status`로 검증했습니다. 게임 셰이더 컴파일 메시지와 빌드 오류, 에디터 콘솔 오류는 0건입니다. 기존 ConvGeneric 및 Sentis 셰이더 경고 345건이 빌드에 기록됐습니다. 앱 로그에는 오류나 예외가 없었고 종료 시 스레드 정리 관련 메시지 11건이 기록됐습니다.
- 두 영상의 총 1,470프레임과 실제 속도 영상의 스테레오 오디오 300,000샘플을 디코딩해 길이를 확인했습니다. 작업 시작 전의 프로젝트 설정과 씬을 보존했습니다. Play 모드와 자동 틱을 끄고 검증을 마쳤습니다.

## 2026-12-15 구체 자체가 쏟아지고 모이는 단일 표면 전환

- `WaterSpray.cs`와 별도 물막, 방울용 렌더러를 제거하고 기존 메타데이터를 유지한 `WaterColumn.cs`로 교체했다. `LiquidSurface.cs`가 같은 정점 32,642개를 사용해 원래 형태, 세로 물기둥과 최종 형태를 잇는다. 부피는 매 프레임 부호 있는 사면체의 합으로 보정한다. 실제 압력과 점성을 계산하지 않는 실시간 표면 모델이다.
- `WaterMorph.cs`에서 즉시 목표로 이동하던 스프링을 단계별 전환으로 교체했다. 기본 전환 길이는 `2.25 × Response`로 0.435초다. 처음 32.5% 동안 기존 윤곽을 풀고 52%가 지날 때까지 목적 형태의 표면을 생성하지 않는다. 이후 아래부터 위로 모이면서 선택한 윤곽과 기울기를 적용한다. 활의 줄은 목표 가중치가 84%를 넘을 때부터 보인다. `SuspendedWater.shader`에서는 물기둥의 흐름에 맞춰 잔물결을 아래로 보낸다.
- 전반부에 재선택하면 같은 물기둥을 유지하고 목적지만 바꾼다. 후반부에는 현재 정점과 화면 구성을 저장해 다음 흐름으로 연결한다. 36회 재선택 시험에서 같은 시간의 입력 직전과 직후 정점 위치 차이는 최대 0.00000025 미만, 회전 차이는 0도였다.
- 초안에서 하단 물이 지나치게 넓고 뾰족하게 퍼지는 현상을 발견해 하부의 물살과 단면 너비를 조정했다. Unity Play 모드 15·60·120Hz로 2,250프레임을 측정했다. 같은 시각의 구체에서 여덟 형태로 전환할 때 60Hz 10번째와 13번째 프레임의 물기둥 위치는 모두 일치했다. 13번째 프레임의 부피 중심은 원래 구체보다 약 0.98만큼 아래였다. 물 본체는 교체되지 않았으며 주변 물막이나 이른 활 줄 표시가 없었다.
- 120Hz에서 17~27번째 프레임에는 물기둥만 있었고, 49번째 프레임에 목표 형태의 가중치 95%를 넘었다. 이전 빌드의 95% 도달 시간 0.339초에서 이번에는 약 0.41초로 늦췄다. 별도 700프레임 검사에서 연결된 표면은 하나, 본체 부피는 4.1887895~4.1887910이었다. 열린 모서리, 퇴화 삼각형, 기본 배율의 화면 이탈은 0건이다. 숫자열 및 숫자패드를 포함한 입력 20개가 일치했다.
- 실제 속도 영상은 아홉 형태에 게임 소리를 더한 12.5초 분량이다. ¼속도 영상은 조작 표시를 숨기고 구체에서 칼로, 다시 구체에서 삼지창으로 전환하고 복귀하는 12초 분량의 무음 영상이다.
- macOS Universal 빌드와 코드 서명 검증을 통과했습니다. Apple M3 Pro에서 구체, 칼과 삼지창 전환, 하단 버튼 선택, 카메라 회전과 R 초기화, 구체 복귀와 Esc 종료를 확인했습니다. Intel Mac, Windows와 모바일에서는 실행하지 않았습니다.
- Unity CLI의 `script recompile_status`, `script eval`, `build status`, `console status`로 검증했습니다. 빌드 오류는 0건이며 기존 AI Inference 패키지의 셰이더 경고 345건이 남았습니다. 게임 셰이더에 컴파일 메시지가 없었고 독립 앱 실행 로그에는 오류나 예외가 없었습니다. 종료 시 스레드 정리 관련 메시지가 이전 빌드와 동일하게 11건 기록됐습니다.
- 자동으로 변경된 프로젝트 설정을 복구했습니다. 시작 씬인 SampleScene은 저장된 상태이며 Play 모드와 자동 틱을 끄고 검증을 마쳤습니다. 에디터의 최종 Console 오류는 0건이며 기존 Unity AI 계정 응답 지연과 패키지 경고가 남았습니다. 검증용 스크립트와 렌더링 중간 파일은 배포 프로젝트에서 제외했습니다.

## 2026-12-15 쏟아진 물이 다시 합쳐지는 전환

- 사용자가 공유한 Pinterest 물기둥 검색에서 [넓게 열린 물기둥](https://kr.pinterest.com/pin/1131951687606350969/)의 가느다란 끝과 [휘감기는 물살](https://kr.pinterest.com/pin/477381629272383268/)의 굵기 변화를 관찰했다. 원본 이미지와 외부 모델은 사용하지 않았다.
- `WaterSpray.cs`의 구면 방향 분사와 독립적인 포물선 운동을 제거했다. 변형 중인 물 본체에서 연속적으로 두 지점을 샘플링하고, 떨어지는 방향과 회전을 반영해 시간차로 물막 세 장을 펼친다. 두께가 0인 경계를 삼각형 단위로 잘라 앞뒤 면을 연결한다. 흐름이 끊기는 곳에서 구멍과 가닥이 생기고 가장자리의 작은 방울도 같은 물막 좌표를 따라 이동한다. 0.145초 이내에 다시 선택하면 진행 중인 물살이 새 모양을 따른다. 그 이후에는 한 차례 전환의 꼬리까지 함께 그린다.
- `WaterMorph.cs`와 `LiquidSurface.cs`에서 형태 전환 속도와 물살을 연동하고, 아래로 이동하는 두꺼운 부분과 좁아지는 부분, 하단 합류점의 짧은 파동을 계산한다. 기존 Response와 숫자키, 카메라, 스카이박스를 유지했다. 본체의 부피를 일정하게 보정한다. 물막과 방울은 별도 메시로 겹쳐 그리므로 본체와의 질량 교환, 점성, 입자 충돌을 물리적으로 풀지 않는다.
- `SuspendedWater.shader`의 작은 물결은 물막과 본체에서 중력 방향으로 이어진다. `LakeAudio.cs`는 0.62초 동안 이어지는 물소리와 두 차례의 약한 합류음을 합성한다. 배경음은 그대로다. 미리보기 두 편은 Unity 카메라로 렌더링했다. 12.5초짜리 보통 속도 영상에는 게임 음원을 넣었고 9초짜리 ¼속도 영상은 조작 표시와 소리를 뺐다.
- 첫 컴파일의 지역 변수 이름 충돌을 수정했다. 첫 물막 검사에서 좁아지는 끝의 삼각형이 겹치는 현상을 발견해 내부 지점 사이에 최소 간격을 두고 경계 보간을 조정했다. 수정 후 60Hz에서 칼 전환 0.2초와 0.4초, 삼지창 전환과 구체 복귀 0.2초의 물막 메시를 검사해 열린 모서리, 중복 모서리, 면적이 0인 삼각형이 모두 0개임을 확인했다.
- 15·60·120Hz로 구체→칼→삼지창→구체, 빠른 재선택 42회를 포함해 1,052프레임을 검사했다. 0.2초에 물막이 펼쳐졌고 0.72초에 남은 물막은 없었다. 잘못된 선택, 비정상 좌표와 인덱스, 대기 중 물막도 없었다. 초당 60프레임에서 구체→무기 8종과 칼→창 모두 21번째 프레임에 가중치 95%를 넘었다. 숫자열과 숫자패드를 포함한 입력 20개가 모두 일치했다. 별도 700프레임 검사에서 물 본체는 연결된 표면 하나, 부피 4.1887895~4.1887911을 유지했다. 열린 모서리, 퇴화 삼각형, 기본 배율의 화면 이탈은 없었다.
- macOS Universal 빌드와 코드 서명 검증을 통과했습니다. Apple M3 Pro에서 구체와 칼, 삼지창과 양날도끼, 하단 선택, 마우스 드래그와 우클릭, R 초기화, 구체 복귀와 Esc 종료를 확인했습니다. Intel Mac, Windows와 모바일에서는 실행하지 않았습니다.
- Unity CLI의 `script recompile_status`, `script eval`, `build status`, `console status`로 검증했습니다. 빌드 오류는 0건이고 기존 AI Inference 패키지의 셰이더 경고 345건이 남았습니다. 게임 셰이더에 컴파일 메시지가 없었고 독립 앱 실행 로그에는 오류나 예외가 없었습니다. 종료 시 스레드 정리 관련 메시지가 이전 빌드와 동일하게 11건 기록됐습니다.
- 자동으로 변경된 프로젝트 설정을 복구했습니다. 시작 씬인 SampleScene은 저장된 상태이며 Play 모드와 자동 틱을 끄고 종료했습니다. 에디터의 최종 Console 오류는 0건이며 기존 Unity AI 계정 응답 지연 및 패키지 경고가 남았습니다. 검증용 스크립트와 렌더링 중간 파일은 배포 프로젝트에서 제외했습니다.

## 2026-12-15 점성이 낮은 물 표현과 전방위 물보라

- Unity 6000.3.30f1과 기존 시작 씬을 유지했다. `WaterMorph`의 Response를 0.29에서 0.19333333으로 변경하고 물 전체의 탄성 반동을 제거했다. `LiquidSurface`의 큰 굴곡과 각도 흔들림을 줄이고 표면에 짧은 파동을 더했다. `SuspendedWater.shader`의 색 흡수와 정적인 기포를 줄이고 하늘의 굴절과 움직이는 잔물결을 강화했다.
- `WaterSpray`는 구면에 분산시킨 방향을 따라 변형 중인 표면에서 물보라를 내보낸다. 무기 전환 시 32개 방향에 5개씩 물방울 160개와 짧은 물줄기 16개, 구체 복귀 시 물방울 100개와 물줄기 10개다. 물줄기는 0.23초 안에 끊어지고 방울은 중력과 크기별 항력을 받는다. 최대 352개를 재사용한다. 본체의 부피를 보정하며 점성과 질량 전달은 시각적으로 근사한다. 배경음은 유지하고 전환음은 0.55초로 줄였다.
- 동일한 Play 인스턴스에서 초당 120회 계산하고 가중치 95% 도달 시점을 보간했다. 구체→칼과 칼→창 모두 이전 0.508243초, 변경 후 0.338936초로 비율은 1.49953이었다. 두 전환 모두 물보라의 초기 속도가 화면의 8개 각도 구간과 앞뒤 방향에 분포했다. 24회 연속 재선택 중 잘못된 형태와 가중치 오류는 0건이었다. 마지막 복귀 1.4초 뒤 물보라는 모두 사라졌다.
- 60Hz 검사에서 무기 8종 모두 21번째 프레임에 95%를 넘었다. 700프레임 동안 물 본체는 연결된 표면 하나, 부피 4.1887895~4.1887910을 유지했다. 열린 모서리, 퇴화 삼각형, 기본 배율에서 화면을 벗어난 프레임은 모두 0개였다. 숫자열과 숫자패드 등 20개 입력을 통과했다.
- macOS Universal 빌드와 코드 서명 검증을 통과했다. Apple M3 Pro에서 독립 앱의 초기 구체, 칼과 삼지창 전환, 물보라와 구체 복귀, 하단 선택, 우클릭과 드래그, Esc 종료를 확인했다. Intel Mac, Windows와 모바일은 실행하지 않았다. 기존 Unity AI Inference 패키지의 셰이더 경고 345건과 에디터의 기존 Unity AI 계정 응답 지연 경고가 있었다. 빌드와 독립 앱 로그에서 오류는 발견되지 않았다.
- 자동으로 바뀐 URP와 ProjectSettings 설정을 원상 복구했다. Play를 종료하고 자동 틱을 끈 뒤 SampleScene이 저장된 상태, 스크립트 컴파일 완료 및 Console 오류 0개를 확인했다. Unity CLI/Pipeline 1.0.1을 사용했다. 검증 코드는 프로젝트 소스에 포함하지 않았다.

## 2026-12-15 하늘 배경, 변형 가속과 물방울

- Unity 6000.3.30f1, URP 17.3.0, Input System 1.20.1을 유지했다. 시작 씬의 카메라를 Skybox로 설정하고 `OpenSky.mat`을 배정했다. `SkyLighting.hlsl`에서 방향별 하늘과 구름을 계산해 물의 반사와 굴절에도 사용한다. 기존 호수 텍스처와 수면 표현을 제거했고 카메라 자식은 조작 표시만 그리는 `Controls`로 바꿨다. 바닥은 없다. 위와 아래, 회전 후의 시야를 검사했다.
- `WaterMorph`의 Response를 0.56에서 0.29로 낮추고 전환 시 감쇠하는 탄성 운동을 추가했다. `LiquidSurface`의 부피 보정에 세로 신축도 포함한다. `WaterSpray`는 변형 중인 표면의 점을 골라 무기 전환 시 18개, 구체 복귀 시 8개의 입자를 시간차로 내보낸다. 최대 48개를 재사용하며 월드 좌표에서 중력과 항력으로 이동시킨다. 입자는 본체와 별도의 시각 효과다. 전환음을 1.5초에서 0.8초로 줄였다.
- Play 모드에서 60Hz로 목표 형태 가중치가 95%에 이르는 시간을 측정했다. 이전 계산식은 59프레임, 새 구체→무기 8종과 칼→창은 모두 31프레임이었다. 대기 시 입자 0개, 한 차례 전환 시 최대 18개, 마지막 입자 관찰 시점은 60프레임 이내였다. 16:9 및 9:16 투영에서 카메라 회전과 연속 전환을 포함한 700프레임을 추가로 검사했다. 물 본체는 연결된 표면 한 개, 부피 4.1887896~4.1887911을 유지했다. 열린 모서리와 기본 배율에서 잘린 프레임은 0개였다.
- 검증용 스크립트에서 MeshFilter가 없는 오브젝트에 접근한 예외를 TryGetComponent로 수정했다. 비활성 게임 뷰에 보낸 키 이벤트는 반영되지 않아 동적 입력 프레임에 가상 키보드 상태를 전달하는 방법으로 재검사했다. 숫자열과 숫자패드 1~9를 포함한 20개 입력을 모두 통과했다. 조작 표시 셰이더의 초기화 경고를 수정하고 물·하늘·조작 표시 셰이더의 컴파일 메시지가 모두 비었음을 확인했다.
- macOS Universal 빌드와 서명 검증을 통과했다. Apple M3 Pro에서 실행한 앱의 구체, 칼과 삼지창, 물방울, 하단 선택, 높은 각도에서 내려다보는 카메라와 R 초기화, Esc 종료를 확인했다. Intel Mac, Windows와 모바일에서는 실행하지 않았다. 기존 AI Inference 패키지 셰이더의 경고가 345건 있었으며 빌드 오류는 0건이다. 앱 로그에는 오류가 없었다.
- 빌드가 자동으로 바꾼 URP와 ProjectSettings 설정을 복원했다. 에디터에서 기존 Unity AI 계정 지연 경고가 재발했다. 도메인 재로드 시 Unity Pipeline이 중지되면서 진행 중이던 상태 조회에 대해 HttpListenerResponse가 닫혔다는 오류 두 건이 기록됐다. 같은 에디터에 재연결해 스크립트 컴파일 완료와 물, 하늘, 조작 표시 셰이더의 메시지 0건, Skybox 및 OpenSky 배정, SampleScene 저장과 Play 종료 상태를 확인했다. 검증 코드는 프로젝트 소스에 포함하지 않았다.

## 2026-12-15 아홉 가지 물 형태와 궤도 카메라

이전 구체·칼 버전의 키 설정을 교체했다. 1 구체, 2 칼, 3 창, 4 양날도끼, 5 망치, 6 대낫, 7 철퇴, 8 활, 9 삼지창이다. 숫자열과 숫자패드, 하단 아이콘을 사용한다. 0은 할당하지 않았다. 왼쪽 드래그로 좌우 360도, 상하 각 86도까지 돌리고 휠로 확대·축소한다. 시점은 놓은 위치에 유지된다. 화면의 좌우를 우클릭하면 45도, 상하를 우클릭하면 30도씩 움직인다. R 및 오른쪽 위 화살표로 초기화한다. H, M, Esc는 그대로다.

- Unity 6000.3.30f1, URP 17.3.0, Input System 1.20.1과 기존 `SampleScene`을 유지했다. `WaterForms.cs`에서 형태별 단면을 정의한다. `WaterMorph.cs`는 형태별 스프링의 위치와 속도를 유지해 도중에 전환할 수 있게 한다. 카메라는 물 중심을 돌고 투영 범위에 따라 거리를 조정한다. `Lake.shader`는 배경을 시점에 따라 옮기고 위아래로 하늘과 수면을 연장한다.
- `LiquidSurface.cs`에서 물 본체의 부피를 보정한다. 활의 가는 선은 양끝 내부에 연결한 LineRenderer로 시각화한다. 플레이 화면에서 활의 끝 부분과 철퇴 위에 겹치던 조작 표시를 수정했다. 동작은 시각적 변형에 한정하며 물리 충돌을 계산하지 않는다.
- Unity CLI/Pipeline 1.0.1에서 Play 모드로 전환해 키 입력과 9개 형태를 확인했다. 16:9 및 9:16 투영, 빠른 재선택, 회전과 복귀를 포함한 700프레임 동안 정점 32,642개와 삼각형 65,280개로 이뤄진 한 표면이 유지됐다. 열린 모서리, 퇴화 삼각형, 기본 배율에서 화면을 벗어난 프레임은 모두 0개였다. 부피는 4.1887896~4.1887911이었다.
- 첫 Mac 앱에서 자동 드래그로 시점 변화를 확인할 수 없어 포인터 좌표 차이로 회전을 계산하고 버튼을 놓는 시점의 움직임까지 반영했다. Play 진입 시 도메인 재로드로 한 차례 연결이 끊겼고 재접속했다. 에디터의 비활성 게임 뷰에서 단순 마우스 이벤트가 누락됐고, 임시 입력 설정 객체 복원 중 예외가 있었다. 입력 모드를 기본값으로 복원하고 게임 프레임의 동적 입력 처리 시점에 가상 마우스 상태를 전달해 다시 검사했다. 61.41도 회전, 안정된 후 각도 변화 0도, 확대, 초기화 오차 0도를 확인했다. 검증 스크립트는 프로젝트에 포함하지 않았다.
- macOS Universal 최종 빌드와 코드 서명 검증이 통과했다. M3 Pro에서 앱 창을 활성화해 구체와 칼의 왼쪽 드래그, 좌우 및 상하 우클릭 이동, 휠, R, 1과 2 전환, Esc 종료를 확인했다. 이전 빌드에서 우측 화살표, 9번과 하단 버튼도 확인했다. Intel Mac, Windows, 모바일은 실행하지 않았다.
- 최종 빌드 오류 0건, 기존 AI Inference 패키지의 Sentis 및 ConvGeneric 셰이더 경고 345건이다. 에디터의 기존 Unity AI 계정 응답 지연 경고가 재발했고 실행 로그에는 macOS TouchGestureResponder 경고 2건이 있었다. 입력 테스트에서 기능 문제는 관찰되지 않았다. 작업 시작 이후 새 Console 오류는 0건이다. 빌드 과정에서 자동으로 바뀐 프로젝트 설정과 URP 파일을 복구했다. Play 모드와 자동 갱신용 틱을 끄고 컴파일 완료, SampleScene 활성 및 미저장 변경 없음을 확인했다.

## 2026-12-14 공중의 물 구체와 칼 변형

Unity 6000.3.30f1, URP 17.3.0, Input System 1.20.1에서 기존 시작 씬 `Assets/Game/Scenes/SampleScene.unity`에 `Floating water`와 카메라 자식 `Lake at dawn`을 추가했다. 실행 시 1번은 칼, 0번은 구체다. 숫자패드와 하단 버튼도 지원한다. 좌우 드래그로 돌려 볼 수 있고 H는 조작 표시, M은 물소리, 독립 실행본의 Esc는 종료다.

- `Assets/Game/Scripts/WaterMorph.cs`가 방향을 바꿀 때도 감쇠 운동의 속도를 유지한다. `LiquidSurface.cs`는 고정된 삼각형 연결과 부피 보정을 사용한다. 이 방식은 두 형태를 연출하기 위한 표면 변형이며, 임의의 유체 충돌이나 입자 분리는 지원하지 않는다. `LakeAudio.cs`는 물소리를 합성한다.
- `Assets/Game/Shaders`의 SuspendedWater, Lake, LakeLighting, KeyHints와 `Materials`의 두 재질이 굴절, 반사, 기포, 수면과 키 표시를 그린다. 배경 `Textures/FirstLight.png`는 내장 이미지 생성 도구로 만든 새벽 호수 풍경이다. 카메라에 SMAA를 적용했다.
- Unity CLI/Pipeline 1.0.1의 `script recompile_status`, `editor status`, `job wait`, `capture game_view`, `script eval`로 컴파일과 플레이 중 프레임 진행, 숫자열 및 숫자패드 양방향 전환을 확인했다. 60Hz에서 왕복 및 도중 반전 603프레임을 측정했다. 정점 24,482개와 삼각형 48,960개가 한 표면에 연결돼 있고 열린 모서리가 없다. 부피 최솟값은 4.1887896, 최댓값은 4.1887910이었다.
- `build run`과 `build status`로 macOS Universal 빌드 성공을 확인했다. Apple M3 Pro에서 앱을 열고 최초 구체, 1과 0의 왕복 동작, 화면 버튼, 조작 표시 숨김과 복원, 음소거 표시, Esc 종료를 확인했다. Intel Mac, Windows, 모바일은 실행하지 않았다.
- 초기에 Metal 셰이더 예약어 충돌을 수정하고 재컴파일했다. 빌드 오류는 0개였으며 기존 AI Inference 패키지의 Sentis 및 ConvGeneric 셰이더 경고가 345개 있었다. 에디터에서 기존 Unity AI 계정 응답 지연 경고가 재발했다. 공용 설정을 복원하는 도중 도메인 재로드로 씬 조회가 한 차례 끊겼고, 같은 에디터에 다시 연결해 컴파일 완료와 Console 오류 0개를 확인했다. 빌드 및 검증에서 자동으로 생긴 URP와 ProjectSettings 변경은 제외했다. 플레이 모드를 종료하고 활성 씬을 저장했다.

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
