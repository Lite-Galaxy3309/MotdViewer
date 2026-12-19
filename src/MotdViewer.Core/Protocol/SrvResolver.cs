using System.Net;
using System.Runtime.InteropServices;

namespace MotdViewer.Core.Protocol;

/// <summary>
/// Resolves "_minecraft._tcp.&lt;host&gt;" SRV records so "play.example.com" works
/// even when the server listens on a non-default port. Uses the Windows resolver
/// through DnsQuery_W (no extra NuGet dependency).
/// </summary>
public static class SrvResolver
{
    private const ushort DnsTypeSrv = 33;
    private const uint DnsQueryStandard = 0x0000;
    private const uint DnsQueryBypassCache = 0x0008;

    [DllImport("dnsapi.dll", EntryPoint = "DnsQuery_W", CharSet = CharSet.Unicode)]
    private static extern int DnsQuery(
        string name,
        ushort type,
        uint options,
        IntPtr extra,
        out IntPtr results,
        IntPtr reserved);

    [DllImport("dnsapi.dll")]
    private static extern void DnsRecordListFree(IntPtr records, int flags);

    /// <summary>DNS_RECORDW header shared by every record type.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct DnsRecordHeader
    {
        public IntPtr Next;
        public IntPtr Name;
        public ushort Type;
        public ushort DataLength;
        public uint Flags;
        public uint Ttl;
        public uint Reserved;
    }

    /// <summary>
    /// DNS_SRV_DATAW. Note that Windows puts the target string pointer FIRST
    /// (unlike the wire order of RFC 2782), and that it is a relative name
    /// ("hogehoge.mcserver.com"), not a NUL-terminated absolute one.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct DnsSrvData
    {
        public IntPtr NameTarget;
        public ushort Priority;
        public ushort Weight;
        public ushort Port;
        public ushort Pad;
    }

    /// <summary>
    /// Returns the highest-priority SRV targets for a Minecraft host, or an empty
    /// list when no usable record exists.
    /// </summary>
    public static IReadOnlyList<(string Target, ushort Port)> Resolve(string host, TimeSpan? timeout = null)
    {
        var cleanHost = (host ?? string.Empty).Trim().Trim('[', ']');
        if (cleanHost.Length == 0 || IPAddress.TryParse(cleanHost, out _))
        {
            return [];
        }

        var query = $"_minecraft._tcp.{cleanHost.TrimEnd('.')}";

        // Never let a resolver bug or a hung lookup crash the app.
        var task = Task.Run(() => Query(cleanHost, query));
        var limit = timeout ?? TimeSpan.FromSeconds(3);

        try
        {
            if (!task.Wait(limit))
            {
                return [];
            }

            return task.Result
                .OrderBy(static r => r.Priority)
                .ThenByDescending(static r => r.Weight)
                .Select(static r => (r.Target.TrimEnd('.'), r.Port))
                .Where(static r => r.Item1.Length > 0 && r.Port != 0)
                .ToList();
        }
        catch (Exception)
        {
            // AggregateException from the worker or anything unexpected: no SRV.
            return [];
        }
    }

    private static List<(ushort Priority, ushort Weight, string Target, ushort Port)> Query(string host, string query)
    {
        var results = new List<(ushort, ushort, string, ushort)>();
        var status = DnsQuery(query, DnsTypeSrv, DnsQueryStandard | DnsQueryBypassCache, IntPtr.Zero, out var list, IntPtr.Zero);
        if (status != 0 || list == IntPtr.Zero)
        {
            return results;
        }

        try
        {
            var headerSize = Marshal.SizeOf<DnsRecordHeader>();
            var current = list;
            var guard = 0;

            while (current != IntPtr.Zero && guard++ < 512)
            {
                var header = Marshal.PtrToStructure<DnsRecordHeader>(current);
                if (header.Type == DnsTypeSrv)
                {
                    var target = TryReadTarget(current, header, headerSize, host);
                    var data = Marshal.PtrToStructure<DnsSrvData>(IntPtr.Add(current, headerSize));
                    if (target.Length > 0 && data.Port != 0)
                    {
                        results.Add((data.Priority, data.Weight, target, data.Port));
                    }
                }

                current = header.Next;
            }
        }
        finally
        {
            DnsRecordListFree(list, 0);
        }

        return results;
    }

    private static string TryReadTarget(IntPtr record, DnsRecordHeader header, int headerSize, string host)
    {
        DnsSrvData data;
        try
        {
            data = Marshal.PtrToStructure<DnsSrvData>(IntPtr.Add(record, headerSize));
        }
        catch
        {
            return string.Empty;
        }

        // DataLength is the size of the record *data* only, and Windows adds
        // padding for pointer alignment, so only sanity-check the pointer.
        if (data.NameTarget == IntPtr.Zero || header.DataLength == 0)
        {
            return string.Empty;
        }

        string relative;
        try
        {
            relative = Marshal.PtrToStringUni(data.NameTarget) ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }

        relative = relative.Trim();

        // Drop a trailing root dot from absolute names.
        relative = relative.TrimEnd('.');

        // "SRV ." explicitly means "this service is not available here".
        if (relative.Length == 0 || relative == ".")
        {
            return string.Empty;
        }

        if (relative.Contains('.') && !relative.StartsWith('.'))
        {
            return relative;
        }

        // Windows returns the target relative to the record owner
        // (_minecraft._tcp.<host>), e.g. "mc." or "mc.example.com.".
        var baseHost = host.Trim().TrimEnd('.');
        return $"{relative}.{baseHost}";
    }
}
