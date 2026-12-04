namespace Earshot.Core.Apple;

/// <summary>
/// Apple "proximity pairing" BLE advertisement (manufacturer 0x004C, type 0x07) that AirPods and
/// Beats broadcast while out of the case or with the lid open. It carries battery, charging and
/// in-ear state in clear text.
/// </summary>
public sealed record AirPodsAdvertisement
{
    public const ushort AppleCompanyId = 0x004C;

    public required ushort Model { get; init; }
    public required byte Status { get; init; }
    public required byte PodsBattery { get; init; }
    public required byte ChargeAndCase { get; init; }
    public required byte LidByte { get; init; }
    public required short Rssi { get; init; }
    public required ulong SenderAddress { get; init; }
    public required DateTimeOffset Timestamp { get; init; }

    /// <summary>Battery 0-100 in steps of 10, or null when that part is not reporting.</summary>
    public int? Left => Level(Flipped ? PodsBattery >> 4 : PodsBattery & 0xF);
    public int? Right => Level(Flipped ? PodsBattery & 0xF : PodsBattery >> 4);
    public int? Case => Level(ChargeAndCase & 0xF);

    public bool LeftCharging => (ChargeAndCase >> 4 & (Flipped ? 0b10 : 0b01)) != 0;
    public bool RightCharging => (ChargeAndCase >> 4 & (Flipped ? 0b01 : 0b10)) != 0;
    public bool CaseCharging => (ChargeAndCase >> 4 & 0b100) != 0;

    public bool LeftInEar => (Status & (Flipped ? 0x08 : 0x02)) != 0;
    public bool RightInEar => (Status & (Flipped ? 0x02 : 0x08)) != 0;
    public int PodsInEar => (LeftInEar ? 1 : 0) + (RightInEar ? 1 : 0);

    /// <summary>Which pod is broadcasting decides the nibble order.</summary>
    private bool Flipped => (Status & 0x20) == 0;

    public string ModelName => Model switch
    {
        0x0220 => "AirPods",
        0x0F20 => Lang.T("AirPods (2.ª gen.)", "AirPods (2nd gen)"),
        0x1320 => Lang.T("AirPods (3.ª gen.)", "AirPods (3rd gen)"),
        0x1920 => "AirPods 4",
        0x1B20 => Lang.T("AirPods 4 con ANC", "AirPods 4 with ANC"),
        0x0E20 => "AirPods Pro",
        0x1420 => "AirPods Pro 2",
        0x2420 => "AirPods Pro 2 (USB-C)",
        0x2720 => "AirPods Pro 3",
        0x0A20 => "AirPods Max",
        0x1F20 => "AirPods Max (USB-C)",
        _ => $"Apple 0x{Model:X4}",
    };

    private static int? Level(int nibble) => nibble <= 10 ? nibble * 10 : null;

    /// <summary>Parses manufacturer data (without the 2-byte company id).</summary>
    public static AirPodsAdvertisement? TryParse(ReadOnlySpan<byte> data, short rssi, ulong sender, DateTimeOffset at)
    {
        if (data.Length < 9 || data[0] != 0x07) return null;
        if (data[1] < 9) return null;
        return new AirPodsAdvertisement
        {
            Model = (ushort)(data[3] << 8 | data[4]),
            Status = data[5],
            PodsBattery = data[6],
            ChargeAndCase = data[7],
            LidByte = data[8],
            Rssi = rssi,
            SenderAddress = sender,
            Timestamp = at,
        };
    }

    /// <summary>Same physical state (ignores RSSI and timestamp).</summary>
    public bool SameStateAs(AirPodsAdvertisement? other) =>
        other is not null && other.Status == Status && other.PodsBattery == PodsBattery
        && other.ChargeAndCase == ChargeAndCase && other.LidByte == LidByte;
}
