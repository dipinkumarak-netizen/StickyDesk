$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$wpf = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"

if (-not (Test-Path $csc)) {
    throw "C# compiler not found at $csc"
}

$dist = Join-Path $root "dist"
New-Item -ItemType Directory -Force -Path $dist | Out-Null

# Ensure icon exists
$ico = Join-Path $root "assets\StickyDesk.ico"
if (-not (Test-Path $ico)) {
    Write-Host "Generating icon..."
    python "assets\generate_icon.py"
}

Write-Host "1/3 Building StickyDesk.exe..."
& $csc /nologo /target:winexe /platform:anycpu /optimize+ `
  /win32icon:"assets\StickyDesk.ico" `
  /win32manifest:"src\StickyDesk\App.manifest" `
  /resource:"assets\StickyDesk.ico,StickyDesk.ico" `
  /out:"dist\StickyDesk.exe" `
  /reference:"$wpf\PresentationCore.dll" `
  /reference:"$wpf\PresentationFramework.dll" `
  /reference:"$wpf\WindowsBase.dll" `
  /reference:"System.Xaml.dll" `
  /reference:"System.Windows.Forms.dll" `
  /reference:"System.Drawing.dll" `
  /reference:"System.Runtime.Serialization.dll" `
  /reference:"System.Xml.dll" `
  "src\StickyDesk\Interop\Win32.cs" `
  "src\StickyDesk\Interop\StartupManager.cs" `
  "src\StickyDesk\Models\NoteModels.cs" `
  "src\StickyDesk\Models\NotesStorage.cs" `
  "src\StickyDesk\UI\NoteWindow.cs" `
  "src\StickyDesk\UI\ManagerWindow.cs" `
  "src\StickyDesk\Program.cs"
if ($LASTEXITCODE -ne 0) { throw "Failed building StickyDesk.exe" }

Write-Host "2/3 Building Uninstall.exe..."
& $csc /nologo /target:winexe /platform:anycpu /optimize+ `
  /win32icon:"assets\StickyDesk.ico" `
  /win32manifest:"src\StickyDesk\App.manifest" `
  /out:"dist\Uninstall.exe" `
  /reference:"$wpf\PresentationCore.dll" `
  /reference:"$wpf\PresentationFramework.dll" `
  /reference:"$wpf\WindowsBase.dll" `
  /reference:"System.Xaml.dll" `
  "src\Installer\Uninstaller.cs"
if ($LASTEXITCODE -ne 0) { throw "Failed building Uninstall.exe" }

Write-Host "3/3 Building StickyDeskSetup.exe..."
& $csc /nologo /target:winexe /platform:anycpu /optimize+ `
  /win32icon:"assets\StickyDesk.ico" `
  /win32manifest:"src\StickyDesk\App.manifest" `
  /resource:"dist\StickyDesk.exe,StickyDesk.exe" `
  /resource:"assets\StickyDesk.ico,StickyDesk.ico" `
  /resource:"dist\Uninstall.exe,Uninstall.exe" `
  /out:"dist\StickyDeskSetup.exe" `
  /reference:"$wpf\PresentationCore.dll" `
  /reference:"$wpf\PresentationFramework.dll" `
  /reference:"$wpf\WindowsBase.dll" `
  /reference:"System.Xaml.dll" `
  /reference:"System.Windows.Forms.dll" `
  /reference:"System.Drawing.dll" `
  "src\Installer\ShortcutHelper.cs" `
  "src\Installer\InstallerProgram.cs"
if ($LASTEXITCODE -ne 0) { throw "Failed building StickyDeskSetup.exe" }

Write-Host ""
Write-Host "Build succeeded! Outputs:"
Get-ChildItem $dist | Select-Object Name, Length, LastWriteTime | Format-Table -AutoSize
