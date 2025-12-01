using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Xunit;
using Pingi.Core;

namespace Pingi.Core.Tests
{
    public class EdgeIntegrationTests
    {
        [Fact]
        public async Task Integration_HandshakeAndEcho()
        {
            // Try to start Go server if available; if not, skip the live integration.
            Process? goProc = null;
            try
            {
                var psi = new ProcessStartInfo("go", "run backend/edge/server.go")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = AppContext.BaseDirectory
                };
                goProc = Process.Start(psi);
            }
            catch (Exception)
            {
                // go not available or failed to start; fallback to skipping live integration
                return;
            }

            try
            {
                // wait until server responds to GETPUB (retry loop, server may take time to start)
                using var udp = new UdpClient();
                var endpoint = new IPEndPoint(IPAddress.Loopback, 50000);
                var getpub = System.Text.Encoding.ASCII.GetBytes("GETPUB");
                byte[]? serverPub = null;
                for (int i = 0; i < 20; i++)
                {
                    await udp.SendAsync(getpub, getpub.Length, endpoint);
                    var t = udp.ReceiveAsync();
                    var completed = await Task.WhenAny(t, Task.Delay(250));
                    if (completed == t)
                    {
                        var resp = t.Result;
                        if (resp.Buffer.Length == 32)
                        {
                            serverPub = resp.Buffer;
                            break;
                        }
                    }
                    await Task.Delay(100);
                }
                if (serverPub == null) throw new Exception("server did not respond with public key");

                // Initiate
                var (initiator, initiatorPub) = Tunnel.InitiateFromResponderPublicKey(serverPub);
                await udp.SendAsync(initiatorPub, initiatorPub.Length, endpoint);
                var okTask = udp.ReceiveAsync();
                var okCompleted = await Task.WhenAny(okTask, Task.Delay(1000));
                if (okCompleted != okTask) throw new Exception("server did not acknowledge initiator public");
                var ok = okTask.Result;
                Assert.Equal("OK", System.Text.Encoding.ASCII.GetString(ok.Buffer));

                var message = System.Text.Encoding.UTF8.GetBytes("hello from integration");
                var sealedMsg = initiator.Seal(message);
                await udp.SendAsync(sealedMsg, sealedMsg.Length, endpoint);

                var respTask = udp.ReceiveAsync();
                var respCompleted = await Task.WhenAny(respTask, Task.Delay(2000));
                if (respCompleted != respTask) throw new Exception("no response from server");
                var resp = respTask.Result;
                var opened = initiator.Open(resp.Buffer);
                Assert.Equal(message, opened);
            }
            finally
            {
                if (goProc != null && !goProc.HasExited)
                {
                    try { goProc.Kill(); } catch { }
                    goProc.Dispose();
                }
            }
        }
    }
}
