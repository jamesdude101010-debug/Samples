import sys,time
from playwright.sync_api import sync_playwright, expect
URL=sys.argv[1] if len(sys.argv)>1 else 'http://localhost:8000'; n=str(int(time.time())); H={'origin':URL}
with sync_playwright() as p:
    a=p.chromium.launch().new_page(viewport={'width':1200,'height':700}); errors=[]; a.on('pageerror',lambda e:errors.append(str(e)))
    assert a.request.post(URL+'/api/register',data={'email':f'mv{n}@example.com','password':'long-password-1','name':'mv'},headers=H).ok
    doc=a.request.post(URL+'/api/documents',headers=H).json()['id']; a.goto(f'{URL}/#doc={doc}'); a.reload(); expect(a.locator('p[role=status]')).to_have_text('')
    cell=lambda c:a.locator(f'[data-cell="{c}"]')
    for c,t in (('A1','one'),('A2','two'),('B1','=A1')): cell(c).click(); a.keyboard.type(t); a.keyboard.press('Enter')
    def head(sel,text,item): a.locator(sel).filter(has_text=text).first.click(button='right'); a.get_by_role('menuitem',name=item).click()
    head('b.rh','1','Move row down'); expect(cell('A2')).to_have_text('one'); expect(cell('A1')).to_have_text('two'); expect(cell('B2')).to_have_text('one')
    a.get_by_role('button',name='Undo',exact=True).click(); expect(cell('A1')).to_have_text('one')
    head('b.ch','A','Move column right'); expect(cell('B1')).to_have_text('one'); expect(cell('A1')).to_have_text('one')
    cell('A1').click(); expect(a.get_by_label('Formula bar')).to_have_value('=B1')
    a.reload(); expect(cell('B2')).to_have_text('two')
    def menu(top,*items):
        a.get_by_role('button',name=top,exact=True).click()
        for i in items: a.get_by_role('menuitem',name=i,exact=True).click()
    cell('B2').click(); menu('Insert','Cells','Insert cells and shift down'); expect(cell('B3')).to_have_text('two')
    a.get_by_role('button',name='Undo',exact=True).click(); expect(cell('B2')).to_have_text('two')
    cell('A2').click(); menu('Edit','Delete','Cells and shift left'); expect(cell('A2')).to_have_text('two')
    print('insert/delete cells with shift and undo: ok')
    print('move row and column, undo, reload: ok; page errors',errors)
