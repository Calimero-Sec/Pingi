using System;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Xunit;
using Pingi.Core;

namespace Pingi.Core.Tests
{
    public class ReplayTests
    {
        private async Task<Process?> StartGoServerAsync()
        {
            try
            {
                var psi = new ProcessStartInfo("go", "run backend/edge/server.go")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WorkingDirectory = AppContext.BaseDirectory
                };
                return Process.Start(psi);
            }
            catch
            {
                return null;
            }
        }

        [Fact]
        public async Task ServerHandlesReorderAndDetectsReplay()
        {
            var proc = await StartGoServerAsync();
            if (proc == null) return; // skip if go not available
            try
            {
                await Task.Delay(500);
                using var udp = new UdpClient();
                var endpoint = new IPEndPoint(IPAddress.Loopback, 50000);

                // GETPUB
                var getpub = System.Text.Encoding.ASCII.GetBytes("GETPUB");
                await udp.SendAsync(getpub, getpub.Length, endpoint);
                var serverPubResp = await udp.ReceiveAsync();
                var serverPub = serverPubResp.Buffer;

                var (initiator, initiatorPub) = Tunnel.InitiateFromResponderPublicKey(serverPub);
                await udp.SendAsync(initiatorPub, initiatorPub.Length, endpoint);
                var ok = await udp.ReceiveAsync();
                Assert.Equal("OK", System.Text.Encoding.ASCII.GetString(ok.Buffer));

                // create two messages
                var m1 = System.Text.Encoding.UTF8.GetBytes("m1");
                var m2 = System.Text.Encoding.UTF8.GetBytes("m2");
                var s1 = initiator.Seal(m1); // counter 0
                var s2 = initiator.Seal(m2); // counter 1

                // send out-of-order: s2 then s1 -> both should be accepted
                await udp.SendAsync(s2, s2.Length, endpoint);
                var r2 = await udp.ReceiveAsync();
                Assert.True(r2.Buffer.Length >= 28);

                await udp.SendAsync(s1, s1.Length, endpoint);
                var r1 = await udp.ReceiveAsync();
                Assert.True(r1.Buffer.Length >= 28);

                // resend s1 -> should be detected as replay (server responds with "REPLAY")
                await udp.SendAsync(s1, s1.Length, endpoint);
                var rep = await udp.ReceiveAsync();
                Assert.Equal("REPLAY", System.Text.Encoding.ASCII.GetString(rep.Buffer));
            }
            finally
            {
                if (proc != null && !proc.HasExited) { try { proc.Kill(); } catch { } proc.Dispose(); }
            }
        }
    }
}
