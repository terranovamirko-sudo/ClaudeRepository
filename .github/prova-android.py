# Temporary: tries the phone part with the official JW Library on Google's own Android emulator.
import hashlib, html, json, os, re, sqlite3, subprocess, sys, tempfile, threading, time, queue, zipfile
JW, HELPER = 'org.jw.jwlibrary.mobile', 'jwlsync.helper'
t0 = time.time(); fails = []
def say(*a): print('[%4ds]' % (time.time() - t0), *a, flush=True)
def check(ok, what):
    say(('OK      ' if ok else 'FALLITO ') + what)
    if not ok: fails.append(what)
def adb(*a, t=60, data=None):
    try: r = subprocess.run(['adb', '-e', *a], capture_output=True, timeout=t, input=data)
    except subprocess.TimeoutExpired: return 'TIMEOUT'
    return (r.stdout + r.stderr).decode('utf-8', 'replace').replace('\r', '').strip()
def sh(c, t=60): return adb('shell', c, t=t)
def ui():
    for i in range(8):
        s = sh('uiautomator dump /data/local/tmp/ui.xml >/dev/null 2>&1; cat /data/local/tmp/ui.xml; rm -f /data/local/tmp/ui.xml')
        out = []
        for m in re.finditer(r'<node\b([^>]*)>', s):
            a = {k: html.unescape(v) for k, v in re.findall(r'([\w-]+)="([^"]*)"', m.group(1))}
            out.append(a)
        wait = [a for a in out if a.get('resource-id', '').endswith('/aerr_wait')]
        if not wait: break
        say('avviso:', next((a['text'] for a in out if a.get('text')), '')); tap(wait[0]); time.sleep(3) # this pretend phone is slow: something else does not respond
    return out
def show(nodes, n=40):
    k = 0
    for a in nodes:
        if a.get('text') or a.get('content-desc') or a.get('clickable') == 'true':
            print('     ', a.get('package'), a.get('class', '').split('.')[-1], a.get('resource-id', '').split('/')[-1], 'T=' + a.get('text', '')[:110], 'D=' + a.get('content-desc', '')[:60], a.get('bounds'), 'on' if a.get('enabled') == 'true' else 'off', flush=True)
            k += 1
            if k >= n: break
def find(nodes, rid=None, text=None):
    for a in nodes:
        if rid and a.get('resource-id', '').split('/')[-1] == rid: return a
        if text and re.search(text, a.get('text', '') or a.get('content-desc', ''), re.I): return a
def tap(a):
    x1, y1, x2, y2 = map(int, re.findall(r'-?\d+', a['bounds'])); sh('input tap %d %d' % ((x1 + x2) // 2, (y1 + y2) // 2))
def wait_tap(rid=None, text=None, t=30):
    end = time.time() + t
    while time.time() < end:
        a = find(ui(), rid, text)
        if a and a.get('enabled') == 'true': tap(a); say('toccato', rid or text); time.sleep(2); return True
        time.sleep(1)
    say('non trovato:', rid or text); show(ui()); return False

class Driver:
    def __init__(self, display='', hold=0):
        apk = sh('pm path ' + HELPER).replace('package:', '')
        self.p = subprocess.Popen(['adb', '-e', 'shell', 'CLASSPATH=%s app_process / jwlsync.Driver 1 %d %s' % (apk, hold, display)], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        self.q = queue.Queue(); threading.Thread(target=self.read, daemon=True).start()
        say('driver:', self.answer(40))
    def read(self):
        for l in self.p.stdout:
            l = l.decode('utf-8', 'replace').rstrip(); print('      |', l, flush=True)
            if l.startswith(('ok ', 'error ', 'ready ')): self.q.put(l)
        print(sh('logcat -d -b main,system,crash | grep -iE "AndroidRuntime|lowmemorykiller|oom|killing" | tail -25 | cut -c1-220'), flush=True); self.q.put('fine')
    def answer(self, t):
        try: return self.q.get(timeout=t)
        except queue.Empty: return 'nessuna risposta'
    def ask(self, c, t=150):
        s = time.time()
        try: self.p.stdin.write((c + '\n').encode()); self.p.stdin.flush()
        except OSError as e: say(c, '-> NON VA', e); return 'fine'
        r = self.answer(t); say(c, '->', r, '(%.0f s)' % (time.time() - s)); return r
    def quit(self):
        try: self.p.stdin.write(b'quit\n'); self.p.stdin.flush(); self.p.wait(10)
        except Exception: self.p.kill()

def unpack(f):
    d = tempfile.mkdtemp(); zipfile.ZipFile(f).extractall(d); return d
def notes(f):
    c = sqlite3.connect(unpack(f) + '/userData.db'); r = c.execute('select Title, Content from Note order by NoteId').fetchall(); v = c.execute('pragma user_version').fetchone()[0]; c.close(); return v, r
def repack(src, dst, sql):
    d = unpack(src); db = d + '/userData.db'; c = sqlite3.connect(db); c.executescript(sql); c.commit(); c.execute('pragma wal_checkpoint(truncate)'); c.execute('pragma journal_mode=delete'); c.close()
    m = json.load(open(d + '/manifest.json')); m['userDataBackup']['hash'] = hashlib.sha256(open(db, 'rb').read()).hexdigest(); json.dump(m, open(d + '/manifest.json', 'w'))
    with zipfile.ZipFile(dst, 'w', zipfile.ZIP_DEFLATED) as z:
        for f in os.listdir(d):
            if not f.endswith(('-wal', '-shm')): z.write(d + '/' + f, f)
RETURN = '/sdcard/Android/data/%s/files/sincronizza/ritorno.jwlibrary' % JW
def push(f): sh('mkdir -p ' + os.path.dirname(RETURN)); say(adb('push', f, RETURN).splitlines()[-1])
def pull(answer, to): return adb('pull', answer.split()[1], to).splitlines()[-1]

say('Android', sh('getprop ro.build.version.release'), 'API', sh('getprop ro.build.version.sdk'), sh('getprop ro.build.fingerprint'), 'lingua', sh('getprop persist.sys.locale'), 'secure', sh('getprop ro.adb.secure'), 'utente', sh('id -un'), 'pagine', sh('getconf PAGE_SIZE'))
sh('settings put global window_animation_scale 0; settings put global transition_animation_scale 0; settings put global animator_duration_scale 0; svc power stayon true; settings put secure immersive_mode_confirmations confirmed')
if os.environ.get('LINGUA'): # only possible on images that allow root
    say(adb('root')); time.sleep(4); sh('setprop persist.sys.locale %s; stop; sleep 1; start' % os.environ['LINGUA'])
    for i in range(60):
        time.sleep(3)
        if sh('getprop sys.boot_completed') == '1' and 'package:' in sh('pm path android'): break
    time.sleep(12); say(adb('unroot')); time.sleep(4); say('lingua:', sh('getprop persist.sys.locale'), 'utente', sh('id -un'))
say('JW Library:', adb('install', '-g', 'jw.apk', t=240)); say('aiuto:', adb('install', '-r', sys.argv[1], t=120))
sh('input keyevent 224; wm dismiss-keyguard; am start -n %s/.MainActivity' % JW)
for i in range(30):
    n = ui()
    if find(n, 'terms_of_use_accept_button'): break
    if i % 5 == 4: show(n, 12); sh('am start -n %s/.MainActivity' % JW)
    time.sleep(2)
for i in range(200):
    n = ui(); a = find(n, 'terms_of_use_accept_button')
    if not a: # the page can be missing for a moment, or be read only in part
        if find(n, 'button2') or find(n, 'nav_personal_study'): break
        time.sleep(1); continue
    if a.get('enabled') == 'true': tap(a); say('condizioni accettate'); time.sleep(3); continue
    top = find(n, 'terms_of_use_review_text')
    if top: # scroll to the end of the terms, first with the finger, then with the keyboard
        x1, _, x2, y1 = map(int, re.findall(r'-?\d+', top['bounds'])); y2 = int(re.findall(r'-?\d+', a['bounds'])[1]); x = (x1 + x2) // 2
        if i % 3 == 1: r = sh('for i in 1 2 3 4 5 6 7 8 9 10; do input mouse scroll %d %d --axis VSCROLL,-40; done' % (x, (y1 + y2) // 2)); i > 1 or say('rotella:', r[:120])
        elif i % 3 == 0: sh('for i in 1 2 3 4 5 6 7 8; do input swipe %d %d %d %d 70; done' % (x, y2 - 60, x, y1 + 60))
        else: sh('input tap %d %d; input keyevent 123; for i in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15; do input keyevent 93; done' % (x1 + 5, y1 + 30))
wait_tap('button2', t=150); wait_tap('nav_personal_study', t=120); time.sleep(3); show(ui(), 30)
sh('input keyevent 3'); time.sleep(4)

d = Driver(); d.ask('state')
r = d.ask('export'); check(r.startswith('ok /'), 'esportazione')
if r.startswith('ok /'):
    say(pull(r, 'a.jwlibrary')); say('note:', notes('a.jwlibrary'))
    repack('a.jwlibrary', 'b.jwlibrary', "INSERT INTO Note(Guid,Title,Content,LastModified,Created,BlockType) VALUES('aaaaaaaa-0000-4000-8000-000000000001','Nota dal PC','perché è così','2026-12-22T10:00:00Z','2026-12-22T10:00:00Z',0);")
    push('b.jwlibrary'); r = d.ask('restore'); check(r == 'ok restored', 'ripristino')
    r = d.ask('export'); check(r.startswith('ok /'), 'seconda esportazione')
    if r.startswith('ok /'): pull(r, 'c.jwlibrary'); v = notes('c.jwlibrary'); say('note:', v); check(any(x[0] == 'Nota dal PC' for x in v[1]), 'la nota del PC e\' sul telefono')
d.ask('close'); time.sleep(3); d.ask('state'); d.quit()

def look(d, name): # why the app is not visible
    print(sh('dumpsys display | grep -E "Sincronizzazione" | head -4 | cut -c1-900'))
    say('energia:', sh('dumpsys power | grep -iE "wakefulness|group" | head -24'))
    say('finestre:', sh('dumpsys window displays | grep -iE "mDisplayId=|sleep|keyguard|mCurrentFocus|mFocusedApp|unlocked" | head -40'))
    say('attivita:', sh('dumpsys activity activities | grep -iE "^Display|keyguard|occlud|ResumedActivity|sleep|mVisibleRequested|state=" | cut -c1-240 | head -60'))
    say('registro:', sh('logcat -d | grep -iE "keyguard|SiloContainer|VirtualD|unlock|sleepToken|companion" | cut -c1-240 | tail -40'))
def whole(name, display='', hold=0):
    say('=== ' + name); sh('logcat -c'); d = Driver(display, hold); d.ask('state'); r = d.ask('export'); check(r.startswith('ok /'), name + ': esportazione')
    if r.startswith('ok /'):
        pull(r, 'x.jwlibrary'); title = 'Nota ' + name; repack('x.jwlibrary', 'y.jwlibrary', "INSERT INTO Note(Guid,Title,Content,LastModified,Created,BlockType) VALUES('%s','%s','x','2026-12-22T10:00:00Z','2026-12-22T10:00:00Z',0);" % (hashlib.md5(name.encode()).hexdigest(), title))
        push('y.jwlibrary'); check(d.ask('restore') == 'ok restored', name + ': ripristino'); r = d.ask('export'); check(r.startswith('ok /'), name + ': seconda esportazione')
        if r.startswith('ok /'): pull(r, 'z.jwlibrary'); check(any(x[0] == title for x in notes('z.jwlibrary')[1]), name + ': la nota e\' sul telefono')
    else: look(d, name)
    d.ask('close'); d.quit(); say('associazioni rimaste:', sh('cmd companiondevice list 0') or 'nessuna')
say('--- telefono bloccato con un codice e schermo spento')
def lock(): say(sh('locksettings set-pin 1234')); sh('svc power stayon false; input keyevent 223'); time.sleep(5)
def unlock(): say(sh('locksettings clear --old 1234')); sh('input keyevent 224; wm dismiss-keyguard; input keyevent 82'); time.sleep(3)
limit = sh('settings get system screen_off_timeout'); say('lo schermo si spegneva dopo', limit); sh('settings put system screen_off_timeout 15000')
lock(); whole('bloccato e spento'); sh('input keyevent 224'); time.sleep(2); whole('bloccato e acceso'); whole('bloccato a lungo', hold=70000)
say('schermi:', sh('dumpsys power | grep -iE "wakefulness|jwlsync|screen.?off.?timeout" | head -20')); unlock()
sh('svc power stayon false; input keyevent 224; wm dismiss-keyguard'); whole('si spegne da solo durante il lavoro', hold=45000); say('alla fine:', sh('dumpsys power | grep -E "^ *mWakefulness="'))
sh('input keyevent 224; wm dismiss-keyguard; svc power stayon true; settings put system screen_off_timeout ' + limit)
if sys.argv[2:] == ['bloccato']:
    print(sh('cmd companiondevice 2>&1 | head -24')); whole('schermo normale', 'plain')
    say('--- si blocca durante il lavoro'); d = Driver(); d.ask('dump', 20); lock(); r = d.ask('export'); check(r.startswith('ok /'), 'bloccato dopo aver aperto lo schermo nascosto'); d.ask('close'); d.quit(); unlock()
    d = Driver('plain'); d.ask('dump', 20); lock(); r = d.ask('export'); check(r.startswith('error locked'), 'schermo normale, bloccato: aspetta lo sblocco'); d.ask('close'); d.quit(); unlock()
else:
    say('--- debug wireless'); time.sleep(3)
    say('wifi:', sh('cmd wifi status | head -4')); sh('settings put global adb_wifi_enabled 1'); time.sleep(5); n = ui(); show(n, 20)
    a = find(n, 'alwaysUse') or find(n, text='sempre|always')
    if a: tap(a); time.sleep(1)
    a = find(ui(), 'button1') or find(ui(), text='^consenti$|^allow$')
    if a: tap(a); time.sleep(4)
    time.sleep(3); say('attivo:', sh('settings get global adb_wifi_enabled'), 'proprieta:', sh('getprop | grep -iE "adb|tls"').replace('\n', ' ; ')); say(sh('dumpsys adb | head -40'))
    def announced():
        m = re.search(r'(adb-\S+)\s+_adb-tls-connect\S*\s+(\S+):(\d+)', adb('mdns', 'services')); return m and m.groups()
    for i in range(10):
        w = announced()
        if w: break
        time.sleep(2)
    say('annunciato:', w, 'seriale:', sh('getprop ro.serialno'), 'indirizzo:', sh('ip -f inet addr show wlan0 | grep inet'))
    if w:
        say(adb('forward', 'tcp:16000', 'tcp:' + w[2])); sh('logcat -c')
        for i in range(8):
            r = adb('connect', '127.0.0.1:16000'); time.sleep(1); e = subprocess.run(['adb', '-s', '127.0.0.1:16000', 'shell', 'echo ciao'], capture_output=True); good = b'ciao' in e.stdout; say('connessione, tentativo', i + 1, ':', r, '|', e.stdout, e.stderr)
            if good: break
            print(sh('logcat -d | grep -iE "adbd|tls|AdbDebug|AdbWifi" | tail -25 | cut -c1-240')); time.sleep(2)
        check(good, 'collegamento senza cavo e senza codice')
        subprocess.run(['adb', 'disconnect', '127.0.0.1:16000'])
    say('esco e torno sulla rete Wi-Fi'); sh('cmd wifi set-wifi-enabled disabled'); time.sleep(6); say('senza rete:', sh('settings get global adb_wifi_enabled')); sh('cmd wifi set-wifi-enabled enabled')
    for i in range(15):
        time.sleep(3); on = sh('settings get global adb_wifi_enabled')
        if on == '1' and announced(): break
    n = ui(); a = find(n, 'alertTitle')
    say('dopo il ritorno:', on, announced(), 'domanda:', a and a.get('text')); check(on == '1', 'tornando sulla rete il debug wireless si riaccende da solo')
if sys.argv[2:] != ['bloccato']:
    say('--- riavvio'); adb('reboot'); time.sleep(20)
    for i in range(60):
        if sh('getprop sys.boot_completed', 8) == '1': break
        time.sleep(3)
    time.sleep(20); say('riavviato:', sh('getprop sys.boot_completed'), 'attivo:', sh('settings get global adb_wifi_enabled'))
    for i in range(15):
        if announced(): break
        time.sleep(3)
    say('dopo il riavvio:', sh('settings get global adb_wifi_enabled'), announced()); check(bool(announced()), 'dopo un riavvio il debug wireless si riaccende da solo')
say('--- riavviato con un codice, e mai sbloccato'); say(sh('locksettings set-pin 1234')); adb('reboot'); time.sleep(20)
for i in range(60):
    r = sh('getprop sys.boot_completed; getprop ro.serialno; settings get global device_name 2>&1; getprop ro.product.model', 8).replace('\n', ' | ')
    if i % 4 == 0 or r.startswith('1 '): say('risponde:', r)
    if r.startswith('1 ') and 'cmd:' not in r: break
    time.sleep(3)
time.sleep(5); say('app:', sh('pm path ' + JW), sh('pm path ' + HELPER), 'chiavi:', sh('getprop sys.user.0.ce_available; getprop ro.crypto.type').replace('\n', ' '))
d = Driver(); r = d.ask('state'); check('sealed=1' in r, 'riavviato e mai sbloccato: lo dice')
sh('input keyevent 224; wm dismiss-keyguard'); time.sleep(2); sh('input text 1234; input keyevent 66'); time.sleep(10)
r = d.ask('state'); check('sealed=0' in r and 'locked=0' in r, 'sbloccato: se ne accorge da solo'); r = d.ask('export'); check(r.startswith('ok /'), 'dopo lo sblocco: esportazione'); d.ask('close'); d.quit(); unlock()
say('ESITO:', 'tutto bene' if not fails else 'falliti: ' + '; '.join(fails))
