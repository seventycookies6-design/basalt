using System.Runtime.InteropServices;
using System.Text;

namespace FlowShield.Services;

/// <summary>
/// Where a running process's executable is, for blocklist entries that
/// block by folder (overhaul item 25).
///
/// The timid way: <c>OpenProcess</c> with PROCESS_QUERY_LIMITED_INFORMATION
/// and <c>QueryFullProcessImageName</c>. That right is granted for other
/// users' and elevated processes too, needs no admin rights, and reads
/// nothing from inside the process. A process Windows will not open (a
/// protected system one) has no path here, so no folder entry can claim it.
///
/// Answers are remembered by process id and creation time, so the two-second
/// sweep asks Windows for a path once per process, not once per sweep, and
/// a process id that Windows has reused is never taken for the old one.
/// </summary>
internal sealed class ProcessPaths
{
    private const uint QueryLimitedInformation = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit,
                                               out long kernel, out long user);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder path,
                                                         ref uint size);

    private readonly object _gate = new();
    private readonly Dictionary<int, (long Created, string? Path)> _known = new();
    private readonly HashSet<int> _askedThisSweep = new();

    /// <summary>The full path of the process's executable, or null when Windows will not say.</summary>
    public string? PathOf(int processId)
    {
        if (processId <= 4) return null;        // Idle and System have no executable to be inside anything

        var handle = OpenProcess(QueryLimitedInformation, false, processId);
        if (handle == IntPtr.Zero) return null;
        try
        {
            if (!GetProcessTimes(handle, out var created, out _, out _, out _)) return null;

            lock (_gate)
            {
                _askedThisSweep.Add(processId);
                if (_known.TryGetValue(processId, out var known) && known.Created == created) return known.Path;
            }

            string? path = null;
            var text = new StringBuilder(1024);
            var size = (uint)text.Capacity;
            if (QueryFullProcessImageName(handle, 0, text, ref size) && size > 0) path = text.ToString(0, (int)size);

            lock (_gate) _known[processId] = (created, path);
            return path;
        }
        catch
        {
            return null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    /// <summary>Forgets processes that were not asked about since the last call: they have gone.</summary>
    public void EndSweep()
    {
        lock (_gate)
        {
            foreach (var gone in _known.Keys.Where(id => !_askedThisSweep.Contains(id)).ToList())
                _known.Remove(gone);
            _askedThisSweep.Clear();
        }
    }

    /// <summary>Forgets everything, when nothing is being enforced.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _known.Clear();
            _askedThisSweep.Clear();
        }
    }
}
