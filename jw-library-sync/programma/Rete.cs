using System;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading;

namespace JwSync
{
    /// <summary>
    /// Finds what other devices announce on the local network, by asking the service of Windows that already listens
    /// for it. If our own programs listened, the Windows firewall would ask the user for permission.
    /// </summary>
    public static class Network
    {
        delegate void Browsed(uint status, IntPtr context, IntPtr records);
        delegate void Resolved(uint status, IntPtr context, IntPtr instance);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Request
        {
            public uint Version, Interface;
            [MarshalAs(UnmanagedType.LPWStr)] public string Name;
            public IntPtr Callback, Context;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Record // the beginning of DNS_RECORDW: for a PTR record the data is a pointer to a name
        {
            public IntPtr Next, Name;
            public ushort Type, Length;
            public uint Flags, TimeToLive, Reserved;
            public IntPtr Data;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Instance // the beginning of DNS_SERVICE_INSTANCE
        {
            public IntPtr Name, Host, Address4, Address6;
            public ushort Port;
        }

        [DllImport("dnsapi.dll")] static extern uint DnsServiceBrowse(ref Request request, ref IntPtr cancel);
        [DllImport("dnsapi.dll")] static extern uint DnsServiceBrowseCancel(ref IntPtr cancel);
        [DllImport("dnsapi.dll")] static extern uint DnsServiceResolve(ref Request request, ref IntPtr cancel);
        [DllImport("dnsapi.dll")] static extern uint DnsServiceResolveCancel(ref IntPtr cancel);
        [DllImport("dnsapi.dll")] static extern void DnsServiceFreeInstance(IntPtr instance);
        [DllImport("dnsapi.dll")] static extern void DnsFree(IntPtr data, int type);

        const uint Pending = 9506;
        const ushort Pointer = 12;
        static readonly object one = new object();
        static readonly AutoResetEvent found = new AutoResetEvent(false);
        // Windows may still call these after a search has ended, so they are never thrown away
        static readonly Browsed browsed = OnBrowsed;
        static readonly Resolved resolved = OnResolved;
        static volatile string wanted, name, address;

        /// <summary>The address and port of the first service whose name begins this way, or null.</summary>
        /// <param name="service">For example "_adb-tls-connect._tcp".</param>
        public static string Find(string service, string beginning, int seconds)
        {
            lock (one)
            {
                wanted = beginning; name = null; address = null;
                IntPtr cancel = IntPtr.Zero;
                found.Reset();
                Request request = new Request { Version = 1, Name = service + ".local", Callback = Marshal.GetFunctionPointerForDelegate(browsed) };
                if (DnsServiceBrowse(ref request, ref cancel) != Pending) return null;
                found.WaitOne(seconds * 1000);
                DnsServiceBrowseCancel(ref cancel);
                if (name == null) return null;

                found.Reset();
                request = new Request { Version = 1, Name = name, Callback = Marshal.GetFunctionPointerForDelegate(resolved) };
                if (DnsServiceResolve(ref request, ref cancel) != Pending) return null;
                if (!found.WaitOne(seconds * 1000)) DnsServiceResolveCancel(ref cancel);
                return address;
            }
        }

        static void OnBrowsed(uint status, IntPtr context, IntPtr records)
        {
            if (records == IntPtr.Zero) return;
            for (IntPtr at = records; at != IntPtr.Zero;)
            {
                Record r = (Record)Marshal.PtrToStructure(at, typeof(Record));
                string target = r.Type == Pointer ? Marshal.PtrToStringUni(r.Data) : null;
                if (target != null && name == null && target.StartsWith(wanted, StringComparison.OrdinalIgnoreCase)) { name = target; found.Set(); }
                at = r.Next;
            }
            DnsFree(records, 1); // 1: a list of records
        }

        static void OnResolved(uint status, IntPtr context, IntPtr instance)
        {
            if (instance != IntPtr.Zero)
            {
                Instance i = (Instance)Marshal.PtrToStructure(instance, typeof(Instance));
                if (i.Address4 != IntPtr.Zero)
                {
                    byte[] ip = new byte[4];
                    Marshal.Copy(i.Address4, ip, 0, 4);
                    address = new IPAddress(ip) + ":" + i.Port;
                }
                DnsServiceFreeInstance(instance);
            }
            found.Set();
        }
    }
}
