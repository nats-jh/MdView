# 검증 기록

## 통과한 항목

| 명령 또는 점검 | 결과 |
| --- | --- |
| 기본 회귀 시험 | 기대 HTML 4개와 업데이트 오류 분류를 포함한 26개 시험 통과 |
| 최신 통합 시험 | 실제 WebBrowser와 1.0.1 exe를 사용하는 UI/휴대 실행/교체 시험 94개 통과 |
| node --check assets/document.js | 스크립트 문법 검사 통과 |
| 최신 수정 exe 크기 | 199,680바이트, 500KB 목표 이내 |
| 배포 ZIP | MdView.exe, 사용법.txt, 예시.md 포함 |

기능 시험은 IE11 문서 모드, 표와 번호 목록, 실제 클립보드 복사와 완료 표시,
두 테마, 파일 수정과 교체 저장, 스크롤 유지, 찾기, 마크다운 링크,
Windows 파일 드롭 전달, Ctrl+휠, 독립 HTML의 그림과 테마를 확인했습니다.
상단 고정의 기본 해제와 켜기/끄기, 밝은 화면과 어두운 화면의 펼친 메뉴,
눌린 메뉴의 흰 배경 회귀, 메뉴 글자색, 두 테마의 정보 창과 작은 제작자 표기를 추가 확인했습니다.
탭별 배율과 스크롤 복원, 정/역방향 키보드 전환, 중복 파일 방지, 실패한 열기의 기존 탭 보존,
뒤쪽 파일 갱신, 빠른 전환, 다중 파일 드롭, 밝은/어두운 탭, X/가운데 클릭/Ctrl+W 닫기를 확인했습니다.
서로 다른 폴더의 같은 파일명 구분과 현재 탭을 닫은 뒤 옆 탭 전환도 확인했습니다.
밝은/어두운 커스텀 404 팝업, 상세 정보 확장, 취소 결과와 오류 뒤 문서 유지를 확인했습니다.

기존 실행 중인 exe는 유지하고 `build.cmd test out\release-1.0.1`로 1.0.1을 빌드했습니다.
`MDVIEW_BUILD_DIR=out\release-1.0.1`로 통합 시험을 실행했으며 휴대 실행/교체도 같은 폴더의 최신 exe를 참조합니다.
이전 수정본에서 완료하지 못했던 별도 프로세스 실행/교체 시험도 이번에는 통과했습니다.
한글 일부 선택 후 Ctrl+C, C# 복사 경로, 우클릭 복사, 선택 없음, Ctrl+A 후 전체 복사를 실제 클립보드 값으로 비교했습니다.
스크립트 오류를 의도적으로 발생시켜 기본 오류창 없이 상태 표시줄로 전달되는지 확인했습니다.
선택과 키 이벤트 시험은 실제 IE 문서의 DOM/스크립트 및 C# 복사 경로를 사용하며 물리적인 키 입력 자동화와는 구분합니다.

한글과 공백이 있는 다른 폴더에 exe만 복사해 문서 인자로 실행했습니다.
업데이트 교체는 로컬의 동일 버전 exe를 사용해 원본 종료, 파일 교체, 재실행과 백업 정리를 확인했습니다.
릴리스 메타데이터, 배포 경로, 파일 제품과 버전, SHA256과 불일치 거부는 별도 시험으로 확인했습니다.

## 캡처

- `mdview-light.png`: 밝은 화면, 표, 번호 목록, 명령 칸과 복사 버튼
- `mdview-dark.png`: 어두운 화면과 도구 모음
- `icon-sizes.png`: 크기별 아이콘 확대와 원래 크기
- `mdview-menu-light.png`, `mdview-menu-dark.png`: 메뉴의 선택 상태와 항목 글자색
- `mdview-toolbar-light.png`, `mdview-toolbar-dark.png`: 펼친 메뉴 버튼의 눌림 배경
- `mdview-about-light.png`, `mdview-about-dark.png`: 새 로고와 작은 제작자 표기가 있는 정보 창
- `mdview-tabs-light.png`, `mdview-tabs-dark.png`: 여러 문서를 연 탭 화면
- `mdview-copy-menu-light.png`, `mdview-copy-menu-dark.png`: 복사와 전체 선택만 있는 우클릭 메뉴
- `mdview-update-error-light.png`, `mdview-update-error-dark.png`: 간결한 업데이트 확인 실패 팝업
- `mdview-update-details-light.png`, `mdview-update-details-dark.png`: 상세 오류 확장 상태
- `local-release-readme-top.png`: 지정 운영 README의 제목과 표
- `local-release-readme-commands.png`: 지정 운영 README의 번호와 명령 칸

외부 문서 캡처인 `local-*.png`는 로컬 확인용이며 Git에서 제외합니다.

## 남은 검증

연결 프로그램 등록 시험은 실행 환경에서 `HKCU\Software\Classes` 쓰기가 거부되어 완료하지 못했습니다.
일반 사용자 터미널에서 `test-association.cmd`를 실행하면 실제 배포 exe 경로와 아이콘을 등록한 뒤 해제하고 기존 기본값을 비교합니다.
기존 MdView 등록이 있으면 설정을 덮어쓰지 않고 시험을 중단합니다.

2026-12-04 공개 저장소와 정식 릴리스 v1.0.1을 등록했습니다. 초기 404 진단은 `update-check-diagnosis.md`에 남겼습니다.
`tests/check-published-release.ps1`로 기존 1.0.0 exe 안의 실제 Updater.Check/Download를 호출했습니다.
인증 없이 새 버전 1.0.1을 조회하고 199,680바이트 exe를 내려받았으며 SHA256과 제품/버전 검증이 통과했습니다.
다운로드 파일은 로컬 배포 파일 및 GitHub 자산 digest와 동일했습니다. 1.0.1의 Check는 최신 버전으로 판정했습니다.
사용 중인 앱을 실제로 종료/교체하지는 않았으며, 실행 파일 교체는 별도 시험용 프로세스에서 검증했습니다.
기본 브라우저를 통한 HTML 열기와 실제 마우스 드래그의 수동 조작 확인도 별도로 권장합니다.
지금까지의 드롭 검증은 Windows 파일 드롭 메시지 전달을 시험한 것입니다.

다른 드라이브와 다른 Windows PC의 실행은 아직 검증하지 않았습니다.
현재 휴대 실행 검증은 같은 드라이브의 다른 폴더에서 수행했습니다.
