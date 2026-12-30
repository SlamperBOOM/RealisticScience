param([Parameter(Mandatory)][string]$Tag)
$ErrorActionPreference = 'Stop'
if ($Tag -cnotmatch '^v\d+\.\d+\.\d+$') { throw 'Expected vX.Y.Z' }
$root = Split-Path $PSScriptRoot
$commit = git -C $root rev-parse --verify "refs/tags/$Tag^{commit}"
if ($LASTEXITCODE -ne 0) { throw 'Unknown tag' }
$temp = New-Item -ItemType Directory -Path "$root\obj\release-$([guid]::NewGuid())" -Force
try {
    git -C $root archive --format=zip "--output=$temp\source.zip" $commit
    if ($LASTEXITCODE -ne 0) { throw 'Cannot export tag' }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory("$temp\source.zip", "$temp\src")
    $props = [xml](Get-Content "$temp\src\Directory.Build.props" -Raw)
    $version = $props.Project.PropertyGroup.Version
    if ("v$version" -cne $Tag) { throw "Tag $Tag does not match version $version" }
    dotnet msbuild "$temp\src\Release.proj" -v:minimal
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed' }
    $name = "RealisticScience-$version.zip"
    New-Item -ItemType Directory -Force "$root\dist" | Out-Null
    Copy-Item -LiteralPath "$temp\src\dist\$name" -Destination "$root\dist\$name" -Force
    Write-Host "Built $root\dist\$name from $commit"
} finally {
    if ($temp.Parent.FullName -eq "$root\obj" -and $temp.Name -like 'release-*') {
        Remove-Item -LiteralPath $temp.FullName -Recurse -Force
    }
}
