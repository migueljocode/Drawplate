namespace Drawplate.Models.Encoding;

/// <summary>A VAAPI render node and whether to request low-power encoding.</summary>
public sealed record VaapiTarget(string Device, bool LowPower);
