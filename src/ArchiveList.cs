using System;
using System.Drawing;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed class ArchiveList:ListView {
  public ArchiveList(){
   View=View.Details;FullRowSelect=true;MultiSelect=false;Dock=DockStyle.Fill;BorderStyle=BorderStyle.None;
   BackColor=Theme.Background;ForeColor=Theme.Ink;UseCompatibleStateImageBehavior=false;HideSelection=false;
   OwnerDraw=true;DoubleBuffered=true;
  }
  protected override void OnDrawColumnHeader(DrawListViewColumnHeaderEventArgs e){
   using(var fill=new SolidBrush(Color.FromArgb(30,47,53)))e.Graphics.FillRectangle(fill,e.Bounds);
   var box=Rectangle.Inflate(e.Bounds,-5,0);
   TextRenderer.DrawText(e.Graphics,e.Header.Text,Font,box,Theme.Gold,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine);
  }
  protected override void OnDrawItem(DrawListViewItemEventArgs e){
   if(View!=View.Details)e.DrawDefault=true;
  }
  protected override void OnDrawSubItem(DrawListViewSubItemEventArgs e){
   var box=e.Bounds;
   if(e.ColumnIndex==0)box.Width=Columns[0].Width;
   var fill=e.Item.Selected?Color.FromArgb(36,70,68):e.ItemIndex%2==0?Theme.Background:Color.FromArgb(20,32,36);
   using(var brush=new SolidBrush(fill))e.Graphics.FillRectangle(brush,box);
   if(e.ColumnIndex==0){
    if(SmallImageList!=null&&SmallImageList.Images.ContainsKey(e.Item.ImageKey)){
     var icon=SmallImageList.Images[e.Item.ImageKey];int edge=Math.Min(box.Height-4,34);
     if(edge>0)e.Graphics.DrawImage(icon,box.X+5,box.Y+(box.Height-edge)/2,edge,edge);
     box.X+=edge+7;box.Width-=edge+7;
    }
   }
   box.Inflate(-5,0);
   if(box.Width>0)TextRenderer.DrawText(e.Graphics,e.SubItem.Text,Font,box,e.Item.Selected?Theme.Green:Theme.Ink,
    TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
  }
 }
}
