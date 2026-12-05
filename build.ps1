$ErrorActionPreference='Stop'
$csc=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if(!(Test-Path -LiteralPath $csc)){throw 'The 64-bit .NET Framework C# compiler was not found.'}
$dist=Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $dist -Force|Out-Null
$exe=Join-Path $dist 'NeatRAM-v1.4.exe'
$icon=Join-Path $PSScriptRoot 'NeatRAM.ico'
$art=Join-Path $PSScriptRoot 'TrayNumbers.bin'
$source=Join-Path $PSScriptRoot 'NeatRAM.cs'
& $csc /nologo /platform:x64 /target:winexe /optimize+ '/reference:System.Windows.Forms.dll' '/reference:System.Drawing.dll' "/resource:$art,TrayNumbers" "/win32icon:$icon" "/out:$exe" $source
if($LASTEXITCODE -ne 0){throw 'NeatRAM compilation failed.'}
Write-Output $exe
