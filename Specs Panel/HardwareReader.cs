using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.PawnIo;
using System.Security.Principal;

namespace SpecsPanel;

internal sealed record Metric(string Group, string Device, string Name, float? Value, string Unit,
    string DeviceId, ThermalLimit? Limit = null);

internal sealed class HardwareReader : IDisposable
{
    public static bool PawnIoInstalled => PawnIo.IsInstalled;
    public static bool IsAdministrator { get; } = CheckAdministrator();

    private static bool CheckAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private readonly Computer computer = new()
    {
        IsCpuEnabled = true,
        IsGpuEnabled = true,
        IsMemoryEnabled = true
    };

    private bool opened;
    public string MemoryDescription { get; private set; } = "Physical memory";

    public List<Metric> ReadPrimary()
    {
        if (!opened)
        {
            computer.Open();
            opened = true;
            var modules = computer.SMBios?.MemoryDevices?.Where(module => module.Size > 0).ToArray() ?? [];
            var brands = modules.Select(module => module.ManufacturerName?.Trim())
                .Where(brand => !string.IsNullOrWhiteSpace(brand) &&
                    !string.Equals(brand, "Unknown", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(brand, "Not Specified", StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase);
            var brandName = string.Join(" / ", brands);
            if (brandName.Length > 0)
                MemoryDescription = brandName;

            var speeds = modules.Select(module => module.ConfiguredSpeed)
                .Where(speed => speed > 0 && speed != 0xFFFF)
                .Distinct().Order().ToArray();
            if (speeds.Length > 0)
                MemoryDescription += $" · {string.Join("/", speeds)} MT/s";
        }

        return ReadDevices(additional: false);
    }

    // Called after the first primary read, on a separate worker for these device groups.
    public List<Metric> ReadAdditional()
    {
        computer.IsStorageEnabled = true;
        computer.IsMotherboardEnabled = true;
        return ReadDevices(additional: true);
    }

    private List<Metric> ReadDevices(bool additional)
    {
        var metrics = new List<Metric>();
        foreach (var device in computer.Hardware)
        {
            if ((device.HardwareType is HardwareType.Storage or HardwareType.Motherboard) != additional)
                continue;

            var group = device.HardwareType switch
            {
                HardwareType.Cpu => "CPU",
                HardwareType.GpuAmd or HardwareType.GpuIntel or HardwareType.GpuNvidia => "GPU",
                HardwareType.Memory => "RAM",
                HardwareType.Storage => "Drives",
                HardwareType.Motherboard => "Motherboard",
                _ => null
            };

            if (group is not null)
                ReadDevice(device, group, device.Name, device.Identifier.ToString(), metrics);
        }

        return metrics;
    }

    private static void ReadDevice(IHardware device, string group, string name, string deviceId, List<Metric> metrics)
    {
        device.Update();
        var count = metrics.Count;
        foreach (var sensor in device.Sensors)
        {
            var unit = sensor.SensorType switch
            {
                SensorType.Temperature => "°C",
                SensorType.Load => "%",
                SensorType.Fan => "RPM",
                SensorType.Clock => "MHz",
                SensorType.Power => "W",
                SensorType.Data => "GB",
                SensorType.SmallData => "MB",
                _ => null
            };

            if (unit is not null)
            {
                var value = sensor.Value;
                if (value is float measured && (!float.IsFinite(measured) ||
                    (sensor.SensorType == SensorType.Temperature && group is "CPU" or "GPU" && measured <= 0)))
                    value = null;
                var limit = sensor.SensorType == SensorType.Temperature ? ReadThermalLimit(device, sensor, name) : null;
                metrics.Add(new(group, name, sensor.Name, value, unit, deviceId, limit));
            }
        }

        foreach (var child in device.SubHardware)
            ReadDevice(child, group, name, deviceId, metrics);

        if (count == metrics.Count)
            metrics.Add(new(group, name, "No sensors available", null, "", deviceId));
    }

    private static ThermalLimit? ReadThermalLimit(IHardware device, ISensor sensor, string name)
    {
        if (device.HardwareType == HardwareType.Cpu)
        {
            var tjMax = sensor.Parameters.FirstOrDefault(parameter => parameter.Name == "TjMax [°C]")?.Value;
            if (tjMax is >= 60 and <= 125)
                return new(tjMax.Value, "CPU TjMax");

            if (sensor.Name is "Core (Tctl/Tdie)" or "Core (Tdie)")
                return ThermalLimits.AmdCpu(name);
        }

        if (device.HardwareType == HardwareType.GpuNvidia && sensor.Name == "GPU Core")
            return ThermalLimits.NvidiaGpu(name);

        return null;
    }

    public void Dispose() => computer.Close();
}
