# ProjectU

웨이브 전투와 강화 카드 선택을 반복하는 Windows 싱글플레이 3D TPS 아레나 슈터 로그라이트다. 근미래의 자율 제어망 U-NET이 시설을 점거하고, 플레이어는 특수 작전 요원으로 들어가 방어 기계를 격파한다. 1인 Unity 게임 클라이언트 포트폴리오 프로젝트다.

## 실행

1. Unity Hub에서 저장소 루트를 프로젝트로 열고 Unity **6000.3.25f1**을 사용한다.
2. 패키지 임포트가 끝나면 빌드 첫 씬인 [MainMenu.unity](Assets/Scenes/MainMenu.unity)를 열고 Play를 누른다.
3. **게임 시작**에 커서를 올리고 오른쪽의 **일반 모드**를 선택한다. 화면을 3등분한 클래스 선택 칸이 왼쪽부터 차례로 나타난다. 첫 칸의 **Soilder**를 누르면 3초간 아레나를 비춘 뒤 스테이지 1 준비 상태에서 조작할 수 있다.
4. 중앙 장치 반경 3m 안에서 **G를 1초간** 눌러 첫 전투를 시작한다. 스테이지를 마치고 보상 카드를 고른 뒤 같은 방법으로 다음 스테이지를 시작한다. 사망 후 재시작하면 첫 스테이지 준비 상태로 돌아간다.

메인 메뉴는 전투 씬과 같은 아레나를 천천히 움직이는 카메라로 보여준다. 엔드리스 모드와 클래스 두 칸은 개발 예정으로 잠겨 있다. 설정은 개발 예정 안내를 열며, Esc로 메인 메뉴에 돌아올 수 있다. 종료는 Windows에서 게임을 종료하고 에디터에서는 Play 모드를 끝낸다.

전투만 테스트하려면 [SampleScene.unity](Assets/Scenes/SampleScene.unity)를 직접 연다. 이 경우 연출을 건너뛰고 첫 전투도 중앙 장치에서 G로 시작한다.

다른 창으로 전환해도 Play 모드와 Windows 빌드에서 게임이 계속 진행된다. 게임 창이 포커스를 잃으면 플레이어 조작 입력을 해제한다.

주요 기술은 C#, URP 17.3.0, Input System 1.20.0, AI Navigation 2.0.14, UGUI 2.0.0, Ayellowpaper Serialized Dictionary다. [패키지 목록](Packages/manifest.json)

## 조작

| 키 | 동작 |
| --- | --- |
| WASD / 마우스 | 카메라 기준 이동 / 시점 및 조준 |
| Space / 좌·우 Shift | 지상 점프 / 스태미나 대시 |
| 좌클릭 / 우클릭 홀드 | 기본 사격 및 연사 / 정밀 조준(ADS) |
| R | 재장전. 탄창이 비면 가능한 시점에 자동으로 재장전 |
| E / F / Q | 전술 수류탄 / 긴급 처치 / 오버클럭 |
| G | 중앙 시작 장치 상호작용. 정산 중 보상 재열기, 허용 상태에서 스폰 재시도 |
| Esc / 커서 해제 후 좌클릭 | 커서 해제 / 조작 재개 |
| F8 | 에디터 Play 모드 디버그 패널과 상세 스테이지·웨이브 상태 표시. `궁극기 게이지 100%` 버튼으로 즉시 충전 |

## 구현 범위

`SampleScene`에는 Soldier와 근접형 Striker, 투사체형 Gunner, 대검을 든 Slayer가 등장하는 2개 테스트 스테이지가 있다. 스테이지 1에는 양산형, 스테이지 2에는 개량형 리컬러가 등장한다. 각 스테이지는 3웨이브로 구성하며 4·6·8마리씩 등장한다. 2스테이지 마지막 웨이브는 Slayer 1명과 개량형 Striker 3명, 개량형 Gunner 4명으로 구성된다. 사격·ADS·장전·대시·스킬, 적 스폰과 생존 추적, 버프와 궁극기 게이지, 보상 선택, 승패 상태와 사망 재시작을 연결했다. 적은 Land 상태로 생성되며 플레이어와 적은 공통 Slow·Stun 적용 API를 사용한다. 첫 출시 목표는 고정 아레나 1개, 10웨이브, 최종 보스 1종, 한 판 15~20분이다. 세부 진행 상태는 [DEVLOG.md](DEVLOG.md)에서 확인한다.

| 경로 | 내용 |
| --- | --- |
| `Assets/Scripts/` | Audio, Player, Combat, Projectiles, Enemy, Interaction, Stage 런타임 |
| `Assets/Data/` | 공격, 버프, 적 능력치, 스테이지, 강화 카드와 카탈로그 |
| `Assets/Scenes/` · `Assets/Prefabs/` | 메인 메뉴, 테스트 아레나, NavMesh, 적과 투사체 프리팹 |
| `Assets/Editor/` | 설정 도구와 에디터 검증기 |
| `Logs/` | 로컬 실행 기록. Git에서 제외 |

Slayer는 일반 베기, 전진하는 3연속 베기, 전방 12m에 충격파를 일으키는 모아 베기를 사용한다. Unity 메뉴의 `ProjectU/Validation/Validate Slayer`에서 스폰과 공격 동작을 검증할 수 있다.

## 기능별 PDF

각 문서에서 기능의 실행 흐름, 관련 클래스, 주요 프로퍼티와 메서드를 확인할 수 있다.

| 문서 | 범위 |
| --- | --- |
| [조작과 입력](Docs/01-input-and-control.pdf) | 입력 스냅샷, 선입력, 이동, 카메라, ADS, 버튼 트리거 |
| [플레이어 액션과 애니메이션](Docs/02-player-actions.pdf) | 액션 단계와 슬롯, Soldier 동작과 애니메이션 동기화 |
| [공격과 피해](Docs/03-attacks-and-damage.pdf) | 공격 데이터, 명중과 피해, 투사체와 풀, 소환·기절 파티클 설정, Gunner 착탄 이벤트, EMP 수류탄 자기장 |
| [능력치와 전투 자원](Docs/04-stats-and-resources.pdf) | 스탯, HP, 스태미나, 탄창, 버프, 궁극기 게이지, CC |
| [적 AI와 스폰](Docs/05-enemies-and-spawning.pdf) | 상태 전이와 추적, 공격 우선순위, 웨이브 배치, 공격 경고, Slayer의 타격 시점과 루트 모션 |
| [스테이지와 UI](Docs/06-stage-and-ui.pdf) | 메인 메뉴, 클래스 선택, 카메라 연출, 런 진행, 웨이브, 보상·재시작, HUD |
| [강화 카드 구현](Docs/07-augmentations.pdf) | 후보 추첨과 획득 조건, 스탯·액션 효과, 슬롯 교체 |
| [기능 간 클래스 관계](Docs/08-class-relationships.pdf) | 입력·공격·스테이지·보상이 클래스 사이에서 이어지는 흐름 |
| [전투 효과음](Docs/09-sfx.pdf) | Soldier, 적, 투사체의 2D·3D SFX 재생 시점과 Inspector 연결 |

에이전트 개발 수칙은 [AGENT.md](AGENT.md)에서 확인한다. 카드명과 수치에는 별도 [강화 카드 기획서](강화%20카드%20기획.md)를 사용한다.

신뢰된 프로젝트의 Codex는 [프로젝트 설정](.codex/config.toml)에 등록된 `AGENT.md`를 읽는다.
