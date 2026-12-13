# RUCHA_IMG_Viewer

광고 없는 가벼운 Windows 이미지 뷰어.

알씨(ALSee)의 **보기·폴더 탐색·해상도 변경** 중심 워크플로만 남기고,
광고·계정·AI 클라우드·제휴 설치를 제거합니다.

## 상태

- [x] 제품·범위·아키텍처 설계
- [x] Phase 1–2 구현: 열기 / 넘기기 / 줌·팬 / 전체화면 / Orientation·다운샘플 / 외부 새로고침 / 해상도 변경(용량 상한)
- [ ] 필름스트립·슬라이드쇼·크롭·일괄·연동 (이후 단계)

## 실행

```bash
dotnet run --project src/Rucha.Img.App -c Release
```

또는 이미지 경로를 인자로:

```bash
dotnet run --project src/Rucha.Img.App -c Release -- "C:\path\to\image.jpg"
```

## 단축키

| 키 | 동작 |
|----|------|
| ← → | 이전 / 다음 |
| 휠 / + - | 줌 |
| F | 맞춤 |
| 1 | 100% |
| F11 / Esc | 전체화면 토글 / 종료 |
| R | 해상도 변경 |
| Ctrl+O | 열기 |

## 스택

.NET 8 + WPF + WIC (`Rucha.Img.App` / `Rucha.Img.Core`)

## 문서

| 문서 | 내용 |
|------|------|
| [docs/PRODUCT.md](docs/PRODUCT.md) | 제품 목표 |
| [docs/SCOPE.md](docs/SCOPE.md) | 포함/제외 |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) | 모듈·흐름 |
| [docs/ADR/001-tech-stack.md](docs/ADR/001-tech-stack.md) | 스택 ADR |

## 라이선스

미정.
