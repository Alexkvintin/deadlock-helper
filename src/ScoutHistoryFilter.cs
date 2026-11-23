using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace DeadlockOverlay {
 public sealed class ScoutHistoryFilter {
  public int Hero,Mode,Outcome,Days,MinMinutes,MaxMinutes;
  public double?[] Minimum=new double?[5];
  public bool Active{get{return Hero!=0||Mode!=0||Outcome!=0||Days!=0||MinMinutes!=0||MaxMinutes!=0||Minimum.Any(v=>v.HasValue);}}
  public ScoutMatch[] Apply(ScoutMatch[] matches,Func<long,ScoutMatchDetail> lookup,DateTime now){
   if(!Active)return matches;
   long cutoff=Days<=0?0:new DateTimeOffset(now.ToUniversalTime().AddDays(-Days)).ToUnixTimeSeconds();
   bool details=Minimum.Skip(1).Take(3).Any(v=>v.HasValue);
   return matches.Where(m=>{
    if(Hero>0&&m.Hero!=Hero||Mode>0&&m.Mode!=Mode||Outcome!=0&&m.Won!=(Outcome==1)||
       cutoff>0&&m.Start<cutoff||MinMinutes>0&&!(m.Duration>=MinMinutes*60)||MaxMinutes>0&&!(m.Duration<=MaxMinutes*60))return false;
    ScoutMatchDetail detail=details?lookup(m.Id):null;
    if(detail!=null&&(!detail.Available||detail.Match!=m.Id||detail.Hero!=m.Hero))detail=null;
    return Meets(0,ScoutProfileData.Metric(m,null,0))&&Meets(1,detail==null?null:detail.Damage)&&
     Meets(2,detail==null?null:detail.Objectives)&&Meets(3,detail==null?null:detail.Healing)&&Meets(4,m.Souls);
   }).ToArray();
  }
  bool Meets(int index,double? value){return !Minimum[index].HasValue||value>=Minimum[index];}
 }

 static class ScoutHistoryDialog {
  static string T(string en,string ru){return L.Choose(en,ru);}
  public static ScoutHistoryFilter Edit(IWin32Window owner,ScoutHistoryFilter current,ScoutMatch[] matches){
   using(var form=new Form{Text=T("Match filters","Фильтры матчей"),Size=new Size(550,590),MinimumSize=new Size(365,360),
    AutoScaleDimensions=new SizeF(96,96),AutoScaleMode=AutoScaleMode.Dpi,StartPosition=FormStartPosition.CenterParent,
    BackColor=Theme.Background,ForeColor=Theme.Ink,Font=new Font("Segoe UI",10),ShowInTaskbar=false}){
    form.Shown+=(s,e)=>Design.Fit(form);
    var scroll=new Panel{Dock=DockStyle.Fill,AutoScroll=true};
    var table=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,ColumnCount=2,Padding=new Padding(12)};
    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,56));table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,44));
    Action<string,Control> row=(label,control)=>{
     int i=table.RowCount++;table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
     table.Controls.Add(new Label{Text=label,AutoSize=true,Margin=new Padding(3,8,3,4)},0,i);
     control.Dock=DockStyle.Fill;table.Controls.Add(control,1,i);
    };
    Func<string[],int,ComboBox> selector=(items,index)=>{
     var box=new ScrollSafeComboBox{DropDownStyle=ComboBoxStyle.DropDownList,BackColor=Theme.Card,ForeColor=Theme.Ink};
     box.Items.AddRange(items);box.SelectedIndex=Math.Max(0,index);return box;
    };
    var heroes=new[]{0}.Concat(matches.Select(m=>m.Hero).Where(h=>h>0).Distinct().OrderBy(LocalSnapshot.HeroName)).ToArray();
    var hero=selector(heroes.Select(h=>h==0?T("Any hero","Любой герой"):LocalSnapshot.HeroName(h)).ToArray(),Array.IndexOf(heroes,current.Hero));
    var mode=selector(new[]{T("Any mode","Любой режим"),T("Ranked","Рейтинговый"),T("Unranked","Обычный")},current.Mode==4?1:current.Mode==1?2:0);
    var outcome=selector(new[]{T("Any result","Любой результат"),T("Victory","Победа"),T("Defeat","Поражение")},current.Outcome);
    row(T("Hero","Герой"),hero);row(T("Mode","Режим"),mode);row(T("Result","Результат"),outcome);
    Func<string,string,TextBox> entry=(label,value)=>{var box=new TextBox{Text=value,MaxLength=13,BackColor=Theme.Card,ForeColor=Theme.Ink};row(label,box);return box;};
    var days=entry(T("Last N days","Последние N дней"),current.Days>0?current.Days.ToString():"");
    var from=entry(T("Minimum minutes","Минимум минут"),current.MinMinutes>0?current.MinMinutes.ToString():"");
    var to=entry(T("Maximum minutes","Максимум минут"),current.MaxMinutes>0?current.MaxMinutes.ToString():"");
    string[] labels={T("Minimum KDA","Минимум KDA"),T("Minimum hero damage","Минимум урона героям"),T("Minimum objective damage","Минимум урона строениям"),T("Minimum healing","Минимум лечения"),T("Minimum net worth","Минимум экономики")};
    var values=labels.Select((label,i)=>entry(label,current.Minimum[i].HasValue?current.Minimum[i].Value.ToString(CultureInfo.CurrentCulture):"")).ToArray();
    var hint=new Label{AutoSize=true,MaximumSize=new Size(440,0),Margin=new Padding(3,8,3,8),ForeColor=Theme.Muted,
     Text=T("Leave fields blank to skip them. A minimum requires a recorded value.","Пустые поля не фильтруют. Для сравнения с минимумом нужен записанный показатель.")};
    table.Controls.Add(hint,0,table.RowCount++);table.SetColumnSpan(hint,2);scroll.Controls.Add(table);
    ScoutHistoryFilter result=null;
    var buttons=new FlowLayoutPanel{Dock=DockStyle.Bottom,Height=45};
    var apply=new Button{Text=T("Apply","Применить"),AutoSize=true};var clear=new Button{Text=T("Clear filters","Сбросить"),AutoSize=true};
    apply.Click+=(s,e)=>{
     int d,f,t;
     var filter=new ScoutHistoryFilter{Hero=heroes[hero.SelectedIndex],Mode=new[]{0,4,1}[mode.SelectedIndex],Outcome=outcome.SelectedIndex};
     bool valid=Integer(days.Text,3650,out d)&Integer(from.Text,1440,out f)&Integer(to.Text,1440,out t);
     filter.Days=d;filter.MinMinutes=f;filter.MaxMinutes=t;
     for(int i=0;i<values.Length;i++){
      if(string.IsNullOrWhiteSpace(values[i].Text))continue;
      double number;
      if(double.TryParse(values[i].Text,NumberStyles.AllowDecimalPoint,CultureInfo.CurrentCulture,out number)&&number>=0&&number<=1000000000)filter.Minimum[i]=number;
      else valid=false;
     }
     if(!valid||t>0&&f>t){hint.Text=T("Check the numeric limits and the duration range.","Проверьте числовые значения и диапазон длительности.");return;}
     result=filter;form.DialogResult=DialogResult.OK;
    };
    clear.Click+=(s,e)=>{result=new ScoutHistoryFilter();form.DialogResult=DialogResult.OK;};
    buttons.Controls.Add(apply);buttons.Controls.Add(clear);
    form.Controls.Add(scroll);form.Controls.Add(buttons);Theme.Skin(buttons);form.AcceptButton=apply;form.ShowDialog(owner);return result;
   }
  }
  static bool Integer(string text,int max,out int value){value=0;return string.IsNullOrWhiteSpace(text)||int.TryParse(text,out value)&&value>=0&&value<=max;}
 }
}
