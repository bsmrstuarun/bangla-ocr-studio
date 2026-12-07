#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
python3 -m venv .venv
.venv/bin/python -m pip install --upgrade pip
.venv/bin/python -m pip install huggingface_hub onnxruntime opencv-python numpy rapidfuzz indra-ocr torch timm
.venv/bin/python -c "from huggingface_hub import snapshot_download; snapshot_download(repo_id='mhabrar/Orus-OCR-V0', local_dir='engine/orus_v0', token=False)"
(cd engine/orus_v0 && ../../.venv/bin/python run.py --demo)
