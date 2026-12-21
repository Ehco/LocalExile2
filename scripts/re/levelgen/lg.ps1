# Run the PoE2 level generator. The optional "poe2" prefix remains supported.
$ErrorActionPreference = 'Continue'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..\..')).Path
$out = Join-Path $PSScriptRoot 'bin\lg'
$dll = Join-Path $out 'levelgen.dll'

$sources = @(Get-ChildItem -Path $PSScriptRoot -File -Filter '*.cs') + @(Get-ChildItem -Path $PSScriptRoot -File -Filter '*.csproj') +
    @(Get-ChildItem -Path (Join-Path $root 'src\GameServer.Data') -Recurse -File -Include '*.cs', '*.csproj' |
        Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' })
$newest = ($sources | Measure-Object -Property LastWriteTimeUtc -Maximum).Maximum
if (-not (Test-Path $dll) -or (Get-Item $dll).LastWriteTimeUtc -lt $newest) {
    $build = & dotnet build (Join-Path $PSScriptRoot 'LevelGen.csproj') -o $out -nologo -v q 2>&1
    if ($LASTEXITCODE -ne 0) { $build | Select-String -Pattern 'error' | ForEach-Object { $_.Line }; exit 1 }
}
& dotnet $dll @args
exit $LASTEXITCODE
