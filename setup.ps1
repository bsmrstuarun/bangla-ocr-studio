$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Check-Exit { if ($LASTEXITCODE -ne 0) { throw "Command failed: $LASTEXITCODE" } }
py -3.12 -m venv .venv
Check-Exit
$python = Join-Path $PSScriptRoot '.venv\Scripts\python.exe'
& $python -m pip install --upgrade pip
Check-Exit
& $python -m pip install huggingface_hub onnxruntime opencv-python numpy rapidfuzz indra-ocr torch timm
Check-Exit
& $python -c "from huggingface_hub import snapshot_download; snapshot_download(repo_id='mhabrar/Orus-OCR-V0', local_dir='engine/orus_v0', token=False)"
Check-Exit
Push-Location engine/orus_v0
try { & $python run.py --demo; Check-Exit } finally { Pop-Location }
