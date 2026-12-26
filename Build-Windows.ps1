$ErrorActionPreference = "Stop"
Set-Location -LiteralPath $PSScriptRoot
python -m PyInstaller --noconfirm VectorBench.spec
if ($LASTEXITCODE -ne 0) { throw "Application build failed" }
$hash = (Get-FileHash dist\VectorBench.exe).Hash
'class Expected {public const string SHA="'+$hash+'";}' | Set-Content -Encoding ascii build\Hash.cs
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:x64 /out:dist\VectorBench-1.4-Setup.exe /resource:dist\VectorBench.exe,VectorBench /r:Microsoft.CSharp.dll /r:System.Windows.Forms.dll Installer.cs build\Hash.cs
if ($LASTEXITCODE -ne 0) { throw "Installer build failed" }
