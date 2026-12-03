# SANABI Mods

[산나비(SANABI)](https://store.steampowered.com/app/1562700/) Steam 판용 BepInEx 모드 2종.
각각 따로 설치/삭제할 수 있습니다.

| 모드 | 기능 |
|---|---|
| **SANABI Boss Assist** | 보스 최대 체력 감소(기본 ×0.5), 보스 기절/그로기 시간 증가(기본 ×2), 보스 체력 표시(F7) |
| **SANABI Fly** | 자유 비행 (F8로 켜기/끄기, W/S·↑/↓로 상승/하강, 입력이 없으면 공중에 멈춤) |

## 설치 / 삭제

1. [Releases](../../releases)에서 원하는 모드의 zip을 받아 압축을 풉니다.
2. **설치:** `install.bat` 더블클릭
3. **삭제:** `uninstall.bat` 더블클릭 (다른 BepInEx 모드가 없으면 BepInEx까지 지울지 물어봅니다)

- Steam 라이브러리에서 산나비 폴더를 자동으로 찾습니다. 못 찾으면 `SNB.exe`가 있는 폴더 경로를 입력하면 됩니다.
- BepInEx 6.0.0-pre.1이 없으면 [공식 GitHub 릴리스](https://github.com/BepInEx/BepInEx/releases/tag/v6.0.0-pre.1)에서 받아 SHA256을 확인한 뒤 설치합니다.
- 다른 버전의 BepInEx가 이미 설치되어 있으면 아무것도 바꾸지 않고 중단합니다.
- BepInEx 첫 실행은 콘솔 창이 함께 뜨고 몇 분 걸릴 수 있습니다.
- 인터넷에서 받은 bat 파일이라 Windows SmartScreen 경고가 뜰 수 있습니다. 스크립트 내용은 [`installer/sanabi-mod.ps1`](installer/sanabi-mod.ps1)에서 확인할 수 있습니다.

## 설정

게임을 한 번 실행하면 `게임폴더\BepInEx\config\`에 설정 파일이 생깁니다. 수정 후 게임을 다시 켜면 적용됩니다.

**`local.sanabi.bossassist.cfg`**

| 항목 | 기본값 | 설명 |
|---|---|---|
| `BossHealth.Multiplier` | 0.5 | 보스 최대 체력 배율 (반올림, 최소 1) |
| `BossStun.Multiplier` | 2.0 | 보스 기절/그로기 시간 배율 |
| `BossHealth.Targets` / `BossStun.Targets` | 모두 true | 보스별 적용 여부 |
| `Hud.Enabled`, `Hud.ToggleKey` | true, F7 | 보스 체력 표시 |

대상 보스: 대형 헬기, 2챕터 포대 방벽, Major(최종 보스), Justice, 호텔 보스(1~3페이즈), WritOfExecution, Overseer(기절), DLC 보스(Bulgasal, WritOfExecution).
최종 보스의 분노 기준 체력도 체력 배율에 맞춰 줄어듭니다.

> 팁: 최종 보스는 차지 대시(갈고리로 당겨서 하는 돌진 공격)로만 피해를 입습니다.

**`local.sanabi.fly.cfg`**

| 항목 | 기본값 | 설명 |
|---|---|---|
| `Fly.ToggleKey` | F8 | 비행 켜기/끄기 |
| `Fly.VerticalSpeed` | 10 | 상승/하강 속도 |

## 호환성

- 확인한 환경: Steam Windows 판, 게임 빌드 `21675470` (Unity 2019.4.41 IL2CPP), BepInEx `6.0.0-pre.1` Unity IL2CPP x64
- 다른 게임 빌드나 BepInEx 버전(bleeding edge, pre.2 이상)에서는 동작하지 않을 수 있습니다.

## 소스에서 빌드

1. 게임 폴더에 BepInEx 6.0.0-pre.1을 설치하고 게임을 한 번 실행합니다 (`BepInEx\unhollowed`가 생성됨).
2. .NET SDK 8 이상을 설치합니다.
3. 실행:
   ```powershell
   powershell -ExecutionPolicy Bypass -File build.ps1 [-SanabiGameDir "D:\...\SANABI"]
   ```
   `dist\`에 모드별 배포 zip이 만들어집니다. 개발 중에는 `dotnet build src\SanabiFly -c Release -p:Deploy=true`로 게임에 바로 복사할 수 있습니다.

## 크레딧

- [BepInEx](https://github.com/BepInEx/BepInEx) (LGPL-2.1): 설치 스크립트가 공식 릴리스에서 내려받으며, 이 저장소에는 포함되어 있지 않습니다.
- 비행 모드는 [boyl/sanabi-infinite-air](https://github.com/boyl/sanabi-infinite-air) (MIT)의 접근 방식(중력 0 + 수직 속도 제어)을 참고해 새로 작성했습니다.
- 이 모드는 비공식 팬 제작물이며 Wonder Potion / Neowiz와 관련이 없습니다.
