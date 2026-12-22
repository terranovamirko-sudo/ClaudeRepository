package android.app;
import android.accessibilityservice.AccessibilityServiceInfo;
public final class UiAutomation {
    public UiAutomation(android.os.Looper looper, IUiAutomationConnection connection) {}
    public void connect(int flags) {}
    public void disconnect() {}
    public AccessibilityServiceInfo getServiceInfo() { return null; }
    public void setServiceInfo(AccessibilityServiceInfo info) {}
    public android.util.SparseArray<java.util.List<android.view.accessibility.AccessibilityWindowInfo>> getWindowsOnAllDisplays() { return null; }
}
