# Builds Lounge.exe with the C# compiler from Visual Studio Build Tools. Nothing is downloaded.
$ErrorActionPreference = 'Stop'
$csc = Get-ChildItem "${env:ProgramFiles(x86)}\Microsoft Visual Studio\*\*\MSBuild\Current\Bin\Roslyn\csc.exe", "$env:ProgramFiles\Microsoft Visual Studio\*\*\MSBuild\Current\Bin\Roslyn\csc.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $csc) { throw 'Visual Studio Build Tools (C# compiler) not found.' }
$fw = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refs = 'WPF\PresentationFramework.dll','WPF\PresentationCore.dll','WPF\WindowsBase.dll','System.Xaml.dll','System.Web.Extensions.dll','System.Security.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll','System.Xml.Linq.dll','Microsoft.CSharp.dll' | ForEach-Object { "/r:$fw\$_" }
$refs += 'System.Runtime.dll','System.Runtime.InteropServices.WindowsRuntime.dll' | ForEach-Object { "/r:$fw\$_" }
$refs += 'Windows.UI.winmd','Windows.Foundation.winmd','Windows.ApplicationModel.winmd','Windows.Data.winmd' | ForEach-Object { "/r:$env:windir\System32\WinMetadata\$_" }     # part of Windows; for reading its notifications
$icon = "$PSScriptRoot\lounge.ico"
if (-not (Test-Path $icon)) {
    Add-Type -AssemblyName System.Drawing
    $b = New-Object Drawing.Bitmap 256, 256; $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'
    $r = New-Object Drawing.Drawing2D.GraphicsPath
    foreach ($c in @(0,0,180),@(156,0,270),@(156,156,0),@(0,156,90)) { $r.AddArc($c[0], $c[1], 100, 100, $c[2], 90) }; $r.CloseFigure()
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(27,29,34))), $r)
    $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(120,244,243,240))), 34, 84, 50, 88)
    $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(120,244,243,240))), 172, 84, 50, 88)
    $g.FillRectangle((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(244,243,240))), 88, 58, 80, 140)
    $m = New-Object IO.MemoryStream; $b.Save($m, [Drawing.Imaging.ImageFormat]::Png); $png = $m.ToArray()
    $w = New-Object IO.BinaryWriter ([IO.File]::Create($icon))
    $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]1); $w.Write([byte[]](0,0,0,0)); $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$png.Length); $w.Write([uint32]22); $w.Write($png); $w.Close()
}
$pads = Get-ChildItem "$PSScriptRoot\pads" -File | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
& $csc.FullName /nologo /target:winexe /platform:x64 /optimize+ /langversion:latest /warn:3 "/win32icon:$icon" "/win32manifest:$PSScriptRoot\src\app.manifest" "/out:$PSScriptRoot\Lounge.exe" "/resource:$PSScriptRoot\src\anticheat.txt,anticheat.txt" "/resource:$PSScriptRoot\src\logos.txt,logos.txt" "/resource:$PSScriptRoot\src\profiles.txt,profiles.txt" "/resource:$PSScriptRoot\src\exact.bin,exact.bin" "/resource:$PSScriptRoot\native\inside.dll,inside.dll" "/resource:$PSScriptRoot\model\hud.net,hud.net" "/resource:$PSScriptRoot\model\picture.net,picture.net" $pads $refs "$PSScriptRoot\src\*.cs"
if ($LASTEXITCODE) { throw 'Build failed.' }
"Built $PSScriptRoot\Lounge.exe"

# Sign with a self-made certificate, created on the first build. Its private key stays in this Windows account and cannot be exported.
# It is not added to the trusted list, so Windows shows the publisher as unknown. To use a bought certificate, put its thumbprint in $thumb.
$thumb = ''
$name = 'CN=Lounge (personal build)'
$cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Where-Object { $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) -and $(if ($thumb) { $_.Thumbprint -eq $thumb } else { $_.Subject -eq $name }) } | Sort-Object NotAfter | Select-Object -Last 1
if (-not $cert) {
    if ($thumb) { throw "No usable code-signing certificate with thumbprint $thumb." }
    $cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject $name -CertStoreLocation Cert:\CurrentUser\My -KeyExportPolicy NonExportable -NotAfter (Get-Date).AddYears(5)
}
foreach ($try in 1..6) {   # a virus scan can hold the new file for a moment
    try { $null = Set-AuthenticodeSignature -FilePath "$PSScriptRoot\Lounge.exe" -Certificate $cert -HashAlgorithm SHA256; if ((Get-AuthenticodeSignature "$PSScriptRoot\Lounge.exe").SignerCertificate) { break }; Start-Sleep 1 } catch { if ($try -eq 6) { throw }; Start-Sleep 1 }
}
$sig = Get-AuthenticodeSignature "$PSScriptRoot\Lounge.exe"
if ($sig.SignerCertificate.Thumbprint -ne $cert.Thumbprint -or $sig.Status -in 'HashMismatch', 'NotSigned') { throw "Signing failed: $($sig.StatusMessage)" }
"Signed by $($cert.Subject), certificate $($cert.Thumbprint)"
