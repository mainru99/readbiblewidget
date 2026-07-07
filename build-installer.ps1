# ReadBible 업데이트 배포 스크립트
# 사용법: .\build-installer.ps1          → 게시 + MSI 빌드
#         .\build-installer.ps1 -Install → 빌드 후 바로 설치(업그레이드)까지
# 버전은 ReadBible.csproj 와 Installer\ReadBible.wxs 의 Version을 올린 뒤 실행하세요.
# MajorUpgrade 설정 덕분에 새 MSI를 설치하면 이전 버전은 자동 제거됩니다.
param([switch]$Install)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot

Write-Host "[1/2] Release 게시 중..." -ForegroundColor Cyan
dotnet publish "$root\ReadBible_CSharp\ReadBible.csproj" -c Release -r win-x64 `
    --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "게시 실패" }

Write-Host "[2/2] MSI 빌드 중..." -ForegroundColor Cyan
Push-Location "$root\Installer"
try {
    wix build ReadBible.wxs -ext WixToolset.UI.wixext -culture ko-KR -o "$root\ReadBible-Setup.msi"
    if ($LASTEXITCODE -ne 0) { throw "MSI 빌드 실패" }
}
finally { Pop-Location }

Write-Host "완료: $root\ReadBible-Setup.msi" -ForegroundColor Green

if ($Install) {
    Write-Host "설치를 시작합니다 (관리자 권한 필요)..." -ForegroundColor Cyan
    Stop-Process -Name ReadBible -Force -ErrorAction SilentlyContinue
    Start-Process msiexec -ArgumentList "/i `"$root\ReadBible-Setup.msi`" /passive" -Verb RunAs -Wait
    Start-Process "C:\Program Files\ReadBible Widget\ReadBible.exe"
    Write-Host "설치 완료 및 실행됨" -ForegroundColor Green
}
