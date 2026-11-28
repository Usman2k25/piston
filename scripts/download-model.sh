#!/bin/sh
# Downloads the all-MiniLM-L6-v2 sentence-embedding model (ONNX, about 90 MB) used for the AI's vector search.
# Usage: scripts/download-model.sh [target-folder]   (default: models/all-MiniLM-L6-v2)
# Without it the API still works: AI search falls back to PostgreSQL full-text search.
set -e
TARGET="${1:-models/all-MiniLM-L6-v2}"
BASE="https://huggingface.co/sentence-transformers/all-MiniLM-L6-v2/resolve/main"
mkdir -p "$TARGET"
[ -f "$TARGET/model.onnx" ] || curl -fSL -o "$TARGET/model.onnx" "$BASE/onnx/model.onnx"
[ -f "$TARGET/vocab.txt" ] || curl -fSL -o "$TARGET/vocab.txt" "$BASE/vocab.txt"
echo "Model ready in $TARGET"
