# Typing while someone else inserts cells must save to the cell that was opened.
import sys,time
from playwright.sync_api import sync_playwright,expect
URL=sys.argv[1] if len(sys.argv)>1 else 'http://localhost:8000'; n=str(int(time.time())); H={'origin':URL}
with sync_playwright() as p:
    br=p.chromium.launch(); ctx=br.new_context(viewport={'width':1200,'height':700}); errors=[]
    a=ctx.new_page(); a.on('pageerror',lambda e:errors.append(str(e)))
    assert a.request.post(URL+'/api/register',data={'email':f't{n}@example.com','password':'long-password-1','name':'T'},headers=H).ok
    doc=a.request.post(URL+'/api/documents',headers=H).json()['id']; a.goto(f'{URL}/#doc={doc}')
    b=ctx.new_page(); b.on('pageerror',lambda e:errors.append(str(e))); b.goto(f'{URL}/#doc={doc}')
    cell=lambda pg,x:pg.locator(f'[data-cell="{x}"]')
    cell(a,'A2').dblclick(); a.get_by_label('Edit cell').fill('typed')
    cell(b,'A1').click(); b.get_by_role('button',name='Insert',exact=True).click(); b.get_by_role('menuitem',name='Cells').hover(); b.get_by_role('menuitem',name='Insert cells and shift down').click()
    time.sleep(1); a.get_by_label('Edit cell').press('Enter')
    expect(cell(b,'A3')).to_have_text('typed'); expect(cell(b,'A2')).to_have_text('')
    assert not errors,errors
    print('PASS typing during concurrent cell insert')
