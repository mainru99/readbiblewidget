# 릴리즈

버전 태그를 푸시하면 GitHub Actions가 Windows MSI를 빌드하고 GitHub Release에 자동으로 첨부합니다.

```powershell
git tag v3.0.1
git push origin v3.0.1
```

워크플로는 태그에서 버전을 읽어 앱과 MSI 버전을 맞춘 뒤 `ReadBible-Setup-v3.0.1.msi`를 생성합니다.

저장소 설정에서 Actions의 `Workflow permissions`가 `Read and write permissions`를 허용해야 릴리즈 생성 권한이 정상 동작합니다.
