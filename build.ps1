[CmdletBinding()]
param([switch]$Test, [switch]$Package)
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot 'Development'
Push-Location -LiteralPath $root
try {
    $where = Join-Path "${env:ProgramFiles(x86)}" 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (Test-Path $where) { $build = & $where -latest -products * -requires Microsoft.Component.MSBuild -find 'MSBuild\**\Bin\MSBuild.exe' | Select-Object -First 1 }
    if (!$build) { $build = (Get-Command MSBuild.exe -ErrorAction Stop).Source }

    $dll = 'lib\DocumentFormat.OpenXml.dll'
    $dllHash = 'E386ADB5FA9F4DBC7E11D59A42AC8A2415310B05D333EBAF5FB4E7424EEAAAB5'
    if (!(Test-Path $dll)) {
        New-Item -ItemType Directory -Force lib | Out-Null
        $local = "$env:USERPROFILE\.nuget\packages\documentformat.openxml\2.16.0\lib\net46\DocumentFormat.OpenXml.dll"
        if (!(Test-Path $local)) {
            [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            Invoke-WebRequest -UseBasicParsing -Uri 'https://api.nuget.org/v3-flatcontainer/documentformat.openxml/2.16.0/documentformat.openxml.2.16.0.nupkg' -OutFile 'lib\sdk.zip'
            if ((Get-FileHash 'lib\sdk.zip').Hash -ne '3DD97968521A187F720ADE3EB586AD2F3DD4756859BCEDD653538FC3B7259AEE') { throw 'NuGet 下载校验失败' }
            Expand-Archive -LiteralPath 'lib\sdk.zip' -DestinationPath 'lib\sdk' -Force
            $local = 'lib\sdk\lib\net46\DocumentFormat.OpenXml.dll'
        }
        Copy-Item -LiteralPath $local -Destination $dll
    }
    if ((Get-FileHash $dll).Hash -ne $dllHash) { throw 'Open XML SDK 文件校验失败' }
    function Build-CalendarConfiguration([string] $configuration) {
        & $build .\ProjectCalendar.csproj /nologo /v:minimal /t:Build "/p:Configuration=$configuration"
        if ($LASTEXITCODE -ne 0) { throw '编译失败' }
    }
    Build-CalendarConfiguration Release
    if ($Test -or $Package) {
        Build-CalendarConfiguration Test
        & '.\bin\Test\CalendarTests.exe'
        if ($LASTEXITCODE -ne 0) { throw '测试未通过' }
    }
    if ($Package) { & '.\Build\Publish.ps1' }
} finally { Pop-Location }
