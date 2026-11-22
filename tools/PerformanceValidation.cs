using System;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using DeadlockOverlay;

// Offline validation over supplied, independently labeled cases. No data downloads.
static class PerformanceValidation {
 public sealed class Case {
  public long Account { get; set; }
  public long PredictionBefore { get; set; }
  public long HoldoutEnd { get; set; }
  public string ObservedClass { get; set; }
  public PerformanceSample[] History { get; set; }
 }
 public sealed class Dataset {
  public PerformanceSample[] Baseline { get; set; }
  public Case[] Holdout { get; set; }
 }
 public static int Main(string[] args) {
  if(args.Length!=1){Console.Error.WriteLine("Usage: PerformanceValidation.exe dataset.json");return 2;}
  var input=new JavaScriptSerializer{MaxJsonLength=16*1024*1024}.Deserialize<Dataset>(File.ReadAllText(args[0]));
  if(input==null||input.Baseline==null||input.Holdout==null){Console.Error.WriteLine("Missing baseline or holdout cases.");return 2;}
  var cases=input.Holdout.Where(c=>c!=null&&c.History!=null&&c.HoldoutEnd>c.PredictionBefore&&
    (c.ObservedClass=="low"||c.ObservedClass=="middle"||c.ObservedClass=="high")).ToArray();
  if(cases.Length==0){Console.Error.WriteLine("No independently labeled holdout cases.");return 2;}
  var predictions=new System.Collections.Generic.Dictionary<int,string[]>();
  foreach(int size in new[]{10,15,20}) {
   var labels=cases.Select(c=>PerformanceCalibration.Classify(PerformanceCalibration.Score(c.Account,c.PredictionBefore,size,c.History,input.Baseline))).ToArray();
   predictions[size]=labels;
   Console.WriteLine("Sample "+size+": coverage="+labels.Count(l=>l!="unavailable")+"/"+labels.Length);
   foreach(var actual in new[]{"low","middle","high"})
    Console.WriteLine("  observed "+actual+" -> "+string.Join(", ",new[]{"low","middle","high","unavailable"}.Select(predicted=>predicted+"="+labels.Where((l,i)=>l==predicted&&cases[i].ObservedClass==actual).Count())));
  }
  foreach(int size in new[]{15,20}){
   var pairs=predictions[10].Zip(predictions[size],(a,b)=>new{First=a,Second=b}).Where(p=>p.First!="unavailable"&&p.Second!="unavailable").ToArray();
   Console.WriteLine("10 vs "+size+": stable="+pairs.Count(p=>p.First==p.Second)+"/"+pairs.Length);
  }
  return 0;
 }
}
