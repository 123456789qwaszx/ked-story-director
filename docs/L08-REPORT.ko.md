# L08 Director 완료 보고

2026-12-25 · ked-story-director · dev · 기준 `0ded51e5d9935446553be9fca4cf416b4650063a` · 공통 자료 L08-4A~D 1.0

## 담당 범위와 변경 파일

- `KedProject`, `ProjectFolder`, `ProjectStore`, `StoryFile`, `ProjectManifestJson`, `JsonSupport`, `ProjectDiskStamp`에서 제작 명세와 고정 원고 경로, 판 ID 및 경로를 검사한다.
- `DirectorSave`, `ExportDelivery`, `ExportDestinations`, `Chapter*`에서 작업 사본, 시작 노드, 진행 및 대사 출력, 지문 확인, 교체와 복구를 처리한다. 조회나 편집 중에는 출력하지 않는다.
- `App`, `MainWindow.*`, `AuthoringSession`, `WorkspaceSave`, `WorkspaceWire`, `StudioModule`, 뷰와 한영 리소스에서 원고 선택 및 외부 출력 설정을 제거했다. 직접 Player를 찾고 실행하던 `PlayerLink`와 `PlayerOutside`를 제거했다. F6은 Workbench에서 사용한다.
- 두 테스트 프로젝트와 견본 경로를 갱신했다. 구형 복제 대상과 독립 Player 전용 테스트는 제거하고 L08 저장·합성 및 파이프 테스트로 교체했다. `tools/Test-L08Compose.ps1`은 실물 CLI 검증용이다.
- [파일 목록과 출력 지문](L08-evidence.txt)에 변경 파일과 측정값을 기록했다. 작업 전 로컬 변경은 없었다. 다른 저장소 및 공통 자료에는 쓰지 않았다.
- 구현·회귀 테스트·견본·검증 도구 커밋은 `cfa00d2988309acb598e4245e6aae14a543ffcb1`이다. 변경 파일 목록은 커밋 직전 상태를 기준으로 기록했다. 고정 버전과 릴리스는 변경하지 않았다.

## 검증 결과

Windows · PowerShell 7.6.9 · .NET SDK 10.0.302 · 저장소 루트에서 실행했다. 공통 자료는 형제 저장소의 `../ked-launcher/docs/L08`에 있다.

| 검증 항목 | 입력·명령 및 환경 | 기대 결과 | 실제 결과와 증거 | 판정 |
|---|---|---|---|---|
| 공통 자료 검사 | `pwsh -NoProfile -File ../ked-launcher/docs/L08/Test-L08.ps1` | 고정 입력 전부 통과 | 스키마, CLI 17건, 화면 응답 9건, 견본 4종, PASS L08-4C, 종료 0 | 통과 |
| 기존 빌드와 회귀 | `dotnet test VnTool.sln -c Release --no-restore -m:1 -p:UseSharedCompilation=false` | 두 프로젝트 성공 | Vn.App.Tests 886건, Vn.Authoring.Tests 952건, 합계 1,838건, 실패·건너뜀 0, 종료 0 | 통과 |
| Debug | `dotnet build src/Vn.App/Vn.App.csproj -c Debug -m:1 --artifacts-path artifacts/debug-check --source "$HOME/.nuget/packages" -p:UseSharedCompilation=false -p:NuGetAudit=false` | 경고·오류 없음 | 로컬 캐시에서 Debug 의존성 복원 후 경고 0, 오류 0, 종료 0 | 통과 |
| 최초 작성 | empty 사본과 동일한 빈 제작 명세를 사용한 시작 창 테스트 | 조회 시 무변경, 최초 작성만 허용 | empty 조회 결과 명세 하나 유지. 첫 챕터·카드 생성, 재열기, 중복 생성 및 기존 재생본 보호 확인 | 통과 |
| 새 계약 | `KedProjectTests`에서 한글·공백 임시 경로에 복사 후 첫 줄을 ‘새 문장’으로 변경 | 목차와 진입점, 원고 재열기, 지문 대조 | dialogue 1개, classic 2개, cycle 8개. classic의 순서는 z_depart, a_arrive이고 별도 시험에서 시작점만 a_arrive로 이동 | 통과 |
| 손상·실패·복구 | 외부 Yarn 수정·누락, 중복 기록 키, 상위 경로, 명세 변경, 합성기 누락, 목차 잠금 | 원본 및 직전 결과 유지 | 저장 전후 파일 목록과 SHA-256 비교. 마지막 연출 삭제는 확인 전 차단하고 확인 후 대사로 복귀 | 통과 |
| Workbench 대역 | `StartPathTests.WorkbenchExportWritesOnlyTheBoundCopy`, `WorkspaceWireTests` | 임시 사본에만 출력, 잘못된 리비전·중복 요청 거부 | 실제 로컬 파이프에 대역 호스트를 연결해 원본 ‘원문’, 사본 ‘변경’ 확인 | 통과 |
| Tools 실물 연동 | `pwsh -NoProfile -File tools/Test-L08Compose.ps1 -St ../ked-story-tools/src/St.Cli/bin/Debug/net10.0/st.exe` | 변경한 대사와 두 명령 유지, 두 번째 장면 그대로 | Composed, 게임 Yarn 1개 갱신, 종료 0. shot_reset_all, shot_zoom, demo_001 및 두 번째 Yarn의 원본 지문 확인 | 통과 |
| 전체 제품 | Launcher·Workbench 실물, Unity Player, 배포 ZIP | 세션 전환과 실제 재생 검증 | 후속 저장소의 L08 연결과 패키지가 필요하다. 공통 참조 검사 결과는 제품 검사와 구분한다. | 미실행 |

초기 샌드박스 실행에서 화면 캡처 쓰기 및 로컬 파이프가 제한되어 일반 권한으로 재실행했다. 중간 실행의 잠금 오류는 대상 경로를 포함한 IOException으로 통일했다. 기존 ChapterSheetEditTests 클릭 영역 검사는 한 차례 실패한 뒤 테스트 수정 없이 최종 실행에서 통과했다.

## 인계 사항

1. Launcher는 제작용 `ked-project/2` 명세를 발급한다. 열기에는 `StoryDirector.exe "<루트>\story\project.vnproject.json"`, 최초 작성에는 `StoryDirector.exe --create-manuscript "<루트>\story\project.vnproject.json"`을 사용한다. GUI 앱은 편집 창을 유지한다. 저장 완료는 프로세스 종료로 통지하지 않는다.
2. Workbench는 원고 절대 경로와 `KED_WORKSPACE_SESSION`을 전달한다. 기존 WorkspaceCall v1을 사용한다. Director가 세션 키에 `-save`를 붙인 채널로 role `save`, command `save` 또는 `preview`, value 선택 줄 ID, 증가하는 revision, 50초 기한을 보낸다. target은 Windows 대문자 정규화 경로의 SHA-256이다.
3. 호스트는 명세와 원고, 연출, 재생본, 두 출력 기록을 포함한 사본을 `.ked/<작업 GUID N>/copy/`에 준비한다. 원래 세션의 role `writer`, command `export`, value 작업 GUID, 같은 revision과 저장 기한 이내의 deadline을 전달한다. 응답은 `completed` 또는 `rejected`다. 같은 요청 ID 재전송은 `duplicate`다. 실패한 사본은 폐기한다.
4. Director는 `story/exported/*.progression.json`, `story/exported/yarn/*.yarn`, `game/script/index.json`, `game/script/*.progression.json` 및 `story/exported/.delivered.json`을 만든다. 연출이 없을 때만 최종 Yarn도 기록한다. 연출이 있으면 호스트가 사본에서 `st compose "<사본>\story\staging" --json --utf8`을 한 번 호출한다. 최종 Yarn 전체와 `story/staging/.composed.json` 검증, 원본 재대조, 반영과 동기화 기록은 호스트가 맡는다. 저장 성공 응답은 `saved`, `review`, `sent`, `shown`, `previewFailed` 중 해당 값이다.
5. **연동 합의 필요** 공통 문서가 최초 생성 플래그와 작업 사본 하위 경로를 지정하지 않아 위 값을 Director에서 정했다. 조사 시 Launcher의 구형 생성 호출과 Workbench의 구형 사본 경로가 남아 있었다. 실제 호출부를 맞추고 왕복 검증해야 한다. Tools 검증은 로컬 Debug CLI로 수행했다.
6. 독립 실행 시 저장 도중 예외는 역순으로 복구한다. 프로세스 강제 종료 뒤 `.ked/director-recovery`가 남아 있으면 열기와 저장을 차단한다. 해당 폴더의 `changes.json` 및 이전 파일과 현 상태를 비교해 수동 복구해야 한다. 전원 차단과 macOS 실행은 미검증이다.
7. `rg`로 src, tests, samples, README에서 구형 선택 경로·인수와 외부 대상 설정을 검색했다. `stories/`, `game/story`, `runtime.target.json`, `compose.json`, `--story`, `--target-story`, `--target-id`, `--create-story`, `--init-story`, `PlayStory`, `.ked-cast-` 실행 경로는 남지 않았다. 기존 설계·사용 설명서 7개에는 이전 버전 설명임을 표시했다. StoryProject, StoryFile, 도구명 및 내부 원고 직렬화 시험용 파일명은 유지했다.
8. 공통 견본 위치를 바꾸려면 `L08_FIXTURES`에 fixtures 디렉터리를 지정한다. 공통 견본 부재 시 해당 통합 시험은 건너뛴다. `L08_EVIDENCE`에 기존 디렉터리를 지정하면 세 견본의 저장 직후 파일 목록과 지문을 남긴다.
