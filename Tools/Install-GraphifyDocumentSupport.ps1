$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
Set-Location -LiteralPath $projectRoot

if (-not (Get-Command uv -ErrorAction SilentlyContinue)) {
    throw 'uv was not found. Run this in the PowerShell session where Graphify works.'
}
$toolRoot = (uv tool dir).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Could not locate the uv tool directory.' }
$graphifyPython = Join-Path $toolRoot 'graphifyy\Scripts\python.exe'
if (-not (Test-Path -LiteralPath $graphifyPython)) { throw "Graphify Python was not found: $graphifyPython" }
$graphifyVersion = (& $graphifyPython -c "import importlib.metadata as m; print(m.version('graphifyy'))").Trim()
if ($LASTEXITCODE -ne 0) { throw 'Could not read the installed Graphify version.' }

Write-Host "Adding PDF, Word, and Excel support to Graphify $graphifyVersion..."
uv tool install --force "graphifyy[pdf,office]==$graphifyVersion"
if ($LASTEXITCODE -ne 0) { throw 'Dependency installation failed. Check the connection to PyPI; the project graph has not been rebuilt.' }

@'
import json
import importlib.metadata as metadata
from pathlib import Path
from graphify.detect import detect, docx_to_markdown, extract_pdf_text
import pypdf, docx, openpyxl, markdownify

root = Path.cwd()
out = root / 'graphify-out'
out.mkdir(exist_ok=True)
versions = {name: metadata.version(name) for name in ('graphifyy', 'pypdf', 'python-docx', 'openpyxl', 'markdownify')}
result = detect(root)
failures = result.get('skipped_sensitive', [])
checked = []
for path in sorted(root.glob('*.docx')) + sorted((root / 'Docs').glob('*.docx')):
    text = docx_to_markdown(path)
    checked.append({'file': str(path.relative_to(root)), 'words': len(text.split())})
    if not text.strip():
        failures.append(f'{path}: empty Word extraction')
for name in result['files'].get('paper', []):
    path = Path(name)
    if path.suffix.lower() == '.pdf':
        text = extract_pdf_text(path)
        checked.append({'file': str(path.relative_to(root)), 'words': len(text.split())})
        if not text.strip():
            failures.append(f'{path}: empty PDF extraction')
report = {'versions': versions, 'counts': {k: len(v) for k, v in result['files'].items()}, 'checked_documents': checked, 'skipped': failures}
(out / 'DOCUMENT_EXTRACTION_CHECK.json').write_text(json.dumps(report, indent=2), encoding='utf-8')
print(json.dumps(report, indent=2))
if failures:
    raise SystemExit('Some files were skipped; review DOCUMENT_EXTRACTION_CHECK.json before rebuilding.')
print('Native document dependencies and project detection verified. Existing graph preserved.')
'@ | & $graphifyPython -
if ($LASTEXITCODE -ne 0) { throw 'Document extraction verification failed.' }
Write-Host 'Document support is ready. Return to the TSS2 chat to rebuild the combined code/document graph.'
