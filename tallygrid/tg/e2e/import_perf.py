# Imports a 5,000 x 20 CSV through the dialog and measures responsiveness while it saves.
import sys,time
from playwright.sync_api import sync_playwright, expect
URL=sys.argv[1] if len(sys.argv)>1 else 'http://localhost:8000'; n=str(int(time.time())); H={'origin':URL}
open('/tmp/big.csv','w').write('\n'.join(','.join(('non-OTC','PACB','PACIFIC BIOSCIENCES','2023','2023-01-09')[c%5] if c<10 else str(r*c%997) for c in range(20)) for r in range(5000)))
with sync_playwright() as p:
    a=p.chromium.launch().new_page(viewport={'width':1600,'height':800}); errors=[]; a.on('pageerror',lambda e:errors.append(str(e)))
    assert a.request.post(URL+'/api/register',data={'email':f'imp{n}@example.com','password':'long-password-1','name':'imp'},headers=H).ok
    doc=a.request.post(URL+'/api/documents',headers=H).json()['id']; a.goto(f'{URL}/#doc={doc}'); a.reload(); expect(a.locator('p[role=status]')).to_have_text('')
    a.get_by_role('button',name='File',exact=True).click(); a.get_by_role('menuitem',name='Import').click()
    a.locator('dialog input[type=file]').set_input_files('/tmp/big.csv')
    a.evaluate("()=>{window.long=[];new PerformanceObserver(l=>l.getEntries().forEach(e=>long.push(e.duration))).observe({entryTypes:['longtask']})}")
    t=time.time(); a.get_by_role('button',name='Import data').click()
    expect(a.locator('[data-cell="A1"]')).to_have_text('non-OTC',timeout=120000)
    for i in range(5):
        s=time.time(); a.locator('[data-cell="B3"]' if i%2 else '[data-cell="C4"]').click(timeout=120000); print(f'  click while saving: {(time.time()-s)*1000:.0f} ms')
    missing=a.evaluate("()=>{const h=new Set([...document.querySelectorAll('b.rh')].map(e=>e.firstChild.textContent));return [...document.querySelectorAll('[data-cell^=A]')].map(e=>e.dataset.cell.slice(1)).filter(r=>/^\\d+$/.test(r)&&!h.has(r)).length}")
    print('visible rows without a header in the page:',missing)
    a.screenshot(path='/tmp/during.png')
    expect(a.get_by_text('Saved',exact=True)).to_be_visible(timeout=240000)
    l=a.evaluate('long'); print(f'saved after {time.time()-t:.1f} s; blocked {sum(l)/1000:.1f} s in {len(l)} long tasks, worst {max(l or [0]):.0f} ms; errors {errors}')
    a.screenshot(path='/tmp/after.png')
