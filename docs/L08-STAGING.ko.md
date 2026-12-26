# L08 Director 후속 검증 보고

2026-12-26 · ked-story-director · dev · 기준 `3a31e93356788171ee1714d84e5a507d0e17744f` · 공통 L08-4A~D 1.0 (Launcher 자료 커밋 `d167039`)

미커밋 변경의 추천 메시지는 `Exclude retired staging and protect verified Director outputs on removal`이다.

## 담당 범위와 변경 파일

- `KedProject.cs`와 `ExportDelivery.cs`에서 연출 판정을 통일했다. 기존에는 staging 바로 아래 Yarn 하나만 있어도 합성했으므로 보관본만 남아도 마지막 연출 제거 확인을 건너뛰었다. 이제 확장자와 보관 접미사를 대소문자 구분 없이 검사한다. 보관본은 복사와 지문 대조 대상에 남긴다.
- `WorkspaceSave.cs`, `MainWindow.axaml.cs`, `AuthoringSession.cs`, `DirectorSave.cs`에서 삭제 승인과 실제 저장 사본의 합성 기록을 대조한다. 합성기가 연출 원본이나 보관본을 바꾸면 단독 저장도 거부한다.
- `ProjectStore.cs`는 이전 목차의 판 목록에서 빠진 도구 생성 파일만 정리한다. 예전에는 목차에 없던 사용자 복사본도 이름이 `sf_12345678.vnstory.json` 같은 형식이면 삭제 대상이었다. 새 판과 미등록 파일이 충돌하면 쓰기 전에 중단한다.
- `StartPathTests.cs`, `KedProjectTests.cs`, `StaleStoryFilesTests.cs`와 `tools/Test-L08Staging.ps1`에 회귀 검사를 추가했다.

## 데이터 손실 검사

아래 파일 수는 Classic 기준이다. Cycle에서는 목차 1개, 진행 8개, Yarn 8개를 검증했다. Cycle 연출 추가 시 단독 사본에 game/cycle/schedule.json이 없어 Tools가 거절하는 현상을 재현했다. DirectorSave에 일정 복사와 변경 거부를 추가했다. 모든 단계에서 원래 일정과 지문이 같았다.

| 상태 | 저장 결과와 확인한 보호 동작 |
|---|---|
| 처음 저장, 활성 연출 없음 | Director가 목차 1개, 진행 2개, 대사 Yarn 2개의 지문을 .delivered.json에 기록했다. |
| 연출 추가 및 수정 | Tools가 최종 Yarn 2개를 .composed.json에 기록했다. .delivered.json에는 목차와 진행만 남았다. z_depart_room의 확대 값이 2에서 3으로 바뀌었고 a_arrive_room 지문은 유지됐다. |
| 마지막 연출 제거 또는 보관 전환, 승인 전 | 두 방식 모두 StagingRemovalException으로 중단했다. 원고, 재생본, 보관본과 출력 기록의 지문이 유지됐다. |
| 승인 후 | 순수 대사로 두 Yarn을 교체하고 .composed.json을 제거했다. .delivered.json의 5개 항목이 실제 출력의 이름 및 SHA-256과 일치했다. |
| 보관 파일만 남은 상태에서 다시 저장 | 합성 호출과 추가 승인 없이 대사만 저장했다. 보관 원본의 내용이 유지됐다. 빈 합성 기록과 구문이 잘못된 보관본도 별도로 검사했다. |
| 손상 및 실패 | 승인 뒤 바뀐 기록, 외부 수정된 재생본, 양쪽에 나뉜 Yarn 소유 기록을 거부했다. Windows에서 .composed.json 삭제를 잠근 채 승인한 경우 앞서 반영한 파일도 복구됐다. |

## 단일 원고 진입점 점검

작품 루트와 ked-project.json은 고정된 story/project.vnproject.json으로 연결한다. Workbench는 원고 목차를 직접 전달한다. 열기 전에 상위 폴더 표기를 정규화하던 처리를 제거했다. 최근 프로젝트 복원도 같은 검증을 적용한다.

src, samples, tests, README.md에서 `stories/`, `game/story`, `--story`, `--target-story`, `--target-id`, `--create-story`, `--init-story`, `runtime.target`, `compose.json`, `.ked-cast-`, `PickKedStory`, `StoryOf(` 검색 결과는 0건이다. 저수준 ProjectStore의 다른 목차 감지는 삭제 방지용이다. 일반 앱 진입점은 추가 목차가 있으면 열기를 거부한다. 단위 테스트용 직접 저장과 조건부 StudioModule의 StoryFolder는 원고 선택에 쓰이지 않는다.

## 검증 결과

| 검증 항목 | 입력·명령 및 환경 | 기대 결과 | 실제 결과와 증거 | 판정 |
|---|---|---|---|---|
| 공통 자료 검사 | `pwsh -NoProfile -File ../ked-launcher/docs/L08/Test-L08.ps1` | 공통 견본 일치 | empty, dialogue, classic, cycle, L08-4C PASS | 통과 |
| 기존 빌드와 회귀 테스트 | Windows, .NET SDK 10.0.302, `dotnet test VnTool.sln -c Release --no-restore -m:1 -p:UseSharedCompilation=false` | 실패 및 건너뜀 0 | 앱 887개, 원고 959개 통과 (artifacts/l08-final.log). Cycle 일정 반영 뒤 앱의 StartPathTests 12개 재통과 (artifacts/l08-start.log) | 통과 |
| 새 계약 | `pwsh -NoProfile -File tools/Test-L08Staging.ps1` | 같은 원고·출력 및 기록 | Classic과 Cycle 각각 10단계에서 story와 game 파일별 지문 일치. 호스트 전용 .ked-sync.json은 별도 검사 | 통과 |
| 손상·실패·복구 | KedProjectTests, StaleStoryFilesTests | 실패 시 변경 없음 | 잠금 복구, 외부 변경, 승인 만료, 미등록 판 보존 | 통과 |
| 다른 제품과 실물 연동 | 위 스크립트와 `tools/Test-L08Compose.ps1 -St ../ked-story-tools/src/St.Cli/bin/Debug/net10.0/st.exe` | 저장 및 재합성 | Kwb.Core StorySync.Save와 ComposeWorkspace, 실제 Tools CLI로 검사. 대사 수정 후 명령과 줄 ID 유지 | 통과 |

## 인계 사항

Director Release 빌드 후 위 명령을 저장소 루트에서 실행한다. Workbench Release Kwb.Core와 Tools Debug st.exe가 필요하다. 다른 빌드는 -Workbench와 -St로 지정한다. 검사 사본은 `artifacts/L08 연출 a0b5565660e64b609cf3b1986ea763e0` (Classic), `artifacts/L08 연출 c2ddb7c17b0f4bb8ab98e8ffae561985` (Cycle) 아래 단독 및 작업 공간 폴더에 있다. Cycle은 `-Fixture ../ked-launcher/docs/L08/fixtures/cycle`로 실행한다. 최종 상태는 보관본만 남긴 뒤 재저장한 결과다.

| 파일 또는 빌드 | SHA-256 |
|---|---|
| Classic story/project.vnproject.json | `9AB2E822AC6DF80B61D39C806C11127F0F4B04B99C22B395E501D1DCFA9A7151` |
| Classic story/exported/.delivered.json | `6E7860D6D8867B36C3616D590F5DAD103C0A911A49BBA7986325633018D7C5AE` |
| Classic story/staging/z_depart_room.retired.yarn | `132DD3A3366C54026AF0D8E709BDC85B9A11F0DB1232B632AD50AB5293A44AA8` |
| Classic game/script/z_depart_room.yarn | `E0956650834D98BA9102F1517075E569BF4023CF21B8FC5200182633E7A142BF` |
| Cycle story/exported/.delivered.json | `0F628EADA20DA1B52A4EE9BF59470B6F4255985873834F2775D8977F658B0DD8` |
| Cycle story/staging/ch_open_room.retired.yarn | `C243234190AB7E1352286759EF35B15165D133B83EB35F7A79267F5BE36A6A18` |
| Cycle game/script/ch_open_room.yarn | `E3DA5C9D12AAC0CE9A4C30C96FFFE255C3D40A2A9E139E8FF72CC457D1CE1237` |
| Cycle game/cycle/schedule.json | `5D63DD17DCAD40A023733420F7A10E7AE990E8F0A0C5D1D2130B57A9D8E9832F` |
| Vn.Authoring.dll 1.0.0+3a31e933 수정 빌드 | `5F3E18CD01B84DB46B8148391002BD9E7596ACD2D3AB446912E9BD7B918B659D` |
| Kwb.Core.dll 1.0.0+7a08948c | `D17840FE3FD669F69630773E906D8D86FC84FC2074FCC70138F66AFB6D0ADE2B` |
| st.exe 1.0.0+9a2bdd33 | `7BB560347FAE0BBF4161568F53BB2B8E3102CD555259C4CABC374D9173995A04` |

### 남은 제약

- 열린 Workbench에서 외부 도구가 활성 파일을 보관 파일로 바꾸면 새 보관 파일이 외부 변경으로 잡혀 내보내기 전에 차단된다. 편집 중인 내용을 보존한 뒤 다시 열고 삭제를 승인해야 한다. 단순히 활성 파일을 밖으로 옮기면 같은 세션에서 승인할 수 있다.
- Workbench가 남긴 story/.ked-sync.json은 Director가 갱신하거나 지우지 않는다. 이후 단독으로 원고를 수정하면 Workbench의 CheckCurrent가 차단하고 Workbench 재저장 후 통과했다. 동기화 기록이 없는 단독 결과도 CheckCurrent를 통과했다.
- 실제 GUI 두 제품을 함께 띄운 전 구간 조작과 강제 전원 중단은 검사하지 않았다. 작업 사본의 반영은 호스트가 담당한다. ExportCopy는 임시 사본에만 호출한다. Cycle의 연출 입력은 견본 첫 장면에 시험용 명령을 추가해 만들었다.
- 시작 시 dev 작업 트리는 깨끗했다. 다른 저장소와 공통 자료는 읽기만 했다. 실제 사용자 프로젝트에는 쓰지 않았다.
