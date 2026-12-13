$ErrorActionPreference="Stop"
Set-Location $PSScriptRoot
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /optimize+ /target:winexe /out:"Snowman Helper.exe" /utf8output /codepage:65001 /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.Web.Extensions.dll Comparison.cs Tactics.cs Editor.cs Vision.cs Solver.cs Helper.cs Tests.cs
if ($LASTEXITCODE) {throw "Build failed"}


