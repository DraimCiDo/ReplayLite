$ErrorActionPreference = 'Stop'
$appRoot = Split-Path -Parent $PSScriptRoot
$root = Join-Path $appRoot ('.deps-cache/screens-' + [Guid]::NewGuid().ToString('N'))
$process = Start-Process -FilePath (Join-Path $appRoot 'ReplayLite.exe') -ArgumentList '--capture-screens', ('"' + $root + '"') -WorkingDirectory $appRoot -WindowStyle Hidden -PassThru
if (-not $process.WaitForExit(120000)) { $process.Kill(); throw 'Screen capture timed out' }
if ($process.ExitCode -ne 0) { throw ([IO.File]::ReadAllText((Join-Path $root 'error.txt'))) }
$output = Join-Path $appRoot '.deps-cache/screens'
New-Item -ItemType Directory -Path $output -Force | Out-Null
Copy-Item -Path (Join-Path $root '*.png') -Destination $output
