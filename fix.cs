// Stops two Alienware Command Center programs from filling your RAM.
// What it changes and why: README.md. Commands: status, apply, undo, test.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Xml;

class Target
{
    public string Program, File, Key, Anchor, Added;
}

static class Fix
{
    const string Folder = @"Alienware\Alienware Command Center\Subsystems\Performance\SubAgent\SCSubAgent\";
    const string Service = "DellTechHub";

    // One character per byte, so everything we do not touch stays exactly as Dell wrote it.
    static readonly Encoding Raw = Encoding.GetEncoding(28591);

    static readonly Target[] Targets =
    {
        new Target
        {
            Program = "AWPerformance.SCSubAgent",
            File = "AWPerformance.SCSubAgent.runtimeconfig.json",
            Key = "System.GC.Gen0MaxBudget",
            Anchor = "\"configProperties\": {\n",
            Added = "      \"System.GC.Gen0MaxBudget\": 262144,\n"
        },
        new Target
        {
            Program = "OCControl.Service",
            File = @"OCControlService\OCControl.Service.exe.config",
            Key = "GCgen0size",
            Anchor = "  </startup>\n",
            Added = "  <runtime>\n    <GCgen0size enabled=\"262144\"/>\n  </runtime>\n"
        }
    };

    static int Main(string[] args)
    {
        string command = args.Length > 0 ? args[0].ToLowerInvariant() : "";
        try
        {
            switch (command)
            {
                case "test": return Test();
                case "status": Status(); return 0;
                case "apply":
                case "undo": return AsAdmin(command);
                case "": return Menu();
            }
            Console.WriteLine("Use one of: status, apply, undo, test");
            return 2;
        }
        catch (Exception e)
        {
            Console.WriteLine("Something went wrong: " + e.Message);
            if (command == "apply" || command == "undo") Pause();
            return 1;
        }
    }

    static int Menu()
    {
        Status();
        Console.WriteLine();
        Console.WriteLine("Close your games first: your fans go back to Dell's default for about 10 seconds.");
        Console.WriteLine();
        Console.Write("Type F to fix, U to undo, or just press Enter to leave: ");
        string answer = (Console.ReadLine() ?? "").Trim().ToUpperInvariant();
        if (answer != "F" && answer != "U") return 0;
        int result = AsAdmin(answer == "F" ? "apply" : "undo");
        Console.WriteLine();
        Status();
        Pause();
        return result;
    }

    static void Status()
    {
        foreach (Target t in Targets)
        {
            string path = PathOf(t);
            string state = !File.Exists(path) ? "not on this PC" : Read(path).Contains(t.Key) ? "fix is on" : "fix is off";
            Process p = Process.GetProcessesByName(t.Program).FirstOrDefault();
            string ram = p == null ? "not running" : string.Format("most RAM since it started: {0:0.00} GB", p.PeakPagedMemorySize64 / 1073741824.0);
            Console.WriteLine("{0,-26} {1,-16} {2}", t.Program, state, ram);
        }
    }

    static int AsAdmin(string command)
    {
        if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
        {
            var start = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, command) { Verb = "runas", UseShellExecute = true };
            try
            {
                using (Process p = Process.Start(start)) { p.WaitForExit(); return p.ExitCode; }
            }
            catch (Win32Exception e)
            {
                if (e.NativeErrorCode != 1223) throw;
                Console.WriteLine("The admin prompt was declined. Nothing was changed.");
                return 1;
            }
        }
        int result = command == "apply" ? Apply() : Undo();
        Pause();
        return result;
    }

    static int Apply()
    {
        var changed = new List<Target>();
        int skipped = 0;
        foreach (Target t in Targets)
        {
            string path = PathOf(t);
            if (!File.Exists(path)) { Console.WriteLine(t.Program + ": not on this PC."); continue; }
            string text = Read(path);
            if (text.Contains(t.Key)) { Console.WriteLine(t.Program + ": already fixed."); continue; }
            string patched;
            try { patched = Patch(t, text); }
            catch (InvalidDataException e) { Console.WriteLine(t.Program + ": left alone. " + e.Message); skipped++; continue; }
            File.Copy(path, Backup(path), true);
            File.WriteAllText(path, patched, Raw);
            changed.Add(t);
            Console.WriteLine(t.Program + ": setting added.");
        }
        if (changed.Count == 0) return skipped;
        if (Restart(changed)) { Console.WriteLine("Done."); return skipped; }

        Console.WriteLine("The programs did not come back, so the change is being taken out again.");
        foreach (Target t in changed) Remove(t);
        Console.WriteLine(Restart(changed) ? "Everything is back as it was." : "Please restart your PC.");
        return 1;
    }

    static int Undo()
    {
        List<Target> removed = Targets.Where(Remove).ToList();
        if (removed.Count == 0) { Console.WriteLine("There was nothing to undo."); return 0; }
        bool ok = Restart(removed);
        Console.WriteLine(ok ? "Done. Dell's settings are back." : "Dell's settings are back. Please restart your PC.");
        return ok ? 0 : 1;
    }

    // Takes out only our own text, so a file Dell has updated since is never replaced by an old copy.
    static bool Remove(Target t)
    {
        string path = PathOf(t);
        if (!File.Exists(path)) return false;
        string text = Read(path), original = Unpatch(t, text);
        if (original == text) return false;
        File.WriteAllText(path, original, Raw);
        File.Delete(Backup(path));
        Console.WriteLine(t.Program + ": setting removed.");
        return true;
    }

    static string Patch(Target t, string text)
    {
        string nl = NewLine(text), anchor = t.Anchor.Replace("\n", nl);
        bool json = t.File.EndsWith(".json");
        if (json)
        {
            // Older .NET versions ignore this setting without a word (checked in the .NET 6 to 10 source).
            Match m = Regex.Match(text, "\"tfm\": *\"net([0-9]+)\\.");
            if (!m.Success || int.Parse(m.Groups[1].Value) < 10)
                throw new InvalidDataException("It needs a Command Center built on .NET 10. Update Command Center and try again.");
        }
        int at = text.IndexOf(anchor, StringComparison.Ordinal);
        if (at < 0 || at != text.LastIndexOf(anchor, StringComparison.Ordinal) || text.Contains("<runtime"))
            throw new InvalidDataException("Dell's file looks different from the one this fix was made for.");
        string patched = text.Insert(at + anchor.Length, t.Added.Replace("\n", nl));
        try
        {
            string decoded = Encoding.UTF8.GetString(Raw.GetBytes(patched)).TrimStart('\uFEFF');
            if (json) new JavaScriptSerializer().DeserializeObject(decoded);
            else new XmlDocument().LoadXml(decoded);
        }
        catch (Exception e) { throw new InvalidDataException("The changed file would not be valid: " + e.Message); }
        return patched;
    }

    static string Unpatch(Target t, string text)
    {
        return text.Replace(t.Added.Replace("\n", NewLine(text)), "");
    }

    // The settings are only read when the programs start. Returns false if they do not all come back.
    static bool Restart(List<Target> targets)
    {
        List<Target> expected = targets.Where(IsRunning).ToList();
        using (var service = new ServiceController(Service))
        {
            Console.WriteLine("Restarting Dell TechHub...");
            ServiceController[] dependents = service.DependentServices.Where(d => d.Status == ServiceControllerStatus.Running).ToArray();
            if (service.Status != ServiceControllerStatus.Stopped) service.Stop();
            service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(60));

            // They do not close with the service, at least not in Command Center 6.14.
            WaitUntil(() => !Targets.Any(IsRunning), 10);
            Process.EnterDebugMode();
            foreach (Process p in Targets.SelectMany(t => Process.GetProcessesByName(t.Program)))
                try { p.Kill(); p.WaitForExit(10000); }
                catch (InvalidOperationException) { } // it closed by itself in the meantime

            service.Start();
            service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(60));
            foreach (ServiceController d in dependents) d.Start();
        }
        return WaitUntil(() => expected.All(IsRunning), 90);
    }

    static bool WaitUntil(Func<bool> done, int seconds)
    {
        for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < seconds; Thread.Sleep(500))
            if (done()) return true;
        return done();
    }

    static bool IsRunning(Target t) { return Process.GetProcessesByName(t.Program).Length > 0; }
    static string PathOf(Target t) { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Folder + t.File); }
    static string Backup(string path) { return path + ".before-ram-fix"; }
    static string Read(string path) { return File.ReadAllText(path, Raw); }
    static string NewLine(string text) { return text.Contains("\r\n") ? "\r\n" : "\n"; }
    static void Pause() { Console.WriteLine("Press Enter to close."); Console.ReadLine(); }

    // Works on made-up files in memory. Touches nothing on the PC.
    static int Test()
    {
        string json = "{\n  \"runtimeOptions\": {\n    \"tfm\": \"net10.0\",\n    \"configProperties\": {\n      \"A\": false\n    }\n  }\n}\n";
        string xml = "\u00EF\u00BB\u00BF<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<configuration>\n  <startup>\n    <supportedRuntime version=\"v4.0\"/>\n  </startup>\n</configuration>\n";
        foreach (string nl in new[] { "\n", "\r\n" })
        {
            string[] files = { json.Replace("\n", nl), xml.Replace("\n", nl) };
            for (int i = 0; i < 2; i++)
            {
                string patched = Patch(Targets[i], files[i]);
                Check(patched.Contains(Targets[i].Key), "the setting is added");
                Check(NewLine(patched) == nl && patched.Split('\n').Length == files[i].Split('\n').Length + Targets[i].Added.Split('\n').Length - 1, "line endings are kept");
                Check(Unpatch(Targets[i], patched) == files[i], "undo gives back the same file");
                Check(Unpatch(Targets[i], files[i]) == files[i], "undo leaves an untouched file alone");
            }
        }
        Refused(Targets[0], json.Replace("net10.0", "net8.0"), "an older .NET");
        Refused(Targets[0], json.Replace("\"tfm\"", "\"other\""), "an unknown .NET");
        Refused(Targets[0], json.Replace("configProperties", "somethingElse"), "a file without the section");
        Refused(Targets[0], json.Replace("      \"A\": false\n", ""), "a section that would end up invalid");
        Refused(Targets[1], xml.Replace("startup", "begin"), "a config without startup");
        Refused(Targets[1], xml.Replace("</configuration>", "  <runtime></runtime>\n</configuration>"), "a config that already has runtime settings");
        Refused(Targets[1], xml.Replace("</configuration>", ""), "a broken config");
        Console.WriteLine("All tests passed.");
        return 0;
    }

    static void Refused(Target t, string text, string what)
    {
        try { Patch(t, text); }
        catch (InvalidDataException) { return; }
        Check(false, what + " is refused");
    }

    static void Check(bool ok, string what) { if (!ok) throw new Exception("test failed: " + what); }
}
