$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
  $arg = '-NoLogo -NoProfile -ExecutionPolicy Bypass -File "' + $MyInvocation.MyCommand.Path + '"'
  Start-Process -FilePath powershell.exe -Verb RunAs -ArgumentList $arg
  exit
}
try {
  Write-Host "Galaxy Internet Monitor 0.1.0 - Ashkan Mahinfallah" -ForegroundColor Cyan
  if (Get-Process -Name 'Galaxy Internet Monitor' -ErrorAction SilentlyContinue) { throw 'Exit Galaxy through its tray icon before installing or upgrading, then rerun INSTALL.cmd.' }
  $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
  if (-not (Test-Path (Join-Path $framework 'csc.exe'))) { $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
  $csc = Join-Path $framework 'csc.exe'
  if (-not (Test-Path $csc)) { throw 'Microsoft .NET Framework 4.x is required (4.8 recommended). Install it from Microsoft first.' }
  $src = Join-Path $root 'src'
  $build = Join-Path ([System.IO.Path]::GetTempPath()) ('GalaxyBuild-' + [Guid]::NewGuid().ToString())
  New-Item -ItemType Directory -Path $build | Out-Null
  $exe = Join-Path $build 'Galaxy Internet Monitor.exe'
  Push-Location $src
  try {
    & $csc /nologo /target:winexe /optimize+ /platform:anycpu /codepage:65001 "/out:$exe" /win32manifest:app.manifest /win32icon:Galaxy.ico /resource:Galaxy.html,Galaxy.html /resource:Galaxy.ico,Galaxy.ico /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll Assembly.cs Engine.cs Trace.cs Main.cs
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $exe)) { throw 'Compilation failed; no installation was performed. Save the compiler messages for troubleshooting.' }
  } finally { Pop-Location }
  $programFiles = $env:ProgramFiles
  if ($env:ProgramW6432) { $programFiles = $env:ProgramW6432 }
  $dest = Join-Path $programFiles 'Galaxy Internet Monitor'
  New-Item -ItemType Directory -Path $dest -Force | Out-Null
  Copy-Item $exe $dest -Force
  Copy-Item (Join-Path $root 'uninstall.ps1') $dest -Force
  Copy-Item (Join-Path $root 'UNINSTALL.cmd') $dest -Force
  Copy-Item (Join-Path $root 'README.md') $dest -Force
  Remove-Item $build -Recurse -Force
  $installedExe = Join-Path $dest 'Galaxy Internet Monitor.exe'
  $scheduler = New-Object -ComObject 'Schedule.Service'
  $scheduler.Connect()
  $folder = $scheduler.GetFolder('\')
  $task = $scheduler.NewTask(0)
  $task.RegistrationInfo.Description = 'Start Galaxy network monitor at user logon.'
  $task.Principal.UserId = $identity.Name
  $task.Principal.LogonType = 3
  $task.Principal.RunLevel = 1
  $task.Settings.Enabled = $true
  $task.Settings.StartWhenAvailable = $true
  $task.Settings.DisallowStartIfOnBatteries = $false
  $task.Settings.StopIfGoingOnBatteries = $false
  $task.Settings.ExecutionTimeLimit = 'PT0S'
  $task.Settings.MultipleInstances = 2
  $trigger = $task.Triggers.Create(9)
  $trigger.UserId = $identity.Name
  $trigger.Enabled = $true
  $action = $task.Actions.Create(0)
  $action.Path = $installedExe
  $action.Arguments = '--background'
  $action.WorkingDirectory = $dest
  $folder.RegisterTaskDefinition('Galaxy Internet Monitor', $task, 6, $identity.Name, $null, 3, $null) | Out-Null
  $shell = New-Object -ComObject WScript.Shell
  $start = [Environment]::GetFolderPath('Programs')
  $link = $shell.CreateShortcut((Join-Path $start 'Galaxy Internet Monitor.lnk'))
  $link.TargetPath = $installedExe; $link.WorkingDirectory = $dest; $link.Save()
  $reg = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\GalaxyInternetMonitor'
  New-Item $reg -Force | Out-Null
  New-ItemProperty $reg DisplayName -Value 'Galaxy Internet Monitor' -Force | Out-Null
  New-ItemProperty $reg DisplayVersion -Value '0.1.0' -Force | Out-Null
  New-ItemProperty $reg Publisher -Value 'Ashkan Mahinfallah' -Force | Out-Null
  New-ItemProperty $reg DisplayIcon -Value $installedExe -Force | Out-Null
  New-ItemProperty $reg InstallLocation -Value $dest -Force | Out-Null
  New-ItemProperty $reg URLInfoAbout -Value 'https://projects.mahinfallah.com/galaxy-internet-monitor' -Force | Out-Null
  New-ItemProperty $reg UninstallString -Value ('powershell.exe -NoProfile -ExecutionPolicy Bypass -File "'+(Join-Path $dest 'uninstall.ps1')+'"') -Force | Out-Null
  Write-Host 'Installed. Opening Galaxy. Review default Windows block rules on first launch.' -ForegroundColor Green
  Start-Process -FilePath $installedExe
  Start-Sleep -Seconds 2
} catch {
  Write-Host $_.Exception.Message -ForegroundColor Red
  Read-Host 'Press Enter to close'
  exit 1
}
