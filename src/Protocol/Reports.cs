using System.Text;

namespace FocusRgb.Driver.Razer.Protocol
{
    internal sealed class Reports(IHid hid) : IDisposable
    {
        private byte _counter = 0x80;

        public void Dispose() => hid.Dispose();

        private bool Send(ReadOnlySpan<byte> payload)
        {
            var packet = new byte[91];
            packet[2] = _counter;
            _counter = (byte)(0x80 | ((_counter + 1) & 31));
            payload.CopyTo(packet.AsSpan(6));
            for (var i = 3; i <= 88; i++)
            {
                packet[89] ^= packet[i];
            }
            return hid.Set(packet);
        }

        public string? Identify()
        {
            var reply = new byte[91];
            if (!Send([0x16, 0, 0x82]) || !hid.Get(reply) || reply[1] != 2)
            {
                return null;
            }
            var serial = reply.AsSpan(9, 15);
            if (serial.ContainsAnyExceptInRange((byte)32, (byte)126))
            {
                return null;
            }
            var id = new string(Encoding.ASCII.GetString(serial).Where(char.IsAsciiLetterOrDigit).ToArray());
            return id.All(c => c == '0') ? null : "usb:1532.0287." + id.ToLowerInvariant();
        }

        public bool Software() => Send([6, 15, 2, 0, 0, 8, 0, 1]);
        public bool Hardware() => Send([6, 15, 2, 0, 0, 3]);

        public bool Write(ReadOnlySpan<byte> pixels, CancellationToken token)
        {
            Span<byte> row = stackalloc byte[77];
            for (byte i = 0; i < 7; i++)
            {
                token.ThrowIfCancellationRequested();
                ReadOnlySpan<byte> header = [0x4A, 15, 3, 0, 0, i, 0, 0x16];
                header.CopyTo(row);
                pixels.Slice(i * 69, 69).CopyTo(row[8..]);
                if (!Send(row))
                {
                    return false;
                }
            }
            return true;
        }
    }
}
