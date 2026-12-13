#!/usr/bin/env python3
"""Writes fixtures/javascript-triggers.pdf (deterministic, standard library only).
Every trigger's script only sets its own marker field. Its /Next chain holds a harmless named action,
which PDFium reports to the host, proving that the trigger reached the action that carries the script.
The .invalid URLs are reserved names; nothing in the tests opens them."""
import pathlib
KEYS = ["Names", "Open", "WC", "WS", "DS", "WP", "DP", "PageO", "PageC", "E", "X", "D", "U", "Fo", "Bl", "K", "V", "F", "C", "A"]
objs = []
def add(body=None): objs.append(body); return len(objs)
def put(n, body): objs[n - 1] = body
def js(key, extra_next=""):
    named = f"<< /S /Named /N /D_{key} >>"
    nxt = f"[ {named} {extra_next} ]" if extra_next else named
    return f'<< /S /JavaScript /JS (this.getField\\("m_{key}"\\).value="EXECUTED";) /Next {nxt} >>'

catalog, pages, page = add(), add(), add()
font = add("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
def widget(name, rect, kind="/FT /Tx /V (UNCHANGED)", extra=""):
    return add(f"<< /Type /Annot /Subtype /Widget {kind} /T ({name}) /Rect [{rect}] /F 4 /P {page} 0 R /DA (/Helv 10 Tf 0 g) {extra} >>")
markers = [widget(f"m_{k}", f"350 {770 - 25 * i} 550 {790 - 25 * i}") for i, k in enumerate(KEYS)]
probe = widget("probe", "50 700 250 730", "/FT /Tx /V ()", "/AA << " + " ".join(f"/{k} {js(k)}" for k in ["E", "X", "D", "U", "Fo", "Bl", "K", "V", "F"]) + " >>")
calc = widget("calc", "50 640 250 670", "/FT /Tx /V ()", f"/AA << /C {js('C')} >>")
outbound = "<< /S /URI /URI (https://example.invalid/uri) >> << /S /SubmitForm /F << /FS /URL /F (https://example.invalid/submit) >> /Flags 4 >>"
button = widget("button", "50 580 150 610", "/FT /Btn /Ff 65536", f"/A {js('A', outbound)}")
fields = markers + [probe, calc, button]
refs = lambda ids: " ".join(f"{i} 0 R" for i in ids)
put(catalog, f"<< /Type /Catalog /Pages {pages} 0 R /Names << /JavaScript << /Names [(doc) {js('Names')}] >> >> /OpenAction {js('Open')} "
             f"/AA << " + " ".join(f"/{k} {js(k)}" for k in ["WC", "WS", "DS", "WP", "DP"]) + f" >> "
             f"/AcroForm << /Fields [{refs(fields)}] /CO [{calc} 0 R] /DR << /Font << /Helv {font} 0 R >> >> /DA (/Helv 10 Tf 0 g) /NeedAppearances true >> >>")
put(pages, f"<< /Type /Pages /Kids [{page} 0 R] /Count 1 >>")
put(page, f"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 600 800] /Resources << /Font << /Helv {font} 0 R >> >> /Annots [{refs(fields)}] /AA << /O {js('PageO')} /C {js('PageC')} >> >>")
out = bytearray(b"%PDF-1.7\n"); offsets = []
for n, body in enumerate(objs, 1):
    offsets.append(len(out)); out += f"{n} 0 obj\n{body}\nendobj\n".encode("ascii")
xref = len(out)
out += f"xref\n0 {len(objs) + 1}\n0000000000 65535 f \n".encode() + b"".join(f"{o:010d} 00000 n \n".encode() for o in offsets)
out += f"trailer\n<< /Size {len(objs) + 1} /Root {catalog} 0 R >>\nstartxref\n{xref}\n%%EOF\n".encode()
pathlib.Path(__file__).parent.joinpath("fixtures", "javascript-triggers.pdf").write_bytes(bytes(out))
