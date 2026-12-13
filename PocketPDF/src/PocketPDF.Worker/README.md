# PocketPDF.Worker

The PDF worker executable: connects to the host's named pipe (`--pipe NAME`), serves one request at a time, and hosts the PDFium engine. On `init` it verifies, in this order, that it runs inside a job object with the promised limits (Windows), that the library SHA-256 matches, and only then loads PDFium. Crash isolation and a resource limit; **not an operating-system sandbox**. `--test-hooks` enables test-only operations and is never passed by the application.
