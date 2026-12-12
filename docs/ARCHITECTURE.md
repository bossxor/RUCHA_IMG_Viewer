# 아키텍처 — RUCHA_IMG_Viewer

설계 전용. 구현 시 이 문서를 기준으로 모듈을 나눈다.

## 개요

```
[Shell open / DnD / Recent]
        ↓
  FolderSession → ImageDecoder → DisplaySurface
        ↓                              ↓
  ResizeEngine ←—— UI (Viewer / ResizeDlg / Batch)
        ↓
  FileStore / Clipboard
```

메인 창은 **한 장 표시**가 기본. 필름스트립·일괄 창은 필요 시만 연다.

## 모듈

| 모듈 | 책임 | 비책임 |
|------|------|--------|
| `AppShell` | 단일 인스턴스, 명령줄 경로, 수명주기 | 디코드 |
| `FolderSession` | 현재 폴더 목록, 인덱스, 정렬, **FileSystemWatcher** | UI 렌더 |
| `ImageDecoder` | 파일 → 비트맵, **EXIF Orientation**, 표시용 다운샘플 | 저장 정책 |
| `DisplaySurface` | 줌·팬·맞춤·전체화면 변환 | 파일 I/O |
| `ResizeEngine` | 리사이즈·크롭·**용량 상한 품질 루프** | UI |
| `RotateService` | 보기 회전 + **무손실 JPEG 회전**(가능 시) | UI |
| `FileStore` | 저장·다른 이름 저장·덮어쓰기·일괄 출력 | 캡처 |
| `ClipboardExport` | 클립보드 복사 | 파일 |
| `ThumbnailCache` | 지연 썸네일, **LRU 기본 200MB** | 원본 디코드 경로와 분리 |
| `Settings` | JSON 로컬 설정 | 원격 정책 |
| `AssocHelper` | 확장자 연동, **여기서 열기·다중 선택** | 뷰어 로직 |

의존 방향: UI → 서비스 → 플랫폼/디코더. 순환 금지.

## 핵심 흐름

### 열기

1. argv / DnD / 열기 대화상자 / 탐색기 다중 선택 → 경로 확정
2. `FolderSession`이 형제 이미지 목록 구성 + 현재 파일 감시 시작
3. `ImageDecoder`: Orientation 적용, 표시용 다운샘플 → `DisplaySurface` 맞춤 표시
4. 실패 시 메시지 후 다음 후보 스킵 가능. 썸네일 캐시는 백그라운드

### 이전/다음

1. 인덱스 ±1 (끝에서 멈춤 또는 순환 — 설정)
2. 현재 비트맵 해제 후 로드 (메모리 상한 유지)
3. 줌 모드 유지 여부: 기본 “맞춤 유지”
4. 손상 파일: 알림 후 한 칸 더 이동(옵션)

### 외부 변경 새로고침

1. Watcher가 현재 경로 Changed/Renamed 감지
2. 미저장 보기 변형(회전 등) 있으면 확인 대화상자
3. 아니면 자동 재디코드

### 해상도 변경

1. Resize 대화상자 → 목표 크기·품질·**용량 상한 KB**·출력 경로
2. `ResizeEngine` 실행 (용량 상한 시 품질 루프, 진행률)
3. 성공 시 세션이 새 파일로 전환(다른 이름 저장) 또는 재로드(덮어쓰기)

### 회전

1. UI 회전 → `DisplaySurface`만 갱신
2. 디스크 적용: JPEG이고 무손실 가능하면 `RotateService` 무손실 경로, 아니면 재인코딩

### 일괄 해상도

1. 폴더 또는 다중 선택 → 출력 폴더·규칙(용량 상한 포함)
2. 큐로 `ResizeEngine` 반복. 취소 가능
3. 실패 파일은 목록에 남기고 계속

## UI 골격

| 화면 | 내용 | 평소 상태 |
|------|------|-----------|
| Main viewer | 캔버스 + 툴바/메뉴 + 상태바 | 상주 |
| Filmstrip | 하단/측면 썸네일 | 토글 (기본 ON 권장) |
| Resize dialog | W×H, 비율, 프리셋, 품질, 용량 상한, 경로 | 모달 |
| Batch resize | 파일 리스트 + 동일 옵션 | 창 |
| Crop overlay | 선택 박스 | 모드 중만 |
| Slideshow | 타이머, Esc 종료 | 모드 |
| Settings | 정렬·연동·배경·단축키 안내 | 모달 |
| About | 버전·라이선스·repo 링크만 | 모달 |

레이아웃에 **광고 영역 예약 금지**. 캔버스·도구만.

## 데이터

### 설정

`%AppData%\RUCHA_IMG_Viewer\settings.json`  
포터블 모드: exe 옆 `settings.json` (구현 시 플래그)

### 최근 파일

설정 파일 내 경로 배열. 존재하지 않으면 목록에서 제거.

### 썸네일 캐시

`%LocalAppData%\RUCHA_IMG_Viewer\thumbs\`  
키: 경로+mtime+size 해시. 기본 상한 **200MB**, 초과 시 LRU 삭제.

## 지원 포맷 (v1)

| 읽기 | 쓰기(저장/리사이즈) |
|------|---------------------|
| JPEG, PNG, BMP, GIF(정적), TIFF, WebP | JPEG, PNG, BMP, WebP(가능 시) |

애니메이션 GIF/WebP 재생은 v1.1 후보. v1은 첫 프레임 표시.

## 보안·프라이버시

- 이미지를 외부로 보내지 않음
- 설정·최근·썸네일만 로컬
- 자동 업데이트 켠 경우에만 HTTPS 체크 (구현 시 별도 ADR)
- 삭제 = Windows 휴지통 API. 강제 영구삭제는 옵션으로만

## 테스트 계획 (구현 단계)

- 단위: 정렬, 리사이즈·용량 상한, Orientation, 설정 직렬화, 세션 인덱스
- 수동: DPI 125/150%, 대용량 JPEG/PNG, 한글 경로, 외부 덮어쓰기 새로고침, 손상 파일
- 성능: 콜드 스타트, 폴더 500장·수천 장 넘기기, 썸네일 200MB 한도

## 구현 순서 (참고, 이번 커밋에 코드 없음)

1. AppShell + Main viewer + 열기/DnD
2. FolderSession 이전/다음 + 줌/전체화면 + Orientation + 손상 스킵
3. ResizeEngine + Resize dialog(용량 상한) + Watcher 새로고침
4. 저장/클립보드/회전(무손실 JPEG)
5. Filmstrip + ThumbnailCache(200MB LRU)
6. Crop + Slideshow
7. Batch resize
8. Settings + 확장자 연동 + 여기서 열기/다중 선택
