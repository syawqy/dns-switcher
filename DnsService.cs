using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Principal;
using Microsoft.Win32;

namespace DnsSwitcher;

public sealed record AdapterInfo(string Name, string Description, string Guid, bool IsPhysical)
{
    public string DisplayName => IsPhysical
        ? $"{Name} — {Description}"
        : $"{Name} (Virtual/VPN) — {Description}";

    public override string ToString() => DisplayName;
}

public sealed record DnsStatus(
    bool IsAutomatic,
    string[] ConfiguredIpv4,
    string[] EffectiveIpv4,
    string[] ConfiguredIpv6);

public static class DnsService
{
    private static readonly string[] VirtualKeywords =
    [
        "tailscale", "wireguard", "tap", "tun", "vpn", "hyper-v",
        "vethernet", "virtual", "vmware", "virtualbox", "wintun", "zerotier"
    ];

    public static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static List<AdapterInfo> GetActiveAdapters()
    {
        var list = new List<AdapterInfo>();

        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up ||
                ni.NetworkInterfaceType == NetworkInterfaceType.Loopback)
            {
                continue;
            }

            var isPhysicalType = ni.NetworkInterfaceType is
                NetworkInterfaceType.Wireless80211 or
                NetworkInterfaceType.Ethernet or
                NetworkInterfaceType.GigabitEthernet or
                NetworkInterfaceType.FastEthernetT or
                NetworkInterfaceType.FastEthernetFx;

            var combined = $"{ni.Name} {ni.Description}".ToLowerInvariant();
            var hasVirtualKeyword = VirtualKeywords.Any(combined.Contains);
            var isPhysical = isPhysicalType && !hasVirtualKeyword;

            list.Add(new AdapterInfo(ni.Name, ni.Description, ni.Id, isPhysical));
        }

        return list
            .OrderByDescending(a => a.IsPhysical)
            .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static DnsStatus GetDnsStatus(AdapterInfo adapter)
    {
        var configuredV4 = Array.Empty<string>();
        var dhcpV4 = Array.Empty<string>();
        var configuredV6 = Array.Empty<string>();

        var v4KeyPath = $@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{adapter.Guid}";
        using (var v4Key = Registry.LocalMachine.OpenSubKey(v4KeyPath))
        {
            if (v4Key is not null)
            {
                configuredV4 = ReadConfiguredDnsFromInterfaceKey(v4Key, "DhcpNetworkHint");
                dhcpV4 = ParseAddressList(v4Key.GetValue("DhcpNameServer") as string);
            }
        }

        var v6KeyPath = $@"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces\{adapter.Guid}";
        using (var v6Key = Registry.LocalMachine.OpenSubKey(v6KeyPath))
        {
            if (v6Key is not null)
            {
                configuredV6 = ReadConfiguredDnsFromInterfaceKey(v6Key, "DhcpV6NetworkHint");
            }
        }

        var isAutomatic = configuredV4.Length == 0 && configuredV6.Length == 0;
        var effectiveV4 = configuredV4.Length > 0 ? configuredV4 : dhcpV4;

        if (effectiveV4.Length == 0)
        {
            var ni = NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n => string.Equals(n.Id, adapter.Guid, StringComparison.OrdinalIgnoreCase));
            if (ni is not null)
            {
                effectiveV4 = ni.GetIPProperties().DnsAddresses
                    .Where(ip => ip.AddressFamily == AddressFamily.InterNetwork)
                    .Select(ip => ip.ToString())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }
        }

        return new DnsStatus(isAutomatic, configuredV4, effectiveV4, configuredV6);
    }

    public static async Task<(bool Success, string Message)> ApplyPresetAsync(AdapterInfo adapter, DnsPreset preset)
    {
        var quotedName = adapter.Name.Replace("\"", string.Empty);
        var psName = adapter.Name.Replace("'", "''");

        if (preset.IsAutomatic)
        {
            ClearProfileDnsRegistry(adapter.Guid, clearNameServerToo: true);

            // Reset via Windows 11 DnsClient CIM stack (mirrors Windows Settings "Automatic (DHCP)").
            var cimResult = await RunProcessAsync(
                "powershell.exe",
                $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"Set-DnsClientServerAddress -InterfaceAlias '{psName}' -ResetServerAddresses\"");

            var v4Result = await RunProcessAsync("netsh", $"interface ipv4 set dnsservers name=\"{quotedName}\" source=dhcp");

            // Best-effort IPv6 reset; ignore failure when IPv6 is disabled on the adapter.
            await RunProcessAsync("netsh", $"interface ipv6 set dnsservers name=\"{quotedName}\" source=dhcp");

            if (!cimResult.Success && !v4Result.Success)
            {
                var detail = string.IsNullOrWhiteSpace(v4Result.Output) ? cimResult.Output : v4Result.Output;
                return (false, $"Gagal mengubah DNS ke Automatic (DHCP): {detail}");
            }
        }
        else
        {
            ClearProfileDnsRegistry(adapter.Guid, clearNameServerToo: false);

            var v4Primary = await RunProcessAsync(
                "netsh",
                $"interface ipv4 set dnsservers name=\"{quotedName}\" source=static address={preset.Ipv4Primary} validate=no");

            if (!v4Primary.Success)
            {
                return (false, $"Gagal mengatur DNS IPv4: {v4Primary.Output}");
            }

            if (!string.IsNullOrWhiteSpace(preset.Ipv4Secondary))
            {
                var v4Secondary = await RunProcessAsync(
                    "netsh",
                    $"interface ipv4 add dnsservers name=\"{quotedName}\" address={preset.Ipv4Secondary} index=2 validate=no");

                if (!v4Secondary.Success)
                {
                    return (false, $"Primary DNS tersimpan, tetapi gagal menambah secondary DNS: {v4Secondary.Output}");
                }
            }

            // Best-effort IPv6 configuration; ignore if IPv6 is not bound on the adapter.
            if (!string.IsNullOrWhiteSpace(preset.Ipv6Primary))
            {
                var v6Primary = await RunProcessAsync(
                    "netsh",
                    $"interface ipv6 set dnsservers name=\"{quotedName}\" source=static address={preset.Ipv6Primary} validate=no");

                if (v6Primary.Success && !string.IsNullOrWhiteSpace(preset.Ipv6Secondary))
                {
                    await RunProcessAsync(
                        "netsh",
                        $"interface ipv6 add dnsservers name=\"{quotedName}\" address={preset.Ipv6Secondary} index=2 validate=no");
                }
            }
        }

        var flush = await FlushDnsAsync();
        await Task.Delay(250);

        return flush.Success
            ? (true, $"Berhasil beralih ke {preset.Name} (DNS cache dibersihkan).")
            : (true, $"Berhasil beralih ke {preset.Name}.");
    }

    private static string[] ReadConfiguredDnsFromInterfaceKey(RegistryKey key, string hintValueName)
    {
        var addresses = new List<string>();
        addresses.AddRange(ParseAddressList(key.GetValue("NameServer") as string));
        addresses.AddRange(ParseAddressList(key.GetValue("ProfileNameServer") as string));

        var hint = key.GetValue(hintValueName) as string;
        if (!string.IsNullOrWhiteSpace(hint))
        {
            using var subKey = key.OpenSubKey(hint);
            if (subKey is not null)
            {
                addresses.AddRange(ParseAddressList(subKey.GetValue("NameServer") as string));
                addresses.AddRange(ParseAddressList(subKey.GetValue("ProfileNameServer") as string));
            }
        }

        return addresses
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static void ClearProfileDnsRegistry(string adapterGuid, bool clearNameServerToo)
    {
        ClearRegistryKeyValues($@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{adapterGuid}", "DhcpNetworkHint", clearNameServerToo);
        ClearRegistryKeyValues($@"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces\{adapterGuid}", "DhcpV6NetworkHint", clearNameServerToo);
    }

    private static void ClearRegistryKeyValues(string keyPath, string hintValueName, bool clearNameServerToo)
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(keyPath, writable: true);
            if (key is null)
            {
                return;
            }

            ClearKeyDnsValues(key, clearNameServerToo);

            var hint = key.GetValue(hintValueName) as string;
            if (!string.IsNullOrWhiteSpace(hint))
            {
                using var subKey = key.OpenSubKey(hint, writable: true);
                if (subKey is not null)
                {
                    ClearKeyDnsValues(subKey, clearNameServerToo);
                }
            }
        }
        catch
        {
            // Best-effort cleanup; ignore missing keys or permission failures.
        }
    }

    private static void ClearKeyDnsValues(RegistryKey key, bool clearNameServerToo)
    {
        if (key.GetValue("ProfileNameServer") is not null)
        {
            key.SetValue("ProfileNameServer", string.Empty, RegistryValueKind.String);
        }

        if (clearNameServerToo && key.GetValue("NameServer") is not null)
        {
            key.SetValue("NameServer", string.Empty, RegistryValueKind.String);
        }
    }

    public static async Task<(bool Success, string Message)> FlushDnsAsync()
    {
        var result = await RunProcessAsync("ipconfig", "/flushdns");
        return result.Success
            ? (true, "DNS cache berhasil dibersihkan.")
            : (false, $"Gagal flush DNS: {result.Output}");
    }

    private static string[] ParseAddressList(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        return raw
            .Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static async Task<(bool Success, string Output)> RunProcessAsync(string fileName, string arguments)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using var process = Process.Start(psi);
        if (process is null)
        {
            return (false, $"Tidak dapat menjalankan {fileName}.");
        }

        var stdOutTask = process.StandardOutput.ReadToEndAsync();
        var stdErrTask = process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync();
        var stdOut = (await stdOutTask).Trim();
        var stdErr = (await stdErrTask).Trim();

        var combined = string.IsNullOrWhiteSpace(stdErr) ? stdOut : $"{stdOut} {stdErr}".Trim();
        return (process.ExitCode == 0, combined);
    }
}
