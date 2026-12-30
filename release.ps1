# Packs the built Lounge.exe for a release: Lounge-vX.zip, and update.json, which tells running copies what to fetch. Both belong on the release, under the tag vX.
# -New: a few words on each new thing, shown before updating.
param([Parameter(Mandatory)][string]$Out, [string[]]$New = @())
$ErrorActionPreference = 'Stop'
$exe = "$PSScriptRoot\Lounge.exe"; $v = [version](Get-Item $exe).VersionInfo.FileVersion; $name = if ($v.Build -gt 0) { $v.ToString(3) } else { $v.ToString(2) }
if (Test-Path "$Out\Lounge") { throw "$Out\Lounge is there already." }
$null = New-Item -ItemType Directory -Force "$Out\Lounge\licences"
Copy-Item $exe, "$PSScriptRoot\README.md", "$PSScriptRoot\LICENSE", "$PSScriptRoot\config.example.json" "$Out\Lounge"
Copy-Item "$PSScriptRoot\model\LICENSE.txt" "$Out\Lounge\licences\Real-ESRGAN.txt"
Copy-Item "$PSScriptRoot\native\rcheevos\LICENSE" "$Out\Lounge\licences\rcheevos.txt"
Copy-Item "$PSScriptRoot\src\anticheat.LICENSE.txt" "$Out\Lounge\licences\AreWeAntiCheatYet.txt"
$zip = "$Out\Lounge-v$name.zip"; Compress-Archive "$Out\Lounge" $zip -Force
$sheet = [ordered]@{ Version = $name; File = "Lounge-v$name.zip"; Size = (Get-Item $zip).Length; Sha256 = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower(); New = @($New) } | ConvertTo-Json
[IO.File]::WriteAllText("$Out\update.json", $sheet)
"Packed $zip"
