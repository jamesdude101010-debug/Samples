# Server must be up with ADMIN_EMAIL=admin@example.com ADMIN_PASSWORD=admin-password-1.
import sys,time
from playwright.sync_api import sync_playwright, expect
URL=sys.argv[1] if len(sys.argv)>1 else 'http://localhost:8000'; n=str(int(time.time())); H={'origin':URL}; PW='long-password-1'
with sync_playwright() as p:
    br=p.chromium.launch()
    def page(): return br.new_context().new_page()
    def post(pg,path,data=None):
        r=pg.request.post(URL+path,data=data,headers=H); assert r.ok,r.text(); return r.json()
    admin=page(); post(admin,'/api/login',{'email':'admin@example.com','password':'admin-password-1'})
    a=page(); mail=f'ann{n}@example.com'; post(a,'/api/register',{'email':mail,'password':PW,'name':'ann'})
    doc=post(a,'/api/documents')['id']
    blocked={'on':False}
    def route(ws):
        server=ws.connect_to_server(); ws.on_message(lambda m: None if blocked['on'] else server.send(m))
    a.route_web_socket('**/live',route)
    def openit(): a.goto(f'{URL}/#doc={doc}'); a.reload()
    cell=lambda c:a.locator(f'[data-cell="{c}"]')
    def put(c,t): cell(c).click(); a.keyboard.type(t); a.keyboard.press('Enter')
    openit(); expect(a.locator('p[role=status]')).to_have_text('')
    put('A1','saved'); a.wait_for_timeout(700)
    name=post(admin,'/api/admin/backups')['name']
    blocked['on']=True; put('A1','stale'); a.wait_for_timeout(700)
    post(admin,'/api/admin/restore',{'name':name,'confirm':'RESTORE'})
    blocked['on']=False
    post(a,'/api/login',{'email':mail,'password':PW}); openit()
    expect(a.locator('p[role=status]')).to_contain_text('restored from a backup')
    expect(cell('A1')).to_have_text('saved')
    put('B1','fresh'); a.reload(); expect(cell('B1')).to_have_text('fresh')
    print('restore: queued edit rejected, later edit saved')
    post(admin,'/api/login',{'email':'admin@example.com','password':'admin-password-1'})
    admin.goto(URL+'/#admin'); box=admin.get_by_label('Allow anyone on the network')
    expect(box).to_be_checked(); box.click(); expect(box).not_to_be_checked()
    guest=page(); guest.goto(URL); expect(guest.get_by_role('button',name='Sign in')).to_be_visible(); guest.wait_for_timeout(500)
    expect(guest.get_by_role('button',name='Create an account')).to_have_count(0)
    r=guest.request.post(URL+'/api/register',data={'email':f'x{n}@example.com','password':PW,'name':'x'},headers=H); assert r.status==403,r.text()
    box.click(); expect(box).to_be_checked()
    guest.reload(); expect(guest.get_by_role('button',name='Create an account')).to_be_visible()
    print('registration: closed and reopened')
