namespace FlowShield.Models;

/// <summary>How hard Basalt pushes back when a blocked app appears.</summary>
public enum ShieldLevel
{
    /// <summary>Full-screen notice on its own screen; the blocked app keeps running unless you choose to close it.</summary>
    Soft = 1,

    /// <summary>Blocked apps are closed on sight. Blocklist stays editable.</summary>
    Firm = 2,

    /// <summary>Closed on sight and the blocklist locks for the sprint.</summary>
    Sealed = 3,
}
