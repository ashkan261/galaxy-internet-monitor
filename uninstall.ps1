$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
  Start-Process powershell.exe -Verb RunAs -ArgumentList ('-NoLogo -NoProfile -ExecutionPolicy Bypass -File "'+$MyInvocation.MyCommand.Path+'"')
  exit
}
try {
  if (Get-Process -Name 'Galaxy Internet Monitor' -ErrorAction SilentlyContinue) { throw 'Exit Galaxy using the tray icon first, then uninstall again.' }
  $fw = New-Object -ComObject HNetCfg.FwPolicy2
  $names = @()
  foreach ($r in $fw.Rules) {
    if ($r.Grouping -eq 'Galaxy Internet Monitor' -and $r.Name -like 'Galaxy-*') { $names += $r.Name }
  }
  foreach ($n in $names) { $fw.Rules.Remove($n) }
  $s = New-Object -ComObject Schedule.Service; $s.Connect(); $f=$s.GetFolder('\')
  try { $f.DeleteTask('Galaxy Internet Monitor',0) } catch { }
  $link = Join-Path ([Environment]::GetFolderPath('Programs')) 'Galaxy Internet Monitor.lnk'
  Remove-Item $link -Force -ErrorAction SilentlyContinue
  Remove-Item 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\GalaxyInternetMonitor' -Recurse -Force -ErrorAction SilentlyContinue
  $pf=$env:ProgramFiles; if($env:ProgramW6432){$pf=$env:ProgramW6432}
  $dest=Join-Path $pf 'Galaxy Internet Monitor'
  if (Test-Path $dest) { Remove-Item $dest -Recurse -Force }
  Write-Host 'Galaxy removed. Its firewall rules and startup task were removed. Your local usage history was preserved.' -ForegroundColor Green
  $data=Join-Path $env:LOCALAPPDATA 'Galaxy Internet Monitor'
  # Preserve historical totals but remove obsolete policy selections, so reinstall starts fresh.
  Remove-Item (Join-Path $data 'policies.json'),(Join-Path $data 'initialized'),(Join-Path $data 'quiet') -Force -ErrorAction SilentlyContinue
  Read-Host 'Press Enter to close'
} catch { Write-Host $_.Exception.Message -ForegroundColor Red; Read-Host 'Press Enter to close'; exit 1 }
