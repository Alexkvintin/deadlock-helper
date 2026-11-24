using System;
using System.Collections.Generic;
using System.Linq;

namespace DeadlockOverlay {
 public sealed class NoteDraft {
  public const int MaxTags=6,MaxText=2000,MaxTag=32;
  public static readonly int[] Palette={0x72d8c6,0xe7be77,0xbea7ef,0x88b9ed,0xf09990,0xb0cf85,0xd8a579,0xb4c2ce};
  public readonly long Account;
  public readonly string Name;
  public readonly PersonalNote Original;
  public readonly List<PersonalTag> Tags;
  public string Text;
  public NoteDraft(PlayerMemory store,long account,string name){
   Account=account;Name=name??"";Original=store.Note(account);Text=Original==null?"":Original.Text;
   Tags=new List<PersonalTag>(Original==null?new PersonalTag[0]:Original.Tags.Select(t=>new PersonalTag{Name=t.Name,Color=t.Color}));
  }
  public bool Empty{get{return string.IsNullOrWhiteSpace(Text)&&Tags.Count==0;}}
  public bool Dirty{
   get{
    if(Original==null)return !Empty;
    return Text!=Original.Text||Tags.Count!=Original.Tags.Length||
     Tags.Zip(Original.Tags,(a,b)=>a.Name==b.Name&&a.Color==b.Color).Any(same=>!same);
   }
  }
  public void Save(PlayerMemory store){
   if(Empty)throw new InvalidOperationException(L.Choose("Write a note or add a tag.","Напишите заметку или добавьте метку."));
   if(Text==null||Text.Length>MaxText||Tags.Count>MaxTags||
    Tags.Any(t=>t==null||string.IsNullOrWhiteSpace(t.Name)||t.Name.Length>MaxTag||t.Name.Any(char.IsControl)||t.Color<0||t.Color>0xffffff)||
    Tags.Select(t=>t.Name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=Tags.Count)
    throw new InvalidOperationException(L.Choose("Use distinct tag names and check the length of the note.","Проверьте длину заметки и используйте разные названия меток."));
   store.SaveNote(new PersonalNote{Account=Account,Name=Name,Text=Text,Tags=Tags.ToArray()});
  }
  public static PersonalTag[] Suggestions(PlayerMemory store){
   return store.Notes().SelectMany(n=>n.Tags).GroupBy(t=>t.Name,StringComparer.OrdinalIgnoreCase)
    .OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key,StringComparer.CurrentCultureIgnoreCase).Take(24).Select(g=>g.First()).ToArray();
  }
 }
}
