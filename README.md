# RUCHA_IMG_Viewer

광고 없는 가벼운 Windows 이미지 뷰어.

## 상태

- [x] 설계
- [x] Phase 1–2: 열기 / 넘기기 / 줌·팬 / 전체화면 / 해상도 변경
- [x] Phase 3: 필름스트립 / 슬라이드쇼 / 크롭
- [x] Phase 4 일부: 일괄 해상도 변경
- [ ] 설정 JSON · 확장자 연동 · 무손실 JPEG 회전

## 실행

```bash
dotnet run --project src/Rucha.Img.App -c Release
dotnet run --project src/Rucha.Img.App -c Release -- "C:\path\to\image.jpg"
```

## 단축키

| 키 | 동작 |
|----|------|
| ← → | 이전 / 다음 |
| 휠 / + - | 줌 |
| F / 1 | 맞춤 / 100% |
| F11 / Esc | 전체화면 / 취소·종료 |
| R | 해상도 변경 |
| S / Space | 슬라이드쇼 |
| C / Enter | 크롭 모드 / 크롭 저장 |
| Ctrl+B | 일괄 해상도 |
| Ctrl+O | 열기 |

## 스택

.NET 8 + WPF + WIC — `src/Rucha.Img.App`, `src/Rucha.Img.Core`

## 문서

[docs/PRODUCT.md](docs/PRODUCT.md) · [SCOPE.md](docs/SCOPE.md) · [ARCHITECTURE.md](docs/ARCHITECTURE.md)
