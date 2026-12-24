from playwright.sync_api import sync_playwright
import time
with sync_playwright() as p:
    pg=p.chromium.launch().new_page(viewport={'width':1100,'height':560}); U='http://localhost:5173'
    pg.request.post(U+'/api/register',data={'email':f's{time.time()}@example.com','password':'long-password-1','name':'Sam'},headers={'origin':U})
    for t in ['Monthly budget','Team tasks']:
        i=pg.request.post(U+'/api/documents',headers={'origin':U}).json()['id']; pg.request.patch(U+'/api/documents/'+i,data={'title':t},headers={'origin':U})
    pg.goto(U); pg.get_by_text('Team tasks').wait_for(); pg.screenshot(path='docs/screens/home.png')
