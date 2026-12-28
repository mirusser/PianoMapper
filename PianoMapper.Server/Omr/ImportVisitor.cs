using System.Net;
using System.Net.Sockets;
using PianoMapper.Scores;

namespace PianoMapper.Server.Omr;

/// <summary>Whose import it is, as far as the server can tell.</summary>
/// <param name="Address">The internet address, or the part of it that one household shares.</param>
/// <param name="Browser">The app's <see cref="ScoreImageApi.BrowserIdHeader"/>. Null for a page from before the line existed.</param>
/// <param name="Ticket">The app's <see cref="ScoreImageApi.ImportTicketHeader"/>. Null for the same older pages.</param>
internal sealed record ImportVisitor(string Address, Guid? Browser, Guid? Ticket)
{
    /// <param name="isProxied">The request proved that it came through the proxy, so the proxy's address header is right.</param>
    internal static ImportVisitor Read(HttpContext context, bool isProxied)
    {
        var headers = context.Request.Headers;
        IPAddress? address = isProxied && IPAddress.TryParse(headers[ScoreImageApi.VisitorAddressHeader], out var visitor)
            ? visitor
            : context.Connection.RemoteIpAddress;
        return new ImportVisitor(DescribeHousehold(address), ReadId(ScoreImageApi.BrowserIdHeader), ReadId(ScoreImageApi.ImportTicketHeader));

        Guid? ReadId(string header) => Guid.TryParse(headers[header], out var id) ? id : null;
    }

    // An IPv6 connection gets at least a /64, and its devices change their addresses within it.
    private static string DescribeHousehold(IPAddress? address) => address switch
    {
        null => string.Empty,
        { IsIPv4MappedToIPv6: true } => address.MapToIPv4().ToString(),
        { AddressFamily: AddressFamily.InterNetworkV6 } => Convert.ToHexString(address.GetAddressBytes().AsSpan(0, 8)),
        _ => address.ToString(),
    };
}
