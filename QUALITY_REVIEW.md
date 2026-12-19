# 첫 사용자 품질 검토: RUCHA_IMG_Viewer

검토 기준: `master` · `017db859dd8999fd4e1013e3284606ecaf7f9785`. **원본 보존을 먼저 확인해야 합니다.** 아래는 저장 경로를 따라 확인한 결과이며, Windows 화면을 직접 조작한 결과는 아닙니다.

| 우선순위 | 확인한 문제와 영향 | 개선 및 통과 기준 |
|---|---|---|
| P1 | 여러 페이지 TIFF·움직이는 GIF도 열리고, 회전은 현재 원본에 바로 저장합니다. 읽기는 단일 BitmapImage, 쓰기는 한 프레임만 추가하므로 나머지 페이지·프레임을 보존하는 경로가 없습니다. | 다중 프레임 원본은 우선 덮어쓰기를 막고 사본 저장을 제공합니다. 2페이지 TIFF와 3프레임 GIF를 Windows에서 회전한 뒤 전체 개수, 순서, 원본 보존을 확인합니다. |
| P1 | JPEG의 EXIF 회전 성공 경로도 메타데이터만 바꾸는 것이 아니라 품질 95 JPEG 인코더로 다시 저장합니다. 사용자는 회전만 했는데 원본이 다시 압축됩니다. | 실제 무손실 저장을 구분하거나, 원본 재압축 전에 명시적으로 사본 저장을 제안합니다. 방향이 맞는 것과 재압축이 없는 것을 별도 검증합니다. |

**근거:** `src/Rucha.Img.App/MainWindow.xaml.cs:305–320` → `src/Rucha.Img.Core/RotateService.cs`의 `SaveRotated`, `TryRewriteJpegOrientation`; `ImageDecoder.cs`의 `TryLoadFull`; `ResizeEngine.cs:84–96`.

**실행 확인:** Python `xml.etree.ElementTree.parse`로 src 아래 XAML·csproj 9개 모두 파싱 성공. XML 문법만 검증하며 WPF 빌드 성공을 뜻하지 않습니다. Linux 환경에서 `command -v dotnet` 결과 없음. Windows 설치·파일 연결·회전 결과물은 미검증입니다. 다음 회귀 테스트는 원본이 한 장인지만 확인하지 말고 프레임 개수와 원본 불변성까지 비교해야 합니다.
