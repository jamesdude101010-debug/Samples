# Server must be up with ADMIN_EMAIL=admin@example.com ADMIN_PASSWORD=admin-password-1.
import sys,time
from playwright.sync_api import sync_playwright, expect
URL=sys.argv[1] if len(sys.argv)>1 else 'http://localhost:8000'; n=str(int(time.time())); H={'origin':URL}
with sync_playwright() as p:
    br=p.chromium.launch(); page=lambda: br.new_context(viewport={'width':1100,'height':600}).new_page()
    admin=page(); assert admin.request.post(URL+'/api/login',data={'email':'admin@example.com','password':'admin-password-1'},headers=H).ok
    admin.goto(URL+'/#admin'); admin.get_by_role('button',name='Users').click()
    admin.get_by_label('New user name').fill('cat'); admin.get_by_label('New user email').fill(f'cat{n}@example.com')
    admin.get_by_role('button',name='Create user').click()
    status=admin.locator('p[role=status]'); expect(status).to_contain_text('#reset=')
    u=page(); u.goto(URL+'/#reset='+status.inner_text().split('#reset=')[1].strip())
    u.get_by_label('New password').fill('long-password-1'); u.get_by_role('button',name='Save password').click()
    u.wait_for_timeout(1000)
    assert u.request.post(URL+'/api/login',data={'email':f'cat{n}@example.com','password':'long-password-1'},headers=H).ok
    print('create user: link sets password, sign-in works')
    doc=u.request.post(URL+'/api/documents',headers=H).json()['id']; u.goto(f'{URL}/#doc={doc}'); u.reload()
    expect(u.locator('p[role=status]')).to_have_text('')
    cell=lambda c:u.locator(f'[data-cell="{c}"]')
    cell('A1').click(); u.keyboard.type('keep'); u.keyboard.press('Enter'); cell('A1').click()
    u.get_by_role('button',name='Insert',exact=True).click(); u.get_by_role('menuitem',name='Rows').click(); u.get_by_role('menuitem',name='Insert row above').click()
    expect(cell('A2')).to_have_text('keep')
    u.get_by_role('button',name='Undo',exact=True).click(); expect(cell('A1')).to_have_text('keep')
    u.get_by_role('button',name='Redo',exact=True).click(); expect(cell('A2')).to_have_text('keep')
    print('row insert: undo and redo from the toolbar')
