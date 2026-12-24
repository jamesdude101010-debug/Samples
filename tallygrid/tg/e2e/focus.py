# Keyboard focus must return to the grid after menu actions, so that undo works at once.
import sys,time
from playwright.sync_api import sync_playwright,expect
URL=sys.argv[1] if len(sys.argv)>1 else 'http://localhost:8000'; n=str(int(time.time())); H={'origin':URL}
expect.set_options(timeout=5000)
with sync_playwright() as p:
    br=p.chromium.launch(); a=br.new_page(viewport={'width':1360,'height':760}); errors=[]; a.on('pageerror',lambda e:errors.append(str(e)))
    assert a.request.post(URL+'/api/register',data={'email':f'f{n}@example.com','password':'long-password-1','name':'F'},headers=H).ok
    doc=a.request.post(URL+'/api/documents',headers=H).json()['id']; a.goto(f'{URL}/#doc={doc}')
    cell=lambda c:a.locator(f'[data-cell="{c}"]'); item=lambda s:a.get_by_role('menuitem',name=s,exact=True)
    def top(s): a.get_by_role('button',name=s,exact=True).click()
    cell('A1').click(); a.keyboard.type('one'); a.keyboard.press('Enter'); expect(cell('A1')).to_have_text('one')
    failed=[]
    def check(name,open_and_run):
        cell('A1').click(); open_and_run(); expect(cell('A1')).to_have_text(''); a.wait_for_timeout(300); a.keyboard.press('Control+z')
        try: expect(cell('A1')).to_have_text('one'); print('ok  ',name)
        except AssertionError:
            failed.append(name); print('FAIL',name,'focus on',a.evaluate("document.activeElement.tagName+' '+document.activeElement.className"))
            top('Edit'); a.get_by_role('menuitem',name='Undo').click(); expect(cell('A1')).to_have_text('one')
    def context(): cell('A1').click(button='right'); a.get_by_role('menuitem',name='Delete row').first.click()
    def menubar(): top('Insert'); item('Cells').hover(); item('Insert cells and shift down').click()
    check('context menu delete row',context); check('menu bar insert cells',menubar)
    cell('A1').click(button='right'); a.keyboard.press('Escape'); a.keyboard.press('ArrowDown'); a.keyboard.type('two'); a.keyboard.press('Enter')
    try: expect(cell('A2')).to_have_text('two'); print('ok   escape from context menu')
    except AssertionError: failed.append('escape'); print('FAIL escape from context menu')
    assert not errors,errors
    sys.exit(1 if failed else 0)
