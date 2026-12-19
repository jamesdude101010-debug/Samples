# SwiftFetch — IDM-style download manager (Phase 1: engine)

Status: **download engine, SQLite persistence, test server, CLI, tested UI-logic layer and a first WPF slice (main window, Add URL, download status) — 129 passing tests (engine + logic; the WPF layer is verified only statically until you run `scripts\ui-smoke.ps1`).**
The WPF project has **never been compiled** (no Windows in my sandbox). Options window, scheduler/queue services, browser extensions, native host, site grabber and installer are **not built yet** — see `docs/ROADMAP.md` and the honest `docs/MATRIX.md`.

Start here: `docs/ARCHITECTURE.md` → `docs/FEATURE_INVENTORY.md` → `docs/BUILDING.md`.

Reference screenshots: `docs/reference/` → `docs/UI_REFERENCE_SPEC.md`.
