# 重新编译 LecturePlayer.exe（用 Windows 自带的 .NET Framework csc，不需要安装 SDK）
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$ms = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if (-not (Test-Path "$ms\csc.exe")) { $ms = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319" }
$csc = Join-Path $ms 'csc.exe'
if (-not (Test-Path $csc)) { throw "找不到 csc.exe" }

$arguments = @(
  '/nologo', '/target:winexe', '/platform:x86', '/optimize+'
  ('/out:' + (Join-Path $root 'LecturePlayer.exe'))
  ('/r:' + (Join-Path $ms 'WPF\PresentationFramework.dll'))
  ('/r:' + (Join-Path $ms 'WPF\PresentationCore.dll'))
  ('/r:' + (Join-Path $ms 'WPF\WindowsBase.dll'))
  ('/r:' + (Join-Path $ms 'System.Xaml.dll'))
  '/r:System.dll'
  '/r:System.Core.dll'
  (Join-Path $root 'LecturePlayer.cs')
  (Join-Path $root 'VlcCore.cs')
)

& $csc $arguments
if ($LASTEXITCODE -ne 0) { throw "编译失败 ($LASTEXITCODE)" }
"SOK -> " + (Join-Path $root 'LecturePlayer.exe')
