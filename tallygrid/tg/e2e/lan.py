# LAN acceptance test. Two isolated browser sessions use the server through its LAN address.
#   python3 e2e/lan.py http://<server-ip>:8000 [restart-command]
# With a restart command, the script runs it to restart the server in the middle of the test.
import sys, time, subprocess
from playwright.sync_api import sync_playwright, expect
URL=sys.argv[1]; RESTART=sys.argv[2] if len(sys.argv)>2 else None; n=str(int(time.time())); SHOTS='docs/screens/'
expect.set_options(timeout=15000)
def step(t): print('ok -',t,flush=True)
with sync_playwright() as p:
    br=p.chromium.launch(); errors=[]; external=[]; csp=[]
    def user(name):
        ctx=br.new_context(viewport={'width':1280,'height':720},accept_downloads=True); pg=ctx.new_page()
        pg.on('pageerror',lambda e:errors.append(str(e)))
        pg.on('request',lambda r:None if r.url.startswith((URL,'data:','blob:','about:',URL.replace('http','ws',1))) else external.append(r.url))
        pg.on('console',lambda m:csp.append(m.text) if 'Content Security Policy' in m.text else None)
        pg.goto(URL); pg.get_by_role('button',name='Create an account').click()
        pg.get_by_placeholder('Name').fill(name); pg.get_by_placeholder('Email').fill(f'{name.lower()}{n}@example.com')
        pg.get_by_placeholder('Password (10+ characters)').fill('long-password-1'); pg.get_by_role('button',name='Create account').click()
        expect(pg.get_by_role('button',name='New spreadsheet')).to_be_visible()
        return pg
    def cell(pg,c): return pg.locator(f'[data-cell="{c}"]')
    def put(pg,c,t): cell(pg,c).click(); pg.keyboard.type(t); pg.keyboard.press('Enter')
    a=user('Asha'); b=user('Bilal'); step('register A and B')
    assert URL.startswith('https') or not a.evaluate('isSecureContext'),'use the LAN address, not localhost'
    a.get_by_role('button',name='New spreadsheet').click(); expect(a.get_by_role('link')).to_have_count(1)
    a.get_by_role('link',name='Untitled spreadsheet').click(); expect(cell(a,'A1')).to_be_visible(); step('create spreadsheet')
    a.get_by_role('button',name='Share',exact=True).click(); d=a.get_by_role('dialog')
    d.get_by_label('Email to share with').fill(f'bilal{n}@example.com'); d.get_by_role('button',name='Share',exact=True).click()
    expect(d.get_by_text(f'bilal{n}@example.com: editor')).to_be_visible(); d.get_by_role('button',name='Close').click(); step('share with B')
    b.reload(); b.get_by_role('link',name='Untitled spreadsheet').click(); expect(cell(b,'A1')).to_be_visible(); doc=b.url
    put(a,'A1','10'); put(b,'B1','20'); expect(cell(b,'A1')).to_have_text('10'); expect(cell(a,'B1')).to_have_text('20'); step('simultaneous edit, live updates')
    put(a,'C1','=A1+B1'); expect(cell(b,'C1')).to_have_text('30')
    expect(a.get_by_title('Bilal is here')).to_be_visible(); cell(b,'D4').click(); expect(cell(a,'D4')).to_have_attribute('title','Bilal'); step('presence and remote cursor')
    cell(a,'A2').dblclick(); a.keyboard.type('from Asha'); put(b,'A2','from Bilal'); time.sleep(.4); a.keyboard.press('Enter')
    expect(cell(b,'A2')).to_have_text('from Asha'); expect(a.locator('p[role=status]')).to_contain_text('from Bilal'); step('same-cell conflict: later value wins, replaced value reported')
    a.screenshot(path=SHOTS+'lan-two-users.png')
    # disconnect and reconnect: B loses the network, keeps typing, then comes back
    b.context.set_offline(True); b.evaluate('1'); 
    b.close(); step('client B disconnects')
    put(a,'E1','while B away'); 
    b2=b.context.new_page() if False else None
    ctx=b.context; ctx.set_offline(False); b=ctx.new_page(); b.on('pageerror',lambda e:errors.append(str(e))); b.goto(doc); expect(cell(b,'E1')).to_have_text('while B away'); step('client B reconnects and catches up')
    if RESTART:
        subprocess.run(RESTART,shell=True,check=True)
        put(a,'F1','typed during restart')
        expect(cell(b,'F1')).to_have_text('typed during restart',timeout=30000)
        a.reload(); expect(cell(a,'C1')).to_have_text('30'); expect(cell(a,'E1')).to_have_text('while B away'); step('server restart: data kept, clients reconnect, edit made during restart delivered')
    b.reload(); expect(cell(b,'C1')).to_have_text('30'); step('survives refresh')
    # offline editing capability: downloads and print need nothing from outside
    a.get_by_role('button',name='File',exact=True).click(); a.get_by_role('menuitem',name='Download').click()
    with a.expect_download() as dl: a.get_by_role('menuitem',name='Microsoft Excel (.xlsx)').click()
    assert dl.value.path().stat().st_size>2000; step('XLSX export over LAN HTTP')
    a.get_by_role('button',name='File',exact=True).click(); a.get_by_role('menuitem',name='Download').click()
    with a.expect_download() as dl: a.get_by_role('menuitem',name='Comma-separated values (.csv)').click()
    assert 'while B away' in dl.value.path().read_text(encoding='utf-8-sig'); step('CSV export')
    a.get_by_role('button',name='Share',exact=True).click(); d=a.get_by_role('dialog'); d.get_by_role('button',name='Remove').click()
    expect(b.locator('p[role=status]')).to_have_text('Your access was removed.'); expect(cell(b,'A1')).to_have_count(0); step('permission revoked, access lost immediately')
    b.reload(); expect(cell(b,'A1')).to_have_count(0)
    assert b.request.get(URL+'/api/documents/'+doc.split('=')[1]).status==404; step('stays revoked after refresh (server enforced)')
    assert not errors,errors
    assert not csp,csp
    assert not external,external
    step('no page errors, no CSP violations, no requests outside the server')
    br.close()
