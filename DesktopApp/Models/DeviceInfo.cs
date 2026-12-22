namespace FlowShield.Models;

/// <summary>
/// Roadmap 5.7 — one row of the licence's "Your devices" list, as read from
/// <c>POST /devices</c>.
///
/// <see cref="DeviceToken"/> is not the server's raw stored device id — the
/// server deliberately never returns that (see server.js's <c>deviceToken</c>
/// helper and its docstring "Names only, never the raw ids"). It is a
/// one-way, per-licence token the app can send back to release that specific
/// device without ever learning its real identifier.
/// </summary>
public record DeviceInfo(
    string Name,
    string DeviceToken,
    bool IsCurrent,
    DateTime? LastSeenUtc);

/// <summary>The outcome of asking the server which devices hold a seat.</summary>
public record DeviceListResult(
    bool Ok,
    IReadOnlyList<DeviceInfo> Devices,
    int DeviceCount,
    int DeviceLimit,
    string? Error = null);

/// <summary>
/// The device ids one request to the license server carries.
/// <see cref="NextDeviceId"/> is set only while this PC is changing over to
/// its stable id: the server then moves the seat held under
/// <see cref="DeviceId"/> to it instead of taking a second seat.
/// </summary>
public record DeviceIds(string DeviceId, string? NextDeviceId);

/// <summary>
/// Which device id a PC presents (overhaul item 10e).
///
/// The first id was a hash that included the PC's name and the Windows user
/// name, so renaming either made the same PC look like a new device and took
/// another seat. The stable id leaves both names out. A seat may already be
/// held under the old id, so the change is made with the server: both ids are
/// sent until the server says it has adopted the new one, and only then is
/// the new one used alone. A server that does not know about this never says
/// so, and the PC simply stays on its old id: neither side can strand a seat
/// by being updated first.
/// </summary>
public static class DeviceIdRules
{
    /// <param name="legacyId">The original id (never empty).</param>
    /// <param name="stableId">The stable id, or null/empty when this PC cannot compute one.</param>
    /// <param name="adoptedId">The stable id the server last confirmed, as saved in settings; empty if none.</param>
    public static DeviceIds For(string legacyId, string? stableId, string? adoptedId)
    {
        if (string.IsNullOrWhiteSpace(stableId) || stableId == legacyId)
            return new DeviceIds(legacyId, null);

        // Compared with the id computed now, not trusted as a flag: settings
        // restored onto another PC carry that PC's id, which is not this one.
        return string.Equals(adoptedId, stableId, StringComparison.Ordinal)
            ? new DeviceIds(stableId, null)
            : new DeviceIds(legacyId, stableId);
    }

    /// <summary>
    /// The id to save as adopted after an answer, or null to leave settings
    /// alone. Only the server's own word counts.
    /// </summary>
    public static string? AdoptedAfter(DeviceIds sent, bool serverAdopted) =>
        serverAdopted && !string.IsNullOrWhiteSpace(sent.NextDeviceId) ? sent.NextDeviceId : null;
}
