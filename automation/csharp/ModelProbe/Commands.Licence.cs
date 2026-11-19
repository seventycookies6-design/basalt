using System.Text.Json.Nodes;
using FlowShield.Models;

namespace FlowShield.ModelProbe;

/// <summary>Licence and seat rules (overhaul item 10).</summary>
internal static partial class Commands
{
    private static JsonNode? LicenceAreaCommands(string cmd, JsonObject request)
    {
        switch (cmd)
        {
            // Which device ids a request carries, and what is saved after the
            // server's answer: {legacy, stable?, adopted?, serverAdopted?}.
            case "device-id-plan":
            {
                var ids = DeviceIdRules.For(
                    (string?)request["legacy"] ?? "",
                    (string?)request["stable"],
                    (string?)request["adopted"]);
                return new JsonObject
                {
                    ["deviceId"] = ids.DeviceId,
                    ["nextDeviceId"] = ids.NextDeviceId,
                    ["saveAsAdopted"] = DeviceIdRules.AdoptedAfter(ids, (bool?)request["serverAdopted"] ?? false),
                };
            }

            default:
                return null;
        }
    }
}
