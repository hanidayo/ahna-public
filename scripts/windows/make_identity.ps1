# 아나 Windows 앱 신분 패키지(Ahna.msix) 만들기 — CI(release.yml)가 Windows에서 실행합니다.
#   make_identity.ps1 -Version 2.1 -AppDir out\...\app -Pfx <base64> -Password <비밀번호>
# 결과: <AppDir>\identity\Ahna.msix (서명됨), <AppDir>\identity\Ahna-Sign.cer (설치할 때 믿을 인증서)
# 서명 인증서가 없으면(포크 등) 아무것도 만들지 않고 넘어갑니다. 그러면 공유 창 등록만 빠집니다.
param(
  [Parameter(Mandatory)][string]$Version,
  [Parameter(Mandatory)][string]$AppDir,
  [string]$Pfx = "",
  [string]$Password = ""
)
$ErrorActionPreference = "Stop"
if (-not $Pfx) { Write-Host "::notice::WINDOWS_SIGN_PFX가 없어 Windows 공유 창 등록(앱 신분)을 건너뜁니다."; exit 0 }

$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$work = Join-Path $env:RUNNER_TEMP "identity"
Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Force "$work\pkg\Assets" | Out-Null

# 버전: X.Y → X.Y.0.0
$parts = $Version.Split(".")
$full = "{0}.{1}.0.0" -f $parts[0], $parts[1]
$manifest = Get-Content (Join-Path $root "windows\identity\AppxManifest.xml") -Raw -Encoding UTF8
$manifest = $manifest -replace 'Version="0\.0\.0\.0"', "Version=""$full"""
[IO.File]::WriteAllText("$work\pkg\AppxManifest.xml", $manifest, (New-Object Text.UTF8Encoding $false))

# 아이콘: icons/AppIcon.png에서 크기별로
Add-Type -AssemblyName System.Drawing
$src = [Drawing.Image]::FromFile((Join-Path $root "icons\AppIcon.png"))
foreach ($item in @(@("StoreLogo.png", 50), @("Square44x44Logo.png", 44), @("Square150x150Logo.png", 150))) {
  $bmp = New-Object Drawing.Bitmap $item[1], $item[1]
  $g = [Drawing.Graphics]::FromImage($bmp)
  $g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
  $g.DrawImage($src, 0, 0, $item[1], $item[1]); $g.Dispose()
  $bmp.Save("$work\pkg\Assets\$($item[0])", [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}
$src.Dispose()

# Windows SDK 도구
$kit = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Directory | Where-Object { $_.Name -match '^10\.' } | Sort-Object Name -Descending | Select-Object -First 1
$makeappx = Join-Path $kit.FullName "x64\makeappx.exe"
$signtool = Join-Path $kit.FullName "x64\signtool.exe"

$out = Join-Path $AppDir "identity"
New-Item -ItemType Directory -Force $out | Out-Null
& $makeappx pack /o /nv /d "$work\pkg" /p "$out\Ahna.msix" | Out-Host
if ($LASTEXITCODE -ne 0) { throw "makeappx 실패" }

$pfxPath = Join-Path $work "sign.pfx"
try {
  [IO.File]::WriteAllBytes($pfxPath, [Convert]::FromBase64String(($Pfx -replace '\s', '')))
  $cert = New-Object Security.Cryptography.X509Certificates.X509Certificate2($pfxPath, $Password.Trim())
} catch {
  # 서명이 안 돼도 나머지 빌드는 계속합니다(공유 창 등록만 빠짐).
  Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
  $hint = if ($Password.Length -gt 200) { "WINDOWS_SIGN_PASSWORD에 비밀번호 대신 인증서 글자(긴 값)가 들어간 것 같습니다." } elseif ($Password.Length -eq 0) { "WINDOWS_SIGN_PASSWORD가 비어 있습니다." } else { "WINDOWS_SIGN_PASSWORD가 인증서를 만들 때 정한 비밀번호와 다릅니다(길이 $($Password.Length)자)." }
  Write-Host "::warning::Windows 서명 인증서를 열지 못해 공유 창 등록을 건너뜁니다. $hint ($($_.Exception.Message.Trim()))"
  exit 0
}
if ($cert.Subject -ne "CN=Ahna Open Source") { throw "서명 인증서의 주체가 CN=Ahna Open Source가 아닙니다(지금: $($cert.Subject)). 인증서 만들기 창으로 다시 만들어 주세요." }
& $signtool sign /fd SHA256 /f $pfxPath /p $Password "$out\Ahna.msix" | Out-Host
if ($LASTEXITCODE -ne 0) { throw "signtool 실패" }
[IO.File]::WriteAllBytes("$out\Ahna-Sign.cer", $cert.Export([Security.Cryptography.X509Certificates.X509ContentType]::Cert))
Remove-Item $pfxPath -Force
Write-Host "::notice::Windows 앱 신분 패키지 서명 완료 ($full, 인증서 $($cert.Thumbprint))"
