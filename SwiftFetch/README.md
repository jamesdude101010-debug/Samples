# SwiftFetch — IDM-style download manager (Phase 1: engine)

Status: **core engine, SQLite persistence, test server, CLI, WPF shell, nine-tab Options dialog, persisted queue and scheduler workflows, bounded Site Grabber, native-host relay, and Chrome/Edge/Firefox extension packages are implemented.**

Build the Windows installer and extension archives with `powershell.exe -ExecutionPolicy Bypass -File installer\build-installer.ps1`. Outputs are written to `final\`: `SwiftFetch-Setup.exe` and extension ZIPs for Chrome, Edge, and Firefox. The setup program installs SwiftFetch per-user and can register native messaging when extension IDs are provided.

The Windows solution and WPF UI smoke tests pass on this machine. Browser-store/runtime testing, clean-machine installer testing, FTP, advanced SOCKS/PAC settings, dial-up, system-tray behavior, and the IDM video panel are not implemented or remain unverified; SwiftFetch is an IDM-inspired download manager, not a complete IDM replacement.

Start here: `docs/ARCHITECTURE.md` → `docs/FEATURE_INVENTORY.md` → `docs/BUILDING.md`.

Reference screenshots: `docs/reference/` → `docs/UI_REFERENCE_SPEC.md`.
