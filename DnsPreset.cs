namespace DnsSwitcher;

public sealed record DnsPreset(
    string Id,
    string Name,
    string Subtitle,
    bool IsAutomatic,
    string? Ipv4Primary,
    string? Ipv4Secondary,
    string? Ipv6Primary,
    string? Ipv6Secondary,
    Color AccentColor)
{
    public string DisplayServers => IsAutomatic
        ? "DHCP (Otomatis / Kosong)"
        : Ipv4Secondary is { Length: > 0 }
            ? $"{Ipv4Primary}  •  {Ipv4Secondary}"
            : Ipv4Primary ?? string.Empty;

    public static IReadOnlyList<DnsPreset> All { get; } =
    [
        new DnsPreset(
            Id: "auto",
            Name: "Automatic (Kosong / DHCP)",
            Subtitle: "Default dari router / ISP (DHCP)",
            IsAutomatic: true,
            Ipv4Primary: null,
            Ipv4Secondary: null,
            Ipv6Primary: null,
            Ipv6Secondary: null,
            AccentColor: Color.FromArgb(96, 165, 250)),

        new DnsPreset(
            Id: "adguard",
            Name: "AdGuard DNS",
            Subtitle: "Blokir iklan & tracker",
            IsAutomatic: false,
            Ipv4Primary: "94.140.14.14",
            Ipv4Secondary: "94.140.15.15",
            Ipv6Primary: "2a10:50c0::ad1:ff",
            Ipv6Secondary: "2a10:50c0::ad2:ff",
            AccentColor: Color.FromArgb(104, 188, 113)),

        new DnsPreset(
            Id: "adguard-family",
            Name: "AdGuard Family",
            Subtitle: "Blokir iklan, tracker & konten dewasa",
            IsAutomatic: false,
            Ipv4Primary: "94.140.14.15",
            Ipv4Secondary: "94.140.15.16",
            Ipv6Primary: "2a10:50c0::bad1:ff",
            Ipv6Secondary: "2a10:50c0::bad2:ff",
            AccentColor: Color.FromArgb(45, 212, 191)),

        new DnsPreset(
            Id: "cloudflare",
            Name: "Cloudflare DNS",
            Subtitle: "Cepat & fokus privasi",
            IsAutomatic: false,
            Ipv4Primary: "1.1.1.1",
            Ipv4Secondary: "1.0.0.1",
            Ipv6Primary: "2606:4700:4700::1111",
            Ipv6Secondary: "2606:4700:4700::1001",
            AccentColor: Color.FromArgb(251, 146, 60)),

        new DnsPreset(
            Id: "google",
            Name: "Google DNS",
            Subtitle: "Stabil & umum",
            IsAutomatic: false,
            Ipv4Primary: "8.8.8.8",
            Ipv4Secondary: "8.8.4.4",
            Ipv6Primary: "2001:4860:4860::8888",
            Ipv6Secondary: "2001:4860:4860::8844",
            AccentColor: Color.FromArgb(59, 130, 246))
    ];

    public static DnsPreset? MatchPreset(DnsStatus status)
    {
        if (status.IsAutomatic)
        {
            return All[0];
        }

        if (status.ConfiguredIpv4.Length == 0)
        {
            return null;
        }

        var primary = status.ConfiguredIpv4[0];
        foreach (var preset in All)
        {
            if (!preset.IsAutomatic &&
                string.Equals(preset.Ipv4Primary, primary, StringComparison.OrdinalIgnoreCase))
            {
                return preset;
            }
        }

        return null;
    }
}
