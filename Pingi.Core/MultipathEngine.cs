using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Pingi.Core
{
    public record PathMetrics(string Id, IPEndPoint Endpoint)
    {
        public double SmoothedRtt { get; set; }
        public double Loss { get; set; }
        public double Jitter { get; set; }
        public double Score { get; set; }
    }

    public class MultipathEngine : IDisposable
    {
        private readonly List<PathMetrics> _paths = new();
        private readonly CancellationTokenSource _cts = new();
        private readonly ConcurrentDictionary<string, UdpClient> _sockets = new();

        public MultipathEngine()
        {
        }

        public void AddPath(string id, IPEndPoint endpoint)
        {
            _paths.Add(new PathMetrics(id, endpoint));
        }

        public async Task StartAsync()
        {
            // start probe loops for each path
            foreach (var p in _paths)
            {
                // create a UdpClient per path for probes
                var sock = new UdpClient();
                _sockets[p.Id] = sock;
                _ = ProbeLoopAsync(p, sock, _cts.Token);
            }

            await Task.CompletedTask;
        }

        private async Task ProbeLoopAsync(PathMetrics path, UdpClient sock, CancellationToken ct)
        {
            var ep = path.Endpoint;
            var probeData = new byte[8];
            var rand = new Random();
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    // send a tiny probe (this is a stub — encryption/auth handled elsewhere)
                    rand.NextBytes(probeData);
                    await sock.SendAsync(probeData, probeData.Length, ep);
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var t = Task.Run(async () => await sock.ReceiveAsync(), ct);
                    var recv = await Task.WhenAny(t, Task.Delay(1000, ct));
                    if (recv == t)
                    {
                        sw.Stop();
                        var rtt = sw.Elapsed.TotalMilliseconds;
                        // update EWMA-like metrics (very simple)
                        path.SmoothedRtt = path.SmoothedRtt == 0 ? rtt : (path.SmoothedRtt * 0.8 + rtt * 0.2);
                        path.Loss = Math.Max(0, path.Loss * 0.9); // placeholder
                        path.Score = ComputeScore(path);
                    }
                    else
                    {
                        // timeout
                        path.Loss = Math.Min(1.0, path.Loss + 0.1);
                        path.Score = ComputeScore(path);
                    }
                }
                catch (Exception)
                {
                    // swallow for now, production should log
                    path.Loss = Math.Min(1.0, path.Loss + 0.2);
                }

                await Task.Delay(250, ct);
            }
        }

        private double ComputeScore(PathMetrics p)
        {
            // simplistic scoring: prioritize low rtt and low loss
            var rttScore = p.SmoothedRtt > 0 ? 1.0 / p.SmoothedRtt : 0.0;
            var lossScore = 1.0 - Math.Min(1.0, p.Loss);
            return rttScore * 0.7 + lossScore * 0.3;
        }

        public IEnumerable<PathMetrics> GetPaths() => _paths;

        public void Dispose()
        {
            _cts.Cancel();
            foreach (var s in _sockets.Values) s.Dispose();
        }
    }
}
