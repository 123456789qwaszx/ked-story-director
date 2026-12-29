# ked-story-director

**이야기의 뼈대와 대사를 쓰는 툴.** 비주얼 노벨 저작 도구 — C#/.NET 10 + Avalonia, 한국어 코드베이스. 화면은 한국어 · 영어 두 벌이다.
작가에게 보이는 이름은 **「스토리 디렉터」**(실행 파일 `StoryDirector`)이고, 솔루션 · 프로젝트 · 네임스페이스(`VnTool.sln` · `Vn.App`)는 안의 이름이다.

원고와 진행 그래프를 편집하고 재생 목차, 진행 JSON, 장면별 대사 Yarn을 출력합니다. Workbench는 원고와 연출을 줄 ID로 합쳐 완본을 보여 주고 편집 무대에서 미리 봅니다.

## 두 그래프

탭은 **[대본]**과 **[구성]** 둘이다. 탭 순서가 작업 순서이고 창은 [대본]에서 열린다 — 먼저 쓰고 잇고, 그다음 조건 · 스탯을 붙인다.
코드의 이름은 [대본] = `GraphEditorView`(옛 이름 「연출 그래프」), [구성] = `ChapterGraphView`(「챕터 그래프」)다.

두 탭 모두 왼쪽에 **하이어아키**(프로젝트 → 챕터 → 장면 → 에피소드), 오른쪽에 **탭 셋 — 인스펙터 · 화자 · 조건 및 스탯**이 서고,
두 기둥은 접힌다. [구성]의 하이어아키는 고르기 · 접기만 한다.

| | **[대본]** (대사 · 흐름) | **[구성]** (기획) |
|---|---|---|
| 만드는 것 | 챕터 · 장면 · 에피소드 세우기와 지우기 · 대사 카드 · 카드 안 글 · 선택지 잇기(선 긋기) · 분기 · 이름(챕터 · 장면 · 에피소드 · 화자 · 조건) · 작가용 글 서식 | 챕터 구조의 수치 — ID · 조건 식 · 스탯 · 선택지의 조건 / 스탯변화 · 화자의 캐릭터 키 |
| 값이 사는 곳 | 프로젝트 | 프로젝트 |
| 도구의 역할 | 편집한다 | 편집하고 검증하고 낸다 |

## 원고와 연출

대사와 구조의 원본은 Director 프로젝트입니다. Workbench에서 편집한 연출은 `story/staging`에 저장합니다.

- **대사 본문·화자** → [대본]의 **대사 카드**(카드마다 대본 하나). 카드 안의 글 칸에서 직접 씁니다.
- **에피소드 구조·간선·조건·스탯** → 챕터(`ChapterDocument`). 에피소드를 세우고 간선을 긋는 곳은 [대본]입니다 — 카드 아래 칸에
  문구를 적어 다른 카드로 끌면 선택지, 맨 위 「자동」 칸을 끌면 자동 길입니다. [구성]에서는 그 ID와 간선의 조건 · 스탯변화를 고칩니다.
  **창구가 둘이지 값이 사는 곳은 하나**입니다.
- 챕터 조건은 그 챕터의 대사 카드 조건 목록에 바로 뜹니다(카드는 조건 이름을 들고, 식은 [구성]에서 고친 그대로 따라갑니다).
- **진행 JSON**은 저장할 때 검증을 통과한 뒤 작성합니다.
- 툴이 만들지 않는 모양의 프로젝트(카드 없는 에피소드 · 장면 없는 에피소드 등)는 **열지 않습니다** — 고쳐 받지 않고 까닭을 알립니다.

**각 값의 주인은 한 곳뿐**이라는 것이 설계 전체를 관통하는 규칙입니다. 같은 사실이 두 곳에
있으면 어긋나고, 어긋남은 최종 출력에서야 드러납니다.

## 장면 메모와 그룹

대본 판에서 **장면 이름표를 우클릭**해 메모나 그룹을 추가합니다. 메모 본문을 한 번 누르면 바로 쓸 수 있고 그룹 이름은 두 번 눌러 고칩니다. 둘 다 제목을 끌어 옮기며, 장면을 움직이면 함께 따라갑니다. 장면 색과 메모별 설정은 인스펙터에서 바꿉니다.

장면 메모와 에피소드 지시는 Yarn 주석에 실립니다. 그룹과 기존 작가 메모는 판에만 저장됩니다. 여러 장면 메모 또는 새 그룹을 저장하면 형식 6 지원이 필요합니다. [작성 방법과 파일 호환성](docs/author-tools.md)을 확인하세요.

## 저장 구조

Launcher가 만든 작품 폴더를 선택하거나 `story/project.vnproject.json`의 절대 경로를 전달합니다. 최초 생성 시에만 `StoryDirector.exe --create-manuscript "<원고 목차 절대 경로>"`를 사용합니다.

```text
작품/
├─ ked-project.json
├─ story/
│  ├─ project.vnproject.json
│  ├─ chapters/<fileId>.vnstory.json
│  ├─ exported/
│  │  ├─ .delivered.json
│  │  ├─ <ChapterId>.progression.json
│  │  └─ yarn/<장면 파일>.yarn
│  └─ staging/                         연출 원본과 합성 기록 .composed.json
└─ game/script/                        index.json, 진행 JSON과 최종 Yarn
```

열기와 편집 중에는 출력을 바꾸지 않습니다. Workbench에서 열면 Ctrl+S로 사본에 대사를 내보내고 Workbench가 합성과 최종 반영을 맡습니다. 독립 실행 시에는 연출이 있는 작품을 같은 내장 라이브러리로 합성합니다. 별도 실행 파일과 프로그램 위치 등록이 필요 없습니다. 연출이 없으면 Director가 대사 Yarn을 확정합니다. 외부 변경이나 합성 실패가 감지되면 직전 재생본을 보존합니다.

Workbench의 **스토리**로 열면 별도 창에서 편집합니다. 작성 중인 원고는 완본에 임시로 표시됩니다. Ctrl+S로 저장과 합성을 요청하고 Workbench의 무대에서 해당 줄을 확인합니다. 완본을 직접 편집하는 동안 Director는 읽기 전용입니다. **편집 완료** 시 변경된 원고를 읽은 뒤 편집을 재개합니다.

[작가 가이드](docs/writer-guide.md) · [연결과 저장 구조](ARCHITECTURE.md#10-workbench와-연결된-창) · [L08 당시 검증 기록](docs/L08-REPORT.ko.md)

## 실행

```powershell
dotnet run --project .\src\Vn.App\Vn.App.csproj
```

## 검증

```powershell
dotnet test .\VnTool.sln -c Release
```

테스트 프로젝트는 둘(`Vn.Authoring.Tests` · `Vn.App.Tests` — Avalonia 헤드리스)입니다. 요약 줄이 둘인지 세어 보세요 —
빌드에 실패한 프로젝트는 조용히 건너뜁니다. CI는 `windows-latest`가 정본이고, `macos-latest`가 한 번 더 돌려 맥 꾸러미를 굽습니다.

## 작가에게 전달할 꾸러미

Windows — `artifacts\StoryDirector-win-x64.zip`(실행 파일 `StoryDirector.exe` · 「먼저 읽어주세요.txt」 · `THIRD-PARTY-NOTICES.txt`):

```powershell
powershell -ExecutionPolicy Bypass -File .\publish-windows.ps1
```

맥 — `artifacts/StoryDirector-osx-arm64.zip`(`StoryDirector.app` · 안내문 · 고지문). 맥에서 돌립니다 — 맥이 없으면 CI의 `macos` 작업이 구워 올려 둔 것을
Actions의 실행 화면 아래 Artifacts에서 받습니다. 인텔 맥은 인자 `x64`:

```bash
./publish-macos.sh
```

둘 다 .NET 런타임을 함께 담으므로 받는 PC에 개발 환경이 필요 없습니다. 서명은 없습니다 — Windows는 파란 경고 창을, 맥은 「그래도 열기」를
처음 한 번 지납니다([`docs/작가에게.txt`](docs/작가에게.txt)). 맥의 서명 · 공증은 하지 않았습니다(Apple 개발자 계정이 듭니다).
판 번호는 `-Version 0.6.0`(맥은 둘째 인자)으로 정하고, GitHub 릴리스로 굽는 길은 [`docs/handover.md`](docs/handover.md) 3절입니다.

`THIRD-PARTY-NOTICES.txt`(저장소 맨 위)는 함께 담기는 오픈소스와 글꼴(Inter)의 저작권 고지 · 라이선스 원문입니다. 패키지 판을 올리면 다시
옮깁니다 — 시험(`ThirdPartyNoticesTests`)이 알립니다([`docs/handover.md`](docs/handover.md) 7절).

아이콘은 원본 `src/Vn.App/Assets/app-icon.png`(1024) 하나에서 굽습니다 — 그림을 바꾸려면 원본을 갈고 다시 굽습니다(Pillow가 있어야 합니다):

```bash
python3 tools/make-app-icons.py
```

## 문서

| 문서 | 무엇이 있나 |
|---|---|
| [`ORIENTATION.md`](ORIENTATION.md) | **처음 보는 사람의 지도.** 프로젝트 · 폴더 · 데이터 흐름 · 지뢰 · 읽는 순서 |
| [`ARCHITECTURE.md`](ARCHITECTURE.md) | 코드 구조 — 저장 형식 · 계층 · "이 기능은 어느 파일" |
| [`docs/design/two-graphs.md`](docs/design/two-graphs.md) | **지금 동작의 정본.** [대본] · [구성] 두 탭이 맡는 것 · 사용자 동작 · 다시 쓸 때 지킬 것 |
| [`docs/writer-guide.md`](docs/writer-guide.md) · [`.en`](docs/writer-guide.en.md) | 작가 설명서 — [대본] 탭 |
| [`docs/chapter-layer-guide.md`](docs/chapter-layer-guide.md) · [`.en`](docs/chapter-layer-guide.en.md) | 기획자 · 개발자 안내 — [구성] 탭(조건 식 · 스탯 · 검증 보고 · 진행 JSON) |
| [`docs/작가에게.txt`](docs/작가에게.txt) · [`docs/to-writers.en.txt`](docs/to-writers.en.txt) | 꾸러미의 「먼저 읽어주세요.txt」 · 「Read me first.txt」 — 처음 켜기 · 프로젝트 주고받기 |
| [`docs/handover.md`](docs/handover.md) | 소유자가 할 일 — 작가에게 앱 · 프로젝트 건네기 · 판 내기(릴리스) · 판마다 섞어 쓰지 않기 · 제3자 고지 |
| [`docs/ui-text.md`](docs/ui-text.md) | 화면 문구 — 두 언어 표 고치는 법 · 영어 용어집 |
| [`docs/runtime-contract.md`](docs/runtime-contract.md) | 유니티 런타임과의 계약 — 진행 JSON의 모양과 규칙 |
| [`docs/work-orders/`](docs/work-orders/) | 지금 진행 중인 일의 지시서(끝나면 지운다 — 지난 기록은 git 기록에 있다) |
| [`src/Ked.Progression/UPSTREAM.md`](src/Ked.Progression/UPSTREAM.md) | 진행 코어 사본 — 정본(런타임 저장소)에서 다시 들이는 법 |
| [`tests/fixtures/`](tests/fixtures/) · [`samples/RuntimeSamples/`](samples/RuntimeSamples/) | 시험 고정물(`festival-eve` 프로젝트 · 견본 챕터) · 런타임 견본 프로젝트 |
