param([Parameter(Mandatory)][string] $Directory)
$ErrorActionPreference = 'Stop'
$schemas = Join-Path $PSScriptRoot 'schema'
function Confirm-Document($document, $schema) {
    if (!(Test-Json -Json $document -Schema $schema -ErrorAction Stop)) {
        throw 'Invalid measurement document'
    }
}
$event = Get-Content (Join-Path $schemas 'event-v1.schema.json') -Raw | ConvertFrom-Json -AsHashtable
$schema = @{ '$schema' = $event['$schema']; type = 'array'; items = $event } | ConvertTo-Json -Depth 90 -Compress
$count = 0
$files = 0
foreach ($stream in (Get-ChildItem $Directory -Recurse -Filter '*.jsonl')) {
    $lines = @(Get-Content $stream.FullName)
    Confirm-Document ('[' + ($lines -join ',') + ']') $schema
    $count += $lines.Count
    $files++
}
$documents = @{
    'prediction.json' = 'prediction'; 'support-prediction.json' = 'prediction'
    'verdict.json' = 'verdict'; 'support-verdict.json' = 'support-verdict'
    'coverage.json' = 'coverage'
}
foreach ($entry in $documents.GetEnumerator()) {
    Confirm-Document (Get-Content (Join-Path $Directory $entry.Key) -Raw) (Get-Content (Join-Path $schemas ($entry.Value+'-v1.schema.json')) -Raw)
}
@{ streams = $files; events = $count; documents = $documents.Count; valid = $true } | ConvertTo-Json -Compress
