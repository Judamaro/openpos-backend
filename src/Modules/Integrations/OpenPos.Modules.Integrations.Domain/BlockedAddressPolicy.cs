// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>
/// The addresses outbound calls must never reach (SSRF protection): loopback, private, link-local, CGNAT, multicast, reserved and unspecified
/// ranges of IPv4 and IPv6, including IPv4 hidden inside IPv6 (IPv4-mapped, NAT64 and 6to4).
/// </summary>
public static class BlockedAddressPolicy
{
    /// <summary>Whether outbound calls to the address are blocked.</summary>
    /// <param name="address">The resolved address.</param>
    /// <returns>True when the address is not a public unicast address.</returns>
    public static bool IsBlocked(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        var bytes = address.GetAddressBytes();
        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => IsBlockedV4(bytes),
            AddressFamily.InterNetworkV6 => IsBlockedV6(bytes),
            _ => true,
        };
    }

    private static bool IsBlockedV4(byte[] b) =>
        b[0] == 0                                                   // 0.0.0.0/8 "this network"
        || b[0] == 10                                               // 10.0.0.0/8
        || (b[0] == 100 && (b[1] & 0xC0) == 64)                     // 100.64.0.0/10 CGNAT
        || b[0] == 127                                              // loopback
        || (b[0] == 169 && b[1] == 254)                             // link-local
        || (b[0] == 172 && (b[1] & 0xF0) == 16)                     // 172.16.0.0/12
        || (b[0] == 192 && b[1] == 0 && b[2] == 0)                  // 192.0.0.0/24 IETF protocol assignments
        || (b[0] == 192 && b[1] == 0 && b[2] == 2)                  // documentation
        || (b[0] == 192 && b[1] == 168)                             // 192.168.0.0/16
        || (b[0] == 198 && (b[1] & 0xFE) == 18)                     // 198.18.0.0/15 benchmarking
        || (b[0] == 198 && b[1] == 51 && b[2] == 100)               // documentation
        || (b[0] == 203 && b[1] == 0 && b[2] == 113)                // documentation
        || b[0] >= 224;                                             // multicast, reserved and broadcast

    private static bool IsBlockedV6(byte[] b)
    {
        if (b.Take(12).All(value => value == 0))
        {
            return true; // ::/96: unspecified, loopback and the deprecated IPv4-compatible form
        }

        if ((b[0] & 0xFE) == 0xFC || b[0] == 0xFF)
        {
            return true; // fc00::/7 unique local, ff00::/8 multicast
        }

        if (b[0] == 0xFE && (b[1] & 0xC0) is 0x80 or 0xC0)
        {
            return true; // fe80::/10 link-local, fec0::/10 site-local
        }

        if (b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xFF && b[3] == 0x9B)
        {
            // 64:ff9b::/96 translates to the IPv4 address in the last 4 bytes; 64:ff9b:1::/48 is local-use.
            return b.Skip(4).Take(8).Any(value => value != 0) || IsBlockedV4(b[12..16]);
        }

        if (b[0] == 0x20 && b[1] == 0x02)
        {
            return IsBlockedV4(b[2..6]); // 6to4 embeds the IPv4 address after 2002:
        }

        return (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x00 && b[3] == 0x00)   // 2001::/32 Teredo
            || (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0D && b[3] == 0xB8)   // 2001:db8::/32 documentation
            || (b[0] == 0x01 && b[1] == 0x00 && b.Skip(2).Take(6).All(value => value == 0)); // 100::/64 discard-only
    }
}
