# Builds DangerousConnection.exe and the zip with the compiler that ships with Windows.
# Close the app first. To build somewhere else: compilar.ps1 -Saida C:\folder
param([string]$Saida = $PSScriptRoot)
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /warn:4 `
    "/out:$Saida\DangerousConnection.exe" `
    "/win32icon:$PSScriptRoot\src\icone.ico" "/resource:$PSScriptRoot\src\icone.png,icone.png" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    "$PSScriptRoot\src\*.cs"
if ($LASTEXITCODE -ne 0) { exit 1 }
Compress-Archive -Force -DestinationPath "$Saida\DangerousConnection.zip" -Path "$Saida\DangerousConnection.exe"
"OK: $Saida\DangerousConnection.exe"
