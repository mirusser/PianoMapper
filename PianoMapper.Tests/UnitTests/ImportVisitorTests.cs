using System.Net;
using Microsoft.AspNetCore.Http;
using PianoMapper.Scores;
using PianoMapper.Server.Omr;

namespace PianoMapper.Tests.UnitTests;

public sealed class ImportVisitorTests
{
    [Theory]
    [InlineData("203.0.113.7", "::ffff:203.0.113.7", true)]
    [InlineData("203.0.113.7", "203.0.113.8", false)]
    // A household gets a whole /64 and its devices change their addresses within it.
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:aaaa:bbbb:cccc:dddd", true)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", false)]
    public void Read_TwoAddresses_RecognizesTheSameHousehold(string first, string second, bool isSame)
    {
        Assert.Equal(isSame, ReadDirect(first).Address == ReadDirect(second).Address);
        Assert.Equal(isSame, ReadProxied(first).Address == ReadProxied(second).Address);
    }

    [Fact]
    public void Read_WithoutAProxy_IgnoresTheAddressInTheHeader()
    {
        var context = CreateContext("203.0.113.7");
        context.Request.Headers[ScoreImageApi.VisitorAddressHeader] = "198.51.100.1";

        Assert.Equal("203.0.113.7", ImportVisitor.Read(context, isProxied: false).Address);
        Assert.Equal("198.51.100.1", ImportVisitor.Read(context, isProxied: true).Address);
    }

    [Fact]
    public void Read_ProxyWithoutAnAddress_UsesTheConnection()
    {
        var context = CreateContext("203.0.113.7");
        context.Request.Headers[ScoreImageApi.VisitorAddressHeader] = "not an address";

        Assert.Equal("203.0.113.7", ImportVisitor.Read(context, isProxied: true).Address);
    }

    [Fact]
    public void Read_Ids_AreOptional()
    {
        var browser = Guid.NewGuid();
        var ticket = Guid.NewGuid();
        var context = CreateContext("203.0.113.7");
        Assert.Equal((null, null), Ids(context));

        context.Request.Headers[ScoreImageApi.BrowserIdHeader] = "none";
        Assert.Equal((null, null), Ids(context));

        context.Request.Headers[ScoreImageApi.BrowserIdHeader] = browser.ToString();
        context.Request.Headers[ScoreImageApi.ImportTicketHeader] = ticket.ToString();
        Assert.Equal((browser, ticket), Ids(context));
    }

    private static (Guid? Browser, Guid? Ticket) Ids(HttpContext context)
    {
        var visitor = ImportVisitor.Read(context, isProxied: false);
        return (visitor.Browser, visitor.Ticket);
    }

    private static ImportVisitor ReadDirect(string address) => ImportVisitor.Read(CreateContext(address), isProxied: false);

    private static ImportVisitor ReadProxied(string address)
    {
        var context = CreateContext("10.0.0.1");
        context.Request.Headers[ScoreImageApi.VisitorAddressHeader] = address;
        return ImportVisitor.Read(context, isProxied: true);
    }

    private static DefaultHttpContext CreateContext(string address)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);
        return context;
    }
}
