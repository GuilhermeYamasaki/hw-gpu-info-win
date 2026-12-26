$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    Write-Error "Compilador C# (.NET Framework 4.x) nao encontrado em $csc"
    exit 1
}

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$desktop = [Environment]::GetFolderPath("Desktop")
$outExe = Join-Path $desktop "HwGpuMonitor.exe"

& $csc `
    /nologo `
    /target:winexe `
    /platform:x64 `
    /optimize+ `
    /codepage:65001 `
    /utf8output `
    /r:System.Windows.Forms.dll `
    /r:System.Drawing.dll `
    /r:System.Web.Extensions.dll `
    /out:$outExe `
    (Join-Path $root "JsonHelper.cs") `
    (Join-Path $root "GpuSensors.cs") `
    (Join-Path $root "GameSessions.cs") `
    (Join-Path $root "FanCurveAdvisor.cs") `
    (Join-Path $root "OverlayForm.cs") `
    (Join-Path $root "Program.cs")

if ($LASTEXITCODE -ne 0) {
    Write-Error "Falha na compilacao. Se o HwGpuMonitor.exe estiver aberto, feche-o antes de compilar."
    exit $LASTEXITCODE
}

Write-Host "Compilado com sucesso: $outExe" -ForegroundColor Green
