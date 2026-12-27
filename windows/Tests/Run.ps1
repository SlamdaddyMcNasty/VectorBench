$ErrorActionPreference="Stop"
Set-Location -LiteralPath $PSScriptRoot
$vs = & "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
$vc = (Get-ChildItem "$vs\VC\Tools\MSVC" -Directory | Sort-Object Name -Descending | Select-Object -First 1).FullName
$kit = "${env:ProgramFiles(x86)}\Windows Kits\10"
$ver = (Get-ChildItem "$kit\Include" -Directory | Sort-Object Name -Descending | Select-Object -First 1).Name
dotnet build DriverTests.csproj -c Release -p:NuGetAudit=false --verbosity quiet
if($LASTEXITCODE){ throw "Test host build failed" }
$bin = "$PSScriptRoot\bin\Release\net10.0-windows"
$oldPath=$env:Path
try {
    $env:Path="$vc\bin\Hostx64\x64;$kit\bin\$ver\x64;$env:Path"
    & "$vc\bin\Hostx64\x64\cl.exe" /nologo /std:c++20 /EHsc /MT /LD /I"$vc\include" /I"$kit\Include\$ver\ucrt" Mock.cpp /Fo"$bin\Mock.obj" /Fe:"$bin\Mock.dll" /link /LIBPATH:"$vc\lib\x64" /LIBPATH:"$kit\Lib\$ver\ucrt\x64" /LIBPATH:"$kit\Lib\$ver\um\x64"
    if($LASTEXITCODE){ throw "Mock driver build failed" }
    & "$bin\DriverTests.exe"
    if($LASTEXITCODE){ throw "Integration tests failed" }
} finally { $env:Path=$oldPath }
