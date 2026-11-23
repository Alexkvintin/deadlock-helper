using System;
using System.Drawing;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed class ArchiveFilter:Button {
  string[] values=new string[0];
  public int SelectedIndex{get;private set;}
  public event EventHandler SelectedIndexChanged;
  public ArchiveFilter(){
   Width=131;Height=31;TextAlign=ContentAlignment.MiddleLeft;AutoEllipsis=true;
   Theme.Skin(this);BackColor=Color.FromArgb(29,47,52);
  }
  public void Fill(int index,string[] values){
   this.values=values;
   Select(Math.Max(0,Math.Min(index,values.Length-1)));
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
   var options=new ContextMenuStrip{BackColor=Theme.Card,ForeColor=Theme.Ink};
   for(int i=0;i<values.Length;i++){
    int index=i;
    var item=new ToolStripMenuItem(values[i]){Checked=i==SelectedIndex};
    item.Click+=(s,args)=>Select(index);options.Items.Add(item);
   }
   options.Closed+=(s,args)=>options.Dispose();
   if(values.Length==0)options.Dispose();else options.Show(this,0,Height);
  }
 }
}
