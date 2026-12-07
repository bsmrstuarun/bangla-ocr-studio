# Bangla OCR Studio

**Local-first Bangla and English optical character recognition for printed and handwritten documents.**

![Version](https://img.shields.io/badge/version-2.1-blue) ![.NET](https://img.shields.io/badge/.NET-10-512BD4) ![Python](https://img.shields.io/badge/Python-3.12-3776AB) ![Platform](https://img.shields.io/badge/platform-Ubuntu%20%7C%20Windows-lightgrey)

## 1. Overview

Bangla OCR Studio is a browser-based image-to-text application built with ASP.NET Core. It integrates the Orus OCR V0 AI engine for handwritten and printed Bangla/English text and an optional Tesseract engine for conventional printed documents. Inference runs on the host machine rather than through a cloud OCR API. Internet access is required for initial dependency and model installation.

The project aims to make Bangla document digitization accessible through a simple interface, editable Unicode text, recognition confidence, label-based field extraction and portable exports. It is a research/personal-use prototype; the upstream AI model has non-commercial terms.

## 2. Features

| Capability | Current implementation |
|---|---|
| AI OCR | Orus V0; handwritten and printed text, automatic language handling |
| Printed OCR | Optional Tesseract; Bangla, English or both |
| Input | JPG, JPEG, PNG, WebP, BMP, TIF, TIFF; maximum 10 MiB |
| Interface | Drag-and-drop, file selection, image preview, editable text |
| Recognition details | AI language, handwriting indicator, inference time and line confidence when supplied by upstream |
| Confidence | Mean AI line confidence or Tesseract word confidence |
| Field extraction | Regular expressions for explicitly labeled fields |
| Export | Clipboard, UTF-8 TXT, JSON containing edited text and original OCR metadata |
| Health | Local model file availability endpoint |
| Execution | CPU-oriented, local subprocess inference; one OCR request processed at a time |

Supported extensions are checked by the backend; actual decoding depends on the selected engine. Confidence is not measured accuracy. Handwritten Bangla CLI inference has been demonstrated on Ubuntu; other language/document combinations require benchmarking.

## 3. Current system architecture

The application uses a **single ASP.NET Core web host with subprocess-based OCR adapters**. It is a compact, single-host architecture, not a microservices system. The Python engine is not a separate HTTP service. There is no database, message broker, cloud OCR API or persistent document repository in V2.1.

```mermaid
flowchart TD
    U[User browser] --> UI[HTML / CSS / JavaScript UI]
    UI -->|Multipart HTTP POST| API[ASP.NET Core Minimal API]
    API --> V[Input validation and concurrency gate]
    V --> TMP[Temporary image workspace]
    TMP --> R{Selected engine}
    R -->|AI| P[Python subprocess: run.py]
    P --> M[Local Orus V0 model files]
    R -->|Printed| T[Tesseract subprocess]
    T --> L[Local ben / eng language data]
    P -->|JSON stdout| N[Text normalization and confidence aggregation]
    T -->|TXT and TSV| N
    N --> F[Regex-based field extraction]
    F -->|JSON response| UI
    UI --> E[Edit / Copy / TXT / JSON export]
    API --> C[Temporary workspace cleanup]
    UI -->|GET /api/health| API
```

### 3.1 Presentation layer

`wwwroot/index.html` contains the responsive interface, CSS styling and vanilla JavaScript. The browser previews the selected image using an object URL and submits it through `FormData` and `fetch`. It displays text and available metadata, supports manual correction, and generates downloadable files using browser Blob APIs. No React, Angular, Node.js or frontend build pipeline is required.

### 3.2 Application and API layer

`Program.cs` hosts static files and two Minimal API endpoints. It validates multipart input, size and allowed filename extensions, selects the OCR engine, manages temporary files, starts child processes, handles timeouts and parses output. A `SemaphoreSlim(1)` serializes recognition jobs within the application process to limit concurrent inference resource consumption. The implementation is intentionally compact; these responsibilities are not yet separate service classes.

### 3.3 AI inference layer

ASP.NET Core starts the local virtual environment's Python executable with `run.py <image> --json`, using `engine/orus_v0` as the working directory. Orus V0 owns model inference and its internal preprocessing, detection and recognition pipeline. The C# application consumes the JSON result rather than implementing neural network inference itself. The upstream model bundle includes ONNX weights; the exact internal model topology is not independently audited here.

### 3.4 Printed recognition layer

Tesseract runs as an external executable with LSTM mode (`--oem 1`), selected language data and page segmentation mode. It produces TXT and TSV files. The application reads recognized text and valid word-level confidence values from these outputs.

### 3.5 Post-processing and storage

Recognized text is trimmed and normalized to Unicode NFC. Regular expressions identify labeled values such as name and address. The API returns JSON, and the temporary working directory is deleted in a `finally` block on a best-effort basis. No OCR results are deliberately stored in a database. Model files and Python dependencies remain on disk. A process crash or cleanup failure may leave temporary files behind.

## 4. Technology stack and design rationale

| Technology | Responsibility and rationale |
|---|---|
| C# / .NET 10 | Cross-platform application host, asynchronous I/O, process orchestration and JSON handling. |
| ASP.NET Core Minimal APIs / Kestrel | Lightweight HTTP endpoints and static-file serving without a separate application server. |
| HTML5 / CSS3 / JavaScript | Dependency-light browser UI, responsive layout, uploads and local exports. |
| Python 3.12 / venv | Runs the upstream OCR CLI and isolates Python dependencies from the system environment. |
| Orus OCR V0 | AI recognition engine selected to support handwritten Bangla in addition to printed text. |
| ONNX Runtime | Installed inference dependency for the upstream ONNX model bundle; no direct C# ONNX integration yet. |
| OpenCV (`opencv-python`) | Installed upstream image-processing dependency; custom application-level preprocessing is not yet implemented. |
| NumPy | Numerical arrays and tensor/image data operations in the Python dependency stack. |
| PyTorch / timm | Installed to satisfy upstream vision/model dependencies; the C# host does not train models. |
| RapidFuzz | Installed upstream text-matching dependency; not evidence of an application-level spell checker. |
| indra-ocr | Installed upstream OCR dependency; not exposed as a separate application engine. |
| Hugging Face Hub | Downloads the model repository during setup; not a remote inference service. |
| Tesseract 5 | Optional conventional printed OCR with locally installed Bengali and English language data. |
| System.Text.Json / Regex | Built-in .NET JSON parsing and deterministic label-based field extraction. |
| Git / Bash / PowerShell | Source versioning and platform-specific installation automation. |

The Python package roles above describe their intended place in the dependency stack. Their exact use inside the upstream model has not been independently verified. No additional NuGet OCR library is declared in the current project file.

### Why two OCR engines?

Orus is the AI path for handwriting and mixed text. Tesseract offers an independent printed-text path with explicit language and layout controls. The user chooses the engine; V2.1 does not automatically fall back to Tesseract if AI inference fails.

### Why subprocesses rather than native ONNX in .NET?

Reusing the upstream Python CLI avoids reimplementing model-specific image processing and decoding. It also keeps Python dependencies isolated. The trade-off is process startup overhead and repeated model initialization; a persistent worker or native ONNX integration is a future optimization.

## 5. OCR request lifecycle

1. Select an image and recognition engine in the browser.
2. Submit multipart form data to `POST /api/ocr`.
3. Validate the upload (nonempty, at most 10 MiB, allowed extension). The multipart body limit is 12 MiB.
4. Acquire the single-request semaphore and create a unique temporary directory.
5. Save the input with its validated extension.
6. Run the selected engine. AI uses JSON stdout; printed OCR uses TXT/TSV files.
7. Normalize text, calculate confidence and extract labeled fields.
8. Return JSON; clean up temporary files and release the semaphore.
9. Review and edit the result in the browser before copying or exporting.

AI subprocess timeout: 10 minutes. Tesseract subprocess timeout: 90 seconds. These limits start after the child process is launched; queue waiting is not included. Cancellation attempts to terminate the child process tree.

### Confidence calculation

- AI: arithmetic mean of valid line scores in the range 0–1, multiplied by 100.
- Tesseract: arithmetic mean of valid nonnegative word confidence scores from TSV.
- Both are rounded to two decimal places; unavailable confidence is returned as `null`.

The two scores have different granularity and are not directly comparable accuracy metrics. Use labeled ground-truth datasets and character/word error rates (CER/WER) for evaluation.

### Structured fields

The backend recognizes explicit Bangla/English labels followed by a colon, full-width colon or hyphen on the same line: `name`, `fatherName`, `motherName`, `address`, `dateOfBirth`, `mobile`, `email`, `idNumber`. This is rule-based extraction, not semantic document understanding or identity verification. Fields and confidence reflect the original OCR result even after manual text edits.

## 6. Repository structure

```text
bangla-ocr-studio/
├── BanglaOCR.csproj          # net10.0 web project
├── Program.cs                # HTTP API and OCR orchestration
├── wwwroot/
│   └── index.html            # Browser UI
├── setup.sh                  # Ubuntu setup
├── setup.ps1                 # Windows setup
├── README.md
├── .gitignore
├── engine/                   # Downloaded; excluded from Git
│   └── orus_v0/
│       ├── run.py
│       ├── det.onnx
│       ├── orus_rec.onnx
│       └── ...               # Other upstream files
├── .venv/                    # Generated per platform; excluded
├── bin/                      # Build output; excluded
└── obj/                      # Build intermediates; excluded
```

## 7. Prerequisites

| Requirement | Details |
|---|---|
| Operating system | Ubuntu or Windows 10/11; Windows installation unverified |
| Architecture | 64-bit recommended |
| .NET | SDK 10.x (not only the runtime) |
| Python | 3.12 recommended; successful local CLI test used this version |
| Git | For cloning and version control |
| Internet | Initial package and model downloads |
| Hardware | CPU inference; sufficient RAM and disk for PyTorch and model files; minimum requirements not benchmarked |
| Tesseract | Optional 5.x with `ben` and `eng` language data |

Review [Orus V0 model terms](https://huggingface.co/mhabrar/Orus-OCR-V0) before downloading. The model is not redistributed with this project.

## 8. Ubuntu installation

### 8.1 Install system packages

```bash
sudo apt update
sudo apt install -y git python3 python3-venv python3-pip libgl1 \
  tesseract-ocr tesseract-ocr-ben tesseract-ocr-eng
# Ubuntu 24.04:
sudo apt install -y libglib2.0-0t64
# Ubuntu 22.04: use libglib2.0-0 instead of the preceding package.
```

Install .NET 10 using the [official Ubuntu installation guide](https://learn.microsoft.com/dotnet/core/install/linux-ubuntu). If the configured repository provides it:

```bash
sudo apt install -y dotnet-sdk-10.0
dotnet --info
python3 --version
tesseract --list-langs
```

Ubuntu 22.04 normally uses Python 3.10; obtain Python 3.12 through a trusted installation method if necessary. The current Bash script invokes `python3`; ensure it resolves to the intended interpreter, or change that invocation to `python3.12`. Do not replace Ubuntu's system Python symlink.

### 8.2 Clone and initialize

Replace `YOUR_USERNAME` with the repository owner's username.

```bash
git clone https://github.com/YOUR_USERNAME/bangla-ocr-studio.git
cd bangla-ocr-studio
chmod +x setup.sh
bash setup.sh
```

The script creates `.venv`, installs Python packages, downloads the V0 repository to `engine/orus_v0`, and runs the upstream demo. It currently uses unpinned dependencies and an unpinned upstream revision.

### 8.3 Verify and start

```bash
.venv/bin/python -m pip check
(cd engine/orus_v0 && ../../.venv/bin/python run.py --demo)
dotnet restore
dotnet build
dotnet run
```

Open http://127.0.0.1:5080. Stop the server with Ctrl+C.

## 9. Windows installation

Install [Git for Windows](https://git-scm.com/download/win), [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and [Python 3.12 x64](https://www.python.org/downloads/). Include the Python launcher. Reopen PowerShell.

```powershell
git --version
dotnet --info
py -3.12 --version
git clone https://github.com/YOUR_USERNAME/bangla-ocr-studio.git
Set-Location bangla-ocr-studio
powershell -ExecutionPolicy Bypass -File setup.ps1
.\.venv\Scripts\python.exe -m pip check
```

The execution policy override applies to the launched PowerShell process; review the script before running it. If native Python DLL imports fail, install the [Microsoft Visual C++ Redistributable x64](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist).

For printed OCR, install Tesseract from the [installation guide](https://tesseract-ocr.github.io/tessdoc/Installation.html), including Bengali and English language data. Configure the executable if it is not on PATH:

```powershell
$env:TESSERACT_PATH = 'C:\Program Files\Tesseract-OCR\tesseract.exe'
& $env:TESSERACT_PATH --list-langs
dotnet restore
dotnet build
dotnet run
```

Open http://127.0.0.1:5080. Windows setup and inference require end-to-end verification.

## 10. Configuration

| Setting | Default / behavior |
|---|---|
| HTTP address | `http://127.0.0.1:5080`, configured in Program.cs |
| Model directory | `engine/orus_v0` under application content root |
| `OCR_PYTHON` | Optional Python executable override; defaults to project `.venv` interpreter |
| `TESSERACT_PATH` | Optional Tesseract executable override; defaults to `tesseract` on PATH |
| `ASPNETCORE_ENVIRONMENT` | Set to `Development` only for local debugging |
| `OCR_DEBUG` | Set to `1` with Development to enable AI stderr logging; synthetic images only |
| `HF_HUB_OFFLINE`, `TRANSFORMERS_OFFLINE` | Set to `1` by the AI subprocess launcher |

There is no `OCR_MODEL_DIR` override in the reviewed source. Run from the project root or preserve the expected content-root structure. Offline flags are not a network sandbox.

## 11. API reference

### GET `/api/health`

```bash
curl http://127.0.0.1:5080/api/health
```

```json
{"version":"2.1","aiFilesPresent":true}
```

Checks the Python executable, `run.py`, `det.onnx` and `orus_rec.onnx`. It does not test imports, inference, all model dependencies or Tesseract readiness.

### POST `/api/ocr`

Content type: `multipart/form-data`.

| Field | Values |
|---|---|
| `image` | Required image file |
| `engine` | `ai` (default behavior) or `printed` |
| `language` | `ben+eng` (default), `ben`, `eng`; printed only |
| `mode` | `3` automatic (default), `6` single block, `11` sparse text; printed only |

```bash
curl -X POST http://127.0.0.1:5080/api/ocr \
  -F 'image=@sample.jpg' -F 'engine=ai'
```

```powershell
curl.exe -X POST http://127.0.0.1:5080/api/ocr `
  -F 'image=@sample.jpg' -F 'engine=printed' -F 'language=ben+eng' -F 'mode=6'
```

Illustrative response (not a benchmark):

```json
{
  "text": "Name: Example",
  "fields": {"name": "Example"},
  "confidence": 95.2,
  "metadata": null
}
```

`metadata` contains the original upstream JSON object in AI mode and is null for printed mode. Typical errors: 400 invalid input or printed recognition failure; 503 missing AI files; 504 subprocess timeout; 500 unexpected processing errors.

## 12. Testing and troubleshooting

### Independent AI smoke test

Ubuntu:

```bash
(cd engine/orus_v0 && ../../.venv/bin/python run.py /absolute/path/to/sample.jpg --json)
```

Windows:

```powershell
$python = Join-Path (Get-Location) '.venv\Scripts\python.exe'
Push-Location engine/orus_v0
try { & $python run.py 'C:\path\sample.jpg' --json } finally { Pop-Location }
```

| Symptom | Diagnostic / action |
|---|---|
| Local V0 model or Python environment missing | Run from project root; verify `.venv` interpreter and required model files. Do not run from an upgrade-only folder. |
| `host/fxr` does not exist | Check `dotnet --info`, executable symlink and package origins; repair consistent SDK/host packages using official Ubuntu guidance. Avoid removing runtimes needed by other services. |
| Model download 401 | Check upstream repository availability and access terms; do not substitute V1 weights. |
| Python module missing | Run the virtual environment's `python -m pip check`; inspect CLI error. |
| Tesseract not found | Install it or set `TESSERACT_PATH`. |
| Bengali language missing | Check `tesseract --list-langs`; install `ben` data. |
| Port 5080 occupied | Stop the conflicting process or change the configured listener in source. |
| AI output format unexpected | Check upstream CLI JSON compatibility; pin a tested model revision. |
| Low quality text | Use a clearer image and manually verify; no guaranteed accuracy or automatic spell correction. |

For reproducibility, capture the working environment and review platform-specific entries before committing:

```bash
.venv/bin/python -m pip freeze > requirements-lock.txt
```

Recommended regression tests: printed Bangla/English, handwritten Bangla/English, mixed text, invalid extensions, oversized files, missing models, timeout handling, concurrent uploads, Unicode export, labeled field extraction and offline inference with networking disabled. These are a proposed test plan, not completed automated tests.

## 13. Security, privacy and deployment

- The current host binds to loopback and has no authentication. Do not expose it directly to the internet.
- For private VPS testing, keep loopback binding and use an SSH tunnel from your workstation: `ssh -L 5080:127.0.0.1:5080 user@server`.
- Run as an unprivileged OS user. Do not process sensitive or production banking documents using this prototype.
- File extension and size validation are not complete content validation; image decompression limits, sandboxing, access control, rate limits and stronger resource management are needed for public deployment.
- Temporary cleanup is best effort; establish retention and cleanup controls for production.
- Do not enable verbose OCR stderr logging for confidential documents. Local inference does not automatically guarantee zero network access.
- HTTPS, authentication, authorization, monitoring and a security review are prerequisites for any public-facing deployment. Commercial model permission is a separate prerequisite.

## 14. Git and release management

Commit source, documentation and setup scripts only. Keep `.venv/`, `engine/`, build outputs, logs, secrets and private samples excluded. If `engine` was staged as an embedded Git repository, remove it from the index with `git rm --cached -f engine` (preserves local files), then verify `/engine/` in `.gitignore`.

```bash
git status
git add .
git diff --cached --name-only
git commit -m "Document Bangla OCR Studio V2.1"
```

For a new empty remote, configure `origin`, push `main`, and tag a release only after verification. Pin Python dependencies and the upstream model revision before claiming reproducible builds.

## 15. Current limitations and proposed roadmap

| Area | Status / proposed improvement |
|---|---|
| V2.1 | Current source: image OCR, metadata, label extraction, exports |
| V2.2 | Bangla spelling correction with original-text preservation |
| V2.3 | Optional OpenCV preprocessing: deskew, contrast, noise reduction |
| V2.4 | Interactive bounding-box overlay |
| V2.5 | Intelligent document/form extraction |
| V2.6 | PDF and multipage processing |
| Later | Batch processing, persistent inference worker, automated regression tests |
| V3 concept | Native .NET ONNX inference, subject to model compatibility |

No PDF OCR, persistent database, custom model training, authentication, automatic engine fallback or interactive bounding-box visualization is implemented in the reviewed V2.1 source. The roadmap is proposed, not a release commitment.

## 16. License and third-party acknowledgments

Application source licensing is to be selected by the repository owner. No application license is assumed. Orus OCR V0 is subject to its upstream non-commercial terms; do not use it for commercial or banking deployment without appropriate permission. A license on this application's source does not override third-party terms.

- [Orus OCR V0](https://huggingface.co/mhabrar/Orus-OCR-V0)
- [ASP.NET Core](https://learn.microsoft.com/aspnet/core/)
- [ONNX Runtime](https://onnxruntime.ai/)
- [Tesseract](https://github.com/tesseract-ocr/tesseract)
- [OpenCV](https://opencv.org/)
- [Python](https://www.python.org/)

## 17. Verification status

| Item | Status |
|---|---|
| V2.1 application source and setup scripts | Reviewed for this documentation |
| Handwritten Bangla V0 CLI on Ubuntu | Confirmed in the original developer's local test |
| Fresh Ubuntu installation | Not independently verified |
| Windows installation and inference | Not verified |
| Full V2.1 build and browser regression | Not independently verified in the documentation environment |
| Dependency and model revision pinning | Pending |
| Accuracy / performance benchmarks | Pending |
| Commercial production readiness | Not established |

---

**Bangla OCR Studio V2.1** — Local-first document recognition prototype.
