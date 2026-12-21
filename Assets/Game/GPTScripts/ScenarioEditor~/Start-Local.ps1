param([int]$Port = 5182)

$ErrorActionPreference = 'Stop'
& python -m http.server $Port --bind 127.0.0.1 --directory $PSScriptRoot
if ($LASTEXITCODE -ne 0) { throw 'The scenario editor server did not start.' }
