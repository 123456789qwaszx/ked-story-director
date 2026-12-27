# L09-R03-4 Director 실행 의존성 후속 검증

2026-12-27 · ked-story-director dev · 기준 `e9f2d45b` · 기존 변경 없음 · Windows x64, .NET SDK 10.0.302, PowerShell 7

## 원인과 조치

이전 [Director 기록](L09-R03-4.ko.md)의 ZIP 검사는 DLL 바이트만 확인했다. Workbench와 Launcher가 보고한 대로 Vn.Authoring의 파일 참조는 DLL을 복사했지만 실행 프로그램의 런타임 목록에는 빠졌다. Vn.App.csproj에 같은 파일을 직접 참조하도록 추가했다. SDK가 StoryDirector의 dependencies, 실행 대상의 runtime, libraries에 Ked.AssetKeys/1.0.0.0을 생성한다. deps.json은 편집하지 않았다.

CI의 Windows 작업에서 tools/Test-DirectorDependencies.ps1로 Release 빌드와 일반 publish의 세 항목 및 DLL 지문을 확인한다. 이전 artifacts/R03-publish는 이 검사에서 거부됐다.

## 인계 파일

경로는 Director 저장소 기준이다. 로컬 산출물이며 출시나 버전 변경은 하지 않았다. **기존 R03-Director-ab176b1e04614ef0b2cc69c13a2332a7.zip과 수동 수정본을 교체한다.**

|경로|SHA-256|
|---|---|
|배포용 단일 파일 패키지 `artifacts/StoryDirector-win-x64.zip`| `78208418ADC86419AFB8F7D38DD40406998ED151AAEA117C9EFA08D24929B218` |
|위 ZIP의 `StoryDirector.exe`| `F9160FDDB542580F42D14BDB54E3822DAD73F11BDB21262B386FAFD0491B399A` |
|.NET 10 설치 환경용 폴더형 `artifacts/R03-deps-e9f2d45b/R03-Director.zip`| `6329B322B05F22F429B8180ED4A7D9E82A79152768AA7423317764E79A310F99` |
|폴더형 ZIP의 `StoryDirector.exe`| `2AFE78290441D625931FDC295273E9931D239DDFA99D3D8726ED8D08AC36C147` |
|클린 빌드·기본 Release·publish·폴더형 ZIP의 `StoryDirector.deps.json`| `952C72F1BAA649353E1BF5DA50DC845AAB651F03CA4C4927520E77E04D3B0151` |
|`lib/Ked.AssetKeys/Ked.AssetKeys.dll` 및 폴더형 배포 DLL| `DDDF8B7461A3942EADA58F76D7F54BA0BA4B3AD30D648BF899905B12FFE33D38` |

## 실제 검증

증거는 `artifacts/R03-deps-e9f2d45b/`에 있다. 격리한 중간 빌드와 Launcher 테스트 사본만 검사 후 정리했다.

|항목|입력 및 기대|실제 결과와 근거|판정|
|---|---|---|---|
|클린 Release 및 publish|새 bin·obj에서 실행 의존성 자동 생성|경고·오류 0, 기본 Release 재빌드와 같은 지문. publish/ 및 ZIP 해제본 director/ 검사|통과|
|명시적 런타임 검사|폴더형 ZIP의 deps와 runtimeconfig로 Probe.dll 실행|CharacterKey.Normalize가 MiNa를 mina로 변환. 실제 로드 위치는 director/Ked.AssetKeys.dll. ProjectStore.Load로 여름 주파수와 사흘의 책갈피 열기 성공. Probe.cs 및 probe.log|통과|
|Workbench RealEditors|두 ZIP 각각 Classic·Cycle 0.7.2 sample-project 사본|실제 writer hello 완료 및 편집기 정상 종료 4건. wb-*.log, portable-wb-*.log|통과|
|Launcher RemoteWorkbenchTests|공식 단일 파일 ZIP, 두 템플릿 각각 편집기 우선·게임 우선|헤드리스 Launcher와 실제 Workbench, Director, Unity 프로세스. 작품 폴더명 표시, 편집 중 종료 차단, Player 유지와 재시작 후 같은 PID 복원 4건. launcher-*.log|통과|
|Director 관련 회귀|StartPathTests, Speaker, CharacterKey 필터|앱 42개, 원고 42개, 실패·건너뜀 0. regression.log|통과|

이번에는 전체 솔루션의 나머지 테스트와 macOS 패키지는 실행하지 않았다. 폴더형 ZIP으로 Launcher 재연결은 별도로 반복하지 않았다. 다른 저장소 및 공통 자료에 쓰지 않았다.

## 재현

```powershell
$a = "artifacts/R03-check-$([guid]::NewGuid().ToString('N'))"
dotnet build src/Vn.App/Vn.App.csproj -c Release --artifacts-path "$a/build" -m:1 -p:NuGetAudit=false -p:UseSharedCompilation=false
dotnet publish src/Vn.App/Vn.App.csproj -c Release --artifacts-path "$a/build" --no-build -m:1 -o "$a/publish"
./tools/Test-DirectorDependencies.ps1 "$a/build/bin/Vn.App/release"
./tools/Test-DirectorDependencies.ps1 "$a/publish"
[IO.Compression.ZipFile]::CreateFromDirectory("$a/publish","$a/R03-Director.zip")
[IO.Compression.ZipFile]::ExtractToDirectory("$a/R03-Director.zip","$a/director")
./tools/Test-DirectorDependencies.ps1 "$a/director"
pwsh -NoProfile -File ./publish-windows.ps1
dotnet test VnTool.sln -c Release --no-restore -m:1 --filter "FullyQualifiedName~StartPathTests|FullyQualifiedName~Speaker|FullyQualifiedName~CharacterKey"
```

Workbench 보고서의 환경 변수 중 KWB_WRITER는 각 ZIP에서 꺼낸 StoryDirector.exe의 Resolve-Path 결과를 사용한다. KWB_CLASSIC은 각 0.7.2 template 폴더다. Launcher 보고서의 bundle에서 templates, tools.json, Assets와 Tools만 별도 복사하고 tools/ked-story-director/0.0.0에 Windows 단일 파일 ZIP을 풀고 release.json을 둔다. KWB_TEST_BUNDLE은 이 사본으로, KWB_TEST_EXE는 기존 Workbench 실행 파일로 지정한다. KWB_TEST_TEMPLATE을 ked-template-classic, ked-template-cycle로 바꿔 실행한다.

```powershell
dotnet vstest ../ked-workbench/tests/Kwb.Tests/bin/Release/net10.0/Kwb.Tests.dll "--ResultsDirectory:$a/wb" --TestCaseFilter:FullyQualifiedName~RealEditors
dotnet vstest ../ked-launcher/tests/Kl.App.Tests/bin/Release/net10.0/Kl.App.Tests.dll "--ResultsDirectory:$a/launcher" --TestCaseFilter:FullyQualifiedName~RemoteWorkbenchTests
```
