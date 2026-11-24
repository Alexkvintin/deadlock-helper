using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace DeadlockOverlay {
 public sealed class RankedSeason {
  public int Interval;
  public string Name;
  public long Start,End;
  public bool Includes(long time){return time>=Start&&time<End;}
 }
 public static class RankedSeasons {
  public const int All=0,Unranked=1,Current=4,Previous=5;
  public static RankedSeason[] Parse(object raw){
   var list=(raw as object[]??new object[0]).Select(Json.Obj)
    .Where(row=>Json.Str(row,"ranked_type")=="normal")
    .SelectMany(row=>(Json.Get(row,"intervals") as object[]??new object[0]).Select(Json.Obj).Select(interval=>new RankedSeason{
      Name=Json.Str(row,"name"),Interval=(int)(Json.Number(interval,"interval")??0),
      Start=Json.Number(interval,"start_timestamp")??0,End=Json.Number(interval,"end_timestamp")??0
    }))
    .Where(s=>s.Name.Length>0&&s.Interval>0&&s.Start>0&&s.End>s.Start)
    .GroupBy(s=>s.Interval).Where(g=>g.Count()==1).Select(g=>g.First()).OrderBy(s=>s.Start).ToArray();
   return list.Where(s=>list.Count(x=>x.Start<s.End&&s.Start<x.End)==1).ToArray();
  }
  public static RankedSeason Choose(RankedSeason[] list,int period,long now){
   if(period==Current)return list.FirstOrDefault(s=>s.Includes(now));
   if(period==Previous)return list.LastOrDefault(s=>s.End<=now);
   return null;
  }
  public static bool Allows(ScoutMatch match,int period,RankedSeason season){
   return period==All?match.Mode==1||match.Mode==4:period==Unranked?match.Mode==1:
    match.Mode==4&&season!=null&&season.Includes(match.Start);
  }
  public static RankedSeason[] Read(string path){
   try{return File.Exists(path)&&new FileInfo(path).Length<1024*1024?
    Parse(ArchiveTransport.Serializer().DeserializeObject(File.ReadAllText(path))):new RankedSeason[0];}
   catch(IOException){return new RankedSeason[0];}catch(ArgumentException){return new RankedSeason[0];}catch(InvalidOperationException){return new RankedSeason[0];}
  }
  public static RankedSeason[] Refresh(string path,CancellationToken token){
   var raw=ArchiveTransport.Get("/v1/assets/ranked-seasons",token);
   var seasons=Parse(raw);
   if(seasons.Length==0)throw new IOException("No validated ranked calendar");
   token.ThrowIfCancellationRequested();
   ArchiveTransport.Write(path,raw);
   return seasons;
  }
 }
 public sealed class ProfileHero {
  public int Id,Games,Scored,Wins;
  public int Ties;
  public bool Main{get{return Games>=10&&Ties==1;}}
  public double? WinRate{get{return Scored>0?(double?)Wins*100/Scored:null;}}
  public static ProfileHero Leading(ScoutMatch[] history){
   var groups=history.Where(m=>m.Hero>0).GroupBy(m=>m.Hero).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key).ToArray();
   if(groups.Length==0)return new ProfileHero();
   var first=groups[0];
   return new ProfileHero{Id=first.Key,Games=first.Count(),Scored=first.Count(m=>m.Won.HasValue),
    Wins=first.Count(m=>m.Won==true),Ties=groups.Count(g=>g.Count()==first.Count())};
  }
 }
}
