[CmdletBinding()]
param([switch]$Check)

$ErrorActionPreference = 'Stop'
if ($env:OS -ne 'Windows_NT') {
    throw 'Windows의 네이티브 PowerShell에서 이 스크립트를 실행하세요.'
}

$projectRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$versionPath = Join-Path $projectRoot 'ProjectSettings/ProjectVersion.txt'
$manifestPath = Join-Path $projectRoot 'Packages/manifest.json'
$packageLockPath = Join-Path $projectRoot 'Packages/packages-lock.json'
if (!(Test-Path -LiteralPath (Join-Path $projectRoot 'Assets') -PathType Container) -or
    !(Test-Path -LiteralPath $versionPath -PathType Leaf) -or
    !(Test-Path -LiteralPath $manifestPath -PathType Leaf) -or
    !(Test-Path -LiteralPath $packageLockPath -PathType Leaf)) {
    throw 'Unity 프로젝트 파일을 찾을 수 없습니다.'
}

# 프로젝트로 검증한 CLI 버전. 이미 설치된 CLI는 그대로 사용한다.
$cliPin = '1.0.1'
$versionFile = Get-Content -Raw -LiteralPath $versionPath
if ($versionFile -notmatch '(?m)^m_EditorVersion:\s*(\d+\.\d+\.\d+[abfp]\d+)\s*$') {
    throw 'ProjectVersion.txt에서 정확한 에디터 버전을 읽을 수 없습니다.'
}
$editorVersion = $Matches[1]
if ($versionFile -notmatch '(?m)^m_EditorVersionWithRevision:.*\(([a-f0-9]+)\)') {
    throw 'ProjectVersion.txt에서 에디터 리비전을 읽을 수 없습니다.'
}
$editorRevision = $Matches[1]

$manifest = Get-Content -Raw -LiteralPath $manifestPath | ConvertFrom-Json
$packageLock = Get-Content -Raw -LiteralPath $packageLockPath | ConvertFrom-Json
$pipelineVersion = $manifest.dependencies.'com.unity.pipeline'
if (!$pipelineVersion -or $pipelineVersion -ne $packageLock.dependencies.'com.unity.pipeline'.version) {
    throw 'manifest.json과 packages-lock.json에서 같은 Unity Pipeline 버전을 찾을 수 없습니다.'
}
Write-Host "프로젝트 $projectRoot"
Write-Host "에디터 $editorVersion ($editorRevision) · Pipeline $pipelineVersion"

$unityBin = (Get-Command unity.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
$unityDefault = Join-Path $env:LOCALAPPDATA 'Unity/bin/unity.exe'
if ($env:UNITY_CLI_HOME) {
    $unityDefault = Join-Path $env:UNITY_CLI_HOME 'bin/unity.exe'
}
if (!$unityBin -and (Test-Path -LiteralPath $unityDefault -PathType Leaf)) {
    $unityBin = $unityDefault
}
if (!$unityBin) {
    if ($Check) { throw 'Unity CLI가 없습니다. 설치하려면 -Check 없이 다시 실행하세요.' }
    $installer = Join-Path ([IO.Path]::GetTempPath()) "unity-cli-install-$([guid]::NewGuid()).ps1"
    $previousSkipSetup = $env:UNITY_CLI_SKIP_SETUP
    try {
        Invoke-WebRequest -Uri 'https://unity.com/install.ps1' -UseBasicParsing -OutFile $installer
        $env:UNITY_CLI_SKIP_SETUP = '1'
        $LASTEXITCODE = 0
        & $installer -Target $cliPin
        if ($LASTEXITCODE -ne 0) { throw "Unity CLI 설치 실패 ($LASTEXITCODE)." }
    }
    finally {
        $env:UNITY_CLI_SKIP_SETUP = $previousSkipSetup
        Remove-Item -LiteralPath $installer -Force -ErrorAction SilentlyContinue
    }
    $unityBin = $unityDefault
}
if (!(Test-Path -LiteralPath $unityBin -PathType Leaf)) {
    throw 'Unity CLI 실행 파일을 찾을 수 없습니다. Unity CLI가 설치된 폴더를 PATH에 추가하세요.'
}

function Invoke-Unity {
    & $unityBin --no-banner --no-pager @args
    if ($LASTEXITCODE -ne 0) {
        throw "Unity CLI 실행 실패 ($LASTEXITCODE). 위에 표시된 Unity 메시지를 확인하세요."
    }
}

$cliVersion = & $unityBin --version
if ($LASTEXITCODE -ne 0) { throw 'Unity CLI 버전을 조회할 수 없습니다.' }
Write-Host "Unity CLI $cliVersion (검증 기준 $cliPin)"

Push-Location -LiteralPath $projectRoot
try {
    $pluginReady = $false
    $codexBin = (Get-Command codex -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1).Source
    if ($codexBin) {
        $pluginId = 'unity@unity-agent-plugin'
        $pluginsJson = & $codexBin plugin list --marketplace unity-agent-plugin --json
        if ($LASTEXITCODE -ne 0) { throw 'Codex CLI에서 플러그인 목록을 조회할 수 없습니다.' }
        $plugins = $pluginsJson | Out-String | ConvertFrom-Json
        $installedPlugin = $plugins.installed |
            Where-Object { $_.pluginId -eq $pluginId -and $_.installed } |
            Select-Object -First 1
        if ($installedPlugin.enabled) {
            $pluginReady = $true
            Write-Host 'Unity Codex 플러그인 활성화 확인'
        }
        elseif ($installedPlugin) {
            Write-Warning 'Unity Codex 플러그인이 비활성화되어 있습니다. 사용하려면 Codex의 Plugins 설정에서 활성화하세요.'
        }
        elseif ($Check) {
            Write-Warning 'Unity Codex 플러그인이 없습니다. 설치하려면 -Check 없이 다시 실행하세요.'
        }
        else {
            $configRoot = if ($env:CODEX_HOME) { $env:CODEX_HOME } else { Join-Path $HOME '.codex' }
            $codexConfig = Join-Path $configRoot 'config.toml'
            if (Test-Path -LiteralPath $codexConfig -PathType Leaf) {
                $backup = Join-Path $configRoot "config.toml.unity-setup.$([guid]::NewGuid()).bak"
                Copy-Item -LiteralPath $codexConfig -Destination $backup
                Write-Host "원본 Codex 설정 백업 $backup"
            }
            $marketsJson = & $codexBin plugin marketplace list --json
            if ($LASTEXITCODE -ne 0) { throw 'Codex CLI에서 플러그인 마켓플레이스 목록을 조회할 수 없습니다.' }
            $markets = $marketsJson | Out-String | ConvertFrom-Json
            if (!($markets.marketplaces | Where-Object { $_.name -eq 'unity-agent-plugin' })) {
                & $codexBin plugin marketplace add Unity-Technologies/unity-agent-plugin
                if ($LASTEXITCODE -ne 0) { throw 'Unity Codex 마켓플레이스 등록에 실패했습니다.' }
            }
            & $codexBin plugin add $pluginId
            if ($LASTEXITCODE -ne 0) { throw 'Unity Codex 플러그인 설치에 실패했습니다.' }
            $pluginReady = $true
            Write-Host '새 Codex 대화에서 /unity: 명령 목록을 확인하세요.'
        }
    }
    else {
        Write-Warning 'Windows용 Codex CLI를 PATH에 추가한 뒤 이 스크립트를 다시 실행해 Unity 플러그인을 확인하세요.'
    }

    $liveEditors = Invoke-Unity --json pipeline editors | Out-String | ConvertFrom-Json
    $editorRunning = [bool]($liveEditors.data.instances | Where-Object { $_.isRunning -and $_.projectPath -eq $projectRoot })
    $projectLock = Join-Path $projectRoot 'Temp/UnityLockfile'
    if (!$editorRunning -and (Test-Path -LiteralPath $projectLock -PathType Leaf)) {
        try {
            $handle = [IO.File]::Open($projectLock, 'Open', 'Read', 'None')
            $handle.Dispose()
        }
        catch [IO.IOException] {
            $editorRunning = $true
        }
    }

    if (!$editorRunning) {
        $editorList = Invoke-Unity --json editors --installed | Out-String | ConvertFrom-Json
        $editorInstalled = [bool]($editorList.data.items | Where-Object { $_.version -eq $editorVersion })
        if ($Check) {
            Write-Host "에디터 설치 감지 $editorInstalled · 현재 프로젝트 연결 미확인"
            throw '프로젝트를 열고 연결을 검증하려면 -Check 없이 다시 실행하세요.'
        }
        if (!$editorInstalled) {
            Invoke-Unity install $editorVersion --changeset $editorRevision
        }
        Invoke-Unity open $projectRoot --editor-version $editorVersion
    }

    $statusOptions = @()
    if (!$Check) { $statusOptions = @('--until-ready', '--timeout', '300') }
    try {
        $liveStatus = Invoke-Unity --json status --project-path $projectRoot @statusOptions | Out-String | ConvertFrom-Json
    }
    catch {
        throw "에디터에서 Unity 로그인, 패키지 임포트 또는 표시된 대화상자를 확인한 뒤 다시 실행하세요. $($_.Exception.Message)"
    }
    $target = $liveStatus.data.instances | Where-Object { $_.projectPath -eq $projectRoot } | Select-Object -First 1
    if (!$target -or $target.editorVersion -ne $editorVersion) {
        throw "열린 에디터 버전($($target.editorVersion))이 프로젝트 기록($editorVersion)과 일치하는지 확인하세요."
    }
    if ($target.state -notin 'ready', 'playing') {
        throw "에디터 상태가 $($target.state)입니다. 임포트 및 컴파일이 끝나면 다시 실행하세요."
    }

    $liveEditors = Invoke-Unity --json pipeline editors | Out-String | ConvertFrom-Json
    $targetPipeline = $liveEditors.data.instances |
        Where-Object { $_.isRunning -and $_.projectPath -eq $projectRoot } |
        Select-Object -First 1
    if (!$targetPipeline -or $targetPipeline.pipelineVersion -ne $pipelineVersion) {
        throw "에디터에서 Pipeline $pipelineVersion 임포트 및 컴파일을 확인한 뒤 다시 실행하세요."
    }

    $editorStatus = Invoke-Unity --json command --project-path $projectRoot editor status | Out-String | ConvertFrom-Json
    if ($editorStatus.compiling -ne $false -or $editorStatus.domainReloadInProgress -ne $false) {
        throw '에디터의 임포트 또는 스크립트 컴파일이 진행 중입니다. 완료 후 다시 실행하세요.'
    }
    Invoke-Unity status --project-path $projectRoot
    if (!$pluginReady) { throw 'Unity 연결은 확인했습니다. Codex 플러그인 확인을 완료한 뒤 다시 실행하세요.' }
}
finally {
    Pop-Location
}
