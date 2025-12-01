using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

public class LocalEchoServer
{
    private readonly int _port;
    private UdpClient? _udp;
    private CancellationTokenSource? _cts;

    public LocalEchoServer(int port)
    {
        _port = port;
    }

    public Task StartAsync()
    {
        _cts = new CancellationTokenSource();
        _udp = new UdpClient(_port);
        return Task.Run(() => RunLoop(_cts.Token));
    }

    private async Task RunLoop(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var result = await _udp!.ReceiveAsync();
                // echo back the received payload to sender
                await _udp.SendAsync(result.Buffer, result.Buffer.Length, result.RemoteEndPoint);
            }
        }
        catch (ObjectDisposedException) { }
        catch (Exception) { }
    }

    public void Stop()
    {
        try
        {
            _cts?.Cancel();
            _udp?.Close();
            _udp?.Dispose();
        }
        catch { }
    }
}
