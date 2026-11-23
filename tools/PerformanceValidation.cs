using System;
using System.Collections.Generic;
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
  public long HoldoutMatch { get; set; }
  public string LabelSource { get; set; }
  public int Hero { get; set; }
  public int RankTier { get; set; }
  public int Mode { get; set; }
  public string Patch { get; set; }
  public int DurationBand { get; set; }
  public string ObservedClass { get; set; }
  public PerformanceSample[] History { get; set; }
 }
 public sealed class Dataset {
  public PerformanceSample[] Baseline { get; set; }
  public Case[] Holdout { get; set; }
 }
 public sealed class SavedMatch {
  public string Path { get; set; }
  public string Patch { get; set; }
 }
 public sealed class Manifest {
  public SavedMatch[] Matches { get; set; }
  public Case[] Labels { get; set; }
 }
 static readonly JavaScriptSerializer Serializer=new JavaScriptSerializer{MaxJsonLength=24*1024*1024,RecursionLimit=100};
 static readonly string[] Classes={"low","middle","high"};
 static bool ValidLabel(Case item){
  return item!=null&&item.Account>0&&item.PredictionBefore>0&&item.HoldoutEnd>item.PredictionBefore&&Classes.Contains(item.ObservedClass);
 }
 static PerformanceSample[] Import(SavedMatch source,string root){
  if(source==null||string.IsNullOrWhiteSpace(source.Path))return new PerformanceSample[0];
  var file=Path.GetFullPath(Path.Combine(root,source.Path));
  if(new FileInfo(file).Length>24*1024*1024)throw new InvalidDataException("Saved metadata exceeds 24 MB.");
  var info=Json.Obj(Json.Get(Json.Obj(Serializer.DeserializeObject(File.ReadAllText(file))),"match_info"));
  long match=Json.Number(info,"match_id")??0,start=Json.Number(info,"start_time")??0,duration=Json.Number(info,"duration_s")??0;
  long mode=Json.Number(info,"match_mode")??0;
  if(match<=0||start<=0||duration<600||duration>7000||Json.Number(info,"game_mode")!=1||(mode!=1&&mode!=4)||
    !FinalMatchMonitor.IsFinal(info,match.ToString())||Json.Bool(info,"not_scored"))return new PerformanceSample[0];
  var rows=(Json.Get(info,"players") as object[]??new object[0]).Select(Json.Obj).ToArray();
  if(rows.Length!=12||rows.Count(p=>Json.Number(p,"team")==0)!=6||rows.Count(p=>Json.Number(p,"team")==1)!=6||
    rows.Any(p=>!(Json.Number(p,"account_id")>0))||rows.Select(p=>Json.Number(p,"account_id")).Distinct().Count()!=12)
    return new PerformanceSample[0];
  return rows.Where(p=>!(Json.Number(p,"abandon_match_time_s")>0)).Select(p=>{
   var ranked=Json.Obj(Json.Get(p,"player_rank_data"));
   int badge=(int)(Json.Number(ranked,"initial_display_rank")??0);
   var snapshots=(Json.Get(p,"stats") as object[]??new object[0]).Select(Json.Obj)
    .Where(s=>Json.Number(s,"time_stamp_s")>=duration-3&&Json.Number(s,"time_stamp_s")<=duration+3)
    .OrderByDescending(s=>Json.Number(s,"time_stamp_s")).ToArray();
   var stats=snapshots.Length>0? snapshots[0]:new Dictionary<string,object>();
   if(snapshots.Length>1&&Json.Number(stats,"time_stamp_s")==Json.Number(snapshots[1],"time_stamp_s"))
    stats=new Dictionary<string,object>();
   return new PerformanceSample{Account=Json.Number(p,"account_id").Value,Match=match,End=start+duration,
    Hero=(int)Math.Min(int.MaxValue,Json.Number(p,"hero_id")??0),Mode=(int)mode,RankTier=ScoutProfileData.RankStep(badge).HasValue?badge/10:0,
    Patch=(source.Patch??"").Trim(),Seconds=(int)duration,Kills=Counter(p,"kills"),Deaths=Counter(p,"deaths"),Assists=Counter(p,"assists"),
    Damage=Json.Number(stats,"player_damage"),Objectives=Json.Number(stats,"boss_damage"),AllyHealing=Json.Number(stats,"teammate_healing"),NetWorth=Json.Number(p,"net_worth")};
  }).ToArray();
 }
 static int? Counter(Dictionary<string,object> row,string key){
  var count=Json.Number(row,key);return count<=int.MaxValue?(int?)count:null;
 }
 static int Prepare(string manifestPath,string output){
  var manifest=Serializer.Deserialize<Manifest>(File.ReadAllText(manifestPath));
  if(manifest==null||manifest.Matches==null||manifest.Labels==null){Console.Error.WriteLine("Manifest needs Matches and Labels arrays.");return 2;}
  var root=Path.GetDirectoryName(Path.GetFullPath(manifestPath));
  var rows=manifest.Matches.SelectMany(source=>Import(source,root)).ToArray();
  var unique=rows.GroupBy(r=>new{r.Account,r.Match}).Where(g=>g.Count()==1).Select(g=>g.First()).ToArray();
  var complete=unique.Where(r=>r.Complete).ToArray();
  var evidence=complete.ToDictionary(r=>Tuple.Create(r.Account,r.Match));
  var labels=new List<Case>();
  foreach(var c in manifest.Labels.Where(c=>ValidLabel(c)&&c.HoldoutMatch>0&&!string.IsNullOrWhiteSpace(c.LabelSource))
   .GroupBy(c=>c.Account).Where(g=>g.Count()==1).Select(g=>g.First())){
   PerformanceSample holdout;
   if(!evidence.TryGetValue(Tuple.Create(c.Account,c.HoldoutMatch),out holdout)||holdout.End!=c.HoldoutEnd||holdout.End-holdout.Seconds<c.PredictionBefore)continue;
   c.Hero=holdout.Hero;c.RankTier=holdout.RankTier;c.Mode=holdout.Mode;c.Patch=holdout.Patch;c.DurationBand=holdout.Seconds/600;
   labels.Add(c);
  }
  var accounts=new HashSet<long>(labels.Select(c=>c.Account));
  var heldMatches=new HashSet<long>(labels.Select(c=>c.HoldoutMatch));
  var baseline=complete.Where(r=>!accounts.Contains(r.Account)&&!heldMatches.Contains(r.Match)).ToArray();
  foreach(var label in labels){
   label.History=complete.Where(r=>r.Account==label.Account&&r.End<label.PredictionBefore&&!heldMatches.Contains(r.Match)&&SameCohort(r,label)).ToArray();
  }
  var dataset=new Dataset{Baseline=baseline,Holdout=labels.ToArray()};
  File.WriteAllText(output,Serializer.Serialize(dataset));
  Console.WriteLine("Imported rows="+rows.Length+" duplicate rows rejected="+(rows.Length-unique.Length)+
   " incomplete rows="+(unique.Length-complete.Length)+" baseline accounts="+baseline.Select(r=>r.Account).Distinct().Count()+
   " independent labels="+labels.Count+" rejected labels="+(manifest.Labels.Length-labels.Count));
  return 0;
 }
 public static int Main(string[] args) {
  try{
   if(args.Length==3&&args[0]=="prepare")return Prepare(args[1],args[2]);
   if(args.Length==1)return Validate(args[0],false);
   if(args.Length==2&&args[0]=="validate")return Validate(args[1],true);
   Console.Error.WriteLine("Usage: PerformanceValidation.exe prepare manifest.json dataset.json | validate dataset.json");return 2;
  }catch(Exception e){Console.Error.WriteLine(e.GetType().Name+": "+e.Message);return 2;}
 }
 static int Validate(string path,bool strict){
  var input=Serializer.Deserialize<Dataset>(File.ReadAllText(path));
  if(input==null||input.Baseline==null||input.Holdout==null){Console.Error.WriteLine("Baseline and Holdout are both required. Use prepare with a manifest and independently labeled cases.");return 2;}
  var cases=input.Holdout.Where(c=>ValidLabel(c)&&c.History!=null&&(!strict||c.HoldoutMatch>0&&!string.IsNullOrWhiteSpace(c.LabelSource)&&
   c.Hero>0&&c.RankTier>=1&&c.RankTier<=11&&(c.Mode==1||c.Mode==4)&&!string.IsNullOrWhiteSpace(c.Patch)&&c.DurationBand>0))
   .GroupBy(c=>c.Account).Where(g=>g.Count()==1).Select(g=>g.First()).ToArray();
  if(cases.Length==0){Console.Error.WriteLine("No usable independent holdout cases. Check unique accounts, label provenance, hero, patch, mode, rank tier, duration band and pre-match history.");return 2;}
  var heldAccounts=new HashSet<long>(cases.Select(c=>c.Account));
  var heldMatches=new HashSet<long>(cases.Where(c=>c.HoldoutMatch>0).Select(c=>c.HoldoutMatch));
  var baseline=input.Baseline.Where(r=>r!=null&&!heldAccounts.Contains(r.Account)&&!heldMatches.Contains(r.Match)).ToArray();
  var predictions=new Dictionary<int,string[]>();
  foreach(int size in new[]{10,15,20}) {
   var scores=cases.Select(c=>PerformanceCalibration.Score(c.Account,c.PredictionBefore,size,
    c.History.Where(r=>r!=null&&!heldMatches.Contains(r.Match)&&(!strict||SameCohort(r,c))),baseline)).ToArray();
   var labels=scores.Select(PerformanceCalibration.Classify).ToArray();
   predictions[size]=labels;
   Console.WriteLine("Sample "+size+": coverage="+labels.Count(l=>l!="unavailable")+"/"+labels.Length);
   if(labels.All(l=>l=="unavailable"))Console.WriteLine("  Check complete pre-holdout records and independent baseline coverage for the same patch, hero, mode, rank tier and duration band.");
   foreach(var actual in new[]{"low","middle","high"})
    Console.WriteLine("  observed "+actual+" -> "+string.Join(", ",new[]{"low","middle","high","unavailable"}.Select(predicted=>predicted+"="+labels.Where((l,i)=>l==predicted&&cases[i].ObservedClass==actual).Count())));
   var falseHigh=Enumerable.Range(0,cases.Length).Where(i=>labels[i]=="high"&&cases[i].ObservedClass!="high").ToArray();
   var falseLow=Enumerable.Range(0,cases.Length).Where(i=>labels[i]=="low"&&cases[i].ObservedClass!="low").ToArray();
   DescribeErrors(cases,scores,falseHigh,"false HIGH");
   DescribeErrors(cases,scores,falseLow,"false LOW");
  }
  foreach(int size in new[]{15,20}){
   var pairs=predictions[10].Zip(predictions[size],(a,b)=>new{First=a,Second=b}).Where(p=>p.First!="unavailable"&&p.Second!="unavailable").ToArray();
   Console.WriteLine("10 vs "+size+": stable="+pairs.Count(p=>p.First==p.Second)+"/"+pairs.Length);
  }
  return 0;
 }
 static bool SameCohort(PerformanceSample row,Case item){
  return row.Hero==item.Hero&&row.RankTier==item.RankTier&&row.Mode==item.Mode&&row.Patch==item.Patch&&row.Seconds/600==item.DurationBand;
 }
 static void DescribeErrors(Case[] cases,double?[] scores,int[] indices,string label){
  foreach(var group in indices.GroupBy(i=>{
   var latest=cases[i].History.Where(r=>r!=null&&r.Complete&&r.End<cases[i].PredictionBefore).OrderByDescending(r=>r.End).FirstOrDefault();
   return latest==null?"unknown cohort":latest.Hero+"/"+latest.RankTier+"/"+latest.Mode+"/"+latest.Patch+"/"+latest.Seconds/600;
  })){
   Console.WriteLine("  "+label+" cohort="+group.Key+" count="+group.Count()+" mean score="+group.Average(i=>scores[i].Value).ToString("0.0"));
  }
 }
}
