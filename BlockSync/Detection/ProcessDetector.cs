
using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using BlockSync.Models;

namespace BlockSync.Detection
{
    public class ProcessDetector
    {
        private class ProcessEntry
        {
            public int ProcessId { get; set; }
            public int ParentProcessId { get; set; }
            public string Name { get; set; } = "";
            public string CommandLine { get; set; } = "";
            public string ExecutablePath { get; set; } = "";
        }


        public List<DetectedLauncher> DetectLaunchers()
        {
            var processes = GetProcesses();

            var tlauncherProcess = processes.FirstOrDefault(p =>
                p.CommandLine.Contains(
                    "org.tlauncher.tlauncher.rmo.TLauncher",
                    StringComparison.OrdinalIgnoreCase));

            var modrinthProcess = processes.FirstOrDefault(IsModrinthProcess);

            return new List<DetectedLauncher>
    {
        new()
        {
            Name = "TLauncher",
            ProcessId = tlauncherProcess?.ProcessId ?? 0,
            IsRunning = tlauncherProcess != null
        },
        new()
        {
            Name = "Modrinth App",
            ProcessId = modrinthProcess?.ProcessId ?? 0,
            IsRunning = modrinthProcess != null
        }
    };
        }


        public List<MinecraftInstance> DetectMinecraftInstances()
        {
            var processes = GetProcesses();
            var instances = new List<MinecraftInstance>();

            var javaProcesses = processes.Where(p =>
                p.Name.Equals("java.exe", StringComparison.OrdinalIgnoreCase) ||
                p.Name.Equals("javaw.exe", StringComparison.OrdinalIgnoreCase));

            foreach (var process in javaProcesses)
            {
                if (!IsMinecraftProcess(process.CommandLine))
                    continue;

                string gameDirectory =
                    GetArgumentValue(process.CommandLine, "--gameDir") ?? "";

                instances.Add(new MinecraftInstance
                {
                    ProcessId = process.ProcessId,
                    GameDirectory = gameDirectory,
                    Launcher = FindParentLauncher(process, processes),
                    ProcessName = process.Name
                });
            }

            return instances;
        }


        private static bool IsMinecraftProcess(string commandLine)
        {
            return commandLine.Contains(
                       "net.minecraft.client.main.Main",
                       StringComparison.OrdinalIgnoreCase)
                   ||
                   commandLine.Contains(
                       "net.minecraft.launchwrapper.Launch",
                       StringComparison.OrdinalIgnoreCase)
                   ||
                   commandLine.Contains(
                       "net.fabricmc.loader.impl.launch.knot.KnotClient",
                       StringComparison.OrdinalIgnoreCase)
                   ||
                   commandLine.Contains(
                       "cpw.mods.bootstraplauncher.BootstrapLauncher",
                       StringComparison.OrdinalIgnoreCase);
        }


        private static bool IsModrinthProcess(ProcessEntry process)
        {
            return process.Name.Contains(
                       "Modrinth",
                       StringComparison.OrdinalIgnoreCase)
                   ||
                   process.ExecutablePath.Contains(
                       "Modrinth",
                       StringComparison.OrdinalIgnoreCase)
                   ||
                   process.CommandLine.Contains(
                       "com.modrinth.theseus",
                       StringComparison.OrdinalIgnoreCase);
        }

        private static string FindParentLauncher(
            ProcessEntry minecraft,
            List<ProcessEntry> processes)
        {
            int parentId = minecraft.ParentProcessId;

            // Follow the parent process chain to find its launcher.
            for (int i = 0; i < 10 && parentId != 0; i++)
            {
                var parent = processes.FirstOrDefault(p =>
                    p.ProcessId == parentId);

                if (parent == null)
                    break;

                if (parent.CommandLine.Contains(
                    "org.tlauncher.tlauncher.rmo.TLauncher",
                    StringComparison.OrdinalIgnoreCase))
                    return "TLauncher";

                if (IsModrinthProcess(parent))
                    return "Modrinth App";

                parentId = parent.ParentProcessId;
            }

            return "Unknown";
        }

        private static string? GetArgumentValue(
            string commandLine,
            string argument)
        {
            var parts = System.Text.RegularExpressions.Regex.Matches(
                commandLine,
                @"(?:""([^""]*)""|(\S+))");

            for (int i = 0; i < parts.Count; i++)
            {
                string value = parts[i].Groups[1].Success
                    ? parts[i].Groups[1].Value
                    : parts[i].Groups[2].Value;

                if (value.Equals(argument, StringComparison.OrdinalIgnoreCase)
                    && i + 1 < parts.Count)
                {
                    var next = parts[i + 1];

                    return next.Groups[1].Success
                        ? next.Groups[1].Value
                        : next.Groups[2].Value;
                }
            }

            return null;
        }

        private static List<ProcessEntry> GetProcesses()
        {
            var processes = new List<ProcessEntry>();

            using var searcher = new ManagementObjectSearcher(
                "SELECT ProcessId, ParentProcessId, Name, " +
                "CommandLine, ExecutablePath FROM Win32_Process");

            using var results = searcher.Get();

            foreach (ManagementObject item in results)
            {
                processes.Add(new ProcessEntry
                {
                    ProcessId = Convert.ToInt32(item["ProcessId"]),
                    ParentProcessId = Convert.ToInt32(item["ParentProcessId"]),
                    Name = item["Name"]?.ToString() ?? "",
                    CommandLine = item["CommandLine"]?.ToString() ?? "",
                    ExecutablePath = item["ExecutablePath"]?.ToString() ?? ""
                });
            }

            return processes;
        }
    }
}
