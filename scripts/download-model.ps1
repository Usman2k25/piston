# Downloads the all-MiniLM-L6-v2 sentence-embedding model (ONNX, about 90 MB) used for the AI's vector search.
# Run once from the repository root:  powershell -ExecutionPolicy Bypass -File scripts/download-model.ps1
# Without it the API still works: AI search falls back to PostgreSQL full-text search.
$ErrorActionPreference = 'Stop'
$target = Join-Path $PSScriptRoot '..\models\all-MiniLM-L6-v2'
$base = 'https://huggingface.co/sentence-transformers/all-MiniLM-L6-v2/resolve/main'
New-Item -ItemType Directory -Force $target | Out-Null
foreach ($file in @(@{ Url = "$base/onnx/model.onnx"; Name = 'model.onnx' }, @{ Url = "$base/vocab.txt"; Name = 'vocab.txt' })) {
    $path = Join-Path $target $file.Name
    if (Test-Path $path) { Write-Host "$($file.Name) already present"; continue }
    Write-Host "Downloading $($file.Name)..."
    Invoke-WebRequest -Uri $file.Url -OutFile $path -UseBasicParsing
}
Write-Host "Model ready in $((Resolve-Path $target).Path)"
