"""Row expansion, private filter views and the date-pattern fix. Usage: python e2e/views_rows_format.py [URL]  (CHANNEL optional).
Registers two disposable accounts."""
import os,re,sys,time
from playwright.sync_api import sync_playwright,expect
URL=sys.argv[1] if len(sys.argv)>1 else 'http://localhost:8000';H={'origin':URL};n=int(time.time());expect.set_options(timeout=8000);fails=[]
with sync_playwright() as p:
    br=p.chromium.launch(channel=os.getenv('CHANNEL') or None)
    def user(tag):
        pg=br.new_context(viewport={'width':1300,'height':700}).new_page();mail=f'{tag}{n}@example.test';pg.answers=[];pg.alerts=[]
        def dialog(d):
            if d.type=='alert': pg.alerts.append(d.message)
            d.accept(pg.answers.pop(0) if d.type=='prompt' and pg.answers else None)
        pg.on('dialog',dialog)
        assert pg.request.post(URL+'/api/register',data={'email':mail,'password':'long-password-1','name':tag},headers=H).ok
        return pg,mail
    (a,_),(b,bmail)=user('va'),user('vb')
    cell=lambda pg,c:pg.locator(f'[data-cell="{c}"]')
    def put(pg,c,t): cell(pg,c).click();pg.keyboard.type(t);pg.keyboard.press('Enter')
    def new():
        d=a.request.post(URL+'/api/documents',headers=H).json()['id'];a.goto(f'{URL}/#doc={d}');expect(cell(a,'A1')).to_be_visible();a.wait_for_timeout(400);return d
    def check(label,fn):
        try: fn();print('PASS',label)
        except Exception as e: print('FAIL',label,str(e).split('\n')[0][:160]);fails.append(label)
    def bottom(pg): pg.evaluate('document.querySelector(".gridview").scrollTop=1e9');pg.wait_for_timeout(300)
    def rows():
        new();bottom(a);expect(a.locator('b.rh',has_text=re.compile('^1000$'))).to_be_visible();add=a.get_by_role('button',name='+ Add 1,000 more rows')
        add.click();a.wait_for_timeout(600);bottom(a);expect(a.locator('b.rh',has_text=re.compile('^2000$'))).to_be_visible()
        a.reload();expect(cell(a,'A1')).to_be_visible();bottom(a);expect(a.locator('b.rh',has_text=re.compile('^2000$'))).to_be_visible()
    def number_format():
        new();put(a,'A1','1234.5');menu=lambda:(cell(a,'A1').click(),a.get_by_role('button',name='Format',exact=True).click(),a.get_by_role('menuitem',name=re.compile('^Number')).hover(),a.get_by_role('menuitem',name=re.compile('^Custom')).click())
        a.answers.append('#,##0.000');menu();expect(cell(a,'A1')).to_have_text('1,234.500')
        a.answers.append('yyyy-mm-dd');menu();assert a.alerts and 'not changed' in a.alerts[-1],a.alerts
        a.reload();expect(cell(a,'A1')).to_have_text('1,234.500')
        put(a,'B1','2026-03-05');cell(a,'B1').click();a.answers.append('dd/mm/yyyy');a.get_by_role('button',name='Format',exact=True).click();a.get_by_role('menuitem',name=re.compile('^Number')).hover();a.get_by_role('menuitem',name=re.compile('^Custom')).click();expect(cell(a,'B1')).to_have_text('05/03/2026')
    def views():
        d=new()
        for c,v in [('A1','Status'),('B1','N'),('A2','Pending'),('B2','1'),('A3','Approved'),('B3','3'),('A4','Approved'),('B4','2')]: put(a,c,v)
        assert a.request.put(f'{URL}/api/documents/{d}/members',data={'email':bmail,'role':'viewer'},headers=H).ok
        b.goto(f'{URL}/#doc={d}');expect(cell(b,'A4')).to_have_text('Approved')
        def data(pg,item):
            pg.get_by_role('button',name='Data',exact=True).click();pg.get_by_role('menuitem',name=re.compile('^Filter views')).hover();pg.get_by_role('menuitem',name=re.compile('^'+item)).click()
        def make(pg,name,keep):
            cell(pg,'A1').click();cell(pg,'B4').click(modifiers=['Shift']);pg.answers.append(name);data(pg,'Create new')
            expect(pg.get_by_role('status').filter(has_text=name)).to_be_visible();pg.get_by_role('button',name=re.compile('^Filter')).first.click()
            pg.get_by_text('Filter by condition').click();pg.get_by_label('Condition',exact=True).select_option('formula');pg.get_by_label('Condition value').fill(f'=$A2="{keep}"');pg.get_by_role('button',name='OK').click()
        make(a,'Approved Only','Approved');expect(cell(a,'A2')).to_have_count(0);expect(cell(b,'A2')).to_have_text('Pending')
        make(b,'Pending Only','Pending');expect(cell(b,'A3')).to_have_count(0);expect(cell(a,'A3')).to_have_text('Approved');expect(cell(a,'A2')).to_have_count(0)
        a.get_by_role('button',name=re.compile('^Filter')).first.click();a.get_by_role('button',name='Sort A to Z').click();a.wait_for_timeout(300)
        a.get_by_role('button',name=re.compile('^Filter')).first.click();a.keyboard.press('Escape')
        for pg in (a,b): pg.reload();expect(cell(pg,'A4')).to_have_text('Approved')
        data(a,'Approved Only');expect(cell(a,'A2')).to_have_count(0);data(b,'Pending Only');expect(cell(b,'A3')).to_have_count(0);expect(cell(b,'A2')).to_be_visible()
        b.get_by_role('button',name='Data',exact=True).click();b.get_by_role('menuitem',name=re.compile('^Filter views')).hover();expect(b.get_by_role('menuitem',name=re.compile('^Approved Only'))).to_have_count(0);b.keyboard.press('Escape')
        a.answers.append('Renamed');data(a,'Rename this view');data(a,'Delete this view');expect(cell(a,'A2')).to_have_text('Pending');expect(cell(b,'A3')).to_have_count(0)
        data(b,'Exit view');expect(cell(b,'A3')).to_have_text('Approved')
    def sorting():
        new()
        for c,v in [('A1','N'),('A2','1'),('A3','3'),('A4','2')]: put(a,c,v)
        cell(a,'A1').click();cell(a,'A4').click(modifiers=['Shift']);a.answers.append('S');a.get_by_role('button',name='Data',exact=True).click();a.get_by_role('menuitem',name=re.compile('^Filter views')).hover();a.get_by_role('menuitem',name=re.compile('^Create new')).click()
        a.get_by_role('button',name=re.compile('^Filter')).first.click();a.get_by_role('button',name='Sort Z to A').click();a.wait_for_timeout(300)
        top=lambda c:cell(a,c).bounding_box()['y'];assert top('A3')<top('A4')<top('A2'),'view not sorted'
        a.get_by_role('button',name='Exit view').click();assert top('A2')<top('A3')<top('A4');expect(cell(a,'A2')).to_have_text('1')
    for label,fn in [('rows: 1,000, add 1,000, reload',rows),('number format kept after rejected date pattern',number_format),('private filter views',views),('sorting inside a view leaves data alone',sorting)]: check(label,fn)
    br.close()
sys.exit(1 if fails else 0)
