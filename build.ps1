$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    Write-Error "Compilador C# (.NET Framework 4.x) nao encontrado em $csc"
    exit 1
}

$outExe = Join-Path $PSScriptRoot "OtimizadorWin11.exe"
$manifest = Join-Path $PSScriptRoot "app.manifest"
$icon = Join-Path $PSScriptRoot "app.ico"
$sources = @(
    (Join-Path $PSScriptRoot "src\Program.cs"),
    (Join-Path $PSScriptRoot "src\SystemInfo.cs"),
    (Join-Path $PSScriptRoot "src\OptimizationItem.cs"),
    (Join-Path $PSScriptRoot "src\TweaksRegistry.cs"),
    (Join-Path $PSScriptRoot "src\DetailDialog.cs"),
    (Join-Path $PSScriptRoot "src\MainForm.cs")
)

$args = @(
    "/target:winexe",
    "/optimize+",
    "/platform:x64",
    "/win32manifest:`"$manifest`"",
    "/win32icon:`"$icon`"",
    "/out:`"$outExe`"",
    "/reference:System.dll",
    "/reference:System.Core.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.Windows.Forms.dll",
    "/reference:System.Management.dll",
    "/reference:System.ServiceProcess.dll"
) + $sources

& $csc @args
if ($LASTEXITCODE -eq 0) {
    Write-Host "Compilado com sucesso: $outExe" -ForegroundColor Green
} else {
    Write-Error "Falha na compilacao (codigo $LASTEXITCODE)"
    exit $LASTEXITCODE
}
