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
    s = sh('uiautomator dump /data/local/tmp/ui.xml >/dev/null 2>&1; cat /data/local/tmp/ui.xml; rm -f /data/local/tmp/ui.xml')
    out = []
    for m in re.finditer(r'<node\b([^>]*)>', s):
        a = {k: html.unescape(v) for k, v in re.findall(r'([\w-]+)="([^"]*)"', m.group(1))}
        out.append(a)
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
    def __init__(self):
        apk = sh('pm path ' + HELPER).replace('package:', '')
        self.p = subprocess.Popen(['adb', '-e', 'shell', 'CLASSPATH=%s app_process / jwlsync.Driver 1' % apk], stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        self.q = queue.Queue(); threading.Thread(target=self.read, daemon=True).start()
        say('driver:', self.answer(40))
    def read(self):
        for l in self.p.stdout:
            l = l.decode('utf-8', 'replace').rstrip(); print('      |', l, flush=True)
            if l.startswith(('ok ', 'error ', 'ready ')): self.q.put(l)
        self.q.put('fine')
    def answer(self, t):
        try: return self.q.get(timeout=t)
        except queue.Empty: return 'nessuna risposta'
    def ask(self, c, t=150):
        s = time.time(); self.p.stdin.write((c + '\n').encode()); self.p.stdin.flush(); r = self.answer(t); say(c, '->', r, '(%.0f s)' % (time.time() - s)); return r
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
say('JW Library:', adb('install', '-g', 'jw.apk', t=240)); say('aiuto:', adb('install', '-r', sys.argv[1], t=120))
sh('input keyevent 224; wm dismiss-keyguard; am start -n %s/.MainActivity' % JW)
for i in range(30):
    n = ui()
    if find(n, 'terms_of_use_accept_button'): break
    if i % 5 == 4: show(n, 12); sh('am start -n %s/.MainActivity' % JW)
    time.sleep(2)
for i in range(40):
    a = find(ui(), 'terms_of_use_accept_button')
    if not a: break
    if a.get('enabled') == 'true': tap(a); say('condizioni accettate'); time.sleep(3); continue
    w = find(ui(), 'terms_of_use_web_app')
    if w: x1, y1, x2, y2 = map(int, re.findall(r'-?\d+', w['bounds'])); [sh('input swipe %d %d %d %d 80' % ((x1 + x2) // 2, y2 - 20, (x1 + x2) // 2, y1 + 20)) for _ in range(4)]
wait_tap('button2', t=30); wait_tap('nav_personal_study'); time.sleep(3); show(ui(), 30)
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

say('--- telefono bloccato con un codice e schermo spento')
say(sh('locksettings set-pin 1234')); sh('svc power stayon false; input keyevent 223'); time.sleep(6); say(sh('dumpsys power | grep -m1 mWakefulness=; dumpsys window | grep -m1 -E "mDreamingLockscreen|isKeyguardShowing"'))
d = Driver(); r = d.ask('export'); check(r.startswith('ok /'), 'esportazione a telefono bloccato')
if r.startswith('ok /') and os.path.exists('b.jwlibrary'): push('b.jwlibrary'); check(d.ask('restore') == 'ok restored', 'ripristino a telefono bloccato')
d.ask('close'); time.sleep(2); d.quit(); say(sh('dumpsys power | grep -m1 mWakefulness=')); say(sh('locksettings clear --old 1234')); sh('input keyevent 224; wm dismiss-keyguard; input keyevent 82')

say('--- debug wireless'); time.sleep(3)
say('wifi:', sh('cmd wifi status | head -4')); sh('settings put global adb_wifi_enabled 1'); time.sleep(5); n = ui(); show(n, 20)
a = find(n, text='sempre|always')
if a: tap(a); time.sleep(1)
a = find(ui(), 'button1') or find(ui(), text='^consenti$|^allow$')
if a: tap(a); time.sleep(4)
port = sh('getprop service.adb.tls.port'); say('attivo:', sh('settings get global adb_wifi_enabled'), 'porta:', port, 'chiavi:', sh('ls -la /data/misc/adb 2>&1 | head -5'))
say(adb('mdns', 'services'))
if port.isdigit() and port != '0':
    say(adb('forward', 'tcp:16000', 'tcp:' + port)); r = adb('connect', '127.0.0.1:16000'); say('connessione:', r); time.sleep(2)
    say(subprocess.run(['adb', 'devices'], capture_output=True).stdout.decode()); r = subprocess.run(['adb', '-s', '127.0.0.1:16000', 'shell', 'echo ciao'], capture_output=True).stdout.decode(); check('ciao' in r, 'collegamento senza cavo e senza codice')
say('ESITO:', 'tutto bene' if not fails else 'falliti: ' + '; '.join(fails))
