using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace FlowShield.Services;

/// <summary>
/// An anonymous identifier for this machine, used to enforce the per-licence
/// device limit.
///
/// What leaves the machine is a salted SHA-256 hash, never the underlying
/// values. The licence server only needs to answer "is this the same machine
/// as last time?", and a hash answers that without telling it anything about
/// the hardware or who is sitting at it.
///
/// There are two. <see cref="LegacyId"/> hashes the Windows MachineGuid, the
/// PC's name and the user name, so renaming the PC or the Windows account
/// produced a new id and took another seat. <see cref="StableId"/> hashes the
/// MachineGuid and the account's SID, which survive both renames. Two accounts
/// on a shared PC still count as two devices. Which one a request carries is
/// decided by <see cref="FlowShield.Models.DeviceIdRules"/>, so a seat held
/// under the old id moves to the new one instead of being lost.
/// </summary>
public static class DeviceIdentity
{
    /// <summary>
    /// Fixed salts. Not secrets — they exist so the hash is specific to
    /// FlowShield and cannot be compared against an identifier produced by
    /// some other application from the same MachineGuid.
    /// </summary>
    private const string Salt = "FlowShield.device.v1";
    private const string StableSalt = "FlowShield.device.v2";

    private static string? _legacy;
    private static string? _stable;
    private static bool _stableComputed;

    /// <summary>The original 32-character hex identifier. Changes if the PC or the Windows account is renamed.</summary>
    public static string LegacyId => _legacy ??= ComputeLegacy();

    /// <summary>
    /// A 32-character hex identifier that survives renaming the PC or the
    /// account, or null when Windows gives no MachineGuid or no account SID to
    /// build one from (the PC then stays on <see cref="LegacyId"/>).
    /// </summary>
    public static string? StableId
    {
        get
        {
            if (!_stableComputed)
            {
                _stable = ComputeStable();
                _stableComputed = true;
            }
            return _stable;
        }
    }

    /// <summary>The ids to send, given which one the server last confirmed (saved in settings).</summary>
    public static FlowShield.Models.DeviceIds For(FlowShield.Models.AppSettings settings) =>
        FlowShield.Models.DeviceIdRules.For(LegacyId, StableId, settings.LicenseDeviceId);

    /// <summary>A human-readable name so the customer can tell their seats apart.</summary>
    public static string Name
    {
        get
        {
            try
            {
                return $"{Environment.MachineName} ({Environment.UserName})";
            }
            catch
            {
                return "Windows PC";
            }
        }
    }

    /// <summary>The Windows installation id. Readable without admin rights; only ever hashed.</summary>
    private static string? MachineGuid()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Cryptography", writable: false);
            var guid = key?.GetValue("MachineGuid") as string;
            return string.IsNullOrWhiteSpace(guid) ? null : guid;
        }
        catch (Exception ex)
        {
            Log.Warn($"MachineGuid unavailable: {ex.Message}");
            return null;
        }
    }

    private static string ComputeLegacy()
    {
        var parts = new List<string> { Salt };

        if (MachineGuid() is { } guid) parts.Add(guid);

        try
        {
            parts.Add(Environment.MachineName);
            parts.Add(Environment.UserName);
        }
        catch
        {
            // Fall through — the salt alone still yields a usable constant.
        }

        return Hash(parts);
    }

    private static string? ComputeStable()
    {
        // Both or nothing: the MachineGuid alone would make every account on
        // a shared PC one device, and a domain account's SID alone is the
        // same on every PC that account signs in to.
        if (MachineGuid() is not { } guid) return null;

        string? sid;
        try
        {
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            sid = identity.User?.Value;
        }
        catch (Exception ex)
        {
            Log.Warn($"account SID unavailable: {ex.Message}");
            return null;
        }

        return string.IsNullOrWhiteSpace(sid) ? null : Hash(new[] { StableSalt, guid, sid });
    }

    private static string Hash(IEnumerable<string> parts)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|", parts)));

        // 128 bits is far more than enough to distinguish machines and keeps
        // the value short enough to display in a support conversation.
        return Convert.ToHexString(bytes, 0, 16).ToLowerInvariant();
    }
}
