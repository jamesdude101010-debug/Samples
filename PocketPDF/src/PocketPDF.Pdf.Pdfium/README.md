# PocketPDF.Pdf.Pdfium

PDFium adapter, used only inside the worker process. Six hand-written imports (init, destroy, load from memory, close, last error, page count). No form environment, no JavaScript platform, no action or annotation API. Only the pinned, hash-checked library is loaded, by explicit absolute path.
