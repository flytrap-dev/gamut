param([Parameter(Mandatory)][string]$Notes)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$version = ([xml](Get-Content app\Gamut.csproj)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$tag = "v$version"

function Invoke-Checked([scriptblock]$Command) { & $Command; if ($LASTEXITCODE) { throw "Release step failed: $Command" } }

if (git status --porcelain) { throw 'Commit your changes first.' }
if (git tag --list $tag) { throw "$tag already exists. Raise Version in app\Gamut.csproj first." }

.\check-release.ps1
& .\build-installer.ps1
.\check-release.ps1 -Setup "installer\GamutSetup-$version.exe"
$setup = "installer\GamutSetup-$version.exe"
$notesFile = New-TemporaryFile
[IO.File]::WriteAllText($notesFile, $Notes)
try {
  Invoke-Checked { git push origin HEAD }
  Invoke-Checked { gh release create $tag $setup --title "Gamut $version" --notes-file $notesFile --target (git rev-parse HEAD) }
  Invoke-Checked { git fetch origin --tags --quiet }
} finally { Remove-Item $notesFile }
