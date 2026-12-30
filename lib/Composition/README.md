# 독립 저장용 합성 라이브러리

Workbench의 `lib/R03`과 같은 판의 `St.Authoring`, `St.Spec`, `Ked.Presentation.Core`를 포함한다. `Ked.AssetKeys`는 기존 참조를 공유한다. 라이브러리를 교체할 때는 Workbench의 `Directory.Build.props`에 기록된 해시와 대조한다.

Workbench에 연결된 Director는 합성을 실행하지 않는다. 독립 저장 시에만 `StandaloneComposition`이 임시 사본에서 합성한다. 보류된 파일, 이동한 beat, 변경된 출력과 원본은 저장을 중단한다.

현재 합성 라이브러리는 ked-story-tools의 44ab8a9에서 검증했다. `story/staging`에서 KED 객체 문법과 기존 문법을 모두 읽고 `game/script`에 Player용 명령을 내보낸다. Director는 원고 내보내기와 독립 저장을 담당한다. Studio에 연결된 상태에서는 Workbench가 합성 결과를 확인한 후 편집권을 돌려준다.
