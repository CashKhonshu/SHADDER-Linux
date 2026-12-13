$ErrorActionPreference = 'Stop'
$csc  = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf  = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF'
$here = $PSScriptRoot
$out  = Join-Path $here 'Shadder.exe'

& $csc /nologo /target:winexe /optimize+ /platform:x64 `
  /win32icon:"$here\assets\shadder.ico" `
  /resource:"$here\assets\shadder_logo_transparent.png,shadder_logo_transparent.png" `
  /resource:"$here\assets\shadder.ico,shadder.ico" `
  /out:"$out" `
  /r:"$wpf\PresentationCore.dll" `
  /r:"$wpf\PresentationFramework.dll" `
  /r:"$wpf\WindowsBase.dll" `
  /r:'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Xaml.dll' `
  /r:'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.dll' `
  /r:'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Core.dll' `
  /r:'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Windows.Forms.dll' `
  "$here\Program.cs"

if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Get-Item $out | Select-Object FullName, Length, LastWriteTime
