param([switch]$Package)
$ErrorActionPreference = 'Stop'
$projects = @('PickBlock','EarthyExtension','FrontierGround','FrameDiagnostics','BetterCraftingBridge')
foreach ($project in $projects) {
    dotnet build (Join-Path $PSScriptRoot "$project/$project.csproj") --nologo -v minimal
    if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}
foreach ($test in @('PickBlock','FrameDiagnostics','FrontierGround')) {
    dotnet run --project (Join-Path $PSScriptRoot "tests/$test")
    if ($LASTEXITCODE -ne 0) { throw "Checks failed: $test" }
}
if ($Package) {
    $outputRoot = Join-Path $PSScriptRoot 'artifacts'
    New-Item -ItemType Directory -Path $outputRoot -Force | Out-Null
    foreach ($project in $projects) {
        $source = Join-Path $PSScriptRoot $project
        $manifest = Get-Content -LiteralPath (Join-Path $source 'manifest.json') -Raw | ConvertFrom-Json
        $stage = Join-Path $outputRoot ("stage-" + [guid]::NewGuid().ToString('N'))
        $folder = Join-Path $stage $project
        New-Item -ItemType Directory -Path $folder -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $source 'manifest.json'),(Join-Path $source 'README.md'),(Join-Path $source "bin/Debug/net6.0/$($manifest.EntryDll)") -Destination $folder
        if (Test-Path -LiteralPath (Join-Path $source 'assets')) { Copy-Item -LiteralPath (Join-Path $source 'assets') -Destination $folder -Recurse }
        if ($project -eq 'EarthyExtension') { Copy-Item -LiteralPath (Join-Path $source 'palette.json') -Destination $folder }
        $archive = Join-Path $outputRoot "$project-$($manifest.Version).zip"
        Compress-Archive -LiteralPath $folder -DestinationPath $archive -Force
        Write-Host "Packaged $archive"
    }
}

