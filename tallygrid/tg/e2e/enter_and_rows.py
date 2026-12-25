"""Checks Enter-to-edit and row-number alignment.
Env: URL, CHANNEL (chrome|msedge, blank = bundled Chromium), EMAIL, PASSWORD (existing account, or a new one is registered),
SHOTS (screenshot folder). Creates one disposable spreadsheet per run."""
import os,re,sys
from playwright.sync_api import sync_playwright,expect
URL=os.getenv('URL','http://localhost:3000');H={'origin':URL};SHOTS=os.getenv('SHOTS','docs/qa-screenshots');expect.set_options(timeout=5000)
EMAIL=os.getenv('EMAIL','qa-enter@example.test');PW=os.getenv('PASSWORD','qa-long-password-1');fails=[]
# Every row number in view must sit level with its own cell, and every row in view must have a number.
ALIGN='''()=>{const g=document.querySelector('.gridview').getBoundingClientRect(),bad=[];
 const rh=new Map([...document.querySelectorAll('b.rh')].map(b=>[b.textContent.trim(),b.getBoundingClientRect()]));
 for(const c of document.querySelectorAll('[data-cell^="B"]')){const r=c.getBoundingClientRect();if(r.top<g.top+30||r.bottom>g.bottom-20)continue;
  const h=rh.get(c.dataset.cell.slice(1));if(!h||Math.abs(h.top-r.top)>1.5)bad.push(c.dataset.cell.slice(1))}return bad}'''
with sync_playwright() as p:
    br=p.chromium.launch(channel=os.getenv('CHANNEL') or None);a=br.new_page(viewport={'width':1300,'height':700})
    r=a.request.post(URL+'/api/register',data={'email':EMAIL,'password':PW,'name':'QA'},headers=H)
    if not r.ok: assert a.request.post(URL+'/api/login',data={'email':EMAIL,'password':PW},headers=H).ok,'Cannot sign in'
    doc=a.request.post(URL+'/api/documents',headers=H).json()['id'];a.goto(f'{URL}/#doc={doc}')
    cell=lambda c:a.locator(f'[data-cell="{c}"]');ed=a.get_by_label('Edit cell',exact=True);name=a.locator('output[aria-label=Cell]');key=a.keyboard.press
    expect(cell('A1')).to_be_visible();a.wait_for_timeout(500)
    def check(label,fn):
        try: fn();print('PASS',label)
        except Exception as e: print('FAIL',label,str(e).split('\n')[0][:150]);fails.append(label);key('Escape');key('Escape')
    def enter_opens():
        cell('B2').click();key('Enter');expect(ed).to_be_focused();expect(name).to_have_text('B2');key('Escape')
    def cycle():
        cell('B2').click();key('Enter');a.keyboard.type('one');key('Enter');expect(cell('B2')).to_have_text('one');expect(name).to_have_text('B3')
        key('Enter');expect(ed).to_be_focused();key('Escape');cell('B2').click();key('Enter');a.keyboard.type('X');key('Escape');expect(cell('B2')).to_have_text('one')
    def tabs():
        cell('C5').click();key('Enter');a.keyboard.type('t');key('Tab');expect(name).to_have_text('D5');key('Shift+Tab');expect(name).to_have_text('C5')
        key('Enter');key('Shift+Enter');expect(name).to_have_text('C4');key('Shift+Enter');expect(name).to_have_text('C3')
    def others():
        cell('E2').dblclick();expect(ed).to_be_focused();a.keyboard.type('dbl');key('Enter');expect(cell('E2')).to_have_text('dbl')
        cell('E4').click();a.keyboard.type('typed');key('Enter');expect(cell('E4')).to_have_text('typed')
        cell('F2').click();bar=a.get_by_label('Formula bar');bar.click();a.keyboard.type('=1+1');key('Enter');expect(cell('F2')).to_have_text('2');expect(name).to_have_text('F3')
        cell('A1').click();key('Control+f');a.get_by_label('Find',exact=True).press('Enter');expect(ed).to_have_count(0)
    for label,fn in [('Enter opens the editor without moving',enter_opens),('Enter commits, moves down; Escape cancels',cycle),('Tab, Shift+Tab, Shift+Enter',tabs),('Double-click, typing, formula bar, dialog',others)]: check(label,fn)
    a.goto(f'{URL}/#doc={doc}');a.reload();expect(cell('A1')).to_be_visible()
    def scroll(y,x=0): a.evaluate('([y,x])=>{const g=document.querySelector(".gridview");g.scrollTop=y;g.scrollLeft=x}',[y,x]);a.wait_for_timeout(250)
    def aligned(where):
        bad=a.evaluate(ALIGN);assert not bad,f'{where}: rows without a level number {bad[:6]}'
    def rows(prefix):
        def run():
            for y,x in [(0,0),(200,0),(5000,0),(10**9,0),(300,0),(12000,600),(0,0),(4000,0)]: scroll(y,x);aligned(f'{prefix} scroll {y},{x}')
        return run
    check('Row numbers while scrolling',rows('plain'));scroll(4000);a.screenshot(path=f'{SHOTS}/rows-scrolled.png')
    def frozen():
        scroll(0);cell('A1').click();a.get_by_role('button',name='View',exact=True).click();a.get_by_role('menuitem',name=re.compile('^Freeze')).hover()
        a.get_by_role('menuitem',name=re.compile('^1 row')).click();rows('frozen')()
    check('Row numbers with a frozen row',frozen)
    def zoomed():
        a.set_viewport_size({'width':900,'height':500});rows('resized window')()
        a.locator('select[aria-label*=oom]').select_option(index=0);rows('zoom out')();a.set_viewport_size({'width':1300,'height':700})
    check('Row numbers after window resize and zoom',zoomed)
    br.close()
sys.exit(1 if fails else 0)
