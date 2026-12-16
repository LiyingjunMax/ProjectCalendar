# Windows PowerShell 5.1 or PowerShell 7, desktop session, VS Build Tools + .NET 4.8 targeting pack.
param([string] $Compiler, [switch] $Glass, [switch] $Clear)
$ErrorActionPreference = 'Stop'
$sourceDir = Split-Path -Parent $PSScriptRoot
$toolsRoot = [Environment]::GetFolderPath('ProgramFilesX86')
$framework = Join-Path $toolsRoot 'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8'
if (!$Compiler) {
    $vswhere = Join-Path $toolsRoot 'Microsoft Visual Studio\Installer\vswhere.exe'
    $Compiler = & $vswhere -latest -products '*' -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\Roslyn\csc.exe' | Select-Object -First 1
}
if (!$Compiler -or !(Test-Path -LiteralPath $Compiler)) { throw 'Specify -Compiler <path to Roslyn\csc.exe>.' }
if (!(Test-Path -LiteralPath $framework)) { throw 'Install the .NET Framework 4.8 targeting pack.' }
$references = 'mscorlib','System','System.Core','System.Xaml','WindowsBase','PresentationFramework','PresentationCore' |
    ForEach-Object { '/reference:' + [IO.Path]::Combine($framework, $_ + '.dll') }
$output = Join-Path $PSScriptRoot ('Checks-' + [Guid]::NewGuid().ToString('N') + '.exe')
try {
    & $Compiler /target:exe /nologo /nostdlib /noconfig /warnaserror /langversion:7.3 /out:"$output" /win32manifest:"$sourceDir\..\App\app.manifest" @references "$sourceDir\DesktopHost.cs" "$sourceDir\DesktopInput.cs" "$sourceDir\DesktopWheel.cs" "$sourceDir\WindowApi.cs" "$sourceDir\GlassBackdrop.cs" "$PSScriptRoot\Checks.cs" "$PSScriptRoot\InteractionChecks.cs" "$PSScriptRoot\GlassChecks.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    $checks = @()
    if ($Glass) { $checks += '--glass' }
    if ($Clear) { $checks += '--clear' }
    & $output @checks
    if ($LASTEXITCODE -ne 0) { throw 'DesktopHost checks failed.' }
} finally {
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
}
