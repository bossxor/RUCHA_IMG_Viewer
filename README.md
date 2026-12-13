# RUCHA_IMG_Viewer

광고 없는 가벼운 Windows 이미지 뷰어 (알씨 워크플로 대체).

## 상태

v1 범위 구현 완료.

- [x] 보기 · 폴더 넘기기 · 줌/팬 · 전체화면
- [x] 해상도 변경 · 용량 상한 · 일괄 리사이즈
- [x] 필름스트립 · 슬라이드쇼 · 크롭
- [x] 회전(EXIF 우선) · 클립보드 복사 · 삭제(휴지통) · 이름 변경
- [x] settings.json · 확장자 연결(현재 사용자)

## 실행

```bash
dotnet run --project src/Rucha.Img.App -c Release
dotnet run --project src/Rucha.Img.App -c Release -- "C:\path\to\image.jpg"
```

설정: `%AppData%\RUCHA_IMG_Viewer\settings.json`

## 단축키

| 키 | 동작 |
|----|------|
| ← → | 이전 / 다음 |
| Ctrl+← / Ctrl+→ | 반시계 / 시계 회전 저장 |
| 휠 / + - | 줌 |
| F / 1 | 맞춤 / 100% |
| F11 / Esc | 전체화면 / 취소 |
| R | 해상도 |
| S / Space | 슬라이드쇼 |
| C / Enter | 크롭 / 크롭 저장 |
| Del / F2 | 삭제 / 이름 변경 |
| Ctrl+C / Ctrl+B / Ctrl+, | 복사 / 일괄 / 설정 |
| Ctrl+O | 열기 |

## 스택

.NET 8 + WPF + WIC — `src/Rucha.Img.App`, `src/Rucha.Img.Core`

## 문서

[docs/PRODUCT.md](docs/PRODUCT.md) · [SCOPE.md](docs/SCOPE.md) · [ARCHITECTURE.md](docs/ARCHITECTURE.md)
