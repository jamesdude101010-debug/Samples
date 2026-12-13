# Stabilization baseline (taken before any stabilization change)
Date: 2026-12-02. Not a git repository, so there is no commit; the baseline is the delivered ZIP.
ZIP: PocketPDF-phase2b-stage1.zip sha256 6d8276bd81f2deef01ce06ef949fb08e1f26ca78e1abce0631e46df9035b1921

## Test results at baseline (recorded earlier, files under test-results/phase2b-stage1/)
test-results/phase2b-stage1/main-suite.txt:SUMMARY total=96 passed=96 failed=0 skipped=0 duration=6.7s
test-results/phase2b-stage1/native-linux.txt:SUMMARY total=14 passed=14 failed=0 skipped=0 duration=4.8s
S2 Linux spike: test-results/s2-linux/s2-run.txt (68 passed, 0 failed, 2 Windows-only skips)
S2 Windows spike / Stage 1 Windows: NOT RUN (no Windows in this environment)

## Hashes
2906a6c663fbe55a0dd93f8a9d6a6e6c39f3e45d5fefc6cfbbb46b2b5bbcf7a4  third-party/README.md
5b210d286c5370c4c62d1edfdffa8644ebca400f0eba836f586e571e0b67bb37  docs/PDFIUM_PROVENANCE.md
cf60ca5889096add50250b5e1d2af9ad0dc27dbe284d7c8c6a53012e1173d44a  src/PocketPDF.Pdf.Pdfium/PdfiumEngine.cs
7d01cf028d2031957918a09003f291dfb7ecc79960e087519d9b855f135b2f12  src/PocketPDF.Pdf.Pdfium/PdfiumNative.cs
154bddd69c468bb65f7e49d64adad4eac5bfb01ed299da59de78ac9189d8fa8a  src/PocketPDF.Worker/Program.cs
ccd23da9b849fbbc1c1e12c72f0e7427b37df6f02fa5f36a3a3bc3aadef80ec3  src/PocketPDF.Worker/WorkerHost.cs
f83c40589988678c83d2222cee62d128ed435643a88073d9804e3db78443509c  src/PocketPDF.Application/PdfWorkerClient.cs
afeb109483e8cc982960f8607f96a15b1f4ab264737457c697b7f1895f9c5abf  src/PocketPDF.Platform.Windows/WindowsWorkerLimiter.cs
13f986773e06ed01e7eff7b0f7315cd9f4c37052ea8e3e23702ebecc0d48b584  src/PocketPDF.Core/Pdf/IPdfDocumentService.cs
9b8cccc2bcd552c73373c0561d2c4e0c64870d700a0fbb78b77229e5ef1368e6  src/PocketPDF.Core/Pdf/PdfErrorCode.cs
d36e8b1059e6351a6b275c6b1ea0f8ac709a0e417410ee12a93cd3fbbda73845  src/PocketPDF.Core/Pdf/WorkerLimits.cs
06f49502e8fd5dc127ed312885dc8c395cab3d0d29d9ff8cedce754281ebe612  src/PocketPDF.Core/Pdf/WorkerProtocol.cs
5d8ef7893f68800c6993a671c7710ff251ac94fb9aec40535dc17664a18d1d96  tools/s2-spike/run-s2-windows.ps1
pinned Windows pdfium.dll (not in repo): 42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29
pinned Linux libpdfium.so (not in repo): c76dc0f7839644bfa7c3e3107a6068df714e339c861bb7d4519907b821d427f9

## Blockers identified at baseline
1. No Windows execution available here: every Windows requirement is NOT RUN.
2. CVE-2026-130976: INCONCLUSIVE (build revision unrecovered).
3. Resource limits inconsistent: 512 MiB file x 8 documents = 4 GiB potential vs 1 GiB Job Object limit.
4. Host gate wait, health check and dispose wait unbounded behind a long request; no queue bound.
5. Two FEATURE_STATUS.md files exist: docs/FEATURE_STATUS.md was created by mistake in Stage 1 (a shell append to a path that did not exist).
6. Docs: '40 functions' (spike report) vs 51 actual LibraryImport entries; stale 'attestation signature not verified' (spike report line ~156) and KNOWN_ISSUES JS wording.
7. Pixel limits (64,000,000 px; 32,767 per side) exist only in the spike (tools/s2-spike/S2Spike/Engine.cs); production has no rendering yet.
