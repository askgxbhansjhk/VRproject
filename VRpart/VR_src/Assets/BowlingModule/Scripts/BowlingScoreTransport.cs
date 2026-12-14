using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;

internal sealed class BowlingScoreTransport : IDisposable
{
    private const int Capacity = 96;
    private const int MaxResultBytes = 8192;

    private readonly string host;
    private readonly int sendPort;
    private readonly int resultPort;
    private readonly LinkedList<(string json, bool frame)> outgoing = new LinkedList<(string, bool)>();
    private readonly Queue<string> incoming = new Queue<string>();
    private bool started;
    private volatile bool stopped;
    private int sendFailed;

    public BowlingScoreTransport(string host, int sendPort, int resultPort)
    {
        this.host = host;
        this.sendPort = sendPort;
        this.resultPort = resultPort;
    }

    public void Send(string json, bool frame)
    {
        if (stopped) return;
        lock (outgoing)
        {
            if (outgoing.Count >= Capacity)
            {
                if (frame) return;
                var previous = outgoing.First;
                while (previous != null && !previous.Value.frame) previous = previous.Next;
                if (previous != null) outgoing.Remove(previous);
                else outgoing.RemoveFirst();
            }

            outgoing.AddLast((json, frame));
            if (started) return;
            started = true;
            new Thread(SendLoop) { IsBackground = true, Name = "Bowling score send" }.Start();
            new Thread(ReceiveLoop) { IsBackground = true, Name = "Bowling score receive" }.Start();
        }
    }

    public bool TakeSendFailure() => Interlocked.Exchange(ref sendFailed, 0) != 0;

    public bool TryReceive(out string result)
    {
        lock (incoming)
        {
            result = incoming.Count > 0 ? incoming.Dequeue() : null;
            return result != null;
        }
    }

    private void SendLoop()
    {
        while (!stopped)
        {
            (string json, bool frame) packet = default;
            lock (outgoing)
            {
                if (outgoing.Count > 0)
                {
                    packet = outgoing.First.Value;
                    outgoing.RemoveFirst();
                }
            }

            if (packet.json == null)
            {
                Thread.Sleep(12);
                continue;
            }

            // Preserve ordering. Retry a control message once, but never resend old motion frames.
            int limit = packet.frame ? 1 : 2;
            for (int attempt = 0; attempt < limit && !stopped; attempt++)
            {
                try
                {
                    using (var client = Connect(sendPort))
                    {
                        byte[] bytes = Encoding.UTF8.GetBytes(packet.json);
                        client.GetStream().Write(bytes, 0, bytes.Length);
                        client.Client.Shutdown(SocketShutdown.Send);
                    }
                    break;
                }
                catch (Exception error) when (IsConnectionError(error))
                {
                    if (attempt == limit - 1) Interlocked.Exchange(ref sendFailed, 1);
                    else Thread.Sleep(35);
                }
            }
        }
    }

    private void ReceiveLoop()
    {
        while (!stopped)
        {
            try
            {
                using (var client = Connect(resultPort))
                {
                    string result = ReadResult(client.GetStream());
                    if (!string.IsNullOrWhiteSpace(result))
                    {
                        lock (incoming)
                        {
                            if (incoming.Count >= Capacity) incoming.Dequeue();
                            incoming.Enqueue(result);
                        }
                    }
                }
            }
            catch (Exception error) when (IsConnectionError(error))
            {
                // No Python process or no returned score yet.
            }

            Thread.Sleep(100);
        }
    }

    private TcpClient Connect(int port)
    {
        var client = new TcpClient { SendTimeout = 600, ReceiveTimeout = 600 };
        try
        {
            if (!client.ConnectAsync(host, port).Wait(450))
                throw new TimeoutException();
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private static string ReadResult(NetworkStream stream)
    {
        using (var result = new MemoryStream())
        {
            var buffer = new byte[1024];
            while (result.Length < MaxResultBytes)
            {
                int read = stream.Read(buffer, 0, Math.Min(buffer.Length, MaxResultBytes - (int)result.Length));
                if (read == 0) return Encoding.UTF8.GetString(result.ToArray());
                int newline = Array.IndexOf(buffer, (byte)'\n', 0, read);
                result.Write(buffer, 0, newline < 0 ? read : newline);
                if (newline >= 0) return Encoding.UTF8.GetString(result.ToArray());
            }
            return null;
        }
    }

    private static bool IsConnectionError(Exception error) =>
        error is IOException || error is SocketException || error is TimeoutException || error is AggregateException;

    public void Dispose() => stopped = true;
}
