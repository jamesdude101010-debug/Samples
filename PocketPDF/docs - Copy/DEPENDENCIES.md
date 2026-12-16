# Dependency and licence report

> **Phase 1 (2026-11-30):** no third-party NuGet package was added. The table below is still the proposal for later phases; see PHASE1.md.


Date: 2026-11-29. This is an engineering assessment, not legal advice.
"Checked" = a source retrieved today supports it. "Recheck" = background knowledge; confirm the licence text at the exact pinned version before adding. **No third-party package has been added yet.**

## Evaluated in Phase 2A (not added to the application)
| Item | Version | SHA-256 | State |
|---|---|---|---|
| PDFium from PyPI pypdfium2 wheel, Windows pdfium.dll | 159.0.8149 (wheel 5.15.2) | 42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29 | Spike only; not executed on Windows; attestation verified; see PDFIUM_PROVENANCE.md |
| Same, Linux libpdfium.so | 159.0.8149 | c76dc0f7839644bfa7c3e3107a6068df714e339c861bb7d4519907b821d427f9 | Used for spike runs |
| PDFium in pypdfium2 5.14.0 | 156.0.8076 | n/a | **Rejected** (CVE-2026-110155) |

No NuGet package. Recommended binding: own P/Invoke. Wheel hashes, provenance limits, advisories, native imports and licences: PHASE2_S2_SPIKE_REPORT.md sections 2 to 6. Notices: third-party/pdfium-159.0.8149/. To reproduce: tools/s2-spike/run-s2-windows.ps1. **The production binary is not yet chosen.**

## Proposed

| Component | Use | Licence | Basis | Obligations / notes |
|---|---|---|---|---|
| .NET 10 + WPF | Runtime, UI | MIT (source); check Windows redistributable binary terms | Support dates checked; licence recheck | LTS to 2028-11-14. We ship runtime patches in new installers |
| PDFium | Render, text, edit | BSD-3-Clause / Apache-2.0 plus third-party licences | Checked (package listing) | Ship every notice in the binary distribution |
| bblanchon/pdfium-binaries | Prebuilt PDFium | Apache-2.0 or BSD-3-Clause listed, plus third party | Checked | Community build. Use non-V8. Pin version and hash |
| PDFiumCore | .NET bindings (listing showed 157.0.8100, 2026-10-15) | Apache-2.0 | Checked | Verify that its bundled binary is non-V8 |
| PDFsharp 6 (6.2.4 seen) | Object-level writing | MIT | Checked | Needs a font resolver in the core build; incremental signing unconfirmed |
| qpdf | Encryption, check, optimise | Apache-2.0 | Checked | Also ship notices for zlib, JPEG library and any crypto provider |
| Tesseract | OCR | Apache-2.0 | Checked through package notices | Proposed: bundle the engine executable and run it as a subprocess, avoiding wrapper lag. Verify build provenance |
| Leptonica | Used by Tesseract | BSD-2-Clause | Checked through a third-party notice | Check bundled image codecs |
| Tesseract trained data | Language packs | Apache-2.0 | Checked for eng/ita via third-party notice | Check each shipped pack |
| WPF-UI (lepoco) | Fluent controls | MIT | Checked on a fork's copy of the repository page; recheck upstream | Behind our own theme tokens |
| Fluent UI System Icons | Icons | MIT | Recheck | |
| CommunityToolkit.Mvvm | MVVM | MIT | Recheck | |
| Microsoft.Extensions.* | DI, logging | MIT | Recheck | |
| Microsoft.Data.Sqlite + SQLitePCLRaw | Storage | MIT / Apache-2.0; SQLite is public domain | Recheck | Check the native bundle |
| DocumentFormat.OpenXml | DOCX/XLSX/PPTX output | MIT | Recheck | Writes files; does no PDF layout analysis |
| PdfPig | Optional layout analysis, Phase 7 | Apache-2.0 | Checked | Add only if PDFium data proves insufficient |
| SkiaSharp | Image processing | MIT plus native notices | MIT checked via third-party list | Windows imaging codecs cover TIFF/BMP |
| DiffPlex | Text comparison | Apache-2.0 | Recheck | |
| xUnit | Tests | Apache-2.0 | Recheck | Not shipped |
| FlaUI | UI automation tests | MIT | Recheck | Not shipped |
| LibreOffice (optional add-on) | Office/HTML to PDF | Mainly MPL-2.0, with other component licences | MPL checked; components recheck | Separate process. Ship licences and a source offer/link. Large download (a third-party project reports roughly 0.7-1 GB added) |
| Inno Setup | Installer | Inno Setup License (permits commercial use) | Checked | Maintainers ask commercial users to buy a licence; stated as not strictly required. Buying one is recommended for commercial use |

## Restricted: excluded

| Component | Restriction | Basis |
|---|---|---|
| iText | AGPL-3.0 or commercial | Checked |
| MuPDF | AGPL or commercial. Distributing under AGPL puts obligations on the whole application | Checked |
| Ghostscript | AGPL or commercial | Recheck |
| Poppler | GPL | Recheck |
| QuestPDF | Source-available community licence with revenue and organisation limits | Checked |
| ImageSharp | Six Labors split licence with commercial conditions | Checked (secondary source) |
| FluentAssertions 8+ | Paid for commercial use; 7.x stayed Apache-2.0 | Checked (secondary source) |
| WiX 6/7 binaries | Source is MS-RL; official binaries carry a maintenance fee for revenue users (v7: threshold US$10,000/year) | Checked |

MuPDF or iText would reduce some engineering (notably low-level writing). Using either means releasing the app under compatible AGPL terms or buying a licence. We do not recommend it without that explicit decision.

## Changes from the brief
- **PdfSharpCore → PDFsharp 6:** use the maintained upstream line; PdfSharpCore is an older fork. Its image dependency also needs licence scrutiny (recheck).
- **OpenCV deferred:** Leptonica, SkiaSharp and Windows codecs cover planned needs. Add it only if OCR accuracy tests justify it.
- **Installer:** Inno Setup produces a setup EXE, not an MSI. If managed deployment requires MSI, revisit WiX and its fee.
- **Code signing:** not a library. An unsigned installer is likely to trigger Windows warnings; a certificate usually costs money.

## Admission rules
Pin exact versions and native hashes; commit lock files; keep an offline package cache for release builds; generate a software bill of materials; fail the build on unapproved licences, including transitive ones; copy licence texts to `third-party/`; review PDF, image and OCR security updates before each release.

## Sources
- https://dotnet.microsoft.com/en-us/platform/support/policy/dotnet-core
- https://learn.microsoft.com/windows/release-health/supported-versions-windows-client
- https://pdfium.googlesource.com/pdfium/+/refs/heads/main/public/fpdf_edit.h
- https://pdfium.googlesource.com/pdfium/+/refs/heads/chromium/5792%5E%21 (thread-safety note)
- https://anaconda.org/channels/bblanchon/packages/pdfium-binaries/overview
- https://www.nuget.org/packages/PDFiumCore
- https://github.com/DrawboardLtd/PDFiumCore
- https://docs.pdfsharp.net/General/Overview/Whats-New.html
- https://github.com/empira/PDFsharp/discussions/178
- https://github.com/qpdf/qpdf
- https://raw.githubusercontent.com/fileman/Hisui.PDF/main/THIRD-PARTY-NOTICES.txt
- https://github.com/weihuajiang/wpfui
- https://www.linuxlinks.com/pdfsharp-net-library-processing-pdf-files/
- https://itextpdf.com/AGPL
- https://mupdf.readthedocs.io/en/1.27.0/license.html
- https://www.questpdf.com/license/community.html
- https://dariusz-wozniak.github.io/fossed/library/imagesharp
- https://dariusz-wozniak.github.io/fossed/library/fluent-assertions
- https://docs.firegiant.com/wix/osmf/
- https://docs.firegiant.com/wix/whatsnew/
- https://jrsoftware.org/isorder.php
- https://spdx.org/licenses/InnoSetup.html
- https://en.wikipedia.org/wiki/LibreOffice_Writer
- https://github.com/rampad/DocFill (size report)

## Update 2026-12-02
Still no NuGet packages. The only native dependency is the pinned PDFium library, which is not in the repository and is development-only until CVE-2026-130976 is resolved.
