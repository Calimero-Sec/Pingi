using System;
using System.Threading.Tasks;
using Pingi.Core;
using System.Net;

class Program
{
    static async Task<int> Main(string[] args)
    {
        Console.WriteLine("Pingi Client (console) — detecting installed games...");
        try
        {
            var games = GameDetector.DetectInstalledGames();
            foreach (var g in games)
            {
                Console.WriteLine($"- {g.Name} | {g.InstallPath} | {g.ExecutablePath} (source: {g.Source})");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Game detection failed: {ex.Message}");
        }

        Console.WriteLine();

        // If user asks for local test, start two local UDP echo servers for probes
        bool localTest = args != null && args.Length > 0 && args[0] == "--local-test";
        LocalEchoServer? echo1 = null;
        LocalEchoServer? echo2 = null;
        if (localTest)
        {
            Console.WriteLine("Starting local echo servers on ports 40000 and 40001...");
            echo1 = new LocalEchoServer(40000);
            echo2 = new LocalEchoServer(40001);
            await echo1.StartAsync();
            await echo2.StartAsync();
        }

        Console.WriteLine("Starting multipath engine (demo stub)...");
        using var engine = new MultipathEngine();
        // Add two paths (loopback examples)
        engine.AddPath("p1", new IPEndPoint(IPAddress.Loopback, 40000));
        engine.AddPath("p2", new IPEndPoint(IPAddress.Loopback, 40001));
        await engine.StartAsync();

        Console.WriteLine("Multipath engine started. Press Enter to exit.");
        Console.ReadLine();

        if (localTest)
        {
            echo1?.Stop();
            echo2?.Stop();
        }

        return 0;
    }
}
