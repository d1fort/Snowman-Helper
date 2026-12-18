# Builds the program, runs the tests and packs dist\Snowman-Helper-<version>-Windows.zip.
# Needs the .NET SDK: https://dotnet.microsoft.com/download
$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

dotnet build src -c Release -nologo
if ($LASTEXITCODE) { throw "Build failed" }
dotnet build tests/Tests.csproj -c Release -nologo
if ($LASTEXITCODE) { throw "Test build failed" }
& "tests/bin/Release/net48/Tests.exe" "tests/fixtures"
if ($LASTEXITCODE) { throw "Tests failed" }

$version = ([xml](Get-Content src/SnowmanHelper.csproj)).Project.PropertyGroup.Version
New-Item -ItemType Directory -Force dist | Out-Null
Copy-Item "src/bin/Release/net48/Snowman Helper.exe", "START.txt" dist -Force
Compress-Archive -Path "dist/Snowman Helper.exe", "dist/START.txt" -DestinationPath "dist/Snowman-Helper-$version-Windows.zip" -Force
Write-Output "Ready: dist/Snowman-Helper-$version-Windows.zip"
