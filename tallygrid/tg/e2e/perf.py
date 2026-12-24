# 100,000-row measurement. Run on the server PC:  python3 e2e/perf.py http://<server>:8000 postgres://user:pass@localhost/db [columns]
import sys, time, subprocess, statistics
from playwright.sync_api import sync_playwright, expect
URL, DB = sys.argv[1], sys.argv[2]; COLS = int(sys.argv[3]) if len(sys.argv) > 3 else 5
H = {'origin': URL}; n = str(int(time.time())); expect.set_options(timeout=180000)
with sync_playwright() as p:
    br = p.chromium.launch(); a = br.new_page(viewport={'width': 1360, 'height': 760}); errors = []
    a.on('pageerror', lambda e: errors.append(str(e)))
    assert a.request.post(URL + '/api/register', data={'email': f'perf{n}@example.com', 'password': 'long-password-1', 'name': 'Perf'}, headers=H).ok
    doc = a.request.post(URL + '/api/documents', headers=H).json()['id']
    # Loaded straight into the database so that this measures opening and editing, not importing.
    subprocess.run(['psql', DB, '-c', 'SET client_min_messages=warning', '-qc', f"""INSERT INTO cells(sheet_id,row_id,col_id,input,style,revision,actor_id)
      SELECT s.id,r::text,c::text,CASE WHEN c={COLS-1} THEN '=A'||(r+1)||'*2' ELSE (r+c)::text END,'{{}}',0,m.user_id
      FROM sheets s JOIN document_members m ON m.document_id=s.document_id, generate_series(0,99999) r, generate_series(0,{COLS-1}) c WHERE s.document_id='{doc}'""", '-c', 'ANALYZE cells'], check=True)
    cell = lambda c: a.locator(f'[data-cell="{c}"]')
    # Timed inside the page: the test driver itself spends seconds copying a large WebSocket frame.
    a.add_init_script("""new MutationObserver((_,o)=>{const c=document.querySelector('[data-cell=A1]');if(c&&c.textContent==='0'){window.shownAt=performance.now();o.disconnect()}}).observe(document,{subtree:true,childList:true,characterData:true})""")
    a.goto(f'{URL}/#doc={doc}'); a.reload(); expect(cell('A1')).to_have_text('0'); print(f'open {COLS*100000:,} cells, navigation to first cells shown: {a.evaluate("shownAt")/1000:.1f} s', flush=True)
    t = time.time(); a.locator('.gridview').evaluate('g=>g.scrollTop=g.scrollHeight'); expect(cell('A100000')).to_have_text('99999'); print(f'jump to row 100,000: {(time.time()-t)*1000:.0f} ms, rendered cells {a.locator("[data-cell]").count()}')
    frames = a.evaluate('''async()=>{const g=document.querySelector('.gridview'),out=[];g.scrollTop=0;await new Promise(requestAnimationFrame);let last=performance.now();
      for(let i=0;i<60;i++){g.scrollTop+=480;await new Promise(requestAnimationFrame);const now=performance.now();out.push(now-last);last=now}return out}''')
    print(f'scroll frame time: median {statistics.median(frames):.0f} ms, max {max(frames):.0f} ms')
    a.locator('.gridview').evaluate('g=>g.scrollTop=0'); ms = []
    for i in range(5):
        cell(f'A{i+1}').click(); a.keyboard.type('7'); t = time.time(); a.keyboard.press('Enter'); expect(cell(f'A{i+1}')).to_have_text('7'); expect(a.get_by_text('Saved', exact=True)).to_be_visible(); ms.append((time.time()-t)*1000)
    print(f'edit to saved: first {ms[0]:.0f} ms (includes the automatic version), then median {statistics.median(ms[1:]):.0f} ms')
    print('page errors:', errors); br.close()
