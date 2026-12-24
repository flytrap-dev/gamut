param([string]$Out = "$PSScriptRoot\installer")
$ErrorActionPreference = 'Stop'
$work = Join-Path ([IO.Path]::GetTempPath()) 'gamut-installer-build'
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
New-Item -ItemType Directory $work, $Out -Force | Out-Null
$version = ([xml](Get-Content "$PSScriptRoot\app\Gamut.csproj")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1

function Invoke-Checked([scriptblock]$Command) { & $Command; if ($LASTEXITCODE) { throw "Build step failed: $Command" } }

Push-Location "$PSScriptRoot\ui"
try {
  if (-not (Test-Path node_modules)) { Invoke-Checked { npm install } }
  Invoke-Checked { npm run build }
} finally { Pop-Location }

Invoke-Checked { dotnet publish "$PSScriptRoot\app\Gamut.csproj" -c Release --self-contained true -v q -o "$work\files" }
Get-ChildItem "$work\files\*" -Include *.xml, Microsoft.Web.WebView2.Wpf.dll | Remove-Item
Invoke-Checked { dotnet build "$PSScriptRoot\setup\Setup.csproj" -c Release -v q -p:Version=$version -o "$work\uninstall" }
Copy-Item "$work\uninstall\GamutSetup.exe" "$work\files\Uninstall.exe"

Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory("$work\files", "$work\payload.zip", 'Optimal', $false)
Invoke-Checked { dotnet build "$PSScriptRoot\setup\Setup.csproj" -c Release -v q -p:Version=$version "-p:Payload=$work\payload.zip" -o "$work\setup" }
Copy-Item "$work\setup\GamutSetup.exe" "$Out\GamutSetup-$version.exe" -Force
Remove-Item $work -Recurse -Force
Get-Item "$Out\GamutSetup-$version.exe" | ForEach-Object { "Built {0} ({1:N0} MB)" -f $_.FullName, ($_.Length / 1MB) }
