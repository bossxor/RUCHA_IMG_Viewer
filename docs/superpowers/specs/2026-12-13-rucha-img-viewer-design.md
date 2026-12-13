# Rucha IMG Viewer Design

Date: 2026-12-13  
Status: Phase 1–4 partial landed (viewer, resize, filmstrip, slideshow, crop, batch); settings/assoc deferred  
Working directory: `f:\AI\tool\rucha_imgviewer`

## Summary

Windows desktop image viewer inspired by ALSee daily workflows.
Goal: open → browse folder → zoom/fullscreen → **resize resolution** → save,
with zero ads and a light footprint. ALSee binaries, icons, skins, and copy are not reused.

Canonical product docs (Korean):

- [PRODUCT.md](../../PRODUCT.md)
- [SCOPE.md](../../SCOPE.md)
- [ARCHITECTURE.md](../../ARCHITECTURE.md)
- [ADR/001-tech-stack.md](../../ADR/001-tech-stack.md)

## Goals

- Native Windows GUI image viewing with folder next/prev
- Resolution change (single + batch, optional KB cap) as first-class feature
- EXIF Orientation, lossless JPEG rotate, external-file auto-reload
- Filmstrip, slideshow, crop, delete/rename, file associations (+ open here / multi-select) in v1
- Display downscale for large images; thumb cache LRU 200MB; corrupt-file skip
- No ads, no account, no promo network calls

## Non-goals

- Copying ALSee assets or trademarked UI text
- AI enhance / cloud / SNS
- Filter studio, plugin marketplace
- Cross-platform v1
- **Any advertising**

## Product one-liner

Local image tool: **open → view/browse → resize → save**, Explorer can hand off the same path.

Working name: **Rucha IMG Viewer** (repo: `RUCHA_IMG_Viewer`)

## Approach (chosen)

| Option | Summary | Verdict |
|--------|---------|---------|
| A. Minimal viewer only | Open/zoom/next only | Too thin vs user ask |
| B. Viewer + resize + high-frequency extras | Filmstrip, slideshow, crop, batch+KB cap, Orientation, lossless rotate, watcher, assoc | **Chosen** |
| C. Near-ALSee parity | Effects, compare, print shop, skins | Rejected — heaviness |

## Stack

.NET 8 + WPF + WIC (`BitmapSource`). Optional ImageSharp only if encode gaps appear.
See ADR 001.

## Architecture (short)

```mermaid
flowchart LR
  subgraph ui [WPF UI]
    Viewer[MainViewer]
    ResizeDlg[ResizeDialog]
    BatchDlg[BatchResize]
    Strip[Filmstrip]
  end
  subgraph core [Rucha.Img.Core]
    Session[FolderSession]
    Decode[ImageDecoder]
    Resize[ResizeEngine]
  end
  Viewer --> Session
  Viewer --> Decode
  Strip --> Decode
  ResizeDlg --> Resize
  BatchDlg --> Resize
  Session --> Decode
```

### Target tree (later)

```
rucha_imgviewer/
  src/Rucha.Img.App/
  src/Rucha.Img.Core/
  docs/
  README.md
```

## Implementation phases

| Phase | Deliverable | Done when |
|-------|-------------|-----------|
| **0 Spec** | Docs + README in git | Pushed |
| **1 Viewer smoke** | Open, next/prev, zoom, fullscreen, Orientation, corrupt skip | Daily browse works |
| **2 Resize + watcher** | Dialog + KB cap + save; external reload | S2/S4 work |
| **3 Filmstrip + slideshow + crop** | Toggle strip, timer show, crop save | Extras usable |
| **4 Batch + settings + assoc** | Batch, settings.json, extensions, open-here/multi-select | Daily replace ALSee for view+resize |
| **5 Polish** | Lossless JPEG rotate, thumbs 200MB LRU, About | Ready to distribute notes |

**Current repo state:** Phases 1–3 + batch resize in `src/`. Settings/assoc/lossless rotate deferred.

## Success criteria

- Replace ALSee for: folder browse, fullscreen, single/batch resize, crop
- Ad path count = 0
- Cold start / idle RSS targets in PRODUCT.md met or documented with cuts

## Resume hint

Next: settings.json, file association, lossless JPEG rotate, delete/rename.
