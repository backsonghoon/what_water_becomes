# WhatWaterBecomes 작업 경로

이 저장소는 SourceTree에서 여는 작업 폴더다. 새 로컬 채팅에서도 같은 파일을 직접 수정한다. 먼저 [Unity 개발 지침](WhatWaterBecomes/AGENTS.md)을 읽는다.

1. `git rev-parse --show-toplevel`과 `git status --short --branch`로 실제 저장소와 기존 변경을 확인한다. 사용자가 별도 작업 공간을 요청하지 않으면 현재 작업 폴더를 유지한다.
2. Unity 프로젝트는 저장소 안의 `WhatWaterBecomes/`다. macOS에서는 `cd "$(git rev-parse --show-toplevel)/WhatWaterBecomes"` 후 `pwd -P`로 실제 경로를 구한다. Unity CLI의 `--project-path`에 이 경로를 지정하고 열린 에디터의 프로젝트와 대조한다. 백업, ZIP, 빌드에서 소스를 덮어쓰지 않는다.
3. 게임 변경은 이 프로젝트의 `Assets/`, `Packages/`, `ProjectSettings/`에 저장한다. 사용자 편집을 보존하고 이번 작업으로 바꾼 씬과 에셋은 디스크에 저장한다. 에디터가 열려 있으면 Unity 개발 지침에 따라 변경된 에셋을 새로고침하고 임포트와 컴파일 결과를 확인한다.
4. 완료 전에 `git status --short --untracked-files=all`로 새 파일과 `.meta`까지 확인한다. 예상한 변경이 빠지면 경로와 `git check-ignore -v` 결과를 점검한다. 별도 요청이 없으면 스테이징, 커밋, 푸시를 하지 않는다.
