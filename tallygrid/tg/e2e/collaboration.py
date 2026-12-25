"""Two isolated browser sessions on one PC. Usage: python e2e/collaboration.py [URL]   (CHANNEL=chrome|msedge optional)
Registers two disposable accounts, so registration must be open."""
import os,re,sys,time
from playwright.sync_api import sync_playwright,expect
URL=sys.argv[1] if len(sys.argv)>1 else 'http://localhost:8000';H={'origin':URL};n=int(time.time());expect.set_options(timeout=8000);fails=[]
with sync_playwright() as p:
    br=p.chromium.launch(channel=os.getenv('CHANNEL') or None)
    def user(tag):
        pg=br.new_context(viewport={'width':1300,'height':700}).new_page();mail=f'{tag}{n}@example.test'
        assert pg.request.post(URL+'/api/register',data={'email':mail,'password':'long-password-1','name':tag},headers=H).ok
        return pg,mail
    (a,_),(b,bmail)=user('owner'),user('guest')
    doc=a.request.post(URL+'/api/documents',headers=H).json()['id']
    def share(role): assert a.request.put(f'{URL}/api/documents/{doc}/members',data={'email':bmail,'role':role},headers=H).ok
    share('viewer');a.goto(f'{URL}/#doc={doc}');b.goto(f'{URL}/#doc={doc}')
    cell=lambda pg,c:pg.locator(f'[data-cell="{c}"]')
    def put(pg,c,t): cell(pg,c).click();pg.keyboard.type(t);pg.keyboard.press('Enter')
    def check(label,fn):
        try: fn();print('PASS',label)
        except Exception as e: print('FAIL',label,str(e).split('\n')[0][:160]);fails.append(label)
    expect(cell(a,'A1')).to_be_visible();expect(cell(b,'A1')).to_be_visible()
    def viewer():
        put(a,'A1','from owner');expect(cell(b,'A1')).to_have_text('from owner')
        cell(b,'A2').click();b.keyboard.press('Enter');expect(b.get_by_label('Edit cell',exact=True)).to_have_count(0);b.keyboard.type('nope');expect(cell(a,'A2')).to_have_text('')
    def editor():
        share('editor');b.wait_for_timeout(500);put(b,'B1','from guest');expect(cell(a,'B1')).to_have_text('from guest')
    def concurrent():
        put(a,'C1','one');put(b,'C2','two');expect(cell(a,'C2')).to_have_text('two');expect(cell(b,'C1')).to_have_text('one')
    def remote_cursor():
        cell(b,'D4').click();expect(cell(a,'D4')).to_have_class(re.compile('remote'))
    def range_move():
        put(a,'E1','9');put(a,'F1','=E1*2');expect(cell(b,'F1')).to_have_text('18');cell(a,'E1').click()
        h=a.locator('.mover').bounding_box();t=cell(a,'E5').bounding_box();a.mouse.move(h['x']+5,h['y']+5);a.mouse.down();a.mouse.move(t['x']+20,t['y']+8,steps=6);a.mouse.up()
        expect(cell(b,'E5')).to_have_text('9');expect(cell(b,'E1')).to_have_text('');expect(cell(b,'F1')).to_have_text('18')
    def reconnect():
        b.reload();expect(cell(b,'B1')).to_have_text('from guest')
        put(a,'G1','while open');expect(cell(b,'G1')).to_have_text('while open')
    def filter_view():
        cell(a,'A1').click();cell(a,'A2').click(modifiers=['Shift']);a.get_by_role('button',name='Data',exact=True).click();a.get_by_role('menuitem',name=re.compile('^Create a filter')).click()
        a.once('dialog',lambda d:d.accept('Shared'));a.get_by_role('button',name='Data',exact=True).click();a.get_by_role('menuitem',name=re.compile('^Filter views')).hover();a.get_by_role('menuitem',name=re.compile('^Save current')).click()
        b.get_by_role('button',name='Data',exact=True).click();b.get_by_role('menuitem',name=re.compile('^Filter views')).hover();expect(b.get_by_role('menuitem',name=re.compile('^Shared'))).to_be_visible();b.keyboard.press('Escape')
    def revoke():
        share(None);put(a,'H1','secret');b.wait_for_timeout(1500)
        assert b.get_by_text('secret').count()==0,'removed user still receives edits'
        assert not b.request.get(f'{URL}/api/documents/{doc}').ok,'removed user can still open the spreadsheet'
    for label,fn in [('viewer sees edits and cannot edit',viewer),('role change to editor',editor),('concurrent edits',concurrent),('remote selection',remote_cursor),('range move reaches the other user',range_move),('refresh and continue',reconnect),('filter view is shared',filter_view),('revoked user loses access',revoke)]: check(label,fn)
    br.close()
sys.exit(1 if fails else 0)
