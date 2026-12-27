$ErrorActionPreference="Stop"
Set-Location -LiteralPath $PSScriptRoot
$finder = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $finder -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (!$vs) { throw "Install Visual Studio 2026 with .NET and C++ desktop workloads." }
$builder = Join-Path $vs "MSBuild\Current\Bin\amd64\MSBuild.exe"
& $builder VectorBench.slnx /restore /p:Configuration=Release /p:Platform=x64 /verbosity:minimal /nologo
if ($LASTEXITCODE) { throw "Build failed." }
$app = Resolve-Path ".\Bench\bin\Release\net10.0-windows\VectorBench.exe"
foreach ($test in @("--test","--smoke")) {
    $process = Start-Process -FilePath $app.Path -ArgumentList $test -WindowStyle Hidden -PassThru
    if (!$process.WaitForExit(30000) -or $process.ExitCode -ne 0) {throw "Failed $test"}
    Write-Output "Passed $test"
}
Write-Output $app.Path
