# Run with the server up (optionally pass its URL):  python3 e2e/two_users.py
import time
from playwright.sync_api import sync_playwright, expect
import sys
URL=sys.argv[1] if len(sys.argv)>1 else 'http://localhost:8000'; n=str(int(time.time()))
with sync_playwright() as p:
    br=p.chromium.launch(); errors=[]
    def user(name):
        pg=br.new_context(viewport={'width':1100,'height':650}).new_page()
        pg.on('pageerror',lambda e:errors.append(str(e)))
        pg.goto(URL); pg.get_by_role('button',name='Create an account').click()
        pg.get_by_placeholder('Name').fill(name)
        pg.get_by_placeholder('Email').fill(f'{name.lower()}{n}@example.com')
        pg.get_by_placeholder('Password (10+ characters)').fill('long-password-1')
        pg.get_by_role('button',name='Create account').click()
        expect(pg.get_by_role('button',name='New spreadsheet')).to_be_visible()
        return pg
    a=user('Ann'); b=user('Bob')
    a.get_by_role('button',name='New spreadsheet').click()
    a.get_by_role('button',name='Share',exact=True).click()
    d=a.get_by_role('dialog')
    d.get_by_label('Email to share with').fill(f'bob{n}@example.com')
    d.get_by_role('button',name='Share',exact=True).click()
    expect(d.get_by_text(f'bob{n}@example.com: editor')).to_be_visible()
    a.screenshot(path='docs/screens/share.png')
    b.reload(); expect(b.get_by_text('Untitled spreadsheet')).to_be_visible()
    b.screenshot(path='docs/screens/shared-with-bob.png')
    d.get_by_role('button',name='Remove').click()
    expect(d.get_by_text(f'bob{n}@example.com')).to_have_count(0)
    b.reload(); expect(b.get_by_text('No spreadsheets here.')).to_be_visible()
    assert not errors,errors
    print('two-user browser test passed')
    br.close()
