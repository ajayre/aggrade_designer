<#
.SYNOPSIS
    Publishes AgGrade Designer and builds its Windows installer.

.DESCRIPTION
    The version comes from APPLICATION_VERSION in ProjectDocument.cs.
    The finished installer is written next to this script.
    Intermediate files go to the temp folder, so the normal bin and obj folders are not touched.

.EXAMPLE
    powershell -ExecutionPolicy Bypass -File .\Build-Installer.ps1
#>

$ErrorActionPreference = 'Stop'

$RepoRoot    = Split-Path -Parent $PSScriptRoot
$Project     = Join-Path $RepoRoot 'Application\AgGradeDesigner\AgGradeDesigner.csproj'
$VersionFile = Join-Path $RepoRoot 'Application\AgGradeDesigner.Core\Models\ProjectDocument.cs'
$WorkDir     = Join-Path ([IO.Path]::GetTempPath()) 'AgGradeDesigner-installer'
$PublishDir  = Join-Path $WorkDir 'publish'

# Find the Inno Setup 6 compiler.
$Iscc = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $Iscc) { throw 'Inno Setup 6 was not found. Install it from https://jrsoftware.org/isdl.php' }

# Read the application version.
$Match = Select-String -Path $VersionFile -Pattern 'APPLICATION_VERSION\s*=\s*"(\d+\.\d+\.\d+)"'
if (-not $Match) { throw "APPLICATION_VERSION was not found in $VersionFile" }
$Version = $Match.Matches[0].Groups[1].Value
Write-Host "Building AgGrade Designer $Version"

# Warn when the installer would contain work that is not committed.
if (Get-Command git -ErrorAction SilentlyContinue) {
    if (git -C $RepoRoot status --porcelain -- Application) {
        Write-Warning 'Application has uncommitted changes. They will be included in this installer.'
    }
}

# Start from an empty publish folder so removed files do not end up in the installer.
if (Test-Path $PublishDir) { Remove-Item $PublishDir -Recurse -Force }

# Self-contained: the customer does not need to install .NET.
dotnet publish $Project -c Release -r win-x64 --self-contained true `
    --artifacts-path (Join-Path $WorkDir 'artifacts') -o $PublishDir `
    "-p:Version=$Version" -p:DebugType=none -nologo -v:m
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

& $Iscc /Qp "/DAppVersion=$Version" "/DPublishDir=$PublishDir" (Join-Path $PSScriptRoot 'AgGradeDesigner.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed.' }

$Setup = Get-Item (Join-Path $PSScriptRoot "AgGradeDesigner-Setup-$Version.exe")
Write-Host ("Created {0} ({1:N0} MB)" -f $Setup.FullName, ($Setup.Length / 1MB))
