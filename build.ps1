# Builds dist\GreeklishSwitch.exe with the C# compiler that ships with Windows.
#   .\build.ps1          build the app
#   .\build.ps1 -Test    also build and run the decision tests
#   -Out <folder>        build somewhere else than dist
#   -TestBuild           separate name, so that it can run next to a real copy
param([switch]$Test, [string]$Out, [switch]$TestBuild)
$ErrorActionPreference = 'Stop'
$fw  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
$src = Join-Path $PSScriptRoot 'src'
if (-not $Out) { $Out = Join-Path $PSScriptRoot 'dist' }
$define = if ($TestBuild) { '/define:TESTBUILD' } else { '/define:RELEASE' }
New-Item -ItemType Directory -Force $out | Out-Null

if ($Test) {
    $exe = Join-Path $out 'DeciderTests.exe'
    & $csc /nologo /codepage:65001 /optimize+ /platform:x64 "/out:$exe" "$PSScriptRoot\tests\DeciderTests.cs" "$src\LayoutMap.cs" "$src\SpellChecker.cs" "$src\CommonWords.cs" "$src\Decider.cs" "$src\Settings.cs" /r:System.Web.Extensions.dll
    if ($LASTEXITCODE) { throw 'Test build failed' }
    & $exe
    if ($LASTEXITCODE) { throw 'Tests failed' }
}

if (Test-Path "$src\Program.cs") {
    & $csc /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe $define "/win32icon:$src\app.ico" "/win32manifest:$src\app.manifest" "/out:$out\GreeklishSwitch.exe" `
        "/lib:$fw\WPF" /r:UIAutomationClient.dll /r:UIAutomationTypes.dll /r:WindowsBase.dll `
        /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll "$src\*.cs"
    if ($LASTEXITCODE) { throw 'Build failed (if the app is running, exit it first)' }
    "Built $out\GreeklishSwitch.exe"
}
