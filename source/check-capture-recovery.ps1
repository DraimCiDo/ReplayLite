$ErrorActionPreference = 'Stop'
$OutputEncoding = [Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$appRoot = Split-Path -Parent $PSScriptRoot
$checks = foreach ($name in 'capture-recovery', 'capture-window') {
    $root = Join-Path $appRoot (".deps-cache\$name-" + [Guid]::NewGuid().ToString('N'))
    $process = Start-Process -FilePath (Join-Path $appRoot 'ReplayLite.exe') -ArgumentList "--$name-test", ('"' + $root + '"') -WindowStyle Hidden -PassThru
    [pscustomobject]@{ Name = $name; Process = $process; Report = Join-Path $root "$name-test.txt" }
}
$failed = $false; $deadline = [DateTime]::UtcNow.AddSeconds(75)
foreach ($check in $checks) {
    $left = [Math]::Max(0, [int]($deadline - [DateTime]::UtcNow).TotalMilliseconds)
    if (-not $check.Process.WaitForExit($left)) { $check.Process.Kill(); Write-Output "$($check.Name): timed out"; $failed = $true; continue }
    Write-Output ([IO.File]::ReadAllText($check.Report))
    if ($check.Process.ExitCode -ne 0) { $failed = $true }
}
if ($failed) { throw 'Capture recovery check failed' }
