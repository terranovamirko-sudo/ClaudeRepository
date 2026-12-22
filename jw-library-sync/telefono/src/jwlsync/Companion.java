package jwlsync;

import android.companion.virtual.IVirtualDeviceManager;
import android.companion.virtual.VirtualDeviceManager;
import android.companion.virtual.VirtualDeviceParams;
import android.content.Context;
import android.hardware.display.VirtualDisplay;
import android.hardware.display.VirtualDisplayConfig;
import android.os.ServiceManager;
import android.view.Surface;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/**
 * A hidden display that goes on working while the phone is locked. Since Android 17 an ordinary one goes to sleep with
 * the phone, unless it belongs to a "virtual device", as those of a car or of a computer that shows the phone's apps.
 * Such a device needs an association with a companion, which here is an invented one and only lasts for one synchronization.
 * (That this is the way out was found by the authors of MotoDeck and NectarLink.)
 */
final class Companion {
    private static final String ADDRESS = "02:00:00:4a:57:4c", PROFILE = "android.app.role.COMPANION_DEVICE_APP_STREAMING";
    private static final int ALWAYS_UNLOCKED = 1; // VirtualDeviceParams.LOCK_STATE_ALWAYS_UNLOCKED

    private final VirtualDeviceManager.VirtualDevice device;

    Companion(Context context) throws Exception {
        VirtualDeviceManager manager = new VirtualDeviceManager(IVirtualDeviceManager.Stub.asInterface(ServiceManager.getService("virtualdevice")), context);
        VirtualDeviceParams params = new VirtualDeviceParams.Builder().setLockState(ALWAYS_UNLOCKED).setName("Sincronizzazione").build();
        try { device = manager.createVirtualDevice(associate(), params); }
        catch (Exception | LinkageError e) { forget(); throw e; }
    }

    VirtualDisplay createDisplay(String name, int width, int height, int dpi, Surface surface, int flags) {
        return device.createVirtualDisplay(new VirtualDisplayConfig.Builder(name, width, height, dpi).setSurface(surface).setFlags(flags).build(), null, null);
    }

    void close() {
        try { device.close(); } catch (RuntimeException ignored) { }
        forget();
    }

    private static int associate() throws Exception {
        int id = find();
        if (id >= 0) return id; // left by a synchronization that was cut off
        String answer = Driver.sh("cmd", "companiondevice", "associate", "0", ShellContext.PACKAGE, ADDRESS, PROFILE);
        for (int i = 0; i < 30; i++, Thread.sleep(100)) if ((id = find()) >= 0) return id;
        throw new IllegalStateException("no association: " + answer);
    }

    /** The number of our association, or -1. Every phone maker prints the list in its own way. */
    private static int find() throws Exception {
        for (String line : Driver.sh("cmd", "companiondevice", "list", "0").split("\n")) {
            int at = line.toLowerCase().indexOf(ADDRESS);
            if (at < 0) continue;
            Matcher named = Pattern.compile("\\bm?[Ii]d=(\\d+)").matcher(line), alone = Pattern.compile("(?<![\\w:.=])(\\d+)(?![\\w:.])").matcher(line);
            if (named.find()) return Integer.parseInt(named.group(1));
            if (alone.find()) return Integer.parseInt(alone.group(1));
        }
        return -1;
    }

    static void forget() {
        try { Driver.sh("cmd", "companiondevice", "disassociate", "0", ShellContext.PACKAGE, ADDRESS); } catch (Exception ignored) { }
    }
}
