using Encoding = System.Text.Encoding;
using static MudServer.Networking.Telnet;

namespace MudServer.Tests;

public class TelnetCodecTests
{
    private static string asString(List<byte> bytes)
    {
        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    private static List<Decoded> feedAll(Decoder dec, params byte[] bytes)
    {
        return dec.feed(bytes);
    }

    private static List<Decoded> feedAll(Decoder dec, string s)
    {
        return dec.feed(Encoding.UTF8.GetBytes(s));
    }

    private static int countOf(List<Decoded> events, Event kind)
    {
        int n = 0;
        foreach (Decoded e in events)
        {
            if (e.kind == kind) ++n;
        }
        return n;
    }

    private static Decoded? firstOf(List<Decoded> events, Event kind)
    {
        foreach (Decoded e in events)
        {
            if (e.kind == kind) return e;
        }
        return null;
    }

    [Fact]
    public void PlainTextProducesOneTextBytePerByte()
    {
        Decoder dec = new();
        List<Decoded> events = feedAll(dec, "look\r\n");
        Assert.Equal(6, countOf(events, Event.TextByte));
        Assert.Equal(0, countOf(events, Event.Negotiation));
        Assert.Equal(0, countOf(events, Event.SubnegStart));
    }

    [Fact]
    public void IacIacCollapsesToASingleEscapedTextByte()
    {
        Decoder dec = new();
        List<Decoded> events = feedAll(dec, IAC, IAC);
        Assert.Single(events);
        Assert.Equal(Event.TextByte, events[0].kind);
        Assert.True(events[0].textByteEscaped);
        Assert.NotEmpty(events[0].data);
        Assert.Equal(IAC, events[0].data[0]);
    }

    [Fact]
    public void IacWillGmcpProducesANegotiationWithTheGmcpOption()
    {
        Decoder dec = new();
        List<Decoded> events = feedAll(dec, IAC, WILL, GMCP);
        Assert.Single(events);
        Assert.Equal(Event.Negotiation, events[0].kind);
        Assert.Equal(GMCP, events[0].option);
        Assert.NotEmpty(events[0].data);
        Assert.Equal(WILL, events[0].data[0]);
    }

    [Fact]
    public void IacDoEchoProducesANegotiationWithTheEchoOption()
    {
        Decoder dec = new();
        List<Decoded> events = feedAll(dec, IAC, DO, 1);
        Assert.Single(events);
        Assert.Equal(Event.Negotiation, events[0].kind);
        Assert.Equal(1, events[0].option);
        Assert.NotEmpty(events[0].data);
        Assert.Equal(DO, events[0].data[0]);
    }

    [Fact]
    public void GmcpPacketProducesSubnegStartAndSubnegEndWithTheVerbatimPayload()
    {
        Decoder dec = new();
        const string payload = "\"Char.Vitals\" {\"hp\":42}";
        List<byte> bytes = [IAC, SB, GMCP];
        bytes.AddRange(Encoding.UTF8.GetBytes(payload));
        bytes.AddRange([IAC, SE]);

        List<Decoded> events = feedAll(dec, bytes.ToArray());

        Assert.Equal(1, countOf(events, Event.SubnegStart));
        Assert.Equal(1, countOf(events, Event.SubnegEnd));

        Assert.Equal(GMCP, firstOf(events, Event.SubnegStart)!.option);

        Decoded? end = firstOf(events, Event.SubnegEnd);
        Assert.NotNull(end);
        Assert.Equal(GMCP, end.option);
        Assert.Equal(payload, asString(end.data));
    }

    [Fact]
    public void InterleavedTextAndNegotiationAreAllDecoded()
    {
        Decoder dec = new();
        const string a = "look\r\n";
        const string b = "north\n";
        List<byte> bytes = new(Encoding.UTF8.GetBytes(a));
        bytes.AddRange([IAC, WILL, GMCP]);
        bytes.AddRange(Encoding.UTF8.GetBytes(b));

        List<Decoded> events = feedAll(dec, bytes.ToArray());

        Assert.Equal(a.Length + b.Length, countOf(events, Event.TextByte));
        Assert.Equal(1, countOf(events, Event.Negotiation));

        Decoded? neg = firstOf(events, Event.Negotiation);
        Assert.NotNull(neg);
        Assert.Equal(GMCP, neg.option);
    }

    [Fact]
    public void IacIacInsideASubnegotiationIsPreservedAsALiteralByte()
    {
        Decoder dec = new();
        List<Decoded> events = feedAll(dec,
            IAC, SB, 99,
            (byte)'f', (byte)'o', (byte)'o',
            IAC, IAC,
            (byte)'b', (byte)'a', (byte)'r',
            IAC, SE);

        Decoded? end = firstOf(events, Event.SubnegEnd);
        Assert.NotNull(end);
        Assert.Equal(7, end.data.Count);
        Assert.Equal(new byte[] { (byte)'f', (byte)'o', (byte)'o', IAC, (byte)'b', (byte)'a', (byte)'r' }, end.data);
    }

    [Fact]
    public void IacSeOutsideASubnegotiationIsDropped()
    {
        Decoder dec = new();
        List<Decoded> events = feedAll(dec, IAC, SE, (byte)'h', (byte)'i');
        Assert.Equal(2, countOf(events, Event.TextByte));
        Assert.Equal(0, countOf(events, Event.SubnegEnd));
    }

    [Fact]
    public void ChunkBoundaryAfterIacWaitsForTheNextChunk()
    {
        Decoder dec = new();

        List<Decoded> e1 = feedAll(dec, (byte)'h', (byte)'i', IAC);
        List<Decoded> e2 = feedAll(dec, WILL, GMCP, (byte)'x');

        Assert.Equal(2, countOf(e1, Event.TextByte));
        Assert.Equal(0, countOf(e1, Event.Negotiation));

        Assert.Equal(1, countOf(e2, Event.TextByte));
        Assert.Equal(1, countOf(e2, Event.Negotiation));
        Decoded? neg = firstOf(e2, Event.Negotiation);
        Assert.NotNull(neg);
        Assert.Equal(GMCP, neg.option);
    }

    [Fact]
    public void ChunkBoundaryAfterTheCommandByteWaitsForTheOptionByte()
    {
        Decoder dec = new();

        List<Decoded> e1 = feedAll(dec, IAC, DO);
        List<Decoded> e2 = feedAll(dec, 31, (byte)'x');

        Assert.Equal(0, countOf(e1, Event.Negotiation));
        Assert.Equal(1, countOf(e2, Event.Negotiation));
        Decoded? neg = firstOf(e2, Event.Negotiation);
        Assert.NotNull(neg);
        Assert.Equal(31, neg.option);
        Assert.Equal(1, countOf(e2, Event.TextByte));
    }

    [Fact]
    public void SubnegotiationIsReassembledAcrossChunkBoundaries()
    {
        Decoder dec = new();

        List<Decoded> e1 = feedAll(dec, IAC, SB, GMCP, (byte)'"', (byte)'M', (byte)'"', (byte)' ');
        List<Decoded> e2 = feedAll(dec, (byte)'{', (byte)'"', (byte)'h', (byte)'p', (byte)'"', (byte)':', (byte)'1', (byte)'}');
        List<Decoded> e3 = feedAll(dec, IAC, SE, (byte)'X');

        Assert.Equal(1, countOf(e1, Event.SubnegStart));
        Assert.Equal(0, countOf(e1, Event.SubnegEnd));
        Assert.Equal(0, countOf(e2, Event.SubnegEnd));
        Assert.Equal(1, countOf(e3, Event.SubnegEnd));

        Decoded? end = firstOf(e3, Event.SubnegEnd);
        Assert.NotNull(end);
        Assert.Equal("\"M\" {\"hp\":1}", asString(end.data));
        Assert.Equal(1, countOf(e3, Event.TextByte));
    }

    [Fact]
    public void EmptyInputIsANoOp()
    {
        Decoder dec = new();
        Assert.Empty(dec.feed(ReadOnlySpan<byte>.Empty));
    }

    [Fact]
    public void EscapeTextDoublesEvery0xFF()
    {
        byte[] input = [.. "hello"u8, 0xFF, .. "world"u8];
        byte[] expected = [.. "hello"u8, 0xFF, 0xFF, .. "world"u8];

        byte[] @out = escapeText(input);

        Assert.Equal(12, @out.Length);
        Assert.Equal(expected, @out);
    }

    [Fact]
    public void EscapeTextLeavesTextWithout0xFFUnchanged()
    {
        Assert.Equal("look north"u8.ToArray(), escapeText("look north"u8));
    }

    [Fact]
    public void BuildNegotiationProducesTheCanonicalThreeBytes()
    {
        byte[] will = buildNegotiation(WILL, GMCP);
        Assert.Equal(3, will.Length);
        Assert.Equal(IAC, will[0]);
        Assert.Equal(WILL, will[1]);
        Assert.Equal(GMCP, will[2]);

        byte[] doe = buildNegotiation(DO, GMCP);
        Assert.Equal(3, doe.Length);
        Assert.Equal(DO, doe[1]);
    }

    [Fact]
    public void BuildGmcpSubnegEmitsTheCanonicalFrame()
    {
        byte[] s = buildGMCPSubneg("Char.Vitals", "{\"hp\":42}");
        Assert.Equal(Encoding.Latin1.GetBytes("\u00ff\u00fa\u00c9\"Char.Vitals\" {\"hp\":42}\u00ff\u00f0"), s);
    }

    [Fact]
    public void BuiltGmcpFrameRoundTripsThroughTheDecoder()
    {
        byte[] frame = buildGMCPSubneg("Room.Info", "{\"num\":3}");
        Decoder dec = new();

        List<Decoded> events = dec.feed(frame);

        Assert.Equal(1, countOf(events, Event.SubnegStart));
        Assert.Equal(1, countOf(events, Event.SubnegEnd));
        Decoded? end = firstOf(events, Event.SubnegEnd);
        Assert.NotNull(end);
        Assert.Equal(GMCP, end.option);
        Assert.Equal("\"Room.Info\" {\"num\":3}", asString(end.data));
    }
}
