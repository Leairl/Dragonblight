using System.Net;
using System.Net.Sockets;

namespace Dragonblight_Website.Server.Helpers;

//The IP address a request came from. On the server every request arrives from Nginx on the same machine, so the visitor's
//own address is in a header that Cloudflare or Nginx adds.
public static class VisitorAddress
{
    //null when only this machine's own address is known: taken as the visitor's, everyone would be the same visitor
    public static IPAddress? From(IHeaderDictionary headers, IPAddress? connection)
    {
        if (connection != null && !IPAddress.IsLoopback(connection))
        {
            return connection;
        }
        //the last address is the one the nearest proxy added; the ones before it can be made up by the visitor
        string[] candidates =
        [
            headers["CF-Connecting-IP"].ToString(),
            headers["X-Forwarded-For"].ToString().Split(',')[^1],
            headers["X-Real-IP"].ToString()
        ];
        foreach (var candidate in candidates)
        {
            if (IPAddress.TryParse(candidate.Trim(), out var address) && !IPAddress.IsLoopback(address))
            {
                return address;
            }
        }
        return null;
    }

    //One IPv6 connection has a whole /64 of addresses and changes between them, so only that part tells visitors apart
    public static string Network(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }
        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return address.ToString();
        }
        return Convert.ToHexString(address.GetAddressBytes(), 0, 8);
    }

    //search engines and link previews open profiles too
    public static bool IsBot(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return true;
        }
        string[] signs = ["bot", "crawl", "spider", "slurp", "headless", "facebookexternalhit", "lighthouse"];
        return signs.Any(s => userAgent.Contains(s, StringComparison.OrdinalIgnoreCase));
    }
}
