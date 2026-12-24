param([string]$Setup)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$problems = @()

function Find-Private([byte[]]$Bytes, [string]$Name) {
  $texts = [Text.Encoding]::GetEncoding(28591).GetString($Bytes), [Text.Encoding]::Unicode.GetString($Bytes)
  if ($Bytes.Length -gt 1) { $texts += [Text.Encoding]::Unicode.GetString($Bytes, 1, $Bytes.Length - 1) }
  foreach ($word in $private) { foreach ($text in $texts) { if ($text.IndexOf($word, [StringComparison]::OrdinalIgnoreCase) -ge 0) { return "$Name contains private text" } } }
}

$email = "$(git config --global user.email)"
$private = @($email, $email.Split('@')[0], $env:USERPROFILE, $env:USERPROFILE.Replace('\', '/'), $env:USERPROFILE.Replace('\', '\\'), $env:COMPUTERNAME) | Where-Object { $_.Length -gt 5 } | Select-Object -Unique

if ($Setup) {
  Add-Type -AssemblyName System.IO.Compression
  $problems += Find-Private ([IO.File]::ReadAllBytes((Resolve-Path $Setup))) $Setup
  $payload = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Resolve-Path $Setup))).GetManifestResourceStream('payload.zip')
  $zip = New-Object IO.Compression.ZipArchive $payload
  foreach ($entry in $zip.Entries) {
    $copy = New-Object IO.MemoryStream
    $stream = $entry.Open(); $stream.CopyTo($copy); $stream.Dispose()
    $problems += Find-Private $copy.ToArray() $entry.FullName
  }
  Write-Host "Checked $($zip.Entries.Count) program files"
} else {
  $wanted = ([xml](Get-Content app\Gamut.csproj)).Project.PropertyGroup.RuntimeFrameworkVersion | Where-Object { $_ } | Select-Object -First 1
  $channel = ($wanted -split '\.')[0..1] -join '.'
  $latest = (Invoke-RestMethod "https://builds.dotnet.microsoft.com/dotnet/release-metadata/$channel/releases.json").'latest-runtime'
  if ([version]$latest -gt [version]$wanted) { $problems += ".NET $latest is out. Raise RuntimeFrameworkVersion in app\Gamut.csproj from $wanted." }

  foreach ($project in 'app\Gamut.csproj', 'setup\Setup.csproj') {
    $report = dotnet list $project package --vulnerable --include-transitive --format json | Out-String
    if ($LASTEXITCODE) { $problems += "Could not check the packages in $project" }
    if ($report -match '"severity"') { $problems += "$project uses a package with a known hole" }
  }
  Push-Location ui
  npm audit --audit-level=low | Out-Null
  if ($LASTEXITCODE) { $problems += 'npm audit found a problem in ui, or could not run' }
  Pop-Location

  $files = git ls-files
  foreach ($file in $files) { $problems += Find-Private ([IO.File]::ReadAllBytes((Join-Path $PSScriptRoot $file))) $file }
  foreach ($address in (git log --format='%ae%n%ce' | Select-Object -Unique)) { if ($address -notlike '*@users.noreply.github.com' -and $address -ne 'noreply@github.com') { $problems += 'A commit shows a personal email' } }
  Write-Host "Checked .NET $wanted, all packages and $(@($files).Count) source files"
}

$problems = @($problems | Where-Object { $_ })
if ($problems) { throw ($problems -join "`n") }
