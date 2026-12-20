# 실제 SFX 음원 적용 현황

기준일 2026-12-20 · `SampleScene`

현재 SFX 재생 로직이 구현된 31개 항목을 대상으로 저장된 씬·프리팹·공격 에셋의 실제 AudioClip 연결 여부를 기록한다.

| 실제 음원 적용 | 실제 음원 미적용 | 전체 |
| --- | --- | --- |
| 0 | 31 | 31 |

- **적용** — 해당 AudioClip 필드에 실제 음원 에셋이 지정된 상태.
- **미적용** — 해당 AudioClip 필드가 비어 있는 상태.

공통 재생은 [`SfxPlayer`](Assets/Scripts/Audio/SfxPlayer.cs)가 담당한다. 플레이어의 직접적인 공격·동작·전투 피드백은 2D, 적의 동작·공격 및 투사체의 충돌·폭발은 3D로 출력한다.

## 1. 실제 음원 적용 목록 (0개)

현재 연결된 AudioClip 없음.

## 2. 실제 음원 미적용 목록 (31개)

### 플레이어 공격 및 동작

| SFX | 방식 | AudioClip 지정 위치 | 소리 콘셉트 |
| --- | --- | --- | --- |
| 소총 발사 | 2D | `SoldierRifleAttack` → `Execution Sfx` | 총성, 금속 작동음 |
| 장전 · 탄창 분리 | 2D | `SoilderReloadAction` → `Magazine Remove` | 탄창 분리음 |
| 장전 · 탄창 삽입 | 2D | `SoilderReloadAction` → `Magazine Insert` | 탄창 삽입음 |
| 장전 · 완료 | 2D | `SoilderReloadAction` → `Reload Complete` | 장전 완료음 |
| ADS 진입 | 2D | `SoilderSecondaryFireAction` → `Ads Enter` | 소총 조작음 |
| ADS 해제 | 2D | `SoilderSecondaryFireAction` → `Ads Exit` | 조준 자세 해제음 |
| 발걸음 | 2D | `SoilderSfx` → `Footstep` | 전투화와 장비 마찰음 |
| 점프 | 2D | `SoilderSfx` → `Jump` | 도약음 |
| 착지 | 2D | `SoilderSfx` → `Landing` | 지면 접촉음 |
| 대시 | 2D | `SoilderDashAction` → `Dash Sfx` | 구르기, 장비 마찰음 |
| 일반 수류탄 투척 | 2D | `SoldierGrenadeAttack` → `Execution Sfx` | 투척음 |
| EMP 수류탄 투척 | 2D | `SoldierEmpGrenadeAttack` → `Execution Sfx` | 투척음 |
| 긴급 처치(F) | 2D | `SoilderSkill2Action` → `First Aid` | 주사기 작동음, 약물 주입음 |
| 오버클럭(Q) 발동 | 2D | `SoilderUltimateAction` → `Overclock Activate` | 시스템 강화 효과음 |
| 오버클럭 종료 | 2D | `SoilderUltimateAction` → `Overclock End` | 시스템 출력 감소음 |

### 전투 피드백

| SFX | 방식 | AudioClip 지정 위치 | 소리 콘셉트 |
| --- | --- | --- | --- |
| 적 명중 | 2D | `SoilderSfx` → `Hit Confirmed` | 히트마커 확인음 |
| 치명타 명중 | 2D | `SoilderSfx` → `Critical Hit Confirmed` | 강조된 명중 확인음 |
| 적 처치 | 2D | `SoilderSfx` → `Kill Confirmed` | 처치 확인음 |
| 플레이어 피격 | 2D | `SoilderSfx` → `Damaged` | 방어구 충격음 |
| 플레이어 사망 | 2D | `SoilderSfx` → `Death` | 시스템 정지음 |

### 적

| SFX | 방식 | AudioClip 지정 위치 | 소리 콘셉트 |
| --- | --- | --- | --- |
| 공통 스폰 착지 | 3D | `EnemyBase` 또는 적 프리팹의 `EnemySfx` → `Landing` | 플라즈마 방출, 기계 착지음 |
| Striker 공격 준비 | 3D | Striker의 `EnemyMeleeAttack` → `Preparation Sfx` | 플라즈마 세이버 충전음 |
| Striker 근접 공격 | 3D | `StrikerMeleeAttack` 공격 에셋 → `Execution Sfx` | 플라즈마 세이버 베기음 |
| Striker 사망 | 3D | Striker의 `EnemySfx` → `Death` | 기계 파손, 쓰러지는 소리 |
| Gunner 공격 준비 | 3D | Gunner의 `EnemyProjectileAttack` → `Preparation Sfx` | 포신 에너지 충전음 |
| Gunner 발사 | 3D | `GunnerProjectileAttack` 공격 에셋 → `Execution Sfx` | 에너지 발사음 |
| Gunner 사망 | 3D | Gunner의 `EnemySfx` → `Death` | 기계 파손, 쓰러지는 소리 |

### 투사체

| SFX | 방식 | AudioClip 지정 위치 | 소리 콘셉트 |
| --- | --- | --- | --- |
| 수류탄 바운스 | 3D | `Grenade.prefab`의 `ProjectileGrenade` → `Bounce Sfx` | 금속 충돌음 |
| 일반 수류탄 폭발 | 3D | `SoldierGrenadeAttack` → `Impact Sfx` | 폭발음 |
| EMP 수류탄 폭발 | 3D | `SoldierEmpGrenadeAttack` → `Impact Sfx` | 전자기 충격음 |
| Gunner 투사체 충돌 | 3D | `GunnerProjectileAttack` → `Impact Sfx` | 에너지 충격음 |

일반 수류탄과 EMP 수류탄은 바운스음을 공유하며, 공격 데이터의 투척음과 폭발음은 각각 지정할 수 있다.

## 3. 음원 연결 및 검증

- 공격 에셋 위치는 `Assets/Data/Attacks/`, 적 프리팹 위치는 `Assets/Prefabs/Enemies/`, 수류탄 프리팹 위치는 `Assets/Prefabs/Projectiles/`이다. Soldier의 액션과 `SoilderSfx`는 `SampleScene`의 Player에 연결되어 있다.
- 실제 음원 확보 후 각 필드에 AudioClip을 지정하고 Inspector에서 재생 시점과 음량을 조율한다. 그룹별 음량 제어용 AudioMixer는 현재 미구현 상태다.
- 기존 Unity 6000.3.25f1 `SampleScene`의 SFX 검증 61개를 통과했으며, 이번 목록은 코드를 비롯한 저장된 씬·프리팹·공격 에셋과 해당 검증 기록을 대조했다.
- 클래스와 실행 흐름에 대한 설명은 [전투 효과음 기능 문서](Docs/09-sfx.pdf)를 참고한다.
