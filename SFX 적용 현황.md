# 실제 SFX 음원 적용 현황

기준일 2026-12-31 · `SampleScene`

아래 33개 항목을 대상으로 저장된 씬·프리팹·공격 에셋의 실제 AudioClip 연결 여부를 기록한다.

| 실제 음원 적용 | 실제 음원 미적용 | 전체 |
| --- | --- | --- |
| 26 | 7 | 33 |

- **적용** — 해당 AudioClip 필드에 실제 음원 에셋이 지정된 상태.
- **미적용** — 해당 AudioClip 필드가 비어 있는 상태.

공통 재생은 [`SfxPlayer`](Assets/Scripts/Audio/SfxPlayer.cs)가 담당한다. 플레이어의 직접적인 공격·동작·전투 피드백은 2D, 적의 동작·공격 및 투사체의 충돌·폭발은 3D로 출력한다. `Assets/Sound/`의 WAV 27개를 연결했다.

## 1. 실제 음원 적용 목록 (26개)

### 플레이어 공격 및 동작

| SFX | 방식 | AudioClip 지정 위치 | 적용 파일 |
| --- | --- | --- | --- |
| 소총 발사 | 2D | `SoldierRifleAttack` → `Execution Sfx` | `SoldierPrimaryFire.wav` |
| 장전 · 탄창 분리 | 2D | Soldier 장전 액션 → `Magazine Remove` | [탄창 분리 WAV](Assets/Sound/SoldierRemoveMagazine.wav) |
| 장전 · 탄창 삽입 | 2D | Soldier 장전 액션 → `Magazine Insert` | [탄창 삽입 WAV](Assets/Sound/SoldierLoadMagazine.wav) |
| 발걸음 | 2D | Soldier 효과음 컴포넌트 → `Footsteps` | `Footsteps01.wav` ~ `Footsteps04.wav` (무작위) |
| 점프 | 2D | Soldier 효과음 컴포넌트 → `Jump` | `Jump.wav` |
| 착지 | 2D | Soldier 효과음 컴포넌트 → `Landing` | `Land.wav` |
| 대시 | 2D | Soldier 대시 액션 → `Dash Sfx` | [대시 WAV](Assets/Sound/SoldierDash.wav) |
| 일반 수류탄 투척 | 2D | `SoldierGrenadeAttack` → `Execution Sfx` | `GrenadeThrow.wav` |
| EMP 수류탄 투척 | 2D | `SoldierEmpGrenadeAttack` → `Execution Sfx` | `GrenadeThrow.wav` |
| 긴급 처치(F) | 2D | Soldier 긴급 처치 액션 → `First Aid` | [긴급 처치 WAV](Assets/Sound/SoldierSkill2.wav) |
| 오버클럭(Q) 발동 | 2D | Soldier 오버클럭 액션 → `Overclock Activate` | [오버클럭 발동 WAV](Assets/Sound/SoldierUltimateOn.wav) |
| 오버클럭 종료 | 2D | Soldier 오버클럭 액션 → `Overclock End` | [오버클럭 종료 WAV](Assets/Sound/SoldierUltimateOff.wav) |
| 적 명중 | 2D | Soldier 효과음 컴포넌트 → `Hit Confirmed` | `PlayerHitConfirm.wav` |
| 약점 명중 | 2D | Soldier 효과음 컴포넌트 → `Critical Hit Confirmed` | `CriticalHitConfirmed.wav` |
| 플레이어 피격 | 2D | Soldier 효과음 컴포넌트 → `Damaged` | `Damaged.wav` |

소총 발사음은 사용자가 제공한 `floraphonic-scifi-gun-shoot-1-266417.mp3`의 0.018~0.320초를 잘라 사용한다.
적 명중음에는 새로 제공된 `hit.mp3`의 0.153~0.490초를 사용한다. 메인 메뉴와 전투 씬의 설정창 클릭음도 이 클립을 공유한다. 약점 명중음과 피격음에는 각각 `critical hit.mp3`의 0.194~0.455초와 `damaged.mp3`의 0.055~0.198초를 사용한다. 각 클립 양끝에 짧은 페이드를 적용했다.

### 적

| SFX | 방식 | AudioClip 지정 위치 | 적용 파일 |
| --- | --- | --- | --- |
| 공통 스폰 착지 | 3D | `EnemyBase`의 `EnemySfx` → `Landing` | `EnemyLand.wav` |
| Striker 공격 준비 | 3D | Striker의 `EnemyMeleeAttack` → `Preparation Sfx` | `StrikerAttackReady.wav` |
| Striker 근접 공격 | 3D | `StrikerMeleeAttack` 공격 에셋 → `Execution Sfx` | `StrikerAttackExecute.wav` |
| Striker 사망 | 3D | `EnemyBase`의 `EnemySfx` → `Death` (상속) | `EnemyDown.wav` |
| Gunner 공격 준비 | 3D | Gunner의 `EnemyProjectileAttack` → `Preparation Sfx` | `GunnerAttackReady.wav` |
| Gunner 발사 | 3D | `GunnerProjectileAttack` 공격 에셋 → `Execution Sfx` | `GunnerAttackExecute.wav` |
| Gunner 사망 | 3D | `EnemyBase`의 `EnemySfx` → `Death` (상속) | `EnemyDown.wav` |
| Vanguard 회전 베기 | 3D | `VanguardSpinArea` → `Execution Sfx` | `VanguardSpinSlash.wav` |
| Vanguard 돌진 베기 | 3D | `VanguardDashContact` → `Execution Sfx` | `VanguardDashSlash.wav` |

회전 베기는 `spinslash.mp3`의 0.046~1.280초를, 돌진 베기는 `dashslash.mp3`의 0.025~0.920초를 모노 WAV로 사용한다. 연속 돌진에서는 각 돌진을 시작할 때 재생한다.

### 투사체

| SFX | 방식 | AudioClip 지정 위치 | 적용 파일 |
| --- | --- | --- | --- |
| 일반 수류탄 폭발 | 3D | `SoldierGrenadeAttack` → `Impact Sfx` | `GrenadeExplosion.wav` |
| EMP 수류탄 폭발 | 3D | `SoldierEmpGrenadeAttack` → `Impact Sfx` | `EMPExplosion.wav` |

## 2. 실제 음원 미적용 목록 (7개)

| SFX | 방식 | AudioClip 지정 위치 | 소리 콘셉트 |
| --- | --- | --- | --- |
| 장전 · 완료 | 2D | Soldier 장전 액션 → `Reload Complete` | 장전 완료음 |
| ADS 진입 | 2D | Soldier 정밀 조준 액션 → `Ads Enter` | 소총 조작음 |
| ADS 해제 | 2D | Soldier 정밀 조준 액션 → `Ads Exit` | 조준 자세 해제음 |
| 적 처치 | 2D | Soldier 효과음 컴포넌트 → `Kill Confirmed` | 처치 확인음 |
| 플레이어 사망 | 2D | Soldier 효과음 컴포넌트 → `Death` | 시스템 정지음 |
| 수류탄 바운스 | 3D | `Grenade.prefab`의 `ProjectileGrenade` → `Bounce Sfx` | 금속 충돌음 |
| Gunner 투사체 충돌 | 3D | `GunnerProjectileAttack` → `Impact Sfx` | 에너지 충격음 |

일반 수류탄과 EMP 수류탄은 투척음과 바운스음 설정을 공유할 수 있으며 각각의 폭발음을 사용한다.

## 3. 음원 연결 및 검증

- 공격 에셋 위치는 `Assets/Data/Attacks/`, 적 프리팹 위치는 `Assets/Prefabs/Enemies/`, 수류탄 프리팹 위치는 `Assets/Prefabs/Projectiles/`이다. Soldier의 액션과 Soldier 효과음 컴포넌트는 `SampleScene`의 Player에 연결되어 있다.
- 발걸음은 Soldier의 전·후·좌·우 이동 클립에 넣은 좌우 발 접지 Animation Event가 발생할 때 네 클립 중 하나를 무작위로 선택한다. 발걸음 이벤트 수신 컴포넌트는 블렌드 트리에서 가중치가 가장 높은 클립의 이벤트를 Soldier 효과음 컴포넌트로 전달하며, 지상에서 실제 이동 중일 때 재생한다. 임포트한 클립은 선로딩을 활성화했다.
- Game Manager의 `SfxPlayer` → `Master Volume`에서 전체 SFX 음량을, `Clip Volumes`의 각 AudioClip → `Volume`에서 개별 음량을 0~1 범위로 조절한다. 두 값에 설정의 효과음 배율을 곱해 재생 중인 소스와 다음 재생에 적용한다. 전체 음량은 `AudioListener`에 적용하고 3D 사운드는 거리 감쇠를 함께 사용한다. 저장된 씬의 Master Volume은 1, EnemyDown·EnemyLand는 0.15, Land·오버클럭 발동/종료음·StrikerAttackReady/Execute·VanguardSpinSlash/VanguardDashSlash는 0.5다. 명중·약점 명중·피격은 각각 1·0.70·0.70이며 소총 발사음은 0.20이다. 나머지는 1이다. Min Distance는 5m, Max Distance는 50m로 설정되어 있다. 현재 Logarithmic Rolloff에서 Max Distance는 거리 감쇠에 적용되지 않는다.
- 최초 음원 연결 시 Unity SFX 검증 88개, 발 접지 Animation Event 적용 후 112개를 통과했다. 음량 설정 추가 직후와 사용자가 조정한 저장값을 적용한 Unity 6000.3.25f1 `SampleScene` SFX 검증은 각각 116개를 통과했다. 개별 음량과 전체 음량의 곱, 2D·3D 및 재사용 AudioSource의 음량 설정, 등록되지 않은 클립의 전체 음량 적용을 확인했다. 수동 청취와 음량 조율은 추후 작업이다.
- 12월 28일 임시 알림음과 사용자가 제공한 알림음을 적용한 뒤 `SampleScene` SFX 검사에서 각각 119개가 통과했다. 당시 세 WAV에 대해 AudioClip 참조와 일반·약점 피해 및 플레이어 피격 시 2D 재생을 확인했다.
- 소총 발사음 교체와 공용 알림음 이름 정리 후 `SampleScene` SFX 검사 119개가 통과했다. 새 소총 발사음이 실제 기본 공격 성공 시 2D로 재생되며, 이름을 바꾼 알림음도 기존 경로에서 재생되는 것을 확인했다.
- 12월 31일 새 명중음과 Vanguard 회전·돌진 베기 연결 후 `SampleScene`에서 SFX 123개와 Vanguard 237개를 통과했다. 일반 명중음의 2D 재생, 설정창 참조, 회전과 각 연속 돌진의 3D 재생을 확인했다.
- 클래스와 실행 흐름에 대한 설명은 [전투 효과음 기능 문서](Docs/09-sfx.pdf)를 참고한다.
