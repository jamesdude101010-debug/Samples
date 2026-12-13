"""Regenerates the PDF test files. Developer tool only; needs reportlab, pypdf, Pillow and the qpdf program."""
import io, os, random, subprocess
from pathlib import Path
from PIL import Image
from reportlab.lib.pagesizes import A4
from reportlab.lib.utils import ImageReader
from reportlab.pdfgen import canvas

OUT = Path(__file__).parent / "pdf"
PASSWORD = "pocketpdf-test"   # test data only

def new(name):
    return canvas.Canvas(str(OUT / name), pagesize=A4, invariant=1)

def pages(name, count, line):
    c = new(name)
    for n in range(1, count + 1):
        c.setFont("Helvetica", 14)
        c.drawString(72, 770, f"{line} - page {n} of {count}")
        c.showPage()
    c.save()

def noise(w, h, seed):
    rng = random.Random(seed)
    return ImageReader(Image.frombytes("RGB", (w, h), rng.randbytes(w * h * 3)))

pages("one-page.pdf", 1, "PocketPDF test file")
pages("multi-page.pdf", 25, "PocketPDF test file")
c = new("text.pdf")
for p in range(3):
    t = c.beginText(60, 780); t.setFont("Times-Roman", 11)
    for i in range(55):
        t.textLine(f"Line {i + 1}: The quick brown fox jumps over the lazy dog. 0123456789")
    c.drawText(t); c.showPage()
c.save()
c = new("images.pdf")
for p in range(2):
    c.drawImage(noise(160, 120, p), 80, 500, 320, 240); c.showPage()
c.save()
c = new("large.pdf")
for p in range(6):
    c.drawImage(noise(560, 560, 100 + p), 36, 150, 520, 520); c.showPage()
c.save()
whole = (OUT / "multi-page.pdf").read_bytes()
(OUT / "corrupted-truncated.pdf").write_bytes(whole[: len(whole) // 3])
(OUT / "corrupted-header.pdf").write_bytes(bytes(random.Random(7).randbytes(4096)).replace(b"%PDF-", b"XXXXX"))
png = io.BytesIO(); Image.new("RGB", (40, 40), "teal").save(png, "PNG")
(OUT / "renamed-image.pdf").write_bytes(png.getvalue())
subprocess.run(["qpdf", "--encrypt", PASSWORD, PASSWORD, "256", "--", str(OUT / "one-page.pdf"), str(OUT / "password-protected.pdf")], check=True)
