# ADR 001 — 기술 스택

- Status: Accepted (설계)
- Date: 2026-12-13

## Context

Windows 전용 경량 이미지 뷰어.
광고·웹 런타임 없이 빠른 표시, 폴더 탐색, 해상도 변경/크롭/일괄 처리가 필요하다.
형제 제품: RUCHA_Zip(WinForms), RUCHA_Capture(WPF).

후보:

1. **.NET 8 + WPF** — 줌/팬/전체화면에 `Transform`이 자연스러움. WIC/`BitmapSource`와 궁합.
2. **.NET 8 + WinForms** — Zip과 동일 셸. `PictureBox` 줌은 직접 구현 필요.
3. **Tauri / Electron** — 웹 UI. 가벼움 목표와 충돌.
4. **C++ / Win32** — 최소 런타임 가능. UI·생산성 비용 큼.

## Decision

**v1: .NET 8 + WPF, C#.**

- 표시: WIC 기반 `BitmapImage` / `BitmapSource` (지연 로드, DecodePixelWidth로 썸네일)
- 리사이즈·인코드: WIC 우선. 품질/포맷 한계 시 **SixLabors.ImageSharp**만 추가 (측정 후). Magick.NET은 용량 커서 기본 제외
- 설정: `System.Text.Json`
- 배포: framework-dependent 폴더 우선. self-contained는 실측 후
- Native AOT: WPF 제약으로 v1 비목표. trim 가능한 라이브러리만 유지

## Consequences

- 장점: Windows 이미지 파이프라인 접근 쉬움, 줌 UX, Capture와 스택 정렬
- 단점: WinForms Zip과 UI 프레임 이원. 공유 코드는 순수 C# 라이브러리로만
- 후속: HEIC/AVIF·애니메이션 재생은 별도 ADR

## Rejected for v1

- Electron/Tauri: 런타임 무거움
- Magick.NET 기본 의존: 배포 비대
- 순수 Win32 C++: 편집/일괄 UI 비용 대비 이득 적음
- AI/클라우드 SDK: 범위 밖
