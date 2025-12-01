using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace Pingi.Core
{
    public record GameInfo(string Name, string InstallPath, string ExecutablePath, string Source);

    public static class GameDetector
    {
        public static IEnumerable<GameInfo> DetectInstalledGames()
        {
            var results = new List<GameInfo>();
            results.AddRange(DetectFromUninstallRegistry());
            results.AddRange(DetectSteamGames());
            results.AddRange(DetectEpicGames());
            results.AddRange(DetectGogGames());
            results.AddRange(DetectBattleNet());

            var unique = new Dictionary<string, GameInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in results)
            {
                if (string.IsNullOrEmpty(g.ExecutablePath) && string.IsNullOrEmpty(g.InstallPath)) continue;
                var key = g.ExecutablePath ?? g.InstallPath;
                if (!unique.ContainsKey(key)) unique[key] = g;
            }
            return unique.Values;
        }

        static IEnumerable<GameInfo> DetectFromUninstallRegistry()
        {
            var results = new List<GameInfo>();
            string[] roots = { @"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall", @"SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall" };
            foreach (var root in roots)
            {
                using var hk = Registry.LocalMachine.OpenSubKey(root);
                if (hk == null) continue;
                foreach (var sub in hk.GetSubKeyNames())
                {
                    using var key = hk.OpenSubKey(sub);
                    try
                    {
                        var displayName = key.GetValue("DisplayName") as string;
                        var installLocation = key.GetValue("InstallLocation") as string;
                        var displayIcon = key.GetValue("DisplayIcon") as string;
                        if (!string.IsNullOrEmpty(displayName))
                        {
                            string exePath = ResolveExecutablePathFromIcon(displayIcon, installLocation);
                            results.Add(new GameInfo(displayName, installLocation, exePath, "RegistryUninstall"));
                        }
                    }
                    catch { /* ignore per-key errors */ }
                }
            }
            return results;
        }

        static string ResolveExecutablePathFromIcon(string iconStr, string installLocation)
        {
            if (string.IsNullOrEmpty(iconStr)) return null;
            var match = Regex.Match(iconStr, "^\"?(?<path>[^,\"]+)\"?");
            if (match.Success)
            {
                var path = match.Groups["path"].Value;
                if (File.Exists(path)) return path;
            }
            if (!string.IsNullOrEmpty(installLocation) && Directory.Exists(installLocation))
            {
                var exe = Directory.GetFiles(installLocation, "*.exe", SearchOption.TopDirectoryOnly);
                if (exe.Length > 0) return exe[0];
            }
            return null;
        }

        static IEnumerable<GameInfo> DetectSteamGames()
        {
            var results = new List<GameInfo>();
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\\Valve\\Steam");
                if (key == null) return results;
                var steamPath = key.GetValue("SteamPath") as string;
                if (string.IsNullOrEmpty(steamPath)) return results;
                var configPath = Path.Combine(steamPath, "steamapps");
                var libraryVdf = Path.Combine(configPath, "libraryfolders.vdf");
                var libraries = new List<string> { configPath };
                if (File.Exists(libraryVdf))
                {
                    var txt = File.ReadAllText(libraryVdf);
                    var rx = new Regex("\"path\"\\s+\"(?<p>[^\"]+)\"", RegexOptions.IgnoreCase);
                    foreach (Match m in rx.Matches(txt)) libraries.Add(Path.Combine(m.Groups["p"].Value, "steamapps"));
                }
                foreach (var lib in libraries)
                {
                    if (!Directory.Exists(lib)) continue;
                    foreach (var mf in Directory.EnumerateFiles(lib, "*.acf", SearchOption.TopDirectoryOnly))
                    {
                        try
                        {
                            var content = File.ReadAllText(mf);
                            var nameMatch = Regex.Match(content, "\"name\"\\s+\"(?<name>[^\"]+)\"");
                            var installMatch = Regex.Match(content, "\"installdir\"\\s+\"(?<dir>[^\"]+)\"");
                            if (nameMatch.Success && installMatch.Success)
                            {
                                var name = nameMatch.Groups["name"].Value;
                                var dir = installMatch.Groups["dir"].Value;
                                var possible = Path.Combine(Path.GetDirectoryName(lib), "common", dir);
                                string exe = null;
                                if (Directory.Exists(possible))
                                {
                                    exe = FindLikelyExe(possible);
                                }
                                results.Add(new GameInfo(name, possible, exe, "Steam"));
                            }
                        }
                        catch { }
                    }
                }
            }
            catch { }
            return results;
        }

        static string FindLikelyExe(string dir)
        {
            var executables = Directory.GetFiles(dir, "*.exe", SearchOption.AllDirectories);
            if (executables.Length == 0) return null;
            var best = Array.Find(executables, e => Path.GetFileNameWithoutExtension(e).Equals(Path.GetFileName(dir), StringComparison.OrdinalIgnoreCase));
            if (best != null) return best;
            long max = 0; string pick = executables[0];
            foreach (var e in executables)
            {
                var size = new FileInfo(e).Length;
                if (size > max) { max = size; pick = e; }
            }
            return pick;
        }

        static IEnumerable<GameInfo> DetectEpicGames()
        {
            var results = new List<GameInfo>();
            var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            var manifestDir = Path.Combine(programData, "Epic", "EpicGamesLauncher", "Data", "Manifests");
            if (!Directory.Exists(manifestDir)) return results;
            foreach (var f in Directory.EnumerateFiles(manifestDir, "*.item", SearchOption.TopDirectoryOnly))
            {
                try
                {
                    var txt = File.ReadAllText(f);
                    var nameMatch = Regex.Match(txt, "\"DisplayName\"\\s*:\\s*\"(?<n>[^\"]+)\"");
                    var installMatch = Regex.Match(txt, "\"InstallLocation\"\\s*:\\s*\"(?<p>[^\"]+)\"");
                    if (nameMatch.Success)
                    {
                        var name = nameMatch.Groups["n"].Value;
                        var p = installMatch.Success ? installMatch.Groups["p"].Value : null;
                        var exe = p != null && Directory.Exists(p) ? FindLikelyExe(p) : null;
                        results.Add(new GameInfo(name, p, exe, "Epic"));
                    }
                } catch { }
            }
            return results;
        }

        static IEnumerable<GameInfo> DetectGogGames()
        {
            var results = new List<GameInfo>();
            var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            var path = Path.Combine(programData, "GOG.com", "Galaxy", "storage");
            if (!Directory.Exists(path)) return results;
            foreach (var f in Directory.EnumerateFiles(path, "*.json", SearchOption.AllDirectories))
            {
                try
                {
                    var txt = File.ReadAllText(f);
                    var nameMatch = Regex.Match(txt, "\"title\"\\s*:\\s*\"(?<t>[^\"]+)\"");
                    var installMatch = Regex.Match(txt, "\"path\"\\s*:\\s*\"(?<p>[^\"]+)\"");
                    if (nameMatch.Success)
                    {
                        var n = nameMatch.Groups["t"].Value;
                        var p = installMatch.Success ? installMatch.Groups["p"].Value : null;
                        var exe = p != null && Directory.Exists(p) ? FindLikelyExe(p) : null;
                        results.Add(new GameInfo(n, p, exe, "GOG"));
                    }
                } catch { }
            }
            return results;
        }

        static IEnumerable<GameInfo> DetectBattleNet()
        {
            var results = new List<GameInfo>();
            var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            var dir = Path.Combine(programData, "Battle.net", "Agent", "Cache");
            if (!Directory.Exists(dir)) return results;
            var commonPaths = new[] {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Battle.net"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Battle.net")
            };
            foreach (var p in commonPaths)
            {
                if (!Directory.Exists(p)) continue;
                foreach (var exe in Directory.GetFiles(p, "*.exe", SearchOption.AllDirectories))
                {
                    results.Add(new GameInfo(Path.GetFileNameWithoutExtension(exe), Path.GetDirectoryName(exe), exe, "Battle.net"));
                }
            }
            return results;
        }
    }
}
