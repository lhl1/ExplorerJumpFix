param([switch]$Test)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
    if (-not (Test-Path -LiteralPath $csc)) { throw 'The .NET Framework C# compiler was not found.' }
    if (-not (Test-Path -LiteralPath '.\out')) { [void](New-Item -ItemType Directory -Path '.\out') }
    $flags = @('/nologo','/optimize+','/codepage:65001','/platform:anycpu','/warn:4','/r:System.Drawing.dll')
    & $csc @flags /target:exe /out:out\IconMaker.exe IconMaker.cs
    if ($LASTEXITCODE -ne 0) { throw 'Icon compilation failed.' }
    & .\out\IconMaker.exe
    if ($LASTEXITCODE -ne 0) { throw 'Icon build failed.' }
    $flags += @('/r:System.Management.dll','/r:System.Windows.Forms.dll','/win32icon:folder.ico','/win32manifest:app.manifest','/resource:out\badge.png,badge.png')
    $sources = @('App.cs','Repair.cs','JumpHelper.cs')
    & $csc @flags /target:winexe /out:out\ExplorerJumpFix.exe @sources
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    if ($Test) {
        & $csc @flags /target:exe /main:ExplorerJumpFix.Tests /out:out\Tests.exe @sources Tests.cs
        if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
        & .\out\Tests.exe
        if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    }
} finally { Pop-Location }
