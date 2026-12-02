namespace SpecsPanel;

internal readonly record struct ThermalLimit(float Celsius, string Label)
{
    public static readonly ThermalLimit Fallback = new(88, "generic alert threshold");
}

internal static class ThermalLimits
{
    public static ThermalLimit? AmdCpu(string name)
    {
        const string suffix = " 6-Core Processor";
        const string eightCoreSuffix = " 8-Core Processor";
        name = name.Replace(suffix, "", StringComparison.OrdinalIgnoreCase)
            .Replace(eightCoreSuffix, "", StringComparison.OrdinalIgnoreCase);

        // AMD product specifications: maximum operating junction temperature.
        float? limit = name.ToUpperInvariant() switch
        {
            "AMD RYZEN 5 5600X" or "AMD RYZEN 7 9800X3D" => 95,
            "AMD RYZEN 7 5800X" or "AMD RYZEN 7 5800X3D" => 90,
            "AMD RYZEN 7 7800X3D" => 89,
            _ => null
        };
        return limit is float celsius ? new(celsius, "CPU thermal limit") : null;
    }

    public static ThermalLimit? NvidiaGpu(string name)
    {
        // NVIDIA GeForce comparison table: desktop reference GPU temperatures.
        float? limit = name.ToUpperInvariant() switch
        {
            "NVIDIA GEFORCE RTX 5090" or "NVIDIA GEFORCE RTX 4090" or
                "NVIDIA GEFORCE RTX 4080 SUPER" or "NVIDIA GEFORCE RTX 4080" or
                "NVIDIA GEFORCE RTX 4070 TI SUPER" or "NVIDIA GEFORCE RTX 4070 TI" or
                "NVIDIA GEFORCE RTX 4070 SUPER" or "NVIDIA GEFORCE RTX 4070" or
                "NVIDIA GEFORCE RTX 4060 TI" or "NVIDIA GEFORCE RTX 4060" => 90,
            "NVIDIA GEFORCE RTX 3090 TI" => 92,
            "NVIDIA GEFORCE RTX 3090" or "NVIDIA GEFORCE RTX 3080 TI" or "NVIDIA GEFORCE RTX 3080" or
                "NVIDIA GEFORCE RTX 3070 TI" or "NVIDIA GEFORCE RTX 3070" or
                "NVIDIA GEFORCE RTX 3060 TI" or "NVIDIA GEFORCE RTX 3060" => 93,
            _ => null
        };
        return limit is float celsius ? new(celsius, "GPU reference limit") : null;
    }
}
