param (
    [Parameter(Mandatory = $true)]
    [string]$filePath
)

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'ScriptOptimizer\ScriptOptimizer.csproj'
& dotnet run --project $project -c Release -- $filePath --keywords-only
if ($LASTEXITCODE -ne 0) {
    throw "Mother Core keyword removal failed (exit $LASTEXITCODE). See the optimizer output above."
}
