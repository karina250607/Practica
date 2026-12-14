param(
    [string]$MySqlDataPath,
    [switch]$Test,
    [switch]$Installer
)
$ErrorActionPreference = 'Stop'
$installerDir = Join-Path $PSScriptRoot 'Installer'
if (-not (Test-Path (Join-Path $installerDir 'autocar.ico'))) {
    & (Join-Path $installerDir 'MakeIcon.ps1')
}
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$msbuild = $null
if (Test-Path $vswhere) {
    $msbuild = & $vswhere -latest -prerelease -products '*' -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1
}
if (-not $msbuild) {
    $msbuild = Get-ChildItem "$env:ProgramFiles\Microsoft Visual Studio" -Filter MSBuild.exe -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -match '\\MSBuild\\Current\\Bin\\MSBuild.exe$' } |
        Select-Object -First 1 -ExpandProperty FullName
}
if (-not $msbuild) { throw 'MSBuild not found. Install Visual Studio with .NET desktop development and .NET Framework 4.7.2 targeting pack.' }
$target = if ($Test) { Join-Path $PSScriptRoot 'Tests\Practica.Tests.csproj' } else { Join-Path $PSScriptRoot 'Practica.sln' }
$arguments = @($target, '/t:Build', '/p:Configuration=Release', '/v:minimal', '/nologo')
if ($MySqlDataPath) { $arguments += "/p:MySqlDataPath=$MySqlDataPath" }
& $msbuild @arguments
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
if ($Test) {
    & (Join-Path $PSScriptRoot 'Tests\bin\Practica.Tests.exe')
    exit $LASTEXITCODE
}
if ($Installer) {
    $iscc = Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'
    if (-not (Test-Path $iscc)) { throw 'Inno Setup 6 not found. Install it from jrsoftware.org and run the build again.' }
    & $iscc (Join-Path $installerDir 'AUTOCAR.iss')
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Write-Host ('Installer folder: ' + (Join-Path $installerDir 'Output'))
}
