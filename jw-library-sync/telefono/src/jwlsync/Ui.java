package jwlsync;

import android.accessibilityservice.AccessibilityServiceInfo;
import android.app.UiAutomation;
import android.app.UiAutomationConnection;
import android.os.HandlerThread;
import android.util.SparseArray;
import android.view.accessibility.AccessibilityNodeInfo;
import android.view.accessibility.AccessibilityWindowInfo;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashSet;
import java.util.List;
import java.util.Set;

/** Reads what is on a display and taps on it, the way a screen reader does. */
final class Ui {
    private final UiAutomation automation;
    private final HandlerThread thread = new HandlerThread("ui");

    Ui() {
        thread.start();
        automation = new UiAutomation(thread.getLooper(), new UiAutomationConnection());
        automation.connect(1); // FLAG_DONT_SUPPRESS_ACCESSIBILITY_SERVICES: leave the user's own services on
        AccessibilityServiceInfo info = automation.getServiceInfo();
        info.flags |= AccessibilityServiceInfo.FLAG_RETRIEVE_INTERACTIVE_WINDOWS
                | AccessibilityServiceInfo.FLAG_REPORT_VIEW_IDS
                | AccessibilityServiceInfo.FLAG_INCLUDE_NOT_IMPORTANT_VIEWS;
        automation.setServiceInfo(info);
    }

    void close() {
        try { automation.disconnect(); } catch (RuntimeException ignored) { }
        thread.quit();
    }

    /** Every node on the display, the front window first. */
    List<AccessibilityNodeInfo> nodes(int display) {
        List<AccessibilityNodeInfo> all = new ArrayList<>();
        List<AccessibilityWindowInfo> windows = automation.getWindowsOnAllDisplays().get(display);
        if (windows != null) for (AccessibilityWindowInfo window : windows) collect(window.getRoot(), all, 0);
        return all;
    }

    /** The app's nodes on every display except this one. */
    List<AccessibilityNodeInfo> elsewhere(int display, String pkg) {
        List<AccessibilityNodeInfo> all = new ArrayList<>();
        SparseArray<List<AccessibilityWindowInfo>> displays = automation.getWindowsOnAllDisplays();
        for (int i = 0; i < displays.size(); i++) {
            if (displays.keyAt(i) == display) continue;
            for (AccessibilityWindowInfo window : displays.valueAt(i)) {
                AccessibilityNodeInfo root = window.getRoot();
                if (root != null && root.getPackageName() != null && pkg.contentEquals(root.getPackageName())) collect(root, all, 0);
            }
        }
        return all;
    }

    private static void collect(AccessibilityNodeInfo node, List<AccessibilityNodeInfo> into, int depth) {
        if (node == null || depth > 60 || into.size() > 5000) return;
        into.add(node);
        for (int i = 0; i < node.getChildCount(); i++) collect(node.getChild(i), into, depth + 1);
    }

    static AccessibilityNodeInfo byId(List<AccessibilityNodeInfo> nodes, String pkg, String id) {
        String full = pkg + ":id/" + id;
        for (AccessibilityNodeInfo n : nodes) if (full.equals(n.getViewIdResourceName()) && n.isVisibleToUser()) return n;
        return null;
    }

    /** The node whose text, or description, is one of these. pkg may be null for any app. */
    static AccessibilityNodeInfo byText(List<AccessibilityNodeInfo> nodes, String pkg, Set<String> texts) {
        for (AccessibilityNodeInfo n : nodes) {
            if (pkg != null && !pkg.contentEquals(n.getPackageName() == null ? "" : n.getPackageName())) continue;
            if (n.isVisibleToUser() && (matches(n.getText(), texts) || matches(n.getContentDescription(), texts))) return n;
        }
        return null;
    }

    private static boolean matches(CharSequence text, Set<String> texts) { return text != null && texts.contains(text.toString().trim()); }

    static List<AccessibilityNodeInfo> without(List<AccessibilityNodeInfo> nodes, String pkg) {
        List<AccessibilityNodeInfo> rest = new ArrayList<>();
        for (AccessibilityNodeInfo n : nodes) if (n.getPackageName() != null && !pkg.contentEquals(n.getPackageName())) rest.add(n);
        return rest;
    }

    /** Taps the node, or the part of the screen that contains it and reacts to taps. */
    static boolean tap(AccessibilityNodeInfo node) {
        for (AccessibilityNodeInfo n = node; n != null; n = n.getParent())
            if (n.isClickable() && n.isEnabled()) return n.performAction(AccessibilityNodeInfo.ACTION_CLICK);
        return false;
    }

    static boolean scroll(List<AccessibilityNodeInfo> nodes, String notIn) {
        boolean moved = false;
        for (AccessibilityNodeInfo n : without(nodes, notIn))
            if (n.isScrollable())
                moved |= n.performAction(AccessibilityNodeInfo.ACTION_SCROLL_FORWARD);
        return moved;
    }

    private static final Set<String> HARMLESS = new HashSet<>(Arrays.asList("alertTitle", "message", "button1", "button2", "button3", "terms_of_use_title"));

    /** The structure of a screen, for diagnosis. Texts could be the user's notes or contacts: only those of messages and buttons are shown. */
    static String describe(List<AccessibilityNodeInfo> nodes) {
        StringBuilder out = new StringBuilder();
        for (AccessibilityNodeInfo n : nodes) {
            String id = n.getViewIdResourceName();
            if (id == null && n.getText() == null && n.getContentDescription() == null && !n.isClickable() && !n.isScrollable()) continue;
            boolean show = id != null && HARMLESS.contains(id.substring(id.indexOf('/') + 1));
            android.graphics.Rect r = new android.graphics.Rect();
            n.getBoundsInScreen(r);
            out.append(n.getPackageName()).append(' ').append(n.getClassName()).append(" id=").append(id).append(" t=").append(cut(n.getText(), show)).append(" d=").append(cut(n.getContentDescription(), show))
               .append(n.isClickable() ? " tap" : "").append(n.isScrollable() ? " scroll" : "").append(n.isVisibleToUser() ? "" : " hidden").append(' ').append(r.toShortString()).append('\n');
        }
        return out.toString();
    }

    private static String cut(CharSequence text, boolean show) {
        if (text == null) return "-";
        if (!show) return "(" + text.length() + ")";
        String s = text.toString().replace('\n', ' ');
        return s.length() > 100 ? s.substring(0, 100) + "…" : s;
    }
}
