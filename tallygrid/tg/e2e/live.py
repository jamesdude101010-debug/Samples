# Run with the server up (optionally pass its URL):  python3 e2e/live.py
import time
from playwright.sync_api import sync_playwright, expect
import sys
URL=sys.argv[1] if len(sys.argv)>1 else 'http://localhost:8000'; n=str(int(time.time()))
with sync_playwright() as p:
    br=p.chromium.launch(); errors=[]
    def user(name):
        pg=br.new_context(viewport={'width':1100,'height':560}).new_page(); pg.on('pageerror',lambda e:errors.append(str(e)))
        r=pg.request.post(URL+'/api/register',data={'email':f'{name}{n}@example.com','password':'long-password-1','name':name},headers={'origin':URL}); assert r.ok,r.text()
        return pg
    a=user('ann'); b=user('bob')
    doc=a.request.post(URL+'/api/documents',headers={'origin':URL}).json()['id']
    def share(role): assert a.request.put(f'{URL}/api/documents/{doc}/members',data={'email':f'bob{n}@example.com','role':role},headers={'origin':URL}).ok
    share('editor')
    blocked={'on':False}
    def route(ws):
        server=ws.connect_to_server(); ws.on_message(lambda m: None if blocked['on'] else server.send(m))
    a.route_web_socket('**/live',route)
    for pg in (a,b): pg.goto(f'{URL}/#doc={doc}'); expect(pg.locator('p[role=status]')).to_have_text('')
    def cell(pg,c): return pg.locator(f'[data-cell="{c}"]')
    def put(pg,c,text): cell(pg,c).click(); pg.keyboard.type(text); pg.keyboard.press('Enter')
    t=time.time(); put(a,'A1','5'); expect(cell(b,'A1')).to_have_text('5'); ms=(time.time()-t)*1000
    put(b,'B1','=A1*2'); expect(cell(a,'B1')).to_have_text('10')
    cell(a,'C1').dblclick(); a.keyboard.type('mine')
    put(b,'C1','theirs'); expect(cell(b,'C1')).to_have_text('theirs'); time.sleep(.5)
    a.keyboard.press('Enter'); expect(b.locator('p[role=status]')).to_contain_text('theirs'); expect(cell(b,'C1')).to_have_text('mine')
    cell(a,'A1').click(); cell(a,'B1').click(modifiers=['Shift']); a.keyboard.press('Control+c')
    cell(a,'A3').click(); a.keyboard.press('Control+v'); expect(cell(b,'B3')).to_have_text('10')
    a.keyboard.press('Control+i'); expect(cell(b,'A3')).to_have_css('font-style','italic')
    cell(a,'A1').click(); a.get_by_role('button',name='Insert',exact=True).click(); a.get_by_role('menuitem',name='Rows').click(); a.get_by_role('menuitem',name='Insert row above').click()
    expect(cell(b,'B2')).to_have_text('10'); cell(b,'B2').click(); expect(b.get_by_label('Formula bar')).to_have_value('=A2*2')
    a.get_by_role('button',name='Add sheet').click(); b.get_by_role('button',name='Sheet2',exact=True).click(); expect(cell(b,'B2')).to_have_text('')
    b.get_by_role('button',name='Sheet1',exact=True).click(); a.screenshot(path='docs/screens/editor.png')
    a.reload(); expect(cell(a,'B2')).to_have_text('10')
    expect(b.get_by_title('ann is here')).to_be_visible()
    cell(a,'D1').click(); expect(cell(b,'D1')).to_have_attribute('title','ann')
    put(a,'D1','keep'); expect(cell(b,'D1')).to_have_text('keep')
    a.get_by_role('button',name='Undo',exact=True).click(); expect(cell(b,'D1')).to_have_text('')
    a.get_by_role('button',name='Redo',exact=True).click(); expect(cell(b,'D1')).to_have_text('keep')
    blocked['on']=True; put(a,'E1','offline'); time.sleep(.5); expect(cell(b,'E1')).to_have_text('')
    blocked['on']=False; a.reload(); expect(cell(b,'E1')).to_have_text('offline')
    share('viewer'); expect(b.get_by_label('Formula bar')).to_have_attribute('readonly','')   # pushed live; server enforcement is covered in server tests
    put(b,'F1','x'); expect(b.get_by_label('Edit cell')).to_have_count(0); b.wait_for_timeout(500); expect(cell(a,'F1')).to_have_text('')
    share(None); expect(b.locator('p[role=status]')).to_have_text('Your access was removed.'); expect(cell(b,'A1')).to_have_count(0)
    assert not errors,errors
    print(f'live test passed; type-to-remote {ms:.0f} ms, rendered cells {a.locator("[data-cell]").count()}, doc {doc}')
    br.close()
