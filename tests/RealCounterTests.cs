using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using DeadlockOverlay;

static class RealCounterTests {
    const BindingFlags Members=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    static void Check(bool result,string message) { if(!result)throw new InvalidOperationException(message); }
    static Dictionary<string,object> Snapshot(ReplayDemoData replay,int second,int focus,long sequence,bool blankInventory=false) {
        var roster=replay.Players.Select((actor,index)=>{
            var sample=replay.ExactSample(actor,second);
            return (object)new Dictionary<string,object>{
                {"slot",index},{"team",actor.Team},{"hero_id",actor.Hero},{"name","Player "+(index+1)},
                {"steam_id",actor.Account.ToString()},{"is_local",index==focus},{"items",sample==null||blankInventory?null:sample.Items},
                {"unspent_souls",sample==null?null:sample.Souls}
            };
        }).ToArray();
        return new Dictionary<string,object>{
            {"kind","snapshot"},{"session","replay-verification-"+replay.Match},{"sequence",sequence},{"match_id",replay.Match},
            {"phase","GameInProgress"},{"seconds",second},{"players",roster}
        };
    }
    static ItemSuggestion[] Evaluate(HudAdvice advice,MatchState state,Settings settings,ReplayDemoData replay,int second,int focus,long sequence,bool blankInventory=false) {
        var sample=Snapshot(replay,second,focus,sequence,blankInventory);
        Check(state.Apply(LocalSnapshot.Packet(sample),DateTime.UtcNow),"snapshot applied");
        advice.Update(state,LocalSnapshot.Map(sample),settings);
        var context=advice.CurrentContext;
        Check(context.Enemies.Length==6&&context.Focus.Hero==replay.Players[focus].Hero,"resolved actual six opponents and correct perspective");
        Check(context.LaneEnemies.Length==0,"no unconfirmed lanes inferred from demo");
        var picks=advice.GetCategory(CounterMode.Auto);
        Check(picks.Length>0&&picks.All(p=>p.Cost>0&&p.Target.Length>0&&p.Why.Length>0),"specific automatic recommendations");
        Check(picks.All(p=>!context.OwnedItems.Contains(p.Id)),"recorded inventory suppresses duplicates");
        Check(picks.All(p=>!context.Souls.HasValue||p.Affordable==(p.Cost<=context.Souls)),"affordability follows recorded souls");
        return picks;
    }
    static void Capture(SettingsWindow window,string name) {
        Application.DoEvents();window.Update();Check(GetForegroundWindow()!=window.Handle,"capture window did not take focus");
        using(var bitmap=new Bitmap(window.Width,window.Height)){
            window.DrawToBitmap(bitmap,new Rectangle(Point.Empty,window.Size));
            var area=new Rectangle((window.Width-window.ClientSize.Width)/2,window.Height-window.ClientSize.Height-7,window.ClientSize.Width,window.ClientSize.Height);
            using(var cropped=bitmap.Clone(area,System.Drawing.Imaging.PixelFormat.Format24bppRgb))cropped.Save(name);
        }
    }
    [STAThread] static void Main(string[] args) {
        string output=args[0],recordings=args[1],source=args[2];
        Directory.CreateDirectory(output);
        typeof(SettingsManager).GetField("Folder").SetValue(null,Path.Combine(output,"isolated"));
        typeof(SettingsManager).GetField("FilePath").SetValue(null,Path.Combine(SettingsManager.Folder,"settings.json"));
        UiReview.Active=true;Application.EnableVisualStyles();
        var json=ArchiveTransport.Serializer();
        var helper=HelperSource.Parse(json.DeserializeObject(File.ReadAllText(Path.Combine(source,"core.json"))),json.DeserializeObject(File.ReadAllText(Path.Combine(source,"helper.json"))),json.DeserializeObject(File.ReadAllText(Path.Combine(source,"items.json"))));
        var replay=ReplayDemoData.Read(Path.Combine(recordings,"134924960.json"),134924960);
        var other=ReplayDemoData.Read(Path.Combine(recordings,"134319322.json"),134319322);
        Check(replay!=null&&other!=null,"two real demo indexes");
        var settings=new Settings { Scout=new ScoutOptions { Network=false,AutoOpen=false } };
        var state=new MatchState();
        using(var advice=new HudAdvice(helper))using(var window=new SettingsWindow(settings,()=>{},_=>{})) {
            typeof(SettingsWindow).GetMethod("AttachCounters",Members).Invoke(window,new object[]{advice});
            var panel=(CounterAdvicePanel)typeof(SettingsWindow).GetProperty("CounterPanel",Members).GetValue(window,null);
            window.StartPosition=FormStartPosition.Manual;window.Location=new Point(-16000,-16000);window.ShowInTaskbar=false;window.Size=new Size(1280,780);
            window.Show();window.SelectPage(15);
            var early=Evaluate(advice,state,settings,replay,240,0,1);
            Check(advice.CurrentContext.InventoryKnown,"recorded second supplies inventory");
            panel.RefreshAdvice();Capture(window,Path.Combine(output,"counter-early-en.png"));
            var late=Evaluate(advice,state,settings,replay,1550,0,2);
            Check(!early.Take(4).Select(p=>p.Id).SequenceEqual(late.Take(4).Select(p=>p.Id)),"stage and purchases change recommendations");
            panel.RefreshAdvice();Capture(window,Path.Combine(output,"counter-late-en.png"));
            var alternate=Evaluate(advice,state,settings,other,540,0,1);
            Check(!late.Take(4).Select(p=>p.Id).SequenceEqual(alternate.Take(4).Select(p=>p.Id)),"a different real lineup changes recommendations");
            Evaluate(advice,state,settings,other,540,0,2,true);Check(!advice.CurrentContext.InventoryKnown,"team fallback remains available without inventory");
            state.Healthy=false;advice.Update(state,new MapSnapshot { Fresh=true,Seconds=540 },settings);
            Check(advice.GetCategory(CounterMode.Auto).Length==0,"invalid connection clears recommendations");
            Evaluate(advice,state,settings,other,540,0,3);
            L.Language="ru";panel.RefreshAdvice(true);Capture(window,Path.Combine(output,"counter-team-ru.png"));
            Console.WriteLine("Real demo 134924960 at 04:00: "+string.Join(", ",early.Take(4).Select(p=>p.Name)));
            Console.WriteLine("Real demo 134924960 at 25:50: "+string.Join(", ",late.Take(4).Select(p=>p.Name)));
            Console.WriteLine("Real demo 134319322 at 09:00: "+string.Join(", ",alternate.Take(4).Select(p=>p.Name)));
            window.Hide();
        }
    }
}
