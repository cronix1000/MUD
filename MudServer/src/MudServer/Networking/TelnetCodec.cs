using System.Text;

namespace MudServer.Networking;

public static class Telnet
{
    public const byte IAC = 255;
    public const byte DONT = 254;
    public const byte DO = 253;
    public const byte WONT = 252;
    public const byte WILL = 251;
    public const byte SB = 250;
    public const byte SE = 240;
    public const byte GMCP = 201;

    public enum Event
    {
        TextByte,
        Negotiation,
        SubnegStart,
        SubnegData,
        SubnegEnd
    }

    public sealed class Decoded
    {
        public Event kind = Event.TextByte;
        public byte option = 0;
        public List<byte> data = new();
        public bool textByteEscaped = false;
    }

    public sealed class Decoder
    {
        private enum State
        {
            Normal,
            GotIAC,
            GotIACCmd,
            GotSubnegOpt,
            InSubneg,
            InSubnegGotIAC
        }

        private State state = State.Normal;
        private byte pendingCmd = 0;
        private byte pendingOpt = 0;
        private readonly List<byte> subnegBuf = new();

        public List<Decoded> feed(ReadOnlySpan<byte> data)
        {
            List<Decoded> events = new();
            if (data.IsEmpty) return events;

            foreach (byte b in data)
            {
                switch (state)
                {
                    case State.Normal:
                    {
                        if (b == IAC)
                        {
                            state = State.GotIAC;
                        }
                        else
                        {
                            Decoded d = new();
                            d.kind = Event.TextByte;
                            d.data.Add(b);
                            events.Add(d);
                        }
                        break;
                    }

                    case State.GotIAC:
                    {
                        if (b == IAC)
                        {
                            Decoded d = new();
                            d.kind = Event.TextByte;
                            d.data.Add(IAC);
                            d.textByteEscaped = true;
                            events.Add(d);
                            state = State.Normal;
                        }
                        else if (b == WILL || b == WONT || b == DO || b == DONT)
                        {
                            pendingCmd = b;
                            state = State.GotIACCmd;
                        }
                        else if (b == SB)
                        {
                            subnegBuf.Clear();
                            state = State.GotSubnegOpt;
                        }
                        else
                        {
                            state = State.Normal;
                        }
                        break;
                    }

                    case State.GotIACCmd:
                    {
                        Decoded d = new();
                        d.kind = Event.Negotiation;
                        d.option = b;
                        d.data.Add(pendingCmd);
                        events.Add(d);
                        state = State.Normal;
                        break;
                    }

                    case State.GotSubnegOpt:
                    {
                        pendingOpt = b;
                        Decoded d = new();
                        d.kind = Event.SubnegStart;
                        d.option = b;
                        events.Add(d);
                        state = State.InSubneg;
                        break;
                    }

                    case State.InSubneg:
                    {
                        if (b == IAC)
                        {
                            state = State.InSubnegGotIAC;
                        }
                        else
                        {
                            subnegBuf.Add(b);
                        }
                        break;
                    }

                    case State.InSubnegGotIAC:
                    {
                        if (b == IAC)
                        {
                            subnegBuf.Add(IAC);
                            state = State.InSubneg;
                        }
                        else if (b == SE)
                        {
                            Decoded d = new();
                            d.kind = Event.SubnegEnd;
                            d.option = pendingOpt;
                            d.data = new List<byte>(subnegBuf);
                            events.Add(d);
                            subnegBuf.Clear();
                            state = State.Normal;
                        }
                        else
                        {
                            subnegBuf.Add(IAC);
                            subnegBuf.Add(b);
                            state = State.InSubneg;
                        }
                        break;
                    }
                }
            }

            return events;
        }
    }

    public static byte[] escapeText(ReadOnlySpan<byte> text)
    {
        List<byte> @out = new(text.Length + 8);

        foreach (byte b in text)
        {
            if (b == IAC)
            {
                @out.Add(IAC);
                @out.Add(IAC);
            }
            else
            {
                @out.Add(b);
            }
        }
        return @out.ToArray();
    }

    public static byte[] buildNegotiation(byte cmd, byte opt)
    {
        return [IAC, cmd, opt];
    }

    public static byte[] buildGMCPSubneg(string module, string jsonPayload)
    {
        List<byte> @out = new(jsonPayload.Length + module.Length + 8);
        @out.Add(IAC);
        @out.Add(SB);
        @out.Add(GMCP);
        @out.Add((byte)'"');
        @out.AddRange(Encoding.UTF8.GetBytes(module));
        @out.Add((byte)'"');
        @out.Add((byte)' ');
        @out.AddRange(Encoding.UTF8.GetBytes(jsonPayload));
        @out.Add(IAC);
        @out.Add(SE);
        return @out.ToArray();
    }
}
