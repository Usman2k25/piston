# Writes docs/API.md from the running API's Swagger document.
# Start the API first:  dotnet run --project src/Piston.Api --launch-profile http
# Then, from the repository root:  powershell -ExecutionPolicy Bypass -File scripts/generate-api-docs.ps1
param(
    [string]$SwaggerUrl = "http://localhost:5080/swagger/v1/swagger.json",
    [string]$Output = "docs/API.md"
)

$ErrorActionPreference = "Stop"
# Read the bytes and decode as UTF-8 ourselves: Windows PowerShell 5.1 would guess the wrong encoding.
$bytes = (New-Object System.Net.WebClient).DownloadData($SwaggerUrl)
$doc = [System.Text.Encoding]::UTF8.GetString($bytes) | ConvertFrom-Json

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("# Piston API")
$lines.Add("")
$lines.Add("Generated from the Swagger document by ``scripts/generate-api-docs.ps1``; do not edit by hand.")
$lines.Add("Open ``/swagger`` on a running API to try every endpoint. All owner endpoints need a bearer token")
$lines.Add("(``POST /api/auth/login``); another owner's data always answers 404. Errors are RFC 7807 ProblemDetails.")
$lines.Add("")

# Group operations by their tag (the controller name).
$operations = foreach ($path in $doc.paths.PSObject.Properties) {
    foreach ($verb in $path.Value.PSObject.Properties) {
        $op = $verb.Value
        $tag = if ($op.tags) { $op.tags[0] } else { "Other" }
        $codes = ($op.responses.PSObject.Properties.Name | Sort-Object) -join ", "
        $summary = if ($op.summary) { ($op.summary -replace "\r?\n", " ").Trim() } else { "" }
        [pscustomobject]@{ Tag = $tag; Method = $verb.Name.ToUpperInvariant(); Path = $path.Name; Summary = $summary; Codes = $codes }
    }
}

foreach ($group in $operations | Group-Object Tag | Sort-Object Name) {
    $lines.Add("## $($group.Name)")
    $lines.Add("")
    $lines.Add("| Method | Path | What it does | Responses |")
    $lines.Add("|---|---|---|---|")
    foreach ($op in $group.Group | Sort-Object Path, Method) {
        $lines.Add("| $($op.Method) | ``$($op.Path)`` | $($op.Summary -replace '\|', '/') | $($op.Codes) |")
    }
    $lines.Add("")
}

$count = @($operations).Count
$lines.Add("_$count endpoints._")
$lines.Add("")
$lines.Add("SignalR hub: ``/hubs/notifications`` (JWT in the ``access_token`` query string). Events: ``JobQueued``,")
$lines.Add("``JobProcessing``, ``JobCompleted``, ``JobFailed``, ``RecordSynced``, ``BookingChanged``, ``DashboardChanged``.")

[System.IO.File]::WriteAllLines((Join-Path (Get-Location) $Output), $lines, (New-Object System.Text.UTF8Encoding($false)))
Write-Host "Wrote $Output ($count endpoints)."
