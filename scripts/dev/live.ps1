param([ValidateSet('Check','Start','Stop')] [string]$Action='Check', [switch]$Disconnect)
$ErrorActionPreference='Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Set-Location -LiteralPath $root
trap {
    [void][IO.Directory]::CreateDirectory((Join-Path $root 'logs'))
    [IO.File]::WriteAllText((Join-Path $root 'logs/waypoint-error.log'), $_.Exception.Message)
    exit 1
}
function Get-LocalServer($role) {
    Get-Process -Name "GameServer.$role" -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq (Join-Path $root "GameServer.$role.exe") }
}
function Stop-LocalServer($process) {
    $signal = [Threading.EventWaitHandle]::OpenExisting("Local\LocalExile2.Stop.$($process.Id)")
    try { [void]$signal.Set() } finally { $signal.Dispose() }
    if (!$process.WaitForExit(10000)) { throw "Timeout $($process.Id)" }
}
$ports=@{Auth=21265;Gateway=6112}
if ($Action -eq 'Stop') {
    foreach($role in 'Gateway','Auth') {
        foreach ($server in @(Get-LocalServer $role)) {
            if (!$Disconnect -and ([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpConnections() |
                Where-Object { $_.LocalEndPoint.Port -eq $ports[$role] -and $_.State -eq 'Established' })) { exit 23 }
        }
    }
    foreach($role in 'Gateway','Auth') { foreach ($server in @(Get-LocalServer $role)) { Stop-LocalServer $server } }
    exit 0
}
$batch = Join-Path $root '启动服务端.bat'
foreach($f in @($batch,'GameServer.Auth.exe','GameServer.Gateway.exe','data/login-keys.json','data/poe2/gems.json')) {
    if (!(Test-Path -LiteralPath $f -PathType Leaf)) { throw "Missing $f" }
}
# Consume only literal server switches, never execute commands from the old console launcher.
foreach($line in [IO.File]::ReadAllLines($batch,[Text.Encoding]::Default)) {
    if ($line -match '^set "(Game_[A-Za-z0-9_]+)=([^"%]+)"$') {
        [Environment]::SetEnvironmentVariable($Matches[1],$Matches[2],'Process')
    }
}
$env:Game_BIND='127.0.0.1'
$env:Game_LOGIN_PORT='21265'
$env:Game_GATEWAY_PORT='6112'
$env:Game_CLIENT='poe2'
$env:Game_POE2_BUILD='1.0'
if (!(Get-Command node.exe -ErrorAction SilentlyContinue)) {
    $env:Path = "$env:USERPROFILE\.cache\codex-runtimes\codex-primary-runtime\dependencies\node\bin;$env:Path"
}
if (!(Get-Command node.exe -ErrorAction SilentlyContinue)) { throw 'Missing node.exe' }
if ($Action -eq 'Check') { exit 0 }
[void][IO.Directory]::CreateDirectory((Join-Path $root 'logs'))
$started = @()
try {
    foreach($role in 'Auth','Gateway') {
        if (Get-LocalServer $role) { continue }
        if ([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port -contains $ports[$role]) { throw "Port occupied $($ports[$role])" }
        $p = Start-Process -FilePath (Join-Path $root "GameServer.$role.exe") -WindowStyle Hidden -WorkingDirectory $root -PassThru -RedirectStandardOutput "$root\logs\$role.log" -RedirectStandardError "$root\logs\$role.err.log"
        $started += $p
        $until = [DateTime]::UtcNow.AddSeconds(30)
        do {
            Start-Sleep -Milliseconds 250
            if ($p.HasExited -or [DateTime]::UtcNow -gt $until) { throw "Check logs/$role.err.log" }
        } until ([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port -contains $ports[$role])
    }
} catch {
    foreach($p in $started) { if (!$p.HasExited) { Stop-LocalServer $p } }
    throw
}
