# PocketPDF viewer integration report

Status of the WPF viewer. CVE-2026-130976 remains INCONCLUSIVE and release-blocking; the PDFium pin is unchanged; nothing here is releasable.

## Executed on Linux (evidence in test-results/viewer/)
- Main suite: 230/230 (viewer logic V01-V31 against a fake document service, XAML contract tests including every binding in the new viewer XAML).
- Native suite with the real Linux PDFium behind the real worker process: 35/35 (render, search, rotated pages, maximum-size page refused without crashing, several open documents).

## NOT VERIFIED (cannot run here; needs Windows)
- Compiling the WPF project (PdfViewerView.xaml/.cs, PdfBitmapConverter, PdfEngineFactory, App.xaml.cs changes). Static XAML contract tests passed, but the compiler has not seen these files.
- Anything on-screen: scrolling, zoom, thumbnails, search highlight, themes, keyboard/wheel behaviour, UI responsiveness, DPI.
- Shared-memory rendering, the Job Object limiter and pdfium.dll on Windows; worker exit on app close; no orphan workers.
- Packaging. Packages are deliberately NOT changed: they would ship a DLL whose CVE status is inconclusive. `build\stage-viewer.ps1` stages a development-only folder instead.

## What was added
Viewer view model (layout, zoom, rotation, cache, render queue, thumbnails, search, failure states), worker search operation, per-tab viewer in MainViewModel, WPF view and converter, composition root (worker + pinned DLL from `worker\` beside the exe; missing files give an honest "engine not available" notice), shutdown that stops the worker (bounded 8 s).
The page pump runs on the UI context so bound collections change on the UI thread; the real work stays in the worker process.

## Commands to run on Windows
    powershell -ExecutionPolicy Bypass -File build\verify-windows.ps1
    powershell -ExecutionPolicy Bypass -File build\stage-viewer.ps1
    artifacts\viewer\PocketPDF.exe        (open tests\fixtures\pdf\*.pdf; check Task Manager shows no PocketPDF.Worker.exe after closing)
    powershell -ExecutionPolicy Bypass -File build\ci-native.ps1
