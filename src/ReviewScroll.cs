using System;
using System.Drawing;
using System.Windows.Forms;

namespace DeadlockOverlay {
 sealed class ReviewScroll:Panel {
  readonly ScrollRail rail=new ScrollRail();
  readonly ReviewDashboard dashboard;
  int offset;
  public ReviewScroll(ReviewDashboard dashboard){
   this.dashboard=dashboard;Dock=DockStyle.Fill;BackColor=Theme.Background;DoubleBuffered=true;AutoScroll=false;
   Controls.Add(dashboard);Controls.Add(rail);rail.BringToFront();
   rail.Seek+=ScrollTo;
   dashboard.SizeChanged+=(s,e)=>ApplyOffset();
   dashboard.MouseWheel+=(s,e)=>ScrollTo(offset-e.Delta/120*85);
  }
  public int Position{get{return offset;}}
  public void ScrollTo(int value){offset=value;ApplyOffset();}
  void ApplyOffset(){
   int max=Math.Max(0,dashboard.Height-ClientSize.Height);
   offset=Math.Min(max,Math.Max(0,offset));dashboard.Location=new Point(0,-offset);
   rail.SetRange(max,ClientSize.Height,offset);
  }
  protected override void OnResize(EventArgs e){
   base.OnResize(e);if(dashboard==null)return;
   dashboard.Width=Math.Max(1,ClientSize.Width-13);
   rail.SetBounds(Math.Max(0,Width-10),8,8,Math.Max(1,Height-16));
   ApplyOffset();
  }
  protected override void OnMouseWheel(MouseEventArgs e){ScrollTo(offset-e.Delta/120*85);}
 }
}
