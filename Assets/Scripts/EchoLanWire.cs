using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;

// One length-prefixed connection per room. Unity state stays on the main thread.
internal sealed class EchoLanWire : IDisposable
{
    private const int MaxPayload = 4096;
    private readonly TcpClient socket;
    private readonly NetworkStream stream;
    private readonly byte[] receive = new byte[MaxPayload * 2 + 4];
    private int used;

    internal EchoLanWire(TcpClient socket)
    {
        this.socket = socket;
        socket.NoDelay = true;
        socket.SendTimeout = 180;
        stream = socket.GetStream();
    }

    internal List<byte[]> Read()
    {
        var messages = new List<byte[]>();
        int available = Math.Min(socket.Available, receive.Length - used);
        if (available > 0)
        {
            int count = stream.Read(receive, used, available);
            if (count == 0) throw new EndOfStreamException();
            used += count;
        }
        else if (socket.Client.Poll(0, SelectMode.SelectRead) && socket.Available == 0)
            throw new EndOfStreamException();

        int offset = 0;
        while (used - offset >= 2)
        {
            int length = receive[offset] | receive[offset + 1] << 8;
            if (length < 1 || length > MaxPayload) throw new IOException("Not an Echo Lantern room packet.");
            if (used - offset < length + 2) break;
            var payload = new byte[length];
            Buffer.BlockCopy(receive, offset + 2, payload, 0, length);
            messages.Add(payload);
            offset += length + 2;
        }
        if (offset > 0)
        {
            used -= offset;
            Buffer.BlockCopy(receive, offset, receive, 0, used);
        }
        return messages;
    }

    internal void Send(Action<BinaryWriter> encode)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write((ushort)0);
        encode(writer);
        int size = (int)buffer.Length;
        if (size > MaxPayload + 2) throw new IOException("Room packet is too large.");
        buffer.Position = 0;
        writer.Write((ushort)(size - 2));
        stream.Write(buffer.GetBuffer(), 0, size);
    }

    public void Dispose() => socket.Close();
}
