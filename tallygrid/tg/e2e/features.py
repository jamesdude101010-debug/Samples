# Browser checks of editor features. Run with the server up:  python3 e2e/features.py http://<server>:8000
import sys, time, re, traceback
from playwright.sync_api import sync_playwright, expect
URL=sys.argv[1] if len(sys.argv)>1 else 'http://localhost:8000'; n=str(int(time.time())); H={'origin':URL}; SHOTS='docs/screens/'
expect.set_options(timeout=6000)
results=[]
with sync_playwright() as p:
    br=p.chromium.launch(); errors=[]
    ctx=br.new_context(viewport={'width':1360,'height':760},accept_downloads=True); a=ctx.new_page()
    a.on('pageerror',lambda e:errors.append(str(e)))
    a.on('dialog',lambda d:d.accept(dialogs.pop(0) if dialogs and d.type=='prompt' else None))
    dialogs=[]
    assert a.request.post(URL+'/api/register',data={'email':f'feat{n}@example.com','password':'long-password-1','name':'Asha'},headers=H).ok
    def new():
        doc=a.request.post(URL+'/api/documents',headers=H).json()['id']; a.goto(f'{URL}/#doc={doc}'); expect(cell('A1')).to_be_visible(); expect(a.locator('p[role=status]')).to_have_text(''); return doc
    cell=lambda c:a.locator(f'[data-cell="{c}"]')
    def put(c,t): cell(c).click(); a.keyboard.type(t); a.keyboard.press('Enter')
    def fill(rows,start=1,col='A'):
        cell(f'{col}{start}').click()
        a.evaluate('t=>{const d=new DataTransfer();d.setData("text/plain",t);document.querySelector(".gridview").dispatchEvent(new ClipboardEvent("paste",{clipboardData:d,bubbles:true}))}','\n'.join('\t'.join(r) for r in rows))
    def sel(x,y): cell(x).click(); cell(y).click(modifiers=['Shift'])
    def menu(*path):
        a.get_by_role('button',name=path[0],exact=True).click()
        for x in path[1:]: a.get_by_role('menuitem',name=re.compile('^'+re.escape(x))).first.click()
    def saved(): expect(a.get_by_text('Saved',exact=True)).to_be_visible()
    DATA=[['Item','Qty','Price'],['Pear','3','2.5'],['Apple','10','1'],['Mango','5','4']]
    def check(name):
        def wrap(f):
            try:
                new(); f(); saved(); results.append((name,'pass','')); print('ok  ',name,flush=True)
            except Exception as e:
                msg=str(e).split('\n')[0][:200]; line=traceback.extract_tb(e.__traceback__)
                line=[x.lineno for x in line if x.filename.endswith('features.py')][-1]
                results.append((name,'FAIL',msg)); print('FAIL',name,'line',line,msg,flush=True); a.screenshot(path=f'/tmp/claude-0/-home-claude/99e1f10d-3fe9-57ac-9416-31f7c737600d/scratchpad/fail-{len(results)}.png'); a.keyboard.press('Escape')
            return f
        return wrap

    @check('paste block, formulas, autocomplete, selection summary')
    def _():
        fill(DATA); put('D2','=B2*C2'); expect(cell('D2')).to_have_text('7.5')
        cell('D3').click(); a.keyboard.type('=SU'); expect(a.locator('.auto')).to_contain_text('SUM'); a.keyboard.press('Tab'); a.keyboard.type('B2:B4)'); a.keyboard.press('Enter'); expect(cell('D3')).to_have_text('18')
        sel('B2','B4'); expect(a.get_by_label('Selection summary')).to_contain_text('Sum: 18')
    @check('toolbar formatting and number formats survive reload')
    def _():
        fill(DATA); sel('A1','C1'); a.get_by_role('button',name='Bold',exact=True).click(); a.get_by_label('Fill colour').fill('#ffee88')
        sel('C2','C4'); a.get_by_role('button',name='Format as currency').click(); saved(); a.reload()
        expect(cell('A1')).to_have_css('font-weight','700'); expect(cell('A1')).to_have_css('background-color','rgb(255, 238, 136)'); expect(cell('C2')).to_have_text('$2.50')
    @check('sort sheet with frozen header; undo and redo')
    def _():
        fill(DATA); cell('A1').click(); menu('View','Freeze','1 row'); cell('A2').click(); menu('Data','Sort sheet','By column A (A to Z)')
        expect(cell('A2')).to_have_text('Apple'); expect(cell('A1')).to_have_text('Item')
        a.get_by_role('button',name='Undo',exact=True).click(); expect(cell('A2')).to_have_text('Pear'); a.get_by_role('button',name='Redo',exact=True).click(); expect(cell('A2')).to_have_text('Apple')
    @check('filter by values hides rows')
    def _():
        fill(DATA); cell('A1').click(); a.get_by_role('button',name='Create a filter').click(); a.get_by_role('button',name='Filter column A').click()
        pop=a.locator('.filtermenu'); pop.get_by_label('Pear').uncheck(); pop.get_by_role('button',name='OK').click(); expect(cell('A2')).to_have_count(0); expect(cell('A3')).to_have_text('Apple')
        a.get_by_role('button',name='Remove filter').click(); expect(cell('A2')).to_have_text('Pear')
    @check('conditional formatting')
    def _():
        fill(DATA); sel('B2','B4'); menu('Format','Conditional formatting'); s=a.get_by_role('complementary',name='Conditional format rules')
        s.get_by_label('Format rule').select_option('gt'); s.get_by_label('Rule value').fill('4'); s.get_by_role('button',name='Done').click()
        expect(cell('B3')).to_have_css('background-color','rgb(183, 225, 205)'); expect(cell('B2')).not_to_have_css('background-color','rgb(183, 225, 205)')
    @check('alternating colours')
    def _():
        fill(DATA); sel('A1','C4'); menu('Format','Alternating colours'); a.get_by_role('complementary').get_by_role('button',name='Done').click()
        expect(cell('A1')).to_have_css('background-color','rgb(189, 189, 189)')
    @check('drop-down validation rejects bad input; tick box toggles')
    def _():
        sel('A1','A3'); menu('Data','Data validation'); s=a.get_by_role('complementary',name='Data validation'); s.get_by_label('Options').fill('Yes\nNo'); s.get_by_role('button',name='Done').click()
        a.get_by_role('button',name='Options for A1').click(); a.get_by_role('menuitem',name='Yes').click(); expect(cell('A1')).to_contain_text('Yes')
        put('A2','Maybe'); expect(a.locator('p[role=status]')).to_contain_text('validation'); 
        sel('C1','C1'); menu('Insert','Tick box'); box=a.get_by_label('Tick box C1'); box.check(); expect(box).to_be_checked(); saved(); a.reload(); expect(a.get_by_label('Tick box C1')).to_be_checked()
    @check('merge and unmerge')
    def _():
        put('A1','Title'); sel('A1','C1'); menu('Format','Merge cells','Merge all'); expect(cell('A1')).to_have_css('width','300px'); expect(cell('B1')).to_have_count(0)
        cell('A1').click(); menu('Format','Merge cells','Unmerge'); expect(cell('B1')).to_have_count(1)
    @check('insert, delete and hide columns; formulas follow')
    def _():
        put('A1','4'); put('B1','=A1*2'); cell('A1').click(); menu('Insert','Columns','Insert column to the left')
        expect(cell('C1')).to_have_text('8'); cell('C1').click(); expect(a.get_by_label('Formula bar')).to_have_value('=B1*2')
        cell('A1').click(); menu('Edit','Delete','Column A'); expect(cell('B1')).to_have_text('8')
        cell('A1').click(); menu('View','Hide and unhide','Hide column'); expect(cell('A1')).to_have_count(0); menu('View','Hide and unhide','Unhide all columns'); expect(cell('A1')).to_have_text('4')
    @check('fill handle continues a series; drag resize')
    def _():
        put('A1','1'); put('A2','2'); sel('A1','A2'); h=a.get_by_label('Fill handle'); h.hover(); a.mouse.down(); cell('A5').hover(); a.mouse.up(); expect(cell('A5')).to_have_text('5')
        s=a.get_by_label('Resize column B').bounding_box(); a.mouse.move(s['x']+s['width']/2,s['y']+10); a.mouse.down(); a.mouse.move(s['x']+80,s['y']+10,steps=4); a.mouse.up()
        expect(cell('B1')).not_to_have_css('width','100px'); saved(); a.reload(); expect(cell('B1')).not_to_have_css('width','100px')
    @check('find and replace')
    def _():
        fill(DATA); cell('A1').click(); a.keyboard.press('Control+h'); d=a.get_by_role('dialog'); d.get_by_label('Find',exact=True).fill('Apple'); d.get_by_label('Replace with').fill('Plum'); d.get_by_role('button',name='Replace all').click()
        expect(cell('A3')).to_have_text('Plum'); d.get_by_role('button',name='Done').click()
    @check('named range used in a formula')
    def _():
        fill(DATA); sel('B2','B4'); menu('Data','Named ranges'); s=a.get_by_role('complementary',name='Named ranges'); s.get_by_label('Range name').fill('qty'); s.get_by_role('button',name='Add range').click()
        put('E1','=SUM(QTY)'); expect(cell('E1')).to_have_text('18')
    @check('chart renders, survives reload, deletes')
    def _():
        fill(DATA); sel('A1','B4'); a.get_by_role('button',name='Insert chart').click(); expect(a.locator('.chart svg').first).to_be_visible()
        s=a.get_by_role('complementary',name='Chart editor'); s.get_by_label('Chart type').select_option('line'); s.get_by_label('Chart title').fill('Stock'); s.get_by_label('Chart title').blur(); expect(a.locator('.chart')).to_contain_text('Stock')
        a.screenshot(path=SHOTS+'chart.png'); saved(); a.reload(); expect(a.locator('.chart')).to_contain_text('Stock')
        a.get_by_role('button',name='Edit chart').click(); a.get_by_role('button',name='Delete chart').click(); expect(a.locator('.chart')).to_have_count(0)
    @check('comments: add, reply, resolve')
    def _():
        cell('B2').click(); menu('Insert','Comment'); s=a.get_by_role('complementary',name='Comments'); s.get_by_label('New comment').fill('Check this'); s.get_by_role('button',name='Comment',exact=True).click()
        expect(s.locator('.thread')).to_contain_text('Check this'); s.get_by_label('Reply').fill('Done'); s.get_by_label('Reply').press('Enter'); expect(s.locator('.thread')).to_contain_text('Done')
        expect(a.get_by_label('Comments on B2')).to_be_visible(); s.get_by_role('button',name='Resolve').click(); expect(s.locator('.thread')).to_have_count(0)
    @check('version history: name, preview, restore')
    def _():
        put('A1','first'); saved(); dialogs.append('v1'); menu('File','Version history','Name current version'); expect(a.locator('p[role=status]')).to_contain_text('Version saved')
        put('A1','second'); saved(); menu('File','Version history','See version history'); s=a.get_by_role('complementary',name='Version history'); s.get_by_role('button',name='v1').click()
        expect(a.get_by_label('Version preview')).to_contain_text('first'); a.screenshot(path=SHOTS+'version-history.png'); s.get_by_role('button',name='Restore this version').click(); expect(cell('A1')).to_have_text('first')
    @check('sheets: add, rename, cross-sheet formula, duplicate, delete')
    def _():
        put('A1','7'); a.get_by_role('button',name='Add sheet').click(); a.get_by_role('button',name='Sheet2',exact=True).click(); put('A1','=Sheet1!A1*3'); expect(cell('A1')).to_have_text('21')
        dialogs.append('Totals'); a.get_by_role('button',name='Options for sheet Sheet2').click(); a.get_by_role('menuitem',name='Rename').click(); expect(a.get_by_role('button',name='Totals',exact=True)).to_be_visible()
        a.get_by_role('button',name='Options for sheet Totals').click(); a.get_by_role('menuitem',name='Duplicate').click(); copy=a.get_by_role('button',name=re.compile('^Copy of Totals')); expect(copy).to_be_visible()
        copy.click(); a.get_by_role('button',name=re.compile('^Options for sheet Copy')).click(); a.get_by_role('menuitem',name='Delete').click(); expect(copy).to_have_count(0)
    @check('CSV import into new sheet; CSV, TSV, HTML and XLSX export; XLSX re-import')
    def _():
        menu('File','Import'); d=a.get_by_role('dialog'); d.get_by_label('File').set_input_files({'name':'fruit.csv','mimeType':'text/csv','buffer':b'name,qty\n"Kiwi, gold",4\nFig,=B2*2\n'}); d.get_by_role('button',name='Import data').click()
        expect(cell('A2')).to_have_text('Kiwi, gold'); expect(cell('B3')).to_have_text('8'); saved()
        out={}
        for label,key in [('Comma-separated','csv'),('Tab-separated','tsv'),('Web page','html'),('Microsoft Excel','xlsx')]:
            a.get_by_role('button',name='File',exact=True).click(); a.get_by_role('menuitem',name='Download').click()
            with a.expect_download() as dl: a.get_by_role('menuitem',name=re.compile('^'+label)).click()
            out[key]=open(dl.value.path(),'rb').read()
        assert b'"Kiwi, gold",4' in out['csv'],out['csv']; assert b'Kiwi, gold\t4' in out['tsv']; assert b'<td' in out['html'] and out['xlsx'][:2]==b'PK'
        new(); menu('File','Import'); d=a.get_by_role('dialog'); d.get_by_label('File').set_input_files({'name':'back.xlsx','mimeType':'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet','buffer':out['xlsx']}); d.get_by_role('button',name='Import data').click()
        expect(a.get_by_role('button',name=re.compile('^fruit'))).to_be_visible(); expect(cell('B3')).to_have_text('8')
    @check('print builds a printable page')
    def _():
        put('A1','print me'); a.evaluate('()=>{window.printed=null;const o=new MutationObserver(()=>{const f=document.querySelector("iframe.printframe");if(f&&!f.dataset.h){f.dataset.h=1;window.printed=f.srcdoc}});o.observe(document.body,{childList:true})}')
        menu('File','Print'); a.wait_for_function('()=>window.printed&&window.printed.includes("print me")')
    @check('context menus and menu search')
    def _():
        put('A1','x'); cell('A1').click(button='right'); a.get_by_role('menuitem',name='Insert row above').click(); expect(cell('A2')).to_have_text('x')
        cell('A2').click(); a.keyboard.press('Alt+/'); a.get_by_label('Menu search').fill('bold'); a.keyboard.press('Enter'); expect(cell('A2')).to_have_css('font-weight','700')
    @check('protected range and settings (locale)')
    def _():
        put('A1','1234.5'); cell('A1').click(); menu('Data','Protect sheets and ranges'); a.get_by_role('button',name='Protect',exact=True).click(); expect(a.get_by_role('button',name='Remove protection')).to_be_visible()
        cell('A1').click(); menu('File','Settings'); d=a.get_by_role('dialog'); d.get_by_label('Locale').select_option('de-DE'); d.get_by_role('button',name='Save settings').click(); a.get_by_role('button',name='Format',exact=True).click(); a.get_by_role('menuitem',name='Number').click(); a.get_by_role('menuitem',name=re.compile('^Number.*1,000')).click(); expect(cell('A1')).to_have_text('1.234,50')
    @check('make a copy; home list: rename, star, trash, restore')
    def _():
        put('A1','orig'); saved(); menu('File','Make a copy'); expect(a.locator('button.name')).to_contain_text('Copy of'); expect(cell('A1')).to_have_text('orig')
        a.get_by_label('Back to home').click(); row=a.locator('li',has_text='Copy of').first; row.get_by_role('button',name='Star').click(); row.get_by_role('button',name='Move to trash').click()
        a.get_by_role('button',name='Trash',exact=True).click(); a.locator('li',has_text='Copy of').first.get_by_role('button',name='Restore').click()
        a.get_by_role('button',name='Starred').click(); expect(a.locator('li',has_text='Copy of').first).to_be_visible(); a.locator('li',has_text='Copy of').first.get_by_role('link').click(); expect(cell('A1')).to_have_text('orig')
    def pick(*path):
        a.get_by_role('button',name=path[0],exact=True).click()
        for x in path[1:]: a.locator('.menu').get_by_role('menuitem',name=re.compile('^'+re.escape(x))).last.click()
    @check('data clean-up: remove duplicates, trim whitespace; split text to columns')
    def _():
        fill([['Name'],['b'],['a'],['b'],['  c  d ']]); sel('A1','A5'); menu('Data','Data clean-up','Trim whitespace'); expect(cell('A5')).to_have_text('c d')
        sel('A1','A5'); menu('Data','Data clean-up','Remove duplicates'); expect(a.locator('p[role=status]')).to_contain_text('Removed 1 duplicate'); expect(cell('A4')).to_have_text('c d'); expect(cell('A5')).to_have_text('')
        put('C1','x,y'); cell('C1').click(); dialogs.append(','); menu('Data','Split text to columns'); expect(cell('D1')).to_have_text('y')
    @check('borders, wrapping, rotation, font, size')
    def _():
        put('A1','a long piece of text that needs wrapping'); cell('A1').click()
        a.get_by_label('Font size').select_option('18'); expect(cell('A1')).to_have_css('font-size',re.compile(r'^2(3\.99\d*|4)px$'))
        a.get_by_label('Font',exact=True).select_option(index=1); pick('Format','Wrapping','Wrap'); expect(cell('A1')).to_have_css('white-space',re.compile('pre-wrap|normal|break-spaces'))
        pick('Format','Borders','All borders'); expect(cell('A1').locator('u.bt')).to_have_count(1)
        put('B1','up'); cell('B1').click(); pick('Format','Rotation','Rotate up'); saved(); a.reload(); expect(cell('A1')).to_have_css('font-size',re.compile(r'^2(3\.99\d*|4)px$'))
    @check('view: formulae, gridlines, zoom, formula bar')
    def _():
        put('A1','=1+1'); pick('View','Show','Formulae'); expect(cell('A1')).to_have_text('=1+1'); pick('View','Show','Formulae'); expect(cell('A1')).to_have_text('2')
        pick('View','Show','Gridlines'); expect(a.locator('.gridview.nolines')).to_have_count(1)
        a.get_by_label('Zoom').select_option('1.5'); expect(a.locator('.gridview [style*="zoom"], .gridview[style*="zoom"]')).not_to_have_count(0)
        pick('View','Show','Formula bar'); expect(a.get_by_label('Formula bar')).to_have_count(0)
    @check('paste special values only and transposed; cut and paste')
    def _():
        ctx.grant_permissions(['clipboard-read','clipboard-write'],origin=URL)
        put('A1','2'); put('B1','=A1*5'); cell('B1').click(); a.keyboard.press('Control+c'); cell('D1').click(); pick('Edit','Paste special','Values only'); expect(cell('D1')).to_have_text('10'); cell('D1').click(); expect(a.get_by_label('Formula bar')).to_have_value('10')
        sel('A1','B1'); a.keyboard.press('Control+c'); cell('A3').click(); pick('Edit','Paste special','Transposed'); expect(cell('A3')).to_have_text('2'); expect(cell('A4')).not_to_have_text('')
        cell('A1').click(); a.keyboard.press('Control+x'); cell('F1').click(); a.keyboard.press('Control+v'); expect(cell('F1')).to_have_text('2'); expect(cell('A1')).to_have_text('')
    @check('advanced sort and filter by condition')
    def _():
        fill(DATA); sel('A1','C4'); menu('Data','Sort range','Advanced'); d=a.get_by_role('dialog'); d.get_by_label(re.compile('header')).check(); d.get_by_role('button',name='Sort',exact=True).click(); expect(cell('A2')).to_have_text('Apple')
        cell('A1').click(); a.get_by_role('button',name='Create a filter').click(); a.get_by_role('button',name='Filter column B').click(); f=a.locator('.filtermenu'); f.get_by_text('Filter by condition').click()
        f.get_by_label('Condition',exact=True).select_option('gt'); f.get_by_label('Condition value').fill('4'); f.get_by_role('button',name='OK').click(); expect(cell('A3')).to_have_text('Mango'); expect(cell('A4')).to_have_count(0)
    @check('link and note')
    def _():
        put('A1','site'); cell('A1').click(); dialogs.append('https://example.com'); menu('Insert','Link'); d=a.get_by_role('dialog')
        if d.count(): d.locator('input').last.fill('https://example.com'); d.get_by_role('button',name=re.compile('Apply|Save|Add|Insert')).click()
        expect(a.get_by_label('Open link in A1')).to_have_attribute('href','https://example.com')
        cell('B1').click(); dialogs.append('remember'); menu('Insert','Note'); d=a.get_by_role('dialog')
        if d.count(): d.locator('textarea').fill('remember'); d.get_by_role('button',name=re.compile('Save|Add|Done')).click()
        expect(cell('B1')).to_have_attribute('title',re.compile('remember'))
    new(); fill(DATA); put('D1','Total'); put('D2','=B2*C2'); sel('A1','D1'); a.get_by_role('button',name='Bold',exact=True).click(); saved()
    a.get_by_role('button',name='Format',exact=True).click(); a.get_by_role('menuitem',name='Text').click(); a.screenshot(path=SHOTS+'format-menu.png'); a.keyboard.press('Escape')
    cell('B3').click(button='right'); a.screenshot(path=SHOTS+'context-menu.png'); a.keyboard.press('Escape')
    a.get_by_label('Back to home').click(); a.screenshot(path=SHOTS+'home.png')
    print('page errors:',errors)
    bad=[r for r in results if r[1]!='pass']; print(f'{len(results)-len(bad)}/{len(results)} feature checks passed'); br.close()
    sys.exit(1 if bad or errors else 0)
