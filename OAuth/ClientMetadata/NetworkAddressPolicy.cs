using System.Net;
using System.Net.Sockets;

namespace Fiszki.OAuth.ClientMetadata;

/// <summary>
/// Decides which IP addresses the server may connect to when it fetches a client metadata document.
/// Everything that is not a public unicast address is refused, so a stranger's client id cannot make
/// the server reach its own network (spec oauth-authorization, "Safe fetching of metadata documents").
/// </summary>
public static class NetworkAddressPolicy
{
    public static bool IsPublic(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => IsPublicIPv4(address.GetAddressBytes()),
            AddressFamily.InterNetworkV6 => IsPublicIPv6(address),
            _ => false,
        };
    }

    private static bool IsPublicIPv4(byte[] b)
    {
        return !(b[0] == 0                                   // 0.0.0.0/8 "this network"
              || b[0] == 10                                  // 10.0.0.0/8 private
              || (b[0] == 100 && (b[1] & 0xC0) == 64)        // 100.64.0.0/10 carrier-grade NAT
              || b[0] == 127                                 // 127.0.0.0/8 loopback
              || (b[0] == 169 && b[1] == 254)                // 169.254.0.0/16 link-local (cloud metadata)
              || (b[0] == 172 && (b[1] & 0xF0) == 16)        // 172.16.0.0/12 private
              || (b[0] == 192 && b[1] == 0 && b[2] == 0)     // 192.0.0.0/24 protocol assignments
              || (b[0] == 192 && b[1] == 0 && b[2] == 2)     // 192.0.2.0/24 documentation
              || (b[0] == 192 && b[1] == 168)                // 192.168.0.0/16 private
              || (b[0] == 198 && (b[1] & 0xFE) == 18)        // 198.18.0.0/15 benchmarking
              || (b[0] == 198 && b[1] == 51 && b[2] == 100)  // 198.51.100.0/24 documentation
              || (b[0] == 203 && b[1] == 0 && b[2] == 113)   // 203.0.113.0/24 documentation
              || b[0] >= 224);                               // multicast, reserved, broadcast
    }

    private static bool IsPublicIPv6(IPAddress address)
    {
        if (address.Equals(IPAddress.IPv6Loopback) || address.Equals(IPAddress.IPv6None)
            || address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast
            || address.IsIPv6UniqueLocal || address.IsIPv6Teredo || address.IsIPv4MappedToIPv6)
        {
            return false;
        }

        var b = address.GetAddressBytes();
        var isDocumentation = b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0D && b[3] == 0xB8; // 2001:db8::/32
        var isNat64 = b[0] == 0x00 && b[1] == 0x64 && b[2] == 0xFF && b[3] == 0x9B;          // 64:ff9b::/96
        var isGlobalUnicast = (b[0] & 0xE0) == 0x20;                                        // 2000::/3
        return isGlobalUnicast && !isDocumentation && !isNat64;
    }
}
