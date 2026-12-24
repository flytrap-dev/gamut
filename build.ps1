$ErrorActionPreference = 'Stop'
Push-Location "$PSScriptRoot\ui"
if (-not (Test-Path node_modules)) { npm install }
npm run build
if ($LASTEXITCODE) { Pop-Location; exit 1 }
Pop-Location
dotnet publish "$PSScriptRoot\app\Gamut.csproj" -c Release --self-contained true -o "$PSScriptRoot\Gamut"
