param([Parameter(ValueFromRemainingArguments = $true)][string[]]$GraphArguments)
$ErrorActionPreference = 'Stop'
$toolRoot = (uv tool dir).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Could not locate the Graphify tool environment.' }
$graphifyPython = Join-Path $toolRoot 'graphifyy\Scripts\python.exe'
& $graphifyPython (Join-Path $PSScriptRoot 'Query-ProjectGraph.py') @GraphArguments
exit $LASTEXITCODE
