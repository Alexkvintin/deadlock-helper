using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DeadlockOverlay {
 public sealed class PersonalTag {
  public string Name;
  public int Color;
 }
 public sealed class PersonalNote {
  public long Account;
  public string Name,Text;
  public DateTime Modified;
  public PersonalTag[] Tags=new PersonalTag[0];
 }
 public sealed class PlayerEncounter {
  public long Account,Match;
  public string Name;
  public DateTime Date;
  public int Hero,Team,OwnHero,OwnTeam;
  public int? Winner;
 }
 public sealed class PlayerContact {
  public long Account;
  public string Name;
  public int Hero,Count;
  public DateTime Date;
  public bool Ally,Noted;
 }
 public sealed class PlayerMemory {
  public const int MaxNotes=500, MaxEncounters=6000, MaxBytes=4*1024*1024;
  const int Schema=1;
  public sealed class Document {
   public int Version;
   public PersonalNote[] Notes=new PersonalNote[0];
   public PlayerEncounter[] Encounters=new PlayerEncounter[0];
  }
  sealed class Index {
   public Document Data;
   public Dictionary<long,PersonalNote> Notes;
   public Dictionary<long,PlayerEncounter[]> Encounters;
  }
  readonly string path;
  readonly object disk=new object(), queue=new object();
  volatile Index index;
  volatile bool readOnly;
  bool recovered;
  PlayerEncounter[] pending;
  Task worker;
  volatile string lastObservation;
  public bool ReadOnly {get{return readOnly;}}
  public int Revision {get;private set;}
  public PlayerMemory(string path) {
   this.path=path;
   Document data;
   try{
    if(File.Exists(path))data=Read(path);
    else if(File.Exists(path+".bak")){data=Read(path+".bak");recovered=true;}
    else data=new Document();
   }
   catch(NotSupportedException){readOnly=true;data=new Document();}
   catch(Exception){
    try{data=Read(path+".bak");recovered=true;}
    catch(Exception){readOnly=true;data=new Document();}
   }
   index=Build(data);
  }
  static JavaScriptSerializer Serializer(){return new JavaScriptSerializer{MaxJsonLength=MaxBytes,RecursionLimit=30};}
  static Document Read(string file){
   if(new FileInfo(file).Length>MaxBytes)throw new InvalidDataException("Player memory file is too large.");
   var serializer=Serializer();
   var data=serializer.DeserializeObject(File.ReadAllText(file)) as Dictionary<string,object>;
   if(data==null||!data.ContainsKey("Notes"))throw new InvalidDataException("Invalid player memory file.");
   var result=serializer.ConvertToType<Document>(data);
   if(result.Notes==null||result.Encounters==null)throw new InvalidDataException("Invalid player memory file.");
   if(result.Version<0||result.Version>Schema)throw new NotSupportedException("Unsupported player memory format.");
   return result;
  }
  static bool AccountId(long id){return id>0&&id<=uint.MaxValue;}
  static string Clean(string text,int limit,bool multiline=false){
   text=new string((text??"").Where(c=>!char.IsControl(c)||multiline&&(c=='\r'||c=='\n'||c=='\t')).Take(limit).ToArray());
   return text.Trim();
  }
  static PersonalNote Copy(PersonalNote note){
   return new PersonalNote{Account=note.Account,Name=Clean(note.Name,64),Text=Clean(note.Text,2000,true),Modified=note.Modified,
    Tags=(note.Tags??new PersonalTag[0]).Where(t=>t!=null&&!string.IsNullOrWhiteSpace(t.Name))
      .Select(t=>new PersonalTag{Name=Clean(t.Name,32),Color=t.Color&0xffffff}).Where(t=>t.Name.Length>0)
      .GroupBy(t=>t.Name,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).Take(6).ToArray()};
  }
  static PlayerEncounter Copy(PlayerEncounter e){
   return new PlayerEncounter{Account=e.Account,Match=e.Match,Name=Clean(e.Name,64),Date=e.Date,Hero=e.Hero,Team=e.Team,OwnHero=e.OwnHero,OwnTeam=e.OwnTeam,Winner=e.Winner};
  }
  static Index Build(Document seed){
   var notes=seed.Notes.Where(n=>n!=null&&AccountId(n.Account)).Select(Copy)
    .Where(n=>n.Text.Length>0||n.Tags.Length>0).OrderByDescending(n=>n.Modified).GroupBy(n=>n.Account).Select(g=>g.First()).Take(MaxNotes).ToArray();
   var encounters=seed.Encounters.Where(e=>e!=null&&AccountId(e.Account)&&e.Match>0&&(e.Team==2||e.Team==3)&&(e.OwnTeam==2||e.OwnTeam==3)&&e.Hero>0&&e.Date!=default(DateTime))
    .GroupBy(e=>new{e.Account,e.Match}).Select(g=>g.OrderByDescending(e=>e.Winner.HasValue).ThenByDescending(e=>e.Date).First())
    .OrderByDescending(e=>e.Date).Take(MaxEncounters).ToArray();
   return new Index{Data=new Document{Version=Schema,Notes=notes,Encounters=encounters},Notes=notes.ToDictionary(n=>n.Account),
    Encounters=encounters.GroupBy(e=>e.Account).ToDictionary(g=>g.Key,g=>g.ToArray())};
  }
  static void Write(string file,Document value,bool backup){
   var bytes=Encoding.UTF8.GetBytes(Serializer().Serialize(value));
   if(bytes.Length>MaxBytes)throw new InvalidDataException("Player memory file is too large.");
   var destination=Path.GetFullPath(file);
   Directory.CreateDirectory(Path.GetDirectoryName(destination));
   var temporary=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
    using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){stream.Write(bytes,0,bytes.Length);stream.Flush(true);}
    if(File.Exists(destination))File.Replace(temporary,destination,backup?destination+".bak":null);
    else File.Move(temporary,destination);
   }finally{if(File.Exists(temporary))File.Delete(temporary);}
  }
  void Commit(Document value){
   if(readOnly)throw new InvalidOperationException("The local player memory could not be read safely.");
   var next=Build(value);Write(path,next.Data,!recovered);recovered=false;index=next;Revision++;
  }
  public bool HasNote(long account){return index.Notes.ContainsKey(account);}
  public PersonalNote Note(long account){PersonalNote note;return index.Notes.TryGetValue(account,out note)?Copy(note):null;}
  public PersonalNote[] Notes(){return index.Data.Notes.Select(Copy).ToArray();}
  public int Count(long account,long excludingMatch=0){PlayerEncounter[] values;return index.Encounters.TryGetValue(account,out values)?values.Count(e=>e.Match!=excludingMatch):0;}
  public PlayerEncounter[] Encounters(long account){
   PlayerEncounter[] values;return index.Encounters.TryGetValue(account,out values)?values.Select(Copy).ToArray():new PlayerEncounter[0];
  }
  public PlayerContact[] RecentContacts(long owner,HashSet<long> ownedMatches){
   if(owner<=0||ownedMatches==null||ownedMatches.Count==0)return new PlayerContact[0];
   var snapshot=index;
   return snapshot.Data.Encounters.Where(e=>ownedMatches.Contains(e.Match)).GroupBy(e=>e.Account).Select(g=>{
    var last=g.OrderByDescending(e=>e.Date).First();PersonalNote note;snapshot.Notes.TryGetValue(g.Key,out note);
    return new PlayerContact{Account=g.Key,Name=note!=null&&note.Name.Length>0?note.Name:string.IsNullOrEmpty(last.Name)?"Account "+g.Key:last.Name,
     Hero=last.Hero,Date=last.Date,Ally=last.Team==last.OwnTeam,Count=g.Count(),Noted=note!=null};
   }).OrderByDescending(e=>e.Date).Take(18).ToArray();
  }
  public void SaveNote(PersonalNote value){
   if(value==null||!AccountId(value.Account))throw new ArgumentException("Steam Account ID is required.");
   var note=Copy(value);note.Modified=DateTime.UtcNow;
   lock(disk){
    var data=index.Data;
    if(!index.Notes.ContainsKey(note.Account)&&data.Notes.Length>=MaxNotes)throw new InvalidOperationException("Personal note limit reached.");
    Commit(new Document{Notes=data.Notes.Where(n=>n.Account!=note.Account).Concat(new[]{note}).ToArray(),Encounters=data.Encounters});
   }
  }
  public void DeleteNote(long account){
   lock(disk){if(!index.Notes.ContainsKey(account))return;Commit(new Document{Notes=index.Data.Notes.Where(n=>n.Account!=account).ToArray(),Encounters=index.Data.Encounters});}
  }
  public void ExportNotes(string file){
   if(InternalPath(file))throw new InvalidOperationException("Choose a separate export file.");
   Write(file,new Document{Version=Schema,Notes=Notes()},false);
  }
  public int ImportNotes(string file){
   if(InternalPath(file))throw new InvalidOperationException("Choose a separate import file.");
   var notes=Build(Read(file)).Data.Notes;
   lock(disk){
    var data=index.Data;
    var merged=data.Notes.Concat(notes).GroupBy(n=>n.Account).Select(g=>g.OrderByDescending(n=>n.Modified).First()).ToArray();
    if(merged.Length>MaxNotes)throw new InvalidOperationException("The import exceeds the personal note limit.");
    Commit(new Document{Notes=merged,Encounters=data.Encounters});return notes.Length;
   }
  }
  bool InternalPath(string file){
   string resolved=Path.GetFullPath(file), primary=Path.GetFullPath(path);
   return string.Equals(resolved,primary,StringComparison.OrdinalIgnoreCase)||string.Equals(resolved,primary+".bak",StringComparison.OrdinalIgnoreCase);
  }
  public void Record(PlayerEncounter[] roster){
   lock(disk){
    var data=index.Data;
    var before=data.Encounters.ToDictionary(e=>Tuple.Create(e.Account,e.Match));
    bool changed=false;
    foreach(var entry in roster){
     var key=Tuple.Create(entry.Account,entry.Match);PlayerEncounter previous;
     if(before.TryGetValue(key,out previous)){
      if(previous.Hero==entry.Hero&&previous.Team==entry.Team&&previous.OwnHero==entry.OwnHero&&previous.OwnTeam==entry.OwnTeam&&(!entry.Winner.HasValue||previous.Winner==entry.Winner))continue;
      var revision=Copy(entry);revision.Date=previous.Date;revision.Winner=entry.Winner??previous.Winner;before[key]=revision;
     }else before[key]=Copy(entry);
     changed=true;
    }
    if(changed)Commit(new Document{Notes=data.Notes,Encounters=before.Values.ToArray()});
   }
  }
  // Called for the player's local match only. A complete 6x6 identity set proves the encounter.
  public void Observe(MatchState state,DateTime now){
   long match;
   if(readOnly||state==null||state.Demo||state.Spectator||!state.Healthy||
     !long.TryParse(state.MatchId,out match)||match<=0||state.Players.Count!=12)return;
   if(!state.Active&&!(LocalSnapshot.Ended(state.Phase)&&(state.WinningTeam==2||state.WinningTeam==3)))return;
   var players=state.Players.Values.OrderBy(p=>p.Slot).ToArray();
   var owner=players.Where(p=>p.Local).Take(2).ToArray();
   if(owner.Length!=1||players.Any(p=>!AccountId(p.AccountId)||p.Hero<=0)||players.Select(p=>p.AccountId).Distinct().Count()!=12||
     players.Count(p=>p.Team==2)!=6||players.Count(p=>p.Team==3)!=6)return;
   var winner=state.WinningTeam==2||state.WinningTeam==3?state.WinningTeam:null;
   string identity=match+"/"+winner+"/"+string.Join(",",players.Select(p=>p.AccountId+"/"+p.Team+"/"+p.Hero+"/"+p.Local));
   if(identity==lastObservation)return;
   lastObservation=identity;
   var roster=players.Where(p=>p.AccountId!=owner[0].AccountId).Select(p=>new PlayerEncounter{
    Account=p.AccountId,Match=match,Name=p.Name,Date=now,Hero=p.Hero,Team=p.Team,OwnHero=owner[0].Hero,OwnTeam=owner[0].Team,Winner=winner}).ToArray();
   lock(queue){
    pending=roster;
    if(worker==null)worker=Task.Run((Action)Drain);
   }
  }
  void Drain(){
   while(true){
    PlayerEncounter[] batch;
    lock(queue){if(pending==null){worker=null;return;}batch=pending;pending=null;}
    try{Record(batch);}catch(Exception e){Log.Write("Player encounter save",e);lastObservation=null;}
   }
  }
  public void Flush(){Task active;lock(queue)active=worker;if(active!=null)active.Wait();}
 }
}
