"""Developer tool: creates the extra S2 fixtures. Needs reportlab, pypdf, pillow and poppler (pdftoppm)."""
import io, pathlib, subprocess, tempfile
from reportlab.pdfgen import canvas
from reportlab.lib.pagesizes import A4
from reportlab.lib.utils import ImageReader
from pypdf import PdfReader, PdfWriter

out = pathlib.Path(__file__).resolve().parent / "fixtures"

# 500 text pages, each with a unique marker.
c = canvas.Canvas(str(out / "text-500.pdf"), pagesize=A4, invariant=1)
for n in range(1, 501):
    c.setFont("Helvetica", 11)
    c.drawString(60, 800, f"PageMarker-{n:04d}")
    for line in range(55):
        c.drawString(60, 780 - line * 13, f"Line {line + 1:02d} of page {n}: the quick brown fox jumps over the lazy dog 0123456789.")
    c.showPage()
c.save()

# Geometry: pages 1-4 are 200x400 with /Rotate 0, 90, 180, 270 and a red square at the unrotated top-left.
# Page 5 is a wide 600x200 page. Page 6 is 14400x14400 points (the PDF maximum).
def page(w, h, mark=True):
    b = io.BytesIO(); c = canvas.Canvas(b, pagesize=(w, h), invariant=1)
    if mark:
        c.setFillColorRGB(1, 0, 0); c.rect(0, h - 40, 40, 40, fill=1, stroke=0)
    c.setFillColorRGB(0, 0, 0); c.setFont("Helvetica", 12); c.drawString(60, h / 2, "Geometry"); c.showPage(); c.save()
    return PdfReader(io.BytesIO(b.getvalue())).pages[0]
w = PdfWriter()
for angle in (0, 90, 180, 270):
    p = w.add_page(page(200, 400)); p.rotate(angle)
w.add_page(page(600, 200)); w.add_page(page(14400, 14400))
w.write(out / "geometry.pdf")

# Outline with two levels, plus metadata with non-ASCII characters.
b = io.BytesIO(); c = canvas.Canvas(b, pagesize=A4, invariant=1)
for n in range(1, 7):
    c.drawString(60, 800, f"Section page {n}"); c.showPage()
c.save()
w = PdfWriter(); w.append(PdfReader(io.BytesIO(b.getvalue())), import_outline=False)
one = w.add_outline_item("Chapter 1", 0); w.add_outline_item("Section 1.1 – café", 1, parent=one); w.add_outline_item("Section 1.2", 2, parent=one)
w.add_outline_item("Chapter 2 日本", 4)
w.add_metadata({"/Title": "Outline test – Ünïcode 日本", "/Author": "PocketPDF fixtures"})
w.write(out / "outline.pdf")

# Scanned: a text page rasterised to one full-page grey image. It has no text objects.
with tempfile.TemporaryDirectory() as t:
    src = out.parent.parent.parent / "tests" / "fixtures" / "pdf" / "text.pdf"
    subprocess.run(["pdftoppm", "-r", "100", "-f", "1", "-l", "1", "-gray", "-png", str(src), f"{t}/p"], check=True)
    png = next(pathlib.Path(t).glob("p*.png"))
    c = canvas.Canvas(str(out / "scanned.pdf"), pagesize=A4, invariant=1)
    c.drawImage(ImageReader(str(png)), 0, 0, *A4); c.showPage(); c.save()

# JavaScript: a document-level script and an open action that would raise alerts if a script engine ran them.
b = io.BytesIO(); c = canvas.Canvas(b, pagesize=A4, invariant=1); c.drawString(60, 800, "JavaScript test page"); c.showPage(); c.save()
w = PdfWriter(); w.append(PdfReader(io.BytesIO(b.getvalue())))
w.add_js('app.alert("document-level script ran");')
from pypdf.generic import DictionaryObject, NameObject, TextStringObject
def action(text):
    return DictionaryObject({NameObject("/S"): NameObject("/JavaScript"), NameObject("/JS"): TextStringObject(f'app.alert("{text}");')})
w._root_object[NameObject("/OpenAction")] = action("open action ran")
w.pages[0][NameObject("/AA")] = DictionaryObject({NameObject("/O"): action("page open action ran")})
w.write(out / "javascript.pdf")
for f in sorted(out.glob("*.pdf")): print(f.name, f.stat().st_size, len(PdfReader(f).pages), "pages")
