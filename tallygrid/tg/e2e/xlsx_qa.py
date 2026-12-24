import sys
import time
import zipfile
from io import BytesIO

from playwright.sync_api import expect, sync_playwright


URL = sys.argv[1] if len(sys.argv) > 1 else "http://localhost:8000"


def valid_xlsx():
    buf = BytesIO()
    with zipfile.ZipFile(buf, "w", zipfile.ZIP_DEFLATED) as book:
        book.writestr("[Content_Types].xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
<Default Extension="xml" ContentType="application/xml"/>
<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>
<Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
<Override PartName="/xl/worksheets/sheet2.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>
<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>
</Types>""")
        book.writestr("_rels/.rels", """<?xml version="1.0" encoding="UTF-8"?>
<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>
</Relationships>""")
        book.writestr("xl/workbook.xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
<sheets><sheet name="Numbers" sheetId="1" r:id="rId1"/><sheet name="Second" sheetId="2" r:id="rId2"/></sheets>
</workbook>""")
        book.writestr("xl/_rels/workbook.xml.rels", """<?xml version="1.0" encoding="UTF-8"?>
<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>
<Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet2.xml"/>
<Relationship Id="rId3" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>
</Relationships>""")
        book.writestr("xl/styles.xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
<numFmts count="1"><numFmt numFmtId="164" formatCode="#,##0.000"/></numFmts>
<fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts>
<fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills>
<borders count="1"><border/></borders>
<cellXfs count="2"><xf/><xf numFmtId="164" applyNumberFormat="1"/></cellXfs>
</styleSheet>""")
        book.writestr("xl/worksheets/sheet1.xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
<sheetData>
<row r="1"><c r="A1" t="inlineStr"><is><t>Name</t></is></c><c r="B1" s="1" t="n"><v>1234.5</v></c><c r="C1" t="str"><f>SUM(B1:B2)</f><v>1234.5</v></c></row>
<row r="2"><c r="A2" t="inlineStr"><is><t>Second</t></is></c><c r="B2" s="1" t="n"><v>0</v></c></row>
</sheetData>
<mergeCells count="1"><mergeCell ref="A3:B3"/></mergeCells>
</worksheet>""")
        book.writestr("xl/worksheets/sheet2.xml", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?>
<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">
<sheetData><row r="1"><c r="D1" t="inlineStr"><is><t>Other sheet</t></is></c></row></sheetData>
</worksheet>""")
    data = buf.getvalue()
    open("docs/qa-screenshots/valid-test-workbook.xlsx", "wb").write(data)
    return data


with sync_playwright() as playwright:
    browser = playwright.chromium.launch()
    context = browser.new_context(viewport={"width": 1360, "height": 760})
    page = context.new_page()
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))

    stamp = str(int(time.time()))
    assert page.request.post(
        URL + "/api/register",
        data={"email": f"xlsx{stamp}@example.com", "password": "long-password-1", "name": "XLSX QA"},
        headers={"origin": URL},
    ).ok
    document_id = page.request.post(URL + "/api/documents", headers={"origin": URL}).json()["id"]
    page.goto(f"{URL}/#doc={document_id}")
    expect(page.locator('[data-cell="A1"]')).to_be_visible()
    page.locator('[data-cell="A1"]').click()
    page.keyboard.type("KEEP")
    page.keyboard.press("Enter")

    def open_import(name, mime, data):
        page.get_by_role("button", name="File", exact=True).click()
        page.get_by_role("menuitem", name="Import").click()
        dialog = page.get_by_role("dialog")
        dialog.get_by_label("File").set_input_files({"name": name, "mimeType": mime, "buffer": data})
        dialog.get_by_role("button", name="Import data").click()
        return dialog

    invalid = open_import("invalid.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", b"not an xlsx")
    expect(invalid.get_by_role("alert")).to_contain_text("not a readable XLSX workbook", timeout=15000)
    expect(page.locator('[data-cell="A1"]')).to_have_text("KEEP")
    invalid.get_by_role("button", name="Cancel").click()

    corrupt = open_import("corrupt.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", b"PK\x03\x04broken")
    expect(corrupt.get_by_role("alert")).to_contain_text("not a readable XLSX workbook", timeout=15000)
    expect(page.locator('[data-cell="A1"]')).to_have_text("KEEP")
    corrupt.get_by_role("button", name="Cancel").click()

    oversized = open_import("oversized.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", b"x" * (15 * 1024 * 1024 + 1))
    expect(oversized.get_by_role("alert")).to_contain_text("15 MB")
    expect(page.locator('[data-cell="A1"]')).to_have_text("KEEP")
    oversized.get_by_role("button", name="Cancel").click()

    valid = open_import("complete.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", valid_xlsx())
    expect(valid).to_be_hidden(timeout=30000)
    expect(page.get_by_role("button", name="Numbers", exact=True)).to_be_visible()
    page.get_by_role("button", name="Numbers", exact=True).click()
    expect(page.locator('[data-cell="A1"]')).to_have_text("Name")
    expect(page.locator('[data-cell="B1"]')).to_have_text("1,234.500")
    page.locator('[data-cell="C1"]').click()
    expect(page.get_by_label("Formula bar")).to_have_value("=SUM(B1:B2)", timeout=15000)
    page.get_by_role("button", name="Second", exact=True).click()
    expect(page.locator('[data-cell="D1"]')).to_have_text("Other sheet")

    repeated = open_import("complete-repeat.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", valid_xlsx())
    expect(repeated).to_be_hidden(timeout=30000)
    expect(page.get_by_role("button", name="Numbers", exact=True)).to_be_visible()

    assert not errors, errors
    page.screenshot(path="docs/qa-screenshots/xlsx-import-valid.png", full_page=True)
    browser.close()

print("XLSX QA passed: invalid, corrupt, oversized and valid multi-sheet imports")
