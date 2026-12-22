package jwlsync;

import android.app.ActivityManager;
import android.app.usage.UsageEvents;
import android.app.usage.UsageStats;
import android.app.usage.UsageStatsManager;
import android.content.Context;
import android.content.Intent;
import android.content.res.Configuration;
import android.content.res.Resources;
import android.graphics.PixelFormat;
import android.hardware.display.DisplayManager;
import android.hardware.display.VirtualDisplay;
import android.media.Image;
import android.media.ImageReader;
import android.os.Build;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.Looper;
import android.os.PowerManager;
import android.os.ServiceManager;
import android.os.UserManager;
import android.view.IWindowManager;
import android.view.accessibility.AccessibilityNodeInfo;
import java.io.BufferedReader;
import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.PrintStream;
import java.io.RandomAccessFile;
import java.lang.reflect.Constructor;
import java.util.Arrays;
import java.util.Collections;
import java.util.HashSet;
import java.util.List;
import java.util.Locale;
import java.util.Set;
import java.util.concurrent.BlockingQueue;
import java.util.concurrent.LinkedBlockingQueue;

/**
 * Runs on the phone as the adb shell user, started by the PC with app_process. It opens JW Library
 * on a hidden display and uses the app's own "Create backup" and "Restore backup" commands, so the
 * phone's screen stays free and the app's private files are never touched.
 *
 * It reads one command per line and answers with one line that starts with "ok" or "error". In
 * between it can write "step ..." and the contents of the hidden display, for diagnosis, and it
 * writes "state ..." whenever JW Library is opened or left, or the phone is locked or unlocked.
 */
public final class Driver {
    private static final String JW = "org.jw.jwlibrary.mobile";
    private static final String HELPER = "jwlsync.helper", HELPER_LABEL = "Sincronizza con il PC";
    static final String DISPLAY = "Sincronizzazione"; // the name of the hidden display
    /** Where our helper app puts the backups that JW Library shares with it: on the hidden display, or by the user's hand. */
    private static final File RECEIVED = new File("/sdcard/Android/data/" + HELPER + "/files/ricevuto.jwlibrary"), SHARED = new File(RECEIVED.getParent(), "condiviso.jwlibrary");
    /** Where the PC puts an archive for JW Library: the only folder that both the shell and the app can use. */
    private static final File RETURN = new File("/sdcard/Android/data/" + JW + "/files/sincronizza/ritorno.jwlibrary");
    /** Some share sheets show only a few apps until this is tapped. */
    private static final Set<String> MORE = new HashSet<>(Arrays.asList("Altro", "Altre app", "Mostra tutto", "More", "More apps", "Show all"));
    private static final int WIDTH = 720, HEIGHT = 1600, DPI = 280;

    /** A step that could not be completed. The code tells the PC what to do. */
    private static final class Stop extends Exception {
        final String code;
        Stop(String code, String message) { super(message); this.code = code; }
    }

    private final PrintStream out;
    private final Context context;
    private final HandlerThread images = new HandlerThread("images");
    private Ui ui;
    private ImageReader reader;
    private VirtualDisplay display;
    private Companion companion;
    private PowerManager.WakeLock awake, lit;
    private volatile boolean busy, alone; // alone: the PC is gone
    private final BlockingQueue<String> commands = new LinkedBlockingQueue<>();
    private final Set<String> open = new HashSet<>(); // JW Library's activities now on the screen
    private final Set<String> told = Collections.synchronizedSet(new HashSet<String>());
    private long eventsUntil, used, launched;
    private long usedWhenTaken; // the value of "used" when a backup shared by hand was taken, 0 if none was
    private long pace = 1; // waiting times are multiplied by this on slow test machines
    private long hold = 0; // for tests: wait this long before confirming a restore
    private boolean plain = Build.VERSION.SDK_INT < 37; // an ordinary hidden display is enough, or is all that this phone allows

    private Driver(PrintStream out) throws Exception {
        this.out = out;
        this.context = ShellContext.create();
        images.start();
    }

    public static void main(String[] args) throws Exception {
        PrintStream out = new PrintStream(System.out, true, "UTF-8");
        Looper.prepareMainLooper();
        final Driver driver = new Driver(out);
        if (args.length > 0) driver.pace = Long.parseLong(args[0]);
        if (args.length > 1) driver.hold = Long.parseLong(args[1]);
        if (args.length > 2 && args[2].equals("plain")) driver.plain = true; // for tests
        // If the connection was cut off, the one before may still be finishing a restore
        try { new RandomAccessFile("/data/local/tmp/jwlsync.lock", "rw").getChannel().lock(); } catch (IOException e) { driver.tell(e); }
        out.println("ready android=" + Build.VERSION.SDK_INT + " model=" + Build.MODEL);
        for (final boolean watcher : new boolean[] { true, false }) {
            Thread thread = new Thread() { @Override public void run() { if (watcher) driver.watch(); else driver.listen(); } };
            thread.setDaemon(true);
            thread.start();
        }
        try {
            for (String command; !(command = driver.commands.take()).equals("quit"); ) {
                driver.busy = true;
                try {
                    out.println("ok " + driver.run(command));
                } catch (Stop e) {
                    out.println("error " + e.code + " " + e.getMessage());
                } catch (Throwable e) {
                    e.printStackTrace(out);
                    out.println("error unexpected " + e);
                }
                driver.busy = driver.display != null;
            }
        } finally {
            driver.close();
        }
        System.exit(0);
    }

    private String run(String command) throws Exception {
        switch (command) {
            case "state": return state();
            case "export": return export();
            case "received": state(); usedWhenTaken = used; return size(SHARED);
            case "restore": return restore();
            case "close": close(); if (usedWhenTaken != 0) SHARED.delete(); usedWhenTaken = 0; return "closed";
            case "dump": open(); out.print(Ui.describe(ui.nodes(displayId()))); return "dump";
            default: throw new Stop("unknown-command", command);
        }
    }

    private void listen() {
        try {
            BufferedReader in = new BufferedReader(new InputStreamReader(System.in, "UTF-8"));
            for (String line; (line = in.readLine()) != null; ) if (!line.trim().isEmpty()) commands.add(line.trim());
        } catch (IOException ignored) { }
        alone = true;
        commands.add("quit");
    }

    // ---- hidden display -------------------------------------------------------------------------

    private void open() throws Exception {
        if (display != null) return;
        PowerManager power = (PowerManager) context.getSystemService(Context.POWER_SERVICE);
        awake = power.newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "jwlsync:sync");
        awake.acquire(5 * 60 * 1000L * pace);
        reader = ImageReader.newInstance(WIDTH, HEIGHT, PixelFormat.RGBA_8888, 3);
        reader.setOnImageAvailableListener(new ImageReader.OnImageAvailableListener() {
            @Override public void onImageAvailable(ImageReader r) {
                Image image = r.acquireLatestImage();
                if (image != null) image.close();
            }
        }, new Handler(images.getLooper()));
        // Hidden constants of DisplayManager, combined as scrcpy does for its own virtual displays
        int flags = DisplayManager.VIRTUAL_DISPLAY_FLAG_PUBLIC | DisplayManager.VIRTUAL_DISPLAY_FLAG_PRESENTATION
                | DisplayManager.VIRTUAL_DISPLAY_FLAG_OWN_CONTENT_ONLY
                | 1 << 6 // SUPPORTS_TOUCH
                | 1 << 8; // DESTROY_CONTENT_ON_REMOVAL: the app must not jump onto the phone's screen when we finish
        if (Build.VERSION.SDK_INT >= 33) flags |= 1 << 10 // TRUSTED
                | 1 << 11 // OWN_DISPLAY_GROUP
                | 1 << 12 // ALWAYS_UNLOCKED
                | 1 << 13; // TOUCH_FEEDBACK_DISABLED
        if (Build.VERSION.SDK_INT >= 34) flags |= 1 << 14 // OWN_FOCUS: do not take the keyboard away from the phone's screen
                | 1 << 15; // DEVICE_DISPLAY_GROUP
        if (!plain) try {
            companion = new Companion(context);
            display = companion.createDisplay(DISPLAY, WIDTH, HEIGHT, DPI, reader.getSurface(), flags & ~(1 << 11)); // it is in the group of its device
        } catch (Exception | LinkageError e) { tell(e); }
        if (display == null) {
            plain = true;
            if (companion != null) { companion.close(); companion = null; }
            Constructor<DisplayManager> constructor = DisplayManager.class.getDeclaredConstructor(Context.class);
            constructor.setAccessible(true);
            display = constructor.newInstance(context).createVirtualDisplay(DISPLAY, WIDTH, HEIGHT, DPI, reader.getSurface(), flags);
        }
        if (display == null) throw new Stop("no-display", "createVirtualDisplay returned null");
        step("display " + displayId() + (companion == null ? "" : " always unlocked"));
        try { // as the phone's own screen, the hidden one goes to sleep if nobody touches it: after ten seconds, if the phone is locked
            lit = (PowerManager.WakeLock) PowerManager.class.getMethod("newWakeLock", int.class, String.class, int.class)
                    .invoke(power, PowerManager.SCREEN_DIM_WAKE_LOCK, "jwlsync:display", displayId());
            lit.acquire(5 * 60 * 1000L * pace);
        } catch (Exception e) { tell(e); }
        ui = new Ui();
    }

    private void close() {
        // If the display disappeared while the app is still starting, its page would appear on the phone's screen
        try { while (ui != null && System.currentTimeMillis() < launched + 15000 * pace && ui.nodes(displayId()).size() < 10) Thread.sleep(250); } catch (InterruptedException ignored) { }
        RECEIVED.delete();
        RETURN.delete();
        if (ui != null) { ui.close(); ui = null; }
        if (display != null) { display.release(); display = null; }
        if (companion != null) { companion.close(); companion = null; }
        if (reader != null) { reader.close(); reader = null; }
        for (PowerManager.WakeLock lock : new PowerManager.WakeLock[] { lit, awake }) if (lock != null && lock.isHeld()) lock.release();
        lit = awake = null;
    }

    private int displayId() { return display.getDisplay().getDisplayId(); }

    // ---- what the user is doing -----------------------------------------------------------------

    /** Sleeps without keeping the phone awake, so it costs nothing while the phone is asleep. */
    private void watch() {
        String last = "";
        try {
            for (String now = ""; ; Thread.sleep(now.contains(" screen=0 ") ? 10000 : 3000)) {
                if (busy) continue;
                try {
                    now = state();
                    String news = now.substring(now.indexOf(' '));
                    if (!news.equals(last) && !busy) out.println("state " + now);
                    last = news;
                } catch (RuntimeException e) { tell(e); }
            }
        } catch (InterruptedException ignored) { }
    }

    /** Whether JW Library is on the phone's screen and when it last was. Times are the phone's own. */
    private synchronized String state() {
        long now = System.currentTimeMillis();
        if (!((UserManager) context.getSystemService(Context.USER_SERVICE)).isUserUnlocked()) // it was turned on, and until its owner unlocks it nothing is known about the apps
            return "now=" + now + " used=0 in-use=0 closed=0 screen=" + (isOn() ? 1 : 0) + " locked=1 sealed=1 received=0";
        UsageStatsManager usage = (UsageStatsManager) context.getSystemService("usagestats");
        if (eventsUntil == 0) {
            UsageStats stats = usage.queryAndAggregateUsageStats(now - 90L * 24 * 3600 * 1000, now).get(JW);
            if (stats != null) used = stats.getLastTimeUsed();
            eventsUntil = now - 24 * 3600 * 1000L;
        }
        UsageEvents events = usage.queryEvents(eventsUntil, now + 1000);
        UsageEvents.Event e = new UsageEvents.Event();
        while (events.hasNextEvent()) {
            events.getNextEvent(e);
            int type = e.getEventType();
            if (type == 26 || type == 27) open.clear(); // the phone was turned off or on
            if (!JW.equals(e.getPackageName()) || e.getTimeStamp() < eventsUntil) continue;
            boolean opened = type == UsageEvents.Event.MOVE_TO_FOREGROUND, left = type == UsageEvents.Event.MOVE_TO_BACKGROUND;
            if (opened) open.add(e.getClassName());
            if (left || type == 23 || type == 24) open.remove(e.getClassName()); // 23, 24: stopped, destroyed, which can come much later
            if (opened || left) used = Math.max(used, e.getTimeStamp());
        }
        eventsUntil = now - 5000; // events can be recorded a little late
        return "now=" + now + " used=" + used + " in-use=" + (open.isEmpty() ? 0 : 1) + " closed=" + (open.isEmpty() && !isRecent() ? 1 : 0)
                + " screen=" + (isOn() ? 1 : 0) + " locked=" + (isLocked() ? 1 : 0) + " sealed=0 received=" + SHARED.lastModified();
    }

    /** Whether JW Library is among the recent apps, so that the user can go back to the page that was open. */
    private boolean isRecent() {
        try {
            for (ActivityManager.RecentTaskInfo task : ((ActivityManager) context.getSystemService(Context.ACTIVITY_SERVICE)).getRecentTasks(100, 0))
                if (task.baseIntent.getComponent() != null && JW.equals(task.baseIntent.getComponent().getPackageName())) return true;
            return false;
        } catch (RuntimeException e) { return true; } // not known: be careful
    }

    /** Whether the lock screen is there. (KeyguardManager would say it too, but since Android 17 only apps can use it.) */
    private boolean isLocked() {
        try { return IWindowManager.Stub.asInterface(ServiceManager.getService("window")).isKeyguardLocked(); }
        catch (Exception | LinkageError e) { tell(e); return !isOn(); }
    }

    private boolean isOn() { return ((PowerManager) context.getSystemService(Context.POWER_SERVICE)).isInteractive(); }

    /** Whether the hidden display is an ordinary one, and the phone is locked. Since Android 17 it then shows nothing. */
    private boolean isDark() { return companion == null && (!isOn() || isLocked()); }

    /** Writes a problem down the first time that it happens. */
    private void tell(Throwable e) { if (told.add(String.valueOf(e))) e.printStackTrace(out); }

    /** Whether JW Library is on the hidden display. */
    private boolean isHere() {
        for (AccessibilityNodeInfo n : ui.nodes(displayId())) if (n.getPackageName() != null && JW.contentEquals(n.getPackageName())) return true;
        return false;
    }

    private void leaveUserAlone() throws Exception {
        if (state().contains(" in-use=1 ")) throw new Stop("in-use", "JW Library is open on the phone");
        String sessions = sh("dumpsys", "media_session");
        for (int at = sessions.indexOf("package=" + JW); at >= 0; at = sessions.indexOf("package=" + JW, at + 1)) {
            int end = sessions.indexOf("package=", at + 8);
            String session = sessions.substring(at, end < 0 ? sessions.length() : end);
            if (session.contains("state=3,") || session.contains("state=PLAYING")) throw new Stop("in-use", "JW Library is playing");
        }
    }

    // ---- commands -------------------------------------------------------------------------------

    /** Makes the app create a backup and share it with our helper app. */
    private String export() throws Exception {
        if (display == null) leaveUserAlone();
        open();
        try { return backup(); }
        catch (Stop e) {
            if (companion == null || !e.code.startsWith("no-")) throw e;
            step("once more with an ordinary display, after " + e.code + " " + e.getMessage());
            plain = true;
            close();
            open();
            return backup();
        }
    }

    private String backup() throws Exception {
        if (isDark() && Build.VERSION.SDK_INT >= 37) throw new Stop("locked", "this phone does not show the app while it is locked");
        RECEIVED.delete();
        Set<String> create = texts("action_backup_create"), label = Collections.singleton(HELPER_LABEL);
        launch();
        AccessibilityNodeInfo item, found;
        long known = System.currentTimeMillis();
        for (long end = deadline(45); ; ) {
            List<AccessibilityNodeInfo> nodes = look();
            if ((item = Ui.byText(nodes, JW, create)) != null) break;
            if (Ui.byId(nodes, JW, "terms_of_use_title") != null) throw new Stop("terms", "JW Library is waiting for the user to accept its terms");
            if ((found = Ui.byId(nodes, JW, "action_backup_restore")) != null) tap("menu", found);
            else if ((found = Ui.byId(nodes, JW, "nav_personal_study")) != null) tap("personal-study", found);
            else if (System.currentTimeMillis() - known > 5000 * pace) { // an open note, a message, a page without the menu
                if (nodes.isEmpty()) launch();
                else step("back " + sh("input", "-d", "" + displayId(), "keyevent", "4"));
                known = System.currentTimeMillis();
            }
            if (found != null) known = System.currentTimeMillis();
            next(end, "no-menu", "the backup command was not found");
        }
        tap("create", item);
        int scrolls = 0;
        for (long end = deadline(40); !RECEIVED.exists(); ) { // with a single possible target Android skips the share sheet
            List<AccessibilityNodeInfo> nodes = look();
            if ((found = Ui.byText(nodes, null, label)) != null) { tap("share", found); break; }
            if (scrolls < 30 && Ui.scroll(nodes, JW)) step("scroll " + ++scrolls);
            else if ((found = Ui.byText(Ui.without(nodes, JW), null, MORE)) != null) tap("more", found);
            next(end, "no-share", "our entry was not found in the share sheet");
        }
        for (long end = deadline(40); !RECEIVED.exists(); ) next(end, "no-file", "the backup did not arrive");
        return size(RECEIVED);
    }

    private static String size(File file) { return file.getPath() + " " + file.length(); }

    /** Makes the app replace its data with the archive that the PC has put in the RETURN folder. */
    private String restore() throws Exception {
        Set<String> done = texts("message_restore_successful"), failed = texts("message_restore_failed");
        if (display == null) { // the backup was shared by hand
            leaveUserAlone();
            if (used != usedWhenTaken) throw new Stop("moved", "JW Library was used after the backup");
            open();
        } else { // the app must still be here: if the user has opened it in the meantime there may be a new note
            look();
            for (long end = deadline(8); !isHere(); look()) next(end, "moved", "JW Library is no longer on the hidden display");
        }
        step("open " + sh("cmd", "activity", "start-activity", "--display", "" + displayId(), "-a", Intent.ACTION_VIEW,
                "-d", "file://" + RETURN, "-t", "application/octet-stream", "-n", JW + "/.activity.SiloContainer").replace('\n', ' '));
        AccessibilityNodeInfo found;
        for (long end = deadline(40); ; ) {
            List<AccessibilityNodeInfo> nodes = look();
            if (Ui.byText(nodes, JW, failed) != null) throw new Stop("refused", "JW Library did not accept the archive");
            if (Ui.byId(nodes, JW, "restore_confirmation_title") != null && (found = Ui.byId(nodes, "android", "button1")) != null) break;
            next(end, "no-dialog", "the restore request did not appear");
        }
        if (hold > 0) { step("hold"); Thread.sleep(hold); look(); }
        tap("restore", found);
        long back = 0; // since when the app has been showing one of its pages again
        for (long end = deadline(90); ; ) {
            List<AccessibilityNodeInfo> nodes = ui.nodes(displayId());
            nodes.addAll(ui.elsewhere(displayId(), JW)); // from here on it cannot be stopped, wherever the app is
            boolean good = Ui.byText(nodes, JW, done) != null;
            if (!good && Ui.byText(nodes, JW, failed) == null) {
                alone = false;
                if (Ui.byId(nodes, JW, "restoring_progress") != null) end = deadline(90); // it is still at work
                if (Ui.byId(nodes, JW, "nav_personal_study") == null) back = 0;
                else if (back == 0) back = System.currentTimeMillis();
                else if (System.currentTimeMillis() - back > 8000 * pace) throw new Stop("no-result", "the app did not say how the restore ended");
                next(end, "no-result", "the restore did not finish");
                continue;
            }
            if ((found = Ui.byId(nodes, "android", "button2")) != null) tap("dismiss", found);
            if (!good) throw new Stop("failed", "JW Library could not restore the archive");
            return "restored";
        }
    }

    // ---- helpers --------------------------------------------------------------------------------

    private void launch() throws Exception {
        Intent start = context.getPackageManager().getLaunchIntentForPackage(JW);
        if (start == null) throw new Stop("no-app", "JW Library is not installed");
        look();
        launched = System.currentTimeMillis();
        step("start " + sh("cmd", "activity", "start-activity", "--display", "" + displayId(), "-a", Intent.ACTION_MAIN, "-c", Intent.CATEGORY_LAUNCHER,
                "-n", start.getComponent().flattenToShortString()).replace('\n', ' '));
    }

    /** A text of the app in all its languages, so that the phone's language does not matter. */
    private Set<String> texts(String name) throws Exception {
        Resources res = context.getPackageManager().getResourcesForApplication(JW);
        int id = res.getIdentifier(name, "string", JW);
        if (id == 0) throw new Stop("app-changed", "text not found: " + name);
        Set<String> texts = new HashSet<>();
        Configuration original = new Configuration(res.getConfiguration());
        for (String locale : res.getAssets().getLocales()) {
            Configuration c = new Configuration(original);
            c.setLocale(Locale.forLanguageTag(locale));
            res.updateConfiguration(c, null);
            texts.add(res.getString(id).trim());
        }
        res.updateConfiguration(original, null);
        texts.add(res.getString(id).trim());
        return texts;
    }

    /**
     * What is on the hidden display now. If the user has opened JW Library on the phone's own screen the work
     * stops here, and a restore that was waiting for confirmation is cancelled: they may be writing a new note.
     */
    private List<AccessibilityNodeInfo> look() throws Exception {
        List<AccessibilityNodeInfo> user = ui.elsewhere(displayId(), JW);
        if (user.isEmpty()) return ui.nodes(displayId());
        AccessibilityNodeInfo cancel = Ui.byId(user, "android", "button2");
        if (cancel != null && Ui.byId(user, JW, "restore_confirmation_title") != null) tap("cancel", cancel);
        throw new Stop("in-use", "JW Library was opened on the phone");
    }

    private void tap(String name, AccessibilityNodeInfo node) throws Exception {
        step(name + (Ui.tap(node) ? "" : " (no reaction)"));
        Thread.sleep(600);
    }

    private void next(long end, String code, String message) throws Exception {
        if (alone) throw new Stop("gone", "the PC is gone");
        if (System.currentTimeMillis() > end) {
            List<AccessibilityNodeInfo> nodes = ui.nodes(displayId());
            out.print(Ui.describe(nodes));
            throw new Stop(nodes.isEmpty() && isDark() ? "locked" : code, message);
        }
        Thread.sleep(250);
    }

    private long deadline(int seconds) { return System.currentTimeMillis() + seconds * 1000L * pace; }
    private void step(String text) { out.println("step " + text); }

    static String sh(String... command) throws IOException, InterruptedException {
        Process p = new ProcessBuilder(command).redirectErrorStream(true).start();
        p.getOutputStream().close();
        ByteArrayOutputStream all = new ByteArrayOutputStream();
        InputStream in = p.getInputStream();
        byte[] b = new byte[4096];
        for (int n; (n = in.read(b)) > 0; ) all.write(b, 0, n);
        p.waitFor();
        return all.toString("UTF-8").trim();
    }
}
