# 물 연출의 프레임 시간과 렌더링 비용

## 마른 지형에서 측정하기

바닥 수면과 저수 기능을 제거한 뒤에는 [현재 동작과 검증 결과](DEVELOPMENT_STATUS.md)를 기준으로 삼는다. [게임 씬](../Assets/Game/Scenes/InGameScene.unity)을 `DryCourtValidation`이라는 이름으로 복제해 그 씬만 재생한다. [MeasureWater](../Tools/Level/MeasureWater.cs)는 준비 150프레임 후 정지 240, 연속 분사 420, 분사와 이동 720, 종료 후 360프레임을 측정한다. [VerifySplashes](../Tools/Level/VerifySplashes.cs)는 같은 복제 씬에서 발걸음, 잔물결, 충돌과 흡수를 재생한다. 검사가 끝나면 재생을 중지하고 원래 씬을 연 뒤 임시 복제본을 지운다.

```sh
cd -P .
unity command --project-path "$PWD" --caller plugin --skill unity-pipeline --timeout 195 script run --file Tools/Level/MeasureWater.cs --entry MeasureWater.Main -- --timeout 150
unity command --project-path "$PWD" --caller plugin --skill unity-pipeline --timeout 225 script run --file Tools/Level/VerifySplashes.cs --entry VerifySplashes.Main --args '[60]' -- --timeout 180
```

## 수면이 있던 버전의 측정 기록

아래 내용은 수면 제거 전의 성능 기록이다. 여기에 나오는 하천과 저수 계산, `RunoffValidation` 검사 도구는 Git의 `15980be9` 시점에서 볼 수 있다. 입력 구간의 길이와 검사 조건이 달라 현재 측정치와 직접 비교하기 어렵다.

2026-12-30 · Unity 6000.7.0f1 · Apple M3 Pro · Metal

Mac 에디터에서 분사와 이동을 반복한 결과 16.67ms를 넘긴 프레임 비율은 변경 전 66.8%에서 최종 세 번을 합쳐 3.4%로 줄었다. 게임 시간을 고정하지 않은 별도 검사에서는 4.5%였고, 드물게 100ms를 넘긴 지연도 있었다.

[InGameScene](../Assets/Game/Scenes/InGameScene.unity)에서 쭈디가 쏜 물은 여전히 경사면을 흐르고, 낮은 곳에 고이며 호수에 닿으면 파문을 만든다. **2**로 분사하고 **WASD**로 이동한다. 점프·대시·회전은 **Space**·**Shift**·**1**이다. 물의 양과 운동을 결정하는 시간 간격은 유지했다. 강은 30Hz, 지면과 잔물결은 60Hz로 갱신한다. 입력, 게임 속도, 프레임 상한과 수직 동기 설정은 바꾸지 않았다.

## 구현과 화질 변화

- `RiverFlow`는 격자 경계마다 흐름을 한 번 계산한다. 두 칸은 같은 이동량을 반대 부호로 반영한다. 힘 계산, 적분, 유량, 수위 저장을 의존 순서대로 Burst 작업에 넘긴다. 분사한 물의 누적량은 기존처럼 배정밀도로 계산한다.
- `RunoffGrid`는 지면의 각 칸에서 네 방향의 이동량을 병렬로 계산한다. 물을 받는 칸이 새로 생기거나 여러 물줄기가 한곳에 합류할 때는 기존 순서대로 더한다. `RunoffSurface`는 젖은 칸이 2,048개 이상일 때 플레이어와 8m 넘게 떨어지고 화면 밖인 물막의 삼각형을 생략한다. 작은 웅덩이는 시야가 바뀌어도 전체를 그린다. 화면 밖에서도 물의 이동과 충돌, 저수와 배수는 계속된다. `ValleyRiver`는 강물을 계산하는 동안 물막의 삼각형을 만들고, 같은 프레임의 수위에 맞춰 정점과 표면 기울기를 갱신한다.
- `Runoff`와 WaterWake는 지면 약 148만 칸의 젖은 흔적을 담는 지도와 첫 파문 버퍼를 씬 로드 중에 준비한다. 이 때문에 첫 분사 전에는 약 7MiB를 더 사용한다. 물막이 커지면 삼각형 생성에서 정점 계산으로 바로 이어지는 작업을 예약하고, 파문과 거품을 계산하는 동안 실행한 뒤 렌더링 직전에 완료한다.
- `LakeSurface`는 원래의 삼각형 위치를 미리 계산하고 호수의 고정 정점은 한 번만 올린다. 가까운 삼각형의 한 변은 6등분에서 3등분으로 줄이고, 이동 중에는 다른 계산이 진행되는 동안 다음 영역을 준비한다. [WaterWake](../Assets/Game/Scripts/WaterWake.cs)는 독립된 파문들을 함께 계산한다. 물리 계산이 없는 프레임에는 같은 수면 이미지를 다시 올리지 않는다.
- [PC](../Assets/Game/Settings/PC_RPAsset.asset)는 내부 해상도 90%, [모바일](../Assets/Game/Settings/Mobile_RPAsset.asset)은 기존 80%다. [PC 렌더러](../Assets/Game/Settings/PC_Renderer.asset)는 Forward를 사용한다. SSAO, HDR, 실시간 그림자, 추가 조명, 카메라 후처리와 안티앨리어싱을 껐다. 키 안내, FPS 표시, 가려진 캐릭터 윤곽과 접지 음영은 유지했다.
- 수면(`ShallowBasin.shader`)은 화면 깊이를 따라 반사를 탐색하는 대신 하늘빛과 구름의 투영을 사용한다. 물기둥 깊이와 물결의 기울기로 PC 굴절을 근사한다. PC에서는 굴절에 필요한 절반 해상도 색상 복사를 남겼다. [공통 셰이더 분기](../Assets/Game/Shaders/SkyLighting.hlsl)에서 모바일·웹의 색상 복사 참조를 제외했다. 해당 품질 등급은 색상과 깊이 복사를 모두 생략한다. [물방울](../Assets/Game/Shaders/SuspendedWater.shader)은 작은 비말에서만 두 번의 굴절을 생략한다.
- 파문 격자(`ShallowBasin.cs`) 간격은 10cm를 유지하며 표시 범위는 PC 640×640에서 512×512, 모바일 480×480에서 384×384로 줄였다. [캐릭터 표면](../Assets/Game/Scripts/LiquidSurface.cs)은 32,642개에서 16,258개 정점으로 줄였다. [물줄기](../Assets/Game/Scripts/JetSurface.cs)의 단면은 24각에서 16각으로, 거품 자취(`RiverFoam.cs`)는 1,920개에서 864개로 줄였다. [분사](../Assets/Game/Scripts/WaterJet.cs) 직후의 보조 비말은 61개에서 32개로 줄이고, [WaterSplash](../Assets/Game/Scripts/WaterSplash.cs)에서 비말이 쌓일수록 추가 생성을 줄인다. 잔물보라는 성기고 먼 파문은 일찍 사라진다. 화면에 비친 물가와 그림자는 단순해지며 얇은 물줄기와 풀 가장자리의 계단 현상이 늘 수 있다.

## 동일한 입력으로 프레임 시간 비교

Unity 6000.7.0f1, URP 17.7.0, Input System 6.7.0, Unity Pipeline 1.0.1을 사용했다. Apple M3 Pro, macOS Metal, StandaloneOSX 대상, PC 품질, Game View 1091×611에서 측정했다. 실행 파일이나 휴대폰의 FPS를 나타내지 않는다.

1. 저장된 게임 씬을 임시 `RunoffValidation`으로 복사하고 단독으로 연다. 매번 깨끗한 복제 씬에서 시작한다. 기존 Profiler 기록을 보관하고 측정 구간에서는 녹화를 끈다.
2. Play 모드에 진입한다. macOS의 Unity 프로젝트 루트에서 `cd -P .`으로 실제 경로를 선택한 뒤 `unity command --project-path "$PWD" --timeout 175 script run --file Tools/Level/MeasureWater.cs --entry MeasureWater.Main -- --timeout 150`을 실행한다. [MeasureWater](../Tools/Level/MeasureWater.cs)는 임시 키보드와 비말 시드 291217을 쓰고 종료 시 원래 키보드, 난수 생성기, 시간 설정을 복원한다. 검사 후 Play 모드를 끝내고 원래 씬을 다시 연 뒤 검증용 복제본을 정리한다.
3. 게임 시간은 1/60초씩 진행한다. 준비 150프레임을 제외하고 정지 240, 연속 분사 420, 분사 중 이동·점프·대시·회전 720, 분사 종료 후 180프레임을 기록한다. 다음 입력 갱신까지 걸린 실제 시간을 `Stopwatch`로 잰다. p95는 프레임의 95%가 이 시간 안에 끝났다는 뜻이다. 60Hz 기준은 16.67ms다. 실제 경과 시간으로 한 검사는 별도다.

| 1,560프레임 | 중앙값(ms) | p95(ms) | p99(ms) | 16.67ms 초과 | 33.33ms 초과 | 최장(ms) |
|---|---:|---:|---:|---:|---:|---:|
| 변경 전 | 20.110 | 31.313 | 36.574 | 1042 | 39 | 125.579 |
| 변경 후 1회차 | 9.405 | 17.713 | 26.152 | 105 | 6 | 57.150 |
| 변경 후 2회차 | 8.799 | 15.371 | 20.352 | 45 | 0 | 29.772 |
| 변경 후 3회차 | 7.730 | 12.143 | 15.079 | 9 | 2 | 56.553 |

동일한 내부 계측을 사용한 변경 전 1회와 최종 3회다. 프레임당 시간의 중앙값은 53.2–61.6%, p95는 43.4–61.2% 감소했다. 16.67ms를 넘긴 비율은 66.8%에서 0.6–6.7%로 줄었다. 세 번을 합치면 4,680프레임 중 159회(3.4%)다. 분사하며 이동한 720프레임의 중앙값은 22.49ms에서 9.43–11.53ms, 호수 메시를 옮긴 24프레임은 30.60ms에서 10.44–11.23ms가 됐다. 세 번 모두 입력 프레임 누락 없이 시작점에서 약 32.3m 떨어진 지점에 도달했다. 실행별 최종 위치 차이는 약 1cm였다.

실행 중 호스트 부하와 에디터 상태가 달라졌다. 첫 변경 전 예비 실행은 비말 시드를 고정하지 않아 중앙값 16.80ms, p95 35.31ms, 16.67ms 초과 791회였다. 최종 코드 직전에는 동일한 복합 입력 세 번에서 16.67ms 초과가 11.7%였고, 실제 시간 검사에서는 분사를 끝낸 뒤 지면에 물이 남은 구간이 특히 느렸다. 버퍼와 작업 예약을 조정한 뒤 위 표처럼 다시 쟀다. 수치 차이 전부를 한 변경의 효과로 볼 수 없다.

저장소의 측정 도구는 비교에 쓰던 임시 계측에서 메시 수와 물방울 개수를 읽는 코드를 뺀 버전이다. 따로 한 번 실행해 1,560프레임, 이동 32.27m, 중앙값 8.24ms, p95 11.71ms, 16.67ms 초과 11회, 33.33ms 초과 0회를 확인했다.

## 실제 시간으로 진행한 검사

`Time.captureDeltaTime`을 0으로 두고 같은 순서의 동작을 한 번에 약 26초 동안 실행했다. 실제 시간에 맞춰 키 입력을 재생해 구간별 프레임 수와 이동 결과에는 차이가 있다. 녹화와 수직 동기는 껐고 게임의 프레임 상한은 기존 설정인 −1이었다.

| 회차 | 프레임 | 평균 FPS | 중앙값(ms) | p95(ms) | 16.67ms 초과 | 33.33ms 초과 | 최장(ms) |
|---|---:|---:|---:|---:|---:|---:|---:|
| 1 | 4066 | 156.4 | 5.44 | 13.317 | 119 | 17 | 83.794 |
| 2 | 3363 | 129.3 | 4.779 | 22.236 | 331 | 44 | 99.333 |
| 3 | 4042 | 155.5 | 5.648 | 12.476 | 66 | 5 | 104.124 |

전체 11,471프레임에서 16.67ms 초과는 516회(4.5%), 33.33ms 초과는 66회(0.6%)였다. 가장 긴 지연은 104.124ms였다. 2회차는 이동 중 분사 p95가 31.37ms, 분사 종료 후 38.55ms였다. 같은 장면에서도 시스템 부하에 따라 끊김이 남는다. 실제 시간 검사는 변경 후만 실행했다.

## 작업별 실행 시간

같은 복합 입력 후 작업별로 따로 호출해 걸린 시간의 중앙값을 쟀다. 변경 전 젖은 칸 32,540개, 변경 후 첫 실행 30,401개였다. 이 비용은 서로 겹치는 구간이 있어 합산하지 않는다.

| 구간 | 반복 | 이전(ms) | 이후(ms) |
|---|---:|---:|---:|
| 강 한 단계와 텍스처 갱신 | 140 | 5.05 | 1.21 |
| 지면의 물 이동과 메시 갱신 | 100 | 18.83 | 3.88 |
| 지면 메시 갱신만 | 60 | 13.77 | 1.91 |
| 호수의 정밀 영역 이동 | 24 | 11.86 | 1.95 |
| 캐릭터 표면 변형 | 100 | 1.13 | 0.55 |

최종 코드에서 위 구간은 준비 후 메인 스레드의 `GC.GetAllocatedBytesForCurrentThread` 증가량이 각각 0바이트였다. 네이티브 버퍼와 에디터 전체 할당은 이 값에 포함되지 않는다. 이동 경로의 최대 호수 삼각형 수는 387,451개에서 145,324개로 줄었다.

## Profiler로 확인한 원인

에디터에서 정지한 채 분사하는 장면을 변경 전, 최적화 도중, 마지막 변경 후 각각 240프레임씩 별도로 녹화했다. CPU, GPU, Rendering, Memory 모듈을 켜고 호출 스택 기록은 껐다. 0번을 제외한 1–239번과 녹화의 시작·종료 영향을 줄인 공통 구간 20–234번을 비교했다. 임시 녹화 파일은 순서대로 `base-jet.data`, `opt-jet.data`, `v9-jet.data`다. 이 결과에는 에디터 UI와 녹화 비용이 포함된다.

- 변경 전 32번 프레임의 Main Thread에서 `Shallows`의 `MonoBehaviour`가 12.195ms 중 6.502ms를 직접 사용했다. 경로는 `EditorLoop/Application.Tick/Application.UpdateScene/UpdateSceneIfNeeded/UpdateScene/PlayerLoop/UpdateScene/PreLateUpdate.ScriptRunBehaviourLateUpdate/LateBehaviourUpdate/Assembly-CSharp.dll!WhatWaterBecomes::ValleyRiver.LateUpdate() [Invoke]`다. 사용자 스크립트 마커에 별도 설명은 없고 상위 마커는 렌더링 전 실행하는 LateUpdate를 뜻한다. 여기서 강, 지면, 파문을 계산하고 메시와 텍스처를 올린다. 202번 프레임에는 자체 시간이 10.848ms였다.
- 같은 경로의 `WaterSplash.LateUpdate()`는 `Breaking water`의 `MonoBehaviour`다. 210번 프레임에서 자체 2.578ms, 자식 `Mesh.RecalculateNormals` 0.828ms였다. 캐릭터와 비말의 기하 밀도를 낮춘 근거다.
- 변경 전 상위 지연 프레임은 CPU로 분류됐다. 1번은 57.779ms로 메모리 정리와 에디터 작업이 컸다. 226번은 27.151ms 중 `PlayerLoop/UpdateScene/TimeUpdate.WaitForLastPresentationAndUpdateTime/GarbageCollector.CollectIncremental/GC.Collect` 자체가 6.175ms였다. 녹화 중 발생한 초기화와 에디터의 GC까지 모두 물 계산 시간으로 볼 수는 없다.

중간 측정에서는 지면 흔적 텍스처가 처음 생성된 81번 프레임에 `ValleyRiver.LateUpdate` 자체 시간이 35.911ms까지 늘었다. 이 프레임에서 메모리 할당도 기록됐다. 150번 프레임은 109.447ms 중 `EditorLoop/Application.Tick/RepaintAllProfilerWindows/UnityEditor.CoreModule.dll!UnityEditor::ProfilerWindow.RepaintAllProfilerWindows() [Invoke]/ProfilerModule.Update` 자체가 54.833ms였다. Profiler 창을 다시 그리는 작업이다. 이 녹화의 중앙값은 30.444ms, p95는 58.376ms로 변경 전보다 느렸다. 에디터를 포함한 같은 환경에서도 부하에 따라 크게 달라지는 사례다.

| Profiler 측정 | 변경 전 | 최종 |
|---|---:|---:|
| 1–239번 CPU 프레임 중앙값 / p95 | 12.195 / 19.295ms | 7.553 / 9.995ms |
| 1–239번 중 16.67ms 초과 | 23회 | 2회 |
| 20–234번 CPU 프레임 중앙값 / p95 | 12.147 / 16.091ms | 7.452 / 9.047ms |
| Render 드로우 콜 / SetPass 중앙값 | 148 / 101 | 94 / 73 |
| Render 삼각형 / 정점 중앙값 | 780,468 / 464,938 | 335,279 / 231,290 |
| 메인 스레드 ValleyRiver 평균 자체 / 자식 포함 시간 | 4.606 / 4.618ms | 1.968 / 2.542ms |
| 메인 스레드 WaterSplash 평균 자체 / 자식 포함 시간 | 1.075 / 1.533ms | 0.691 / 0.943ms |

최종 녹화의 40번 프레임에서 같은 `Shallows`의 `ValleyRiver.LateUpdate` 자체 시간은 1.941ms, 236번에서 최대 4.982ms였다. 작업 스레드에서 동시에 실행한 시간은 메인 스레드 자체 시간에 포함되지 않는다. 233번에서 이 함수의 `JobHandle.Complete/WaitForJobGroupID`가 0.502ms를 사용했다. 같은 프레임의 Worker 5에서 `RiverFlow:Store (Burst)`가 0.652ms 동안 유량을 수위에 반영했다. 1–239번에서 `ValleyRiver`와 `WaterSplash`의 LateUpdate에 기록된 GC 할당은 각각 0바이트였고, 에디터를 포함한 전체 프레임의 GC 할당 중앙값은 15,777바이트에서 15,725바이트로 바뀌었다. UI Toolkit의 별도 드로우 콜과 정점 중앙값은 두 녹화 모두 1회와 16개였다.

최종 녹화에서 16.67ms를 넘긴 두 프레임은 모두 CPU로 분류됐다. 1번은 `GameView`의 `GameView.Render/UIR.DrawChain` 자체가 12.464ms, 11번은 `ProfilerModule.Update` 자체가 5.289ms였다. 20–234번은 모두 16.67ms 안에 끝났다.

GPU 병목은 판단할 수 없었다 [unavailable — Metal에서 `SystemInfo.supportsGpuRecorder`가 false였고 GPU 모듈을 켜도 패스별 마커가 없었다]. `profiler_summary`의 GPU 시간 중앙값은 변경 전 3.613ms, 최종 5.492ms로 표시됐지만 최종 239프레임 중 4개는 값이 없었고 80개는 프레임 시간보다 길었다. 특히 144번은 CPU 8.018ms에 GPU 21.403ms로 표시돼 GPU 분류를 신뢰할 수 없다. 표의 Render 수치는 그린 항목 수를 측정한 값이다 [measured — Rendering 모듈의 카운터]. GPU 시간 단축으로 환산하지 않았다. GPU 병목을 더 판단하려면 대상 기기에서 GPU 프레임을 캡처해야 한다.

## 게임 동작 확인

- [VerifyValley](../Tools/Level/VerifyValley.cs)에서 44,129칸이 연결되고 16개 흐름 구간에 모두 도달했다. `VerifyLake`는 첫 충돌 12프레임, 3m 지점 30프레임, 중심 진폭 0.1879m에서 0.0112m로 감쇠했다. `VerifyLake.Spill(30)`에 9.6m³를 넣자 호수에 9.56394m³, 지면에 0.03606m³가 남았다.
- `VerifyRunoff`의 중간 버전 검사에서 웅덩이와 호수의 합계가 한 번 허용 오차를 넘었다. 화면에 그려진 메시로 추정하는 검사다. 저장된 격자를 따로 네 번 합산한 결과 11.472002m³가 유지됐고, 카메라 뒤에 남은 얕은 물은 메시에서 제외됐다. 작은 웅덩이의 시야 선별을 없앤 뒤 원래 검사 기준으로 다시 통과했다. 분사량 4.536m³ 중 4.50269m³가 호수에 도달하고 0.03331m³가 경사면에 남았다. 23,896개 표본에서 지형과의 최소 간격은 0.01067m였다. 착지 때 중심 수심이 0.458m에서 0.004m로 줄었다가 0.456m로 회복됐다.
- 시야 판정을 제외한 삼각형 생성 규칙은 별도 계산으로 4×4칸의 젖음 조합 65,536가지를 전수 비교했다. 물이 닿은 사각형을 빠짐없이 한 번씩 만들었다. 비말 시드를 291217, 1, 37로 고정한 별도 재현도 모두 통과했다. 첫 배수 직후 그려진 수량과 격자 수량은 소수점 여섯 자리까지 일치했고, 웅덩이 검사 중 차이는 최대 0.001876m³였다.
- `VerifyExchange`는 15·30·60·120fps의 게임 시간 간격에서 공중과 경사면, 호수를 오가는 물의 양을 검사했다. 네 경우 모두 통과했고 수량 오차는 최대 9.147×10⁻⁷m³였다. `VerifyExchange.Flood`에서 6곳에 60초간 864m³를 붓고 35초 더 관찰했다. 지면 최대 396.017m³, 95초에 호수 665.415m³와 지면 198.585m³로 최대 오차는 1.660×10⁻¹¹m³였다. 이 검사는 수량과 안정성을 본다. 120fps 성능 달성을 뜻하지 않는다.

## 검증 환경과 한계

- `script recompile_status`, `editor status`, `console status`, `console get --level warn --tail 20`을 확인했다. 씬 복제본에서 `script run`으로 위 검사를 돌리고, `capture game_view`로 물줄기·물보라·호수·지형·키 안내를 확인했다. Metal에서 주요 셰이더 7종은 지원 상태였고 컴파일 메시지는 없었다.
- 작업 전부터 Pipeline 이력에 오류 20개와 경고 1,185개가 있었고, 현재 콘솔은 오류·경고가 각각 0개였다. 중간 검사 중 자동 녹화가 512MiB 버퍼 한도를 넘어 Profiler가 정지한 경고가 한 번 있었다. 성능 비교는 녹화를 끄고 다시 수행했고, 녹화는 비교용 240프레임으로 제한했다. 버퍼 한도는 그대로 두고 녹화 설정은 복원했다. 평소 편집기에서 플레이만 할 때는 Profiler의 녹화가 꺼져 있는지 확인하면 이 부하를 피할 수 있다.
- 씬 복제본과 해당 `.meta`는 삭제했다. 원래의 `InGameScene`과 Main Camera 선택을 복원했다. Play 모드는 종료했고 자동 틱 설정은 바꾸지 않았다. 기존 Profiler 기록은 별도로 저장했다가 2,000프레임을 다시 불러왔다. 모든 분석 세션을 닫았다. 플레이어 빌드와 Android·iOS·WebGL 실기 검사는 진행하지 않았다.
- 확인에 사용한 Unity Pipeline 1.0.1의 로컬 문서는 `connectivity.md`와 `commands/` 아래의 `editor-lifecycle-and-observability.md`, `assets-and-files.md`, `scenes.md`, `scripts.md`, `build-and-compilation.md`, `runtime.md`, `wait.md`, `capture.md`, `profiling-and-memory.md`다. 녹화는 `diagnostics profiler_record`, 분석은 `profiler_session`, `profiler_summary`, `profiler_markers`, `profiler_frame`, `profiler_sample`, `profiler_counters`로 진행하고 `profiler_close`로 마무리했다.
