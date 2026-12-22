package jwlsync;

import android.app.Application;
import android.app.Instrumentation;
import android.content.AttributionSource;
import android.content.Context;
import android.content.ContextWrapper;
import android.content.pm.ApplicationInfo;
import java.lang.reflect.Constructor;
import java.lang.reflect.Field;

/**
 * The context of the adb shell user, for code started with app_process instead of as an app.
 * The preparation of ActivityThread follows scrcpy (Workarounds.java and FakeContext.java,
 * Copyright (C) 2018 Genymobile, 2018-2026 Romain Vimont, Apache License 2.0).
 */
final class ShellContext extends ContextWrapper {
    static final String PACKAGE = "com.android.shell";
    private static final int SHELL_UID = 2000;

    private ShellContext(Context system) { super(system); }

    static ShellContext create() throws Exception {
        Class<?> threadClass = Class.forName("android.app.ActivityThread");
        Constructor<?> constructor = threadClass.getDeclaredConstructor();
        constructor.setAccessible(true);
        Object thread = constructor.newInstance();
        set(threadClass, thread, "sCurrentActivityThread", thread);
        set(threadClass, thread, "mSystemThread", true);
        try { // some Samsung phones read the configuration while they look up a display
            Class<?> controller = Class.forName("android.app.ConfigurationController");
            Constructor<?> c = controller.getDeclaredConstructor(Class.forName("android.app.ActivityThreadInternal"));
            c.setAccessible(true);
            set(threadClass, thread, "mConfigurationController", c.newInstance(thread));
        } catch (Throwable ignored) { }
        try {
            Class<?> dataClass = Class.forName("android.app.ActivityThread$AppBindData");
            Constructor<?> c = dataClass.getDeclaredConstructor();
            c.setAccessible(true);
            Object data = c.newInstance();
            ApplicationInfo info = new ApplicationInfo();
            info.packageName = PACKAGE;
            set(dataClass, data, "appInfo", info);
            set(threadClass, thread, "mBoundApplication", data);
        } catch (Throwable ignored) { }
        ShellContext context = new ShellContext((Context) threadClass.getDeclaredMethod("getSystemContext").invoke(thread));
        try {
            set(threadClass, thread, "mInitialApplication", Instrumentation.newApplication(Application.class, context));
        } catch (Throwable ignored) { }
        return context;
    }

    private static void set(Class<?> type, Object target, String field, Object value) throws Exception {
        Field f = type.getDeclaredField(field);
        f.setAccessible(true);
        f.set(target, value);
    }

    @Override public String getPackageName() { return PACKAGE; }
    public String getOpPackageName() { return PACKAGE; }
    public int getDeviceId() { return 0; }
    public AttributionSource getAttributionSource() { return new AttributionSource.Builder(SHELL_UID).setPackageName(PACKAGE).build(); }
    @Override public Context getApplicationContext() { return this; }
    @Override public Context createPackageContext(String name, int flags) { return this; }
}
