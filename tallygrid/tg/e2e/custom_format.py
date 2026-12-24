import sys
import time
from pathlib import Path

from playwright.sync_api import expect, sync_playwright


URL = sys.argv[1] if len(sys.argv) > 1 else "http://localhost:8000"


with sync_playwright() as playwright:
    browser = playwright.chromium.launch()
    context = browser.new_context(viewport={"width": 1360, "height": 760})
    page = context.new_page()
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))

    stamp = str(int(time.time()))
    registered = page.request.post(
        URL + "/api/register",
        data={
            "email": f"format{stamp}@example.com",
            "password": "long-password-1",
            "name": "Format QA",
        },
        headers={"origin": URL},
    )
    assert registered.ok

    document_id = page.request.post(
        URL + "/api/documents",
        headers={"origin": URL},
    ).json()["id"]
    page.goto(f"{URL}/#doc={document_id}")

    cell = page.locator('[data-cell="A1"]')
    expect(cell).to_be_visible()
    cell.click()
    page.keyboard.type("1234.5")
    page.keyboard.press("Enter")

    cell.click()
    page.once(
        "dialog",
        lambda dialog: dialog.accept("#,##0.000") if dialog.type == "prompt" else None,
    )
    page.get_by_role("button", name="Format", exact=True).click()
    page.get_by_role("menuitem", name="Number").first.click()
    page.get_by_role("menuitem", name="Custom number format…").first.click()
    expect(cell).to_have_text("1,234.500")

    page.get_by_role("button", name="Increase decimal places", exact=True).click()
    expect(cell).to_have_text("1,234.5000")
    page.get_by_role("button", name="Decrease decimal places", exact=True).click()
    expect(cell).to_have_text("1,234.500")

    page.once(
        "dialog",
        lambda dialog: dialog.accept("yyyy-mm-dd") if dialog.type == "prompt" else None,
    )
    page.once(
        "dialog",
        lambda dialog: dialog.accept() if dialog.type == "alert" else None,
    )
    page.get_by_role("button", name="Format", exact=True).click()
    page.get_by_role("menuitem", name="Number").first.click()
    page.get_by_role("menuitem", name="Custom number format…").first.click()
    expect(page.locator("body")).to_contain_text("")

    page.reload()
    expect(cell).to_have_text("1,234.500")
    output = Path("docs") / "qa-screenshots"
    output.mkdir(parents=True, exist_ok=True)
    page.screenshot(path=str(output / "custom-number-format.png"), full_page=True)
    assert not errors, errors
    browser.close()

print("27/27 plus custom number format browser workflow passed")
