# Bangla OCR Studio V2.1

Local Bangla and English printed and handwritten OCR using ASP.NET Core 10, Orus OCR V0 and optional Tesseract 5. Upload an image (up to 10 MiB), review editable text, confidence and label-based fields, and export results. Confidence is not measured accuracy.

## Requirements
- .NET 10 SDK, Git, Python 3.12 (64-bit recommended), internet for initial setup and sufficient disk space for PyTorch and model weights.
- Ubuntu or Windows 10/11; CPU inference. Windows setup is not yet tested.
- Optional Tesseract 5 with `ben` and `eng` language data for printed mode.
- Model: https://huggingface.co/mhabrar/Orus-OCR-V0 — review its non-commercial terms before downloading or deploying. No model weights are redistributed here.

## Ubuntu
Install .NET 10 SDK following https://learn.microsoft.com/dotnet/core/install/linux-ubuntu for your Ubuntu release. Then:
```bash
sudo apt update
sudo apt install git python3 python3-venv libgl1 libglib2.0-0 tesseract-ocr tesseract-ocr-ben tesseract-ocr-eng
# Ubuntu 24.04 may use libglib2.0-0t64 instead.
dotnet --version
python3 --version
git clone <YOUR_REPOSITORY_URL>
cd bangla-ocr-studio
bash setup.sh
dotnet restore
dotnet build
dotnet run
```
Python 3.12 is the version used in the successful local CLI test; other versions may need dependency adjustments.

## Windows (PowerShell)
Install .NET 10 SDK from https://dotnet.microsoft.com/download/dotnet/10.0, Python 3.12 from https://www.python.org/downloads/ and Git from https://git-scm.com/download/win. Reopen PowerShell.
```powershell
dotnet --version
py -3.12 --version
git clone <YOUR_REPOSITORY_URL>
cd bangla-ocr-studio
powershell -ExecutionPolicy Bypass -File setup.ps1
dotnet restore
dotnet build
dotnet run
```
Optional printed OCR: install Tesseract using the Windows installer linked from https://tesseract-ocr.github.io/tessdoc/Installation.html. Install Bengali and English language data. Add its installation folder to PATH or set `$env:TESSERACT_PATH = 'C:\Program Files\Tesseract-OCR\tesseract.exe'` before running .NET. Verify `tesseract --list-langs` (or invoke the executable by full path). If native Python imports fail, install Microsoft Visual C++ Redistributable x64.

## Use
Open http://127.0.0.1:5080, choose AI mode for handwriting or printed mode for Tesseract, upload an image and extract text. Check http://127.0.0.1:5080/api/health for model file presence. The health endpoint does not test inference.

## Troubleshooting
Run from the project root, not a separate upgrade folder. Preserve `.venv` and `engine/orus_v0`. If model access fails, check upstream availability and permissions; do not switch to V1 weights. Setup scripts use V0 only. Dependencies are not pinned; record the versions from your successful environment (`.venv/bin/python -m pip freeze > requirements-lock.txt`) and test a clean installation before publishing a release.

Ubuntu CLI smoke test:
```bash
(cd engine/orus_v0 && ../../.venv/bin/python run.py /absolute/path/to/sample.jpg --json)
```
Windows CLI smoke test:
```powershell
$python = Join-Path (Get-Location) '.venv\Scripts\python.exe'
Push-Location engine/orus_v0
& $python run.py 'C:\path\sample.jpg' --json
Pop-Location
```
For local debugging with synthetic images only, set `ASPNETCORE_ENVIRONMENT=Development` and `OCR_DEBUG=1` before running. Never log confidential OCR content. Offline environment flags do not guarantee complete network isolation; verify with networking disabled if required. The server binds to loopback only and has no authentication; do not expose it publicly without security hardening.

## License and status
Choose a license for your own application code separately. Third-party model and dependency terms remain applicable. Orus V0 is non-commercial; do not use for commercial/banking deployment without permission. Setup scripts and Windows installation have not been executed in the authoring environment. The user confirmed V0 CLI inference on Ubuntu, not a clean cross-platform installation.
