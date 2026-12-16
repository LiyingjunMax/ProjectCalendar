# Called by build.ps1 -Package after the Release build and test suite pass.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Add-Type -AssemblyName System.IO.Compression.FileSystem

# Keep the old archive in place until the replacement has closed successfully.
function Write-CalendarArchive([string] $name, [hashtable] $entries) {
    $dest = Join-Path $root "Packages\$name.zip"
    $temp = "$dest.$([Guid]::NewGuid().ToString('N')).tmp"
    try {
        $zip = [IO.Compression.ZipFile]::Open($temp, 'Create', [Text.Encoding]::UTF8)
        try {
            foreach ($entry in ($entries.Keys | Sort-Object)) {
                $file = (Get-Item -LiteralPath $entries[$entry]).FullName
                [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file, $entry.Replace('\','/')) | Out-Null
            }
        } finally { $zip.Dispose() }
        Move-Item -LiteralPath $temp -Destination $dest -Force
        Write-Host "$dest ($($entries.Count) files)"
    } finally {
        if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp }
    }
}

Push-Location -LiteralPath $root
try {
    foreach ($dir in 'Release','Packages','Preview') {
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
    }
    $workbooks = @('团队排期.xlsx','个人节点.xlsx')
    $bundle = @{
        '项目日历.exe' = 'Development\bin\Release\项目日历.exe'
        'DocumentFormat.OpenXml.dll' = 'Development\bin\Release\DocumentFormat.OpenXml.dll'
        '使用说明.txt' = 'Development\使用说明.txt'
        'OpenXml-LICENSE.txt' = 'Development\OpenXml-LICENSE.txt'
    }
    foreach ($book in $workbooks) { $bundle[$book] = "Development\Template\$book" }
    # The live workbooks are user data. Never read them into either archive.
    $updates = foreach ($file in $bundle.Keys) {
        $live = Join-Path 'Release' $file
        if (Test-Path -LiteralPath $live) {
            if ($file -in $workbooks) { continue }
            if ((Get-FileHash -LiteralPath $live).Hash -eq (Get-FileHash -LiteralPath $bundle[$file]).Hash) { continue }
        }
        $file
    }
    if ($updates -match '\.(exe|dll)$') {
        $exe = Join-Path $root 'Release\项目日历.exe'
        if (Get-Process -Name '项目日历' -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }) {
            throw '程序文件有更新。请从托盘退出此目录的项目日历，再运行打包命令。'
        }
    }
    foreach ($file in $updates) {
        $destination = Join-Path $root "Release\$file"
        [IO.File]::Copy((Get-Item -LiteralPath $bundle[$file]).FullName, $destination, ($file -notin $workbooks))
    }
    Write-CalendarArchive '项目日历-Windows' $bundle

    # Only include the checked-in template and selected documentation images.
    $sources = @{}
    $paths = @(
        '.gitattributes','.gitignore','README.md','CHANGELOG.md','build.ps1',
        'docs\images\desktop.png','docs\images\overview.png','docs\images\tray.png','docs\images\styles.png',
        'docs\images\todo-remaining.png','docs\images\todo-info.png','docs\images\todo-overdue.png',
        'Development\README.md','Development\使用说明.txt','Development\OpenXml-LICENSE.txt',
        'Development\ProjectCalendar.csproj','Development\App\*.cs','Development\App\app.manifest',
        'Development\Assets\Calendar.ico','Development\Build\*.ps1','Development\Core\*.cs',
        'Development\Native\*.cs','Development\Native\_Checks\*.cs','Development\Native\_Checks\Run.ps1',
        'Development\Template\build.py','Development\Template\workbook.mjs',
        'Development\Template\团队排期.xlsx','Development\Template\个人节点.xlsx',
        'Development\Tests\*.cs','Development\UI\*.cs','Development\UI\Chrome.xaml'
    )
    foreach ($item in Get-ChildItem -Path $paths -File -Force) {
        $sources[$item.FullName.Substring($root.Length + 1)] = $item.FullName
    }
    Write-CalendarArchive '项目日历-源代码' $sources

    # These local test renders are not the curated images used by GitHub.
    $pictures = @{
        'glass-light'='浅色壁纸深色文字'; 'colors'='日期底色示例'; 'popup'='托盘月历'
        'current'='桌面版本日历'; 'styles'='桌面风格对比'; 'versions'='托盘版本排期'
        'todo-remaining'='剩余工作节点'; 'todo-info'='个人节点详情'
        'todo-overdue'='跨周逾期待办'
        'todo-three'='本周待办'; 'settings'='托盘设置'; 'holiday-90'='跳转假期与返回今天'
        'tray-holiday'='托盘假期'; 'today-90'='桌面今日预览'; 'holiday-line'='假期倒计时'
        'desktop-mono-90'='等宽风格预览'; 'tray-festival'='节日节气颜色'
        'today-150'='桌面日历大图'; 'target-day'='选中目标日'; 'holiday-150'='目标日倒计时大图'
        'team-agenda'='团建日与个人事项'; 'team-version'='团队节点版本详情'
        'team-and-personal'='团队节点与个人待办'; 'team-only'='团队自定义节点'
        'multi-2'='双月同屏'; 'multi-3'='三月同屏'; 'multi-4'='四月同屏'
    }
    foreach ($key in $pictures.Keys) {
        Copy-Item -LiteralPath "Development\bin\Test\preview\$key.png" -Destination "Preview\$($pictures[$key]).png" -Force
    }
} finally { Pop-Location }
