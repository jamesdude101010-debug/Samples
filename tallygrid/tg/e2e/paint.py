# Paint format: copies formatting onto the next selection, keeps values and notes, undoes in one step.
import sys,time
from playwright.sync_api import sync_playwright,expect
URL=sys.argv[1] if len(sys.argv)>1 else 'http://localhost:8000'; n=str(int(time.time())); H={'origin':URL}
expect.set_options(timeout=5000)
with sync_playwright() as p:
    br=p.chromium.launch(); a=br.new_page(viewport={'width':1360,'height':760}); errors=[]; a.on('pageerror',lambda e:errors.append(str(e)))
    assert a.request.post(URL+'/api/register',data={'email':f'p{n}@example.com','password':'long-password-1','name':'P'},headers=H).ok
    doc=a.request.post(URL+'/api/documents',headers=H).json()['id']; a.goto(f'{URL}/#doc={doc}')
    cell=lambda c:a.locator(f'[data-cell="{c}"]'); paint=a.get_by_role('button',name='Paint format')
    weight=lambda c:cell(c).evaluate("e=>getComputedStyle(e).fontWeight")
    for c,t in (('A1','bold'),('B2','plain')): cell(c).click(); a.keyboard.type(t); a.keyboard.press('Enter')
    cell('A1').click(); a.keyboard.press('Control+b'); a.wait_for_timeout(300); bold=weight('A1')
    paint.click(); expect(paint).to_have_attribute('aria-pressed','true'); cell('B2').click()
    a.wait_for_timeout(300); assert weight('B2')==bold,(weight('B2'),bold); expect(cell('B2')).to_have_text('plain'); expect(paint).to_have_attribute('aria-pressed','false')
    a.keyboard.press('Control+z'); a.wait_for_timeout(500); assert weight('B2')!=bold; expect(cell('B2')).to_have_text('plain')
    cell('A1').click(); paint.click(); a.keyboard.press('Escape'); expect(paint).to_have_attribute('aria-pressed','false')
    cell('C3').click(); a.wait_for_timeout(300); assert weight('C3')!=bold
    a.reload(); expect(cell('A1')).to_have_text('bold'); assert weight('A1')==bold and weight('B2')!=bold
    assert not errors,errors
    print('PASS paint format')
