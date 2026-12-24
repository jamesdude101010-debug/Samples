import sys
import time

from playwright.sync_api import expect, sync_playwright


URL = sys.argv[1] if len(sys.argv) > 1 else "http://localhost:8000"


with sync_playwright() as playwright:
    browser = playwright.chromium.launch(
        executable_path=r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe"
    )
    context = browser.new_context(viewport={"width": 1360, "height": 760})
    page = context.new_page()
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))

    stamp = str(int(time.time()))
    assert page.request.post(
        URL + "/api/register",
        data={"email": f"edge{stamp}@example.com", "password": "long-password-1", "name": "Edge QA"},
        headers={"origin": URL},
    ).ok
    document_id = page.request.post(URL + "/api/documents", headers={"origin": URL}).json()["id"]
    page.goto(f"{URL}/#doc={document_id}")
    cell = page.locator('[data-cell="A1"]')
    expect(cell).to_be_visible()
    cell.click()
    page.keyboard.type("1234.5")
    page.keyboard.press("Enter")
    page.get_by_role("button", name="Format", exact=True).click()
    expect(page.get_by_role("menuitem", name="Number").first).to_be_visible()
    assert not errors, errors
    page.screenshot(path="docs/qa-screenshots/edge-format-menu.png", full_page=True)
    browser.close()

print("Edge smoke passed")
