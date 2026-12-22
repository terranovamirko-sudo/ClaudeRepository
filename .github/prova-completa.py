# Temporary: what the user does on the phone, for the complete test.
import sys
src = open('.github/prova-android.py', encoding='utf-8').read()
exec(src[:src.index("say('Android'")])
sys.stdout.reconfigure(encoding='utf-8')
def study():
    sh('input keyevent 224; wm dismiss-keyguard; am start -n %s/.MainActivity' % JW); time.sleep(3); wait_tap('nav_personal_study', t=150); time.sleep(4)
def texts(): return [a['text'] for a in ui() if a.get('text') and a.get('package') == JW]
what, words = sys.argv[1], ' '.join(sys.argv[2:])
if what == 'prepara':
    part = src[src.index("sh('settings put global window_animation_scale"):src.index("sh('input keyevent 3'); time.sleep(4)")]
    part = part[:part.index("if os.environ.get('LINGUA')")] + part[part.index("say('JW Library:'"):]
    part = part.replace("; say('aiuto:', adb('install', '-r', sys.argv[1], t=120))", '')
    part = part.replace("say('JW Library:', adb('install', '-g', 'jw.apk', t=240))", 'install()')
    def install():
        for i in range(8): # at the beginning the phone can still be busy
            if 'package:' in sh('pm path ' + JW): return
            r = adb('install', '-g', 'jw.apk', t=400); say('JW Library:', r)
            if 'Success' in r: return
            time.sleep(20)
    say('Android', sh('getprop ro.build.version.release'), 'API', sh('getprop ro.build.version.sdk'), sh('getprop ro.build.fingerprint')); exec(part); check(find(ui(), 'nav_personal_study') is not None, 'JW Library pronta sul telefono'); sh('input keyevent 3')
elif what == 'scrivi':
    study(); wait_tap(text='^add note$'); time.sleep(2)
    for i in range(40):
        a = [a for a in ui() if a.get('class', '').endswith('EditText') and a.get('text') == 'Note']
        if a: break
        time.sleep(1)
    tap(a[0]); time.sleep(1); sh("input text '%s'" % words.replace(' ', '%s')); time.sleep(3); say('scritta:', words in texts()); wait_tap('modal_close'); time.sleep(2); say('elenco:', texts()); sh('input keyevent 3')
elif what == 'mostra':
    study(); t = []
    for i in range(6):
        t = texts()
        if any(words in x for x in t): break
        time.sleep(2)
    say('sul telefono si legge:', t); sh('input keyevent 3'); check(any(words in x for x in t), 'la vera app del telefono mostra «%s»' % words)
elif what == 'togli': # swiped away from the recent apps
    sh('input keyevent 187'); time.sleep(3); w, h = map(int, re.findall(r'(\d+)x(\d+)', sh('wm size'))[-1]); sh('input swipe %d %d %d %d 120' % (w // 2, h // 2, w // 2, 20)); time.sleep(2); say('app recenti:', sh('dumpsys activity recents | grep -E "realActivity=.*jwlibrary|Recent #0" | head -4') or 'nessuna'); sh('input keyevent 3')
elif what == 'blocca': say(sh('locksettings set-pin 1234')); sh('svc power stayon false; input keyevent 223'); time.sleep(4); say('schermo:', sh('dumpsys power | grep mWakefulness='))
elif what == 'sblocca': say('schermo:', sh('dumpsys power | grep mWakefulness=')); say(sh('locksettings clear --old 1234')); sh('input keyevent 224; wm dismiss-keyguard; input keyevent 82; svc power stayon true'); time.sleep(3)
sys.exit(1 if fails else 0)
