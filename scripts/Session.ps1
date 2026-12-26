param([Parameter(Mandatory=$true)][string]$SessionFile)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSScriptRoot 'SteamMonitorTray.Core.dll')
$global:SmtSession = Get-Content -LiteralPath $SessionFile -Raw -Encoding UTF8 | ConvertFrom-Json
[SteamMonitorTray.L]::SetLanguage($global:SmtSession.Language)
[SteamMonitorTray.SessionBridge]::Connect($global:SmtSession.ShellPipe, $global:SmtSession.Token)
Set-Location -LiteralPath $global:SmtSession.Profile.WorkingDirectory
Import-Module PSReadLine -ErrorAction Stop
# Process-local settings: do not change the user's profile or persist command history.
Set-PSReadLineOption -HistorySaveStyle SaveNothing -AddToHistoryHandler {
    param([string]$line)
    [SteamMonitorTray.SessionBridge]::Busy()
    return $true
}
$global:SmtOriginalPrompt = (Get-Command prompt).ScriptBlock
function global:prompt {
    [SteamMonitorTray.SessionBridge]::Prompt()
    & $global:SmtOriginalPrompt
}
function global:steam_monitor {
    $monitorArguments = @($args)
    $oneShot = @('--setup','--doctor','--help','-h','--version','--generate-config','--set-steam-api-key','--set-webhook-url','--set-smtp-password','--send-test-email','--send-test-webhook','-i','--info','-r','--resolve-community-url')
    $managed = $true
    foreach ($argument in $monitorArguments) {
        if ($oneShot -contains $argument) { $managed = $false }
    }
    $prefix = @()
    if (!($monitorArguments -contains '--config-file')) { $prefix += @('--config-file', $global:SmtSession.Profile.ConfigFile) }
    if (!($monitorArguments -contains '--env-file')) {
        $envPath = $global:SmtSession.Profile.EnvFile
        if ([string]::IsNullOrEmpty($envPath)) { $envPath = 'none' }
        $prefix += @('--env-file', $envPath)
    }
    $result = 0
    if ($managed) { [SteamMonitorTray.SessionBridge]::Started() }
    try {
        $launcher = $global:SmtSession.Profile.Executable
        $name = [IO.Path]::GetFileName($launcher).TrimEnd(' ', '.')
        if ($name -in @('steam_monitor.exe', 'steam_monitor')) {
            # LG TV Companion scans process names for Steam streaming. Recheck
            # every invocation, including retries and --version.
            $helper = Join-Path $PSScriptRoot 'EngineUpdate.py'
            $json = & $global:SmtSession.PythonPath -I -B $helper _launcher $launcher
            $plan = if ($LASTEXITCODE -eq 0) { $json | ConvertFrom-Json }
            if (!$plan.ok -or ![IO.File]::Exists($plan.python)) {
                $global:LASTEXITCODE = $result = 1
                Write-Host ([SteamMonitorTray.L]::Text('无法验证 steam_monitor.exe 的 pip 入口和 Python 路径。为避免误报串流，已取消启动。请选择受支持的 pip 安装。', @())) -ForegroundColor Red
                return
            }
            # Keep distlib's own __main__ and argv[0] normalization. The EXE is
            # a ZIP input, never the process image. Preserve native console I/O.
            $worker = Join-Path $PSScriptRoot 'SteamMonitorTray.Monitor.exe'
            if ($plan.library -and [IO.File]::Exists($worker)) {
                $mode = if ($plan.userSite) { 'user' } else { 'standard' }
                & $worker $plan.library $plan.python $mode $launcher @prefix @monitorArguments
            } else {
                Write-Host ([SteamMonitorTray.L]::Text('专用监测进程不可用，正在使用 python.exe 兼容模式。', @())) -ForegroundColor Yellow
                if ($plan.userSite) {
                    # Expose the verified user site without enabling .pth startup hooks.
                    $bootstrap = 'import runpy,sys; sys.path.insert(0,sys.argv[1]); del sys.argv[:2]; runpy.run_path(sys.argv[0],run_name=__name__)'
                    & $plan.python -I -B -c $bootstrap $plan.userSite $launcher @prefix @monitorArguments
                } else {
                    & $plan.python -I -B $launcher @prefix @monitorArguments
                }
            }
        } else {
            & $launcher @prefix @monitorArguments
        }
        $result = $LASTEXITCODE
    }
    catch [System.Management.Automation.PipelineStoppedException] { $result = 0; throw }
    catch { $global:LASTEXITCODE = $result = 1; Write-Error -ErrorRecord $_ -ErrorAction Continue }
    finally { if ($managed) { [SteamMonitorTray.SessionBridge]::Stopped([int]$result) } }
}
# An explicit path bypasses aliases, but typing the bare .exe name in this
# dedicated shell should not accidentally start a different copy from PATH.
if ([IO.Path]::GetFileName($global:SmtSession.Profile.Executable) -eq 'steam_monitor.exe') {
    Set-Alias -Scope Global -Name steam_monitor.exe -Value steam_monitor
}
function global:Invoke-SteamMonitorTrayStart { steam_monitor }
Set-PSReadLineKeyHandler -Chord F24 -BriefDescription SteamMonitorTray -ScriptBlock {
    $request = [SteamMonitorTray.SessionBridge]::TakeRequest()
    if (!$request) { return }
    $line = ''; $cursor = 0
    [Microsoft.PowerShell.PSConsoleReadLine]::GetBufferState([ref]$line, [ref]$cursor)
    if ($line.Length -ne 0) { [SteamMonitorTray.SessionBridge]::RejectInput(); return }
    if ($request -eq 'Start') {
        [Microsoft.PowerShell.PSConsoleReadLine]::Insert('Invoke-SteamMonitorTrayStart')
    }
    elseif ($request -eq 'Exit') {
        [SteamMonitorTray.SessionBridge]::Exiting()
        [Microsoft.PowerShell.PSConsoleReadLine]::Insert('exit')
    }
    [Microsoft.PowerShell.PSConsoleReadLine]::AcceptLine()
}
Write-Host ([SteamMonitorTray.L]::Text('SteamMonitorTray — 使用 steam_monitor 启动，Ctrl+C 停止，最小化收进托盘。', @())) -ForegroundColor Cyan
