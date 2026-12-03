<#
  SANABI 모드 설치/삭제 스크립트 (install.bat / uninstall.bat 에서 호출)

  - 게임 폴더: Steam 라이브러리에서 SANABI\SNB.exe 를 자동 탐색 (못 찾으면 경로 입력)
  - BepInEx 6.0.0-pre.1 (Unity IL2CPP x64) 이 없으면 공식 GitHub 릴리스에서 받아 SHA256 확인 후 설치
  - 다른 버전의 BepInEx 가 있으면 덮어쓰지 않고 중단
#>
param(
    [Parameter(Mandatory)] [ValidateSet('Install', 'Uninstall')] [string] $Action,
    [Parameter(Mandatory)] [string] $ModName,
    [Parameter(Mandatory)] [string] $PluginDll,
    [Parameter(Mandatory)] [string] $ConfigFile,
    [string] $GameDir,
    [string] $BepInExZip,          # 테스트/오프라인용: 미리 받아둔 BepInEx zip 경로
    [switch] $NonInteractive,
    [switch] $RemoveBepInEx        # NonInteractive 삭제 시 BepInEx 까지 삭제
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$BepInExVersion = '6.0.0-pre.1'
$BepInExUrl     = 'https://github.com/BepInEx/BepInEx/releases/download/v6.0.0-pre.1/BepInEx_UnityIL2CPP_x64_6.0.0-pre.1.zip'
$BepInExSha256  = 'B5AC213EE70B029BDA1353A82B067D89709EC1A55EC9B775779C2813F3D84212'
# BepInEx 패키지가 게임 폴더 최상위에 만드는 항목 (BepInEx 삭제 시 이것만 지운다)
$BepInExRootItems = @('BepInEx', 'mono', 'winhttp.dll', 'doorstop_config.ini', 'changelog.txt')

function Write-Step([string] $msg) { Write-Host "  - $msg" }
function Write-Ok([string] $msg)   { Write-Host "  [OK] $msg" -ForegroundColor Green }
function Write-Warn([string] $msg) { Write-Host "  [!] $msg" -ForegroundColor Yellow }
function Stop-WithError([string] $msg) { Write-Host "  [X] $msg" -ForegroundColor Red; exit 1 }

function Ask-YesNo([string] $question) {
    if ($NonInteractive) { return $false }
    $a = Read-Host "  $question (Y/N)"
    return $a -match '^(y|yes|ㅛ)$'
}

function Get-SteamLibraries {
    $roots = New-Object System.Collections.Generic.List[string]
    foreach ($key in 'HKCU:\Software\Valve\Steam', 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam') {
        try {
            $p = Get-ItemProperty -Path $key -ErrorAction Stop
            foreach ($v in $p.SteamPath, $p.InstallPath) { if ($v) { $roots.Add(($v -replace '/', '\')) } }
        } catch { }
    }
    $roots.Add('C:\Program Files (x86)\Steam')

    $libs = New-Object System.Collections.Generic.List[string]
    foreach ($root in ($roots | Select-Object -Unique)) {
        if (-not (Test-Path $root)) { continue }
        $libs.Add($root)
        $vdf = Join-Path $root 'steamapps\libraryfolders.vdf'
        if (Test-Path $vdf) {
            foreach ($m in [regex]::Matches((Get-Content $vdf -Raw), '"path"\s+"([^"]+)"')) {
                $libs.Add(($m.Groups[1].Value -replace '\\\\', '\'))
            }
        }
    }
    return $libs | Select-Object -Unique
}

function Resolve-GameDir {
    if ($GameDir) {
        if (Test-Path (Join-Path $GameDir 'SNB.exe')) { return (Resolve-Path $GameDir).Path }
        Stop-WithError "지정한 폴더에 SNB.exe 가 없습니다: $GameDir"
    }
    foreach ($lib in Get-SteamLibraries) {
        $dir = Join-Path $lib 'steamapps\common\SANABI'
        if (Test-Path (Join-Path $dir 'SNB.exe')) { return $dir }
    }
    if ($NonInteractive) { Stop-WithError '산나비 설치 폴더를 찾지 못했습니다. -GameDir 로 지정하세요.' }
    Write-Warn '산나비 설치 폴더를 자동으로 찾지 못했습니다.'
    $in = (Read-Host '  SNB.exe 가 있는 폴더 경로를 입력하세요').Trim('"', ' ')
    if ($in -and (Test-Path (Join-Path $in 'SNB.exe'))) { return (Resolve-Path $in).Path }
    Stop-WithError "그 폴더에 SNB.exe 가 없습니다: $in"
}

function Get-BepInExState([string] $game) {
    $core = Join-Path $game 'BepInEx\core\BepInEx.IL2CPP.dll'
    if (-not (Test-Path $core)) {
        if (Test-Path (Join-Path $game 'BepInEx\core')) { return 'other' } # Mono 판 등
        return 'none'
    }
    $ver = (Get-Item $core).VersionInfo.ProductVersion
    if ($ver -eq $BepInExVersion -and (Test-Path (Join-Path $game 'winhttp.dll'))) { return 'ok' }
    if ($ver -eq $BepInExVersion) { return 'broken' }
    return "other:$ver"
}

function Install-BepInEx([string] $game) {
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ("sanabi-bepinex-" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $tmp | Out-Null
    try {
        $zip = Join-Path $tmp 'bepinex.zip'
        if ($BepInExZip) {
            Write-Step "BepInEx $BepInExVersion 압축 파일 사용: $BepInExZip"
            Copy-Item $BepInExZip $zip
        } else {
            Write-Step "BepInEx $BepInExVersion 다운로드 중... (약 10MB)"
            [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
            Invoke-WebRequest -Uri $BepInExUrl -OutFile $zip -UseBasicParsing
        }
        $hash = (Get-FileHash $zip -Algorithm SHA256).Hash
        if ($hash -ne $BepInExSha256) { Stop-WithError "BepInEx 파일 검증 실패 (SHA256 불일치: $hash)" }
        Write-Step '파일 검증 완료, 게임 폴더에 압축 해제 중...'
        Expand-Archive -Path $zip -DestinationPath $game -Force
        Set-Content -Path (Join-Path $game 'BepInEx\.installed-by-sanabi-mods') -Value $BepInExVersion -Encoding ASCII
        Write-Ok "BepInEx $BepInExVersion 설치 완료"
    } finally {
        Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Assert-GameNotRunning {
    while (Get-Process -Name 'SNB' -ErrorAction SilentlyContinue) {
        if ($NonInteractive) { Stop-WithError '산나비가 실행 중입니다. 게임을 끄고 다시 실행하세요.' }
        Write-Warn '산나비가 실행 중입니다. 게임을 종료한 뒤 Enter 를 누르세요. (취소: Ctrl+C)'
        [void](Read-Host)
    }
}

# ---------------------------------------------------------------------------

Write-Host ''
Write-Host "=== $ModName : $(if ($Action -eq 'Install') { '설치' } else { '삭제' }) ===" -ForegroundColor Cyan

$game = Resolve-GameDir
Write-Step "게임 폴더: $game"
Assert-GameNotRunning

$plugins = Join-Path $game 'BepInEx\plugins'
$config  = Join-Path $game 'BepInEx\config'

if ($Action -eq 'Install') {
    $src = Join-Path $PSScriptRoot $PluginDll
    if (-not (Test-Path $src)) { Stop-WithError "$PluginDll 파일이 install.bat 와 같은 폴더에 없습니다. 압축을 전부 푼 뒤 실행하세요." }

    $state = Get-BepInExState $game
    $fresh = $false
    switch -Wildcard ($state) {
        'ok'      { Write-Ok "BepInEx $BepInExVersion 이미 설치됨" }
        'none'    { Install-BepInEx $game; $fresh = $true }
        'broken'  { Write-Warn 'BepInEx 파일 일부가 없어 다시 설치합니다.'; Install-BepInEx $game; $fresh = $true }
        'other*'  {
            $v = $state -replace '^other:?', ''
            Stop-WithError ("다른 버전의 BepInEx{0} 가 이미 설치되어 있습니다. 이 모드는 BepInEx {1} 전용입니다." -f $(if ($v) { " ($v)" } else { '' }), $BepInExVersion)
        }
    }

    New-Item -ItemType Directory -Force -Path $plugins | Out-Null
    Copy-Item $src -Destination $plugins -Force
    Write-Ok "$PluginDll 설치 완료 -> BepInEx\plugins"

    Write-Host ''
    Write-Host '  설치가 끝났습니다. Steam 에서 산나비를 실행하세요.' -ForegroundColor Green
    if ($fresh -or -not (Test-Path (Join-Path $game 'BepInEx\unhollowed\Assembly-CSharp.dll'))) {
        Write-Warn 'BepInEx 첫 실행은 콘솔 창이 함께 뜨고 몇 분 걸릴 수 있습니다. 멈춘 게 아니니 기다려 주세요.'
    }
    Write-Step "설정 파일 (첫 실행 후 생성): BepInEx\config\$ConfigFile"
}
else {
    $removed = $false
    foreach ($f in (Join-Path $plugins $PluginDll), (Join-Path $config $ConfigFile)) {
        if (Test-Path $f) { Remove-Item $f -Force; Write-Ok "삭제: $(Split-Path $f -Leaf)"; $removed = $true }
    }
    if (-not $removed) { Write-Warn "$ModName 파일이 설치되어 있지 않습니다." }

    if (Test-Path (Join-Path $game 'BepInEx')) {
        $others = @()
        if (Test-Path $plugins) { $others = @(Get-ChildItem $plugins -Recurse -Filter '*.dll' -File) }
        if ($others.Count -gt 0) {
            Write-Step "다른 BepInEx 모드가 남아 있어 BepInEx 는 그대로 둡니다: $(($others | ForEach-Object Name) -join ', ')"
        } else {
            $byUs = Test-Path (Join-Path $game 'BepInEx\.installed-by-sanabi-mods')
            $q = if ($byUs) { '남은 BepInEx 모드가 없습니다. BepInEx 도 삭제할까요?' }
                 else { '남은 BepInEx 모드가 없습니다. (이 BepInEx 는 이 설치 스크립트가 설치한 것이 아닙니다) BepInEx 도 삭제할까요?' }
            $doRemove = if ($NonInteractive) { [bool]$RemoveBepInEx } else { Ask-YesNo $q }
            if ($doRemove) {
                foreach ($item in $BepInExRootItems) {
                    $p = Join-Path $game $item
                    if (Test-Path $p) { Remove-Item $p -Recurse -Force }
                }
                Write-Ok 'BepInEx 삭제 완료 (게임이 원래 상태로 돌아갔습니다)'
            } else {
                Write-Step 'BepInEx 는 그대로 둡니다.'
            }
        }
    }
    Write-Host ''
    Write-Host '  삭제가 끝났습니다.' -ForegroundColor Green
}
exit 0
