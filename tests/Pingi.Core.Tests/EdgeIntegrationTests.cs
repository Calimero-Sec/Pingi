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
                // allow server to start
                await Task.Delay(500);

                using var udp = new UdpClient();
                var endpoint = new IPEndPoint(IPAddress.Loopback, 50000);

                // GETPUB
                var getpub = System.Text.Encoding.ASCII.GetBytes("GETPUB");
                await udp.SendAsync(getpub, getpub.Length, endpoint);
                var serverPubResp = await udp.ReceiveAsync();
                var serverPub = serverPubResp.Buffer;
                Assert.True(serverPub.Length == 32, "server pub expected 32 bytes");

                // Initiate
                var (initiator, initiatorPub) = Tunnel.InitiateFromResponderPublicKey(serverPub);
                await udp.SendAsync(initiatorPub, initiatorPub.Length, endpoint);
                var ok = await udp.ReceiveAsync();
                Assert.Equal("OK", System.Text.Encoding.ASCII.GetString(ok.Buffer));

                var message = System.Text.Encoding.UTF8.GetBytes("hello from integration");
                var sealedMsg = initiator.Seal(message);
                await udp.SendAsync(sealedMsg, sealedMsg.Length, endpoint);

                var resp = await udp.ReceiveAsync();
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
