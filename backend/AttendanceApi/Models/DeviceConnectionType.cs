using System.Text.Json.Serialization;

namespace AttendanceApi.Models;

// How a device's punches reach this server. Stored as an int - never renumber.
[JsonConverter(typeof(JsonStringEnumConverter<DeviceConnectionType>))]
public enum DeviceConnectionType
{
    // The API connects to the terminal itself over TCP:4370 via zkemkeeper
    // (DevicesController's /sync). Only works when the server can reach the device.
    Direct = 0,

    // A Site Agent on the device's LAN pulls it and uploads to /api/agent/*. The
    // usual case: sites are on their own networks and only make outbound calls.
    Agent = 1,

    // The terminal pushes to /iclock/* by itself (ADMS / Cloud Server Setting).
    Adms = 2,
}
