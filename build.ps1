# 두 모드를 빌드하고 배포용 zip 을 dist\ 에 만든다.
#   powershell -ExecutionPolicy Bypass -File build.ps1 [-SanabiGameDir "D:\...\SANABI"]
param([string] $SanabiGameDir)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$dist = Join-Path $root 'dist'
$utf8Bom = New-Object System.Text.UTF8Encoding $true

$mods = @(
    @{ Project = 'SanabiBossAssist'; Name = 'SANABI Boss Assist'; Config = 'local.sanabi.bossassist.cfg'; Source = 'BossAssistPlugin.cs'
       Readme = @'
SANABI Boss Assist - 보스 체력 감소 / 기절 시간 증가 / 보스 체력 표시

[설치]   install.bat 더블클릭
[삭제]   uninstall.bat 더블클릭
         (다른 BepInEx 모드가 없으면 BepInEx 까지 지울지 물어봅니다)

- 설치 시 BepInEx 6.0.0-pre.1 이 없으면 공식 GitHub 에서 자동으로 받아 설치합니다.
- BepInEx 첫 실행은 콘솔 창이 함께 뜨고 몇 분 걸릴 수 있습니다.
- F7 : 보스 체력 표시 켜기/끄기 (화면 왼쪽 위)
- 설정: 게임폴더\BepInEx\config\local.sanabi.bossassist.cfg
    BossHealth.Multiplier (기본 0.5)  보스 최대 체력 배율
    BossStun.Multiplier   (기본 2.0)  보스 기절/그로기 시간 배율
    BossHealth.Targets / BossStun.Targets 에서 보스별 적용 여부
- 최종 보스는 차지 대시(갈고리로 당겨서 하는 돌진 공격)로만 피해를 입습니다.
'@ },
    @{ Project = 'SanabiFly'; Name = 'SANABI Fly'; Config = 'local.sanabi.fly.cfg'; Source = 'FlyPlugin.cs'
       Readme = @'
SANABI Fly - 자유 비행 모드

[설치]   install.bat 더블클릭
[삭제]   uninstall.bat 더블클릭
         (다른 BepInEx 모드가 없으면 BepInEx 까지 지울지 물어봅니다)

- 설치 시 BepInEx 6.0.0-pre.1 이 없으면 공식 GitHub 에서 자동으로 받아 설치합니다.
- BepInEx 첫 실행은 콘솔 창이 함께 뜨고 몇 분 걸릴 수 있습니다.
- F8         : 비행 켜기/끄기 (켜지면 화면 오른쪽 위에 FLY ON)
- W/S, 위/아래: 상승/하강 (입력이 없으면 그 높이에 멈춤), 좌우 이동은 원래대로
- 설정: 게임폴더\BepInEx\config\local.sanabi.fly.cfg
    Fly.ToggleKey (기본 F8), Fly.VerticalSpeed (기본 10)
'@ }
)

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = 'C:\Program Files\dotnet\dotnet.exe' }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'

if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }
New-Item -ItemType Directory -Path $dist | Out-Null

foreach ($m in $mods) {
    $proj = Join-Path $root "src\$($m.Project)\$($m.Project).csproj"
    $buildArgs = @('build', $proj, '-c', 'Release', '-nologo', '-v', 'q')
    if ($SanabiGameDir) { $buildArgs += "-p:SanabiGameDir=$SanabiGameDir" }
    & $dotnet @buildArgs
    if ($LASTEXITCODE -ne 0) { throw "build failed: $($m.Project)" }

    $src = Get-Content (Join-Path $root "src\$($m.Project)\$($m.Source)") -Raw
    $version = [regex]::Match($src, 'Version\s*=\s*"([^"]+)"').Groups[1].Value

    $stage = Join-Path $dist "$($m.Project)-v$version"
    New-Item -ItemType Directory -Path $stage | Out-Null
    Copy-Item (Join-Path $root "src\$($m.Project)\bin\Release\$($m.Project).dll") $stage
    Copy-Item (Join-Path $root 'installer\sanabi-mod.ps1') $stage

    $common = "-ModName `"$($m.Name)`" -PluginDll `"$($m.Project).dll`" -ConfigFile `"$($m.Config)`""
    foreach ($action in 'Install', 'Uninstall') {
        $bat = @(
            '@echo off'
            'setlocal'
            "powershell -NoProfile -ExecutionPolicy Bypass -File `"%~dp0sanabi-mod.ps1`" -Action $action $common"
            'echo.'
            'pause'
        ) -join "`r`n"
        [IO.File]::WriteAllText((Join-Path $stage "$($action.ToLower()).bat"), $bat + "`r`n", [Text.Encoding]::ASCII)
    }
    [IO.File]::WriteAllText((Join-Path $stage 'README.txt'), ($m.Readme -replace "`r?`n", "`r`n"), $utf8Bom)

    $zip = "$stage.zip"
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
    Write-Host "packaged: $zip"
}
