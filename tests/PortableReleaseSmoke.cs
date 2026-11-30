using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using DeadlockOverlay;

static class PortableReleaseSmoke {
    [STAThread] static void Main(string[] args) {
        string isolated=Path.GetFullPath(args[0]);
        Directory.CreateDirectory(isolated);
        typeof(SettingsManager).GetField("Folder").SetValue(null,isolated);
        typeof(SettingsManager).GetField("FilePath").SetValue(null,Path.Combine(isolated,"settings.json"));
        var assembly=typeof(SettingsManager).Assembly;
        var product=FileVersionInfo.GetVersionInfo(assembly.Location);
        if(product.ProductVersion!="1.11.1-beta.1")throw new InvalidOperationException("Wrong executable in clean ZIP");
        var stopwatch=Stopwatch.StartNew();
        assembly.GetType("DeadlockOverlay.Program").GetMethod("Main",BindingFlags.Static|BindingFlags.NonPublic)
            .Invoke(null,new object[]{new[]{"--minimized","--exit-after","3"}});
        if(stopwatch.Elapsed.TotalSeconds<2.8)throw new InvalidOperationException("App exited before idle smoke interval");
        var log=Path.Combine(isolated,"errors.log");
        if(File.Exists(log)&&File.ReadLines(log).Any(line=>line.Contains("Startup:")||line.Contains("UI error:")||line.Contains("Fatal:")))throw new InvalidOperationException("Startup log contains an unhandled error");
        Console.WriteLine("Production app started minimized and exited normally from clean ZIP");
        var replay=new ReplayDataProvider(isolated);
        long id=134924960;
        using(var cancel=new CancellationTokenSource(TimeSpan.FromMinutes(4))){
            var demo=replay.Load(id,args[1],false,cancel.Token,Console.WriteLine);
            if(demo.Players.Length!=12||demo.Build!=6860||!demo.Players.All(p=>p.Samples.Any(s=>s.Health>0)))throw new InvalidOperationException("Unexpected real demo result");
            if(replay.Load(id,null,false,cancel.Token,_=>{}).Players.Length!=12)throw new InvalidOperationException("Reopen failed");
            Console.WriteLine("Imported real demo {0} with packaged parser, build {1}, {2} players, {3} events. Offline reopen passed.",id,demo.Build,demo.Players.Length,demo.Events.Length);
        }
    }
}
