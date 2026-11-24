using System;
using System.Drawing;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed class ArchiveFilter:Button {
  string[] values=new string[0];
  readonly PopupMenu options;
  public int SelectedIndex{get;private set;}
  public event EventHandler SelectedIndexChanged;
  public ArchiveFilter(){
   options=new PopupMenu(this);
   Width=131;Height=31;TextAlign=ContentAlignment.MiddleLeft;AutoEllipsis=true;
   WorkspaceSkin.ButtonStyle(this);BackColor=WorkspaceSkin.Glass;Padding=new Padding(5,0,0,0);
  }
  public void Fill(int index,string[] values){
   this.values=values??new string[0];
   if(this.values.Length==0){SelectedIndex=-1;Text="";return;}
   Select(Math.Max(0,Math.Min(index,this.values.Length-1)));
  }
  public void SetSelection(int index){if(index>=0&&index<values.Length)Select(index);}
  void Select(int index){
   bool changed=SelectedIndex!=index;
   SelectedIndex=index;
   Text=values[index]+" ▾";
   if(changed&&SelectedIndexChanged!=null)SelectedIndexChanged(this,EventArgs.Empty);
  }
  protected override void OnClick(EventArgs e){
   base.OnClick(e);
   options.Reset();
   for(int i=0;i<values.Length;i++){
    int index=i;
    var entries=values;
    options.Add(values[i],()=>{if(ReferenceEquals(values,entries))Select(index);},i==SelectedIndex);
   }
   options.Show(this,new Point(0,Height));
  }
  protected override void Dispose(bool disposing){if(disposing)options.Dispose();base.Dispose(disposing);}
 }
}
