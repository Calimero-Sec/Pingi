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
        Console.WriteLine("Starting multipath engine (demo stub)...");
        using var engine = new MultipathEngine();
        // Add two dummy paths (loopback examples)
        engine.AddPath("p1", new IPEndPoint(IPAddress.Loopback, 40000));
        engine.AddPath("p2", new IPEndPoint(IPAddress.Loopback, 40001));
        await engine.StartAsync();

        Console.WriteLine("Multipath engine started. Press Enter to exit.");
        Console.ReadLine();
        return 0;
    }
}
