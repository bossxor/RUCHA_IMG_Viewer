# Rucha IMG Viewer Design

Date: 2026-12-13  
Status: Phase 0 (design) — awaiting implementation approval  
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
- Resolution change (single + batch) as first-class feature
- Filmstrip, slideshow, crop, delete/rename, file associations in v1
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
| B. Viewer + resize + high-frequency extras | Filmstrip, slideshow, crop, batch resize, assoc | **Chosen** |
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
| **1 Viewer smoke** | Open, next/prev, zoom, fullscreen | Daily browse works |
| **2 Resize** | Dialog + save/overwrite | S2 scenario works |
| **3 Filmstrip + slideshow + crop** | Toggle strip, timer show, crop save | Extras usable |
| **4 Batch + settings + assoc** | Batch folder, settings.json, extensions | Daily replace ALSee for view+resize |
| **5 Polish** | Rotate persist, thumbs cache limits, About | Ready to distribute notes |

**Current repo state:** Phase 0 only.

## Success criteria

- Replace ALSee for: folder browse, fullscreen, single/batch resize, crop
- Ad path count = 0
- Cold start / idle RSS targets in PRODUCT.md met or documented with cuts

## Resume hint

Next session: user approves this Phase 0 → start **Phase 1** (`Rucha.Img.App` + `FolderSession` + open/next/zoom).
