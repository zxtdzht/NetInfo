# 编译：使用 Windows 内置 .NET Framework 4.8 编译器，生成单文件 exe（Windows 10/11 免安装运行时）
$ErrorActionPreference = "Stop"

$root = $PSScriptRoot
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $fw "csc.exe"
$dist = Join-Path $root "dist"
$out = Join-Path $dist "网络信息查看器.exe"

if (-not (Test-Path $dist)) { New-Item -ItemType Directory -Path $dist | Out-Null }
if (-not (Test-Path $csc)) { throw "未找到 .NET Framework 编译器：$csc" }

$cscArgs = @(
    "/nologo",
    "/target:winexe",
    "/platform:anycpu",
    "/optimize+",
    "/codepage:65001",
    "/debug-",
    "/out:$out",
    "/win32icon:$root\res\icon.ico",
    "/win32manifest:$root\res\app.manifest",
    "/resource:$root\res\icon.ico,NetInfo.icon",
    "/resource:$root\res\logo.png,NetInfo.png"
)
foreach ($r in @("System.dll", "System.Core.dll", "System.Management.dll", "System.Drawing.dll", "System.Windows.Forms.dll")) {
    $cscArgs += "/reference:" + (Join-Path $fw $r)
}
Get-ChildItem (Join-Path $root "src") -Filter *.cs | Sort-Object Name | ForEach-Object {
    $cscArgs += $_.FullName
}

& $csc $cscArgs
if ($LASTEXITCODE -ne 0) { throw "编译失败" }

$info = Get-Item $out
Write-Host ("编译成功：{0}  ({1:N0} 字节)" -f $info.FullName, $info.Length)

