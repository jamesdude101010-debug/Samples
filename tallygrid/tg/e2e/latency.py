# Enter-to-remote-paint latency, timed inside the pages (same machine, same clock).
# Run with API and web servers up:  python3 e2e/latency.py [url] [samples]
import sys, time, statistics
from playwright.sync_api import sync_playwright, expect
URL = sys.argv[1] if len(sys.argv) > 1 else 'http://localhost:8000'
N = int(sys.argv[2]) if len(sys.argv) > 2 else 40
H = {'origin': URL}
n = str(int(time.time() * 1000))
with sync_playwright() as p:
    br = p.chromium.launch()
    def user(name):
        ctx = br.new_context(viewport={'width': 1100, 'height': 650})
        ctx.route('**/fonts.g*/**', lambda r: r.abort())
        pg = ctx.new_page()
        r = pg.request.post(URL + '/api/register', data={'email': f'{name}{n}@example.com', 'password': 'long-password-1', 'name': name}, headers=H)
        assert r.ok, r.text()
        return pg
    a, b = user('ann'), user('bob')
    doc = a.request.post(URL + '/api/documents', headers=H).json()['id']
    a.request.put(f'{URL}/api/documents/{doc}/members', data={'email': f'bob{n}@example.com', 'role': 'editor'}, headers=H)
    for pg in (a, b):
        pg.goto(f'{URL}/#doc={doc}'); expect(pg.locator('p[role=status]')).to_have_text('')
    ms = []
    for i in range(N):
        cell, text = f'{"ABCDE"[i % 5]}{i % 15 + 1}', f'v{i}'
        a.locator(f'[data-cell="{cell}"]').click(); a.keyboard.type(text)
        b.evaluate('''([c,t])=>{window.seen=new Promise(ok=>{const f=()=>{const e=document.querySelector(`[data-cell="${c}"]`);
            if(e&&e.textContent===t){o.disconnect();ok(performance.timeOrigin+performance.now())}};
            const o=new MutationObserver(f);o.observe(document.body,{subtree:true,childList:true,characterData:true});f()})}''', [cell, text])
        a.evaluate('''()=>addEventListener('keydown',e=>{if(e.key==='Enter')window.sent=performance.timeOrigin+performance.now()},{capture:true,once:true})''')
        a.keyboard.press('Enter')
        ms.append(b.evaluate('window.seen') - a.evaluate('window.sent'))
        time.sleep(0.15)
    ms.sort()
    print(f'n={N} median={statistics.median(ms):.0f}ms p95={ms[int(N*0.95)-1]:.0f}ms max={ms[-1]:.0f}ms')
    br.close()
