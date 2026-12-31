# Builds inside.dll, the part of Lounge written in C: core.c (what the cores talk to), cheevos.c and rcheevos (native\rcheevos, MIT license, version 12.5.0). Only needed after changing them: build.ps1 puts the finished file into Lounge.exe.
$ErrorActionPreference = 'Stop'; Set-Location $PSScriptRoot
$vars = Get-ChildItem "${env:ProgramFiles(x86)}\Microsoft Visual Studio\*\*\VC\Auxiliary\Build\vcvars64.bat", "$env:ProgramFiles\Microsoft Visual Studio\*\*\VC\Auxiliary\Build\vcvars64.bat" -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $vars) { throw 'Visual Studio Build Tools (C++ compiler) not found.' }
$out = Join-Path $env:TEMP 'lounge-inside'; New-Item -ItemType Directory -Force $out | Out-Null
$src = @('core.c', 'cheevos.c', 'hud.c', 'disc.c') + (Get-ChildItem rcheevos\src -Recurse -Filter *.c | Where-Object { $_.Name -notin 'rc_client_raintegration.c', 'rc_client_external.c' } | Resolve-Path -Relative)
$cmd = "@call `"$($vars.FullName)`" >nul`r`n@cl /nologo /O2 /MT /LD /MP /W2 /guard:cf /DRC_CLIENT_SUPPORTS_HASH /DRC_DISABLE_LUA /D_CRT_SECURE_NO_WARNINGS /I. /Ircheevos\include /Ircheevos\src /Fo`"$out\\`" /Fe`"$out\inside.dll`" $($src -join ' ') /link d3d11.lib dxguid.lib d3dcompiler.lib opengl32.lib gdi32.lib user32.lib /guard:cf /Brepro"
Set-Content "$out\go.cmd" $cmd -Encoding ascii; & cmd /c "$out\go.cmd"; if ($LASTEXITCODE) { throw 'Build failed.' }
Copy-Item "$out\inside.dll" "$PSScriptRoot\inside.dll" -Force; "Built $PSScriptRoot\inside.dll"
