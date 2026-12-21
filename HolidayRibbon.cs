using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Diagnostics;

namespace RocketSkillDesk {
 // Dedicated decorative strip: no overlay over cards or interactive controls.
 sealed class HolidayRibbon : Control {
  readonly Timer timer;
  readonly Stopwatch watch=Stopwatch.StartNew();
  readonly Random random=new Random(4927);
  readonly Flake[] flakes=new Flake[48];
  double phase=0;
  long last;
  bool motion=true, disposed=false;
  Form linkedForm;
  static readonly Color[] palette={Color.FromArgb(240,189,90),Color.FromArgb(227,91,101),Color.FromArgb(246,231,189),Color.FromArgb(91,184,146),Color.FromArgb(153,202,217)};
  class Flake {public float x,y,size,speed,drift; public int alpha;}
  public HolidayRibbon(){
   SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
   BackColor=Theme.PineDark;TabStop=false;AccessibleName="圣诞彩灯与飘雪装饰";
   for(int i=0;i<flakes.Length;i++)flakes[i]=new Flake{x=(float)random.NextDouble(),y=(float)random.NextDouble(),size=0.8f+(float)random.NextDouble()*1.8f,speed=7+(float)random.NextDouble()*13,drift=(float)(random.NextDouble()*2-1),alpha=random.Next(46,132)};
   timer=new Timer{Interval=60};timer.Tick+=(o,e)=>TickFrame();
  }
  public bool MotionEnabled {get{return motion;}set{if(motion==value)return;motion=value;UpdateTimer();Invalidate();}}
  protected override void OnHandleCreated(EventArgs e){base.OnHandleCreated(e);if(!disposed){AttachForm();UpdateTimer();}}
  protected override void OnParentChanged(EventArgs e){base.OnParentChanged(e);if(timer!=null&&!disposed){AttachForm();UpdateTimer();}}
  protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(timer!=null)UpdateTimer();}
  void AttachForm(){
   Form f=FindForm();if(f==linkedForm)return;DetachForm();linkedForm=f;if(f!=null){f.Resize+=FormChanged;f.VisibleChanged+=FormChanged;}
  }
  void DetachForm(){if(linkedForm!=null){linkedForm.Resize-=FormChanged;linkedForm.VisibleChanged-=FormChanged;linkedForm=null;}}
  void FormChanged(object sender,EventArgs e){UpdateTimer();}
  void UpdateTimer(){
   if(timer==null||disposed)return;bool active=motion&&IsHandleCreated&&Visible&&linkedForm!=null&&linkedForm.Visible&&linkedForm.WindowState!=FormWindowState.Minimized;
   if(active&&!timer.Enabled){last=watch.ElapsedMilliseconds;timer.Start();}else if(!active&&timer.Enabled)timer.Stop();
  }
  void TickFrame(){
   long now=watch.ElapsedMilliseconds;double dt=Math.Min(.12,Math.Max(0,(now-last)/1000.0));last=now;phase+=dt;
   float h=Math.Max(1,Height),w=Math.Max(1,Width);
   foreach(var f in flakes){f.y+=(float)(f.speed*dt/h);f.x+=(float)((f.drift*4+Math.Sin(phase*.48+f.y*6)*3)*dt/w);if(f.y>1.04f){f.y=-.04f;f.x=(float)random.NextDouble();}if(f.x<0)f.x+=1;if(f.x>1)f.x-=1;}
   Invalidate();
  }
  protected override void Dispose(bool disposing){if(disposing&&!disposed){disposed=true;DetachForm();if(timer!=null){timer.Stop();timer.Dispose();}watch.Stop();}base.Dispose(disposing);}
  static float WireY(float x,float width,float height){return height*(.23f+.12f*(float)Math.Sin(x/Math.Max(1,width)*Math.PI*6.0));}
  static Color Mix(Color a,Color b,float t){return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));}
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);if(Width<1||Height<1)return;
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
   float w=Width,h=Height;
   using(var bg=new LinearGradientBrush(ClientRectangle,Color.FromArgb(14,54,47),Color.FromArgb(35,86,68),LinearGradientMode.Horizontal))g.FillRectangle(bg,ClientRectangle);
   // Slow snow stays in the banner; it does not cover the content area.
   int limit=Math.Min(flakes.Length,Math.Max(12,Width/23));
   for(int i=0;i<limit;i++){var f=flakes[i];float x=f.x*w,y=f.y*h,r=f.size;
    using(var p=new SolidBrush(Color.FromArgb(f.alpha,231,247,239)))g.FillEllipse(p,x-r,y-r,r*2,r*2);
    if(i%10==0){using(var pen=new Pen(Color.FromArgb(f.alpha,246,232,190),.75f)){g.DrawLine(pen,x-r*2,y,x+r*2,y);g.DrawLine(pen,x,y-r*2,x,y+r*2);}}
   }
   // Small evergreen branches around the two ends, painted behind the bulbs.
   for(int side=0;side<2;side++){
    float origin=side==0?0:w;float direction=side==0?1:-1;
    for(int branch=0;branch<3;branch++){
     float len=32+branch*15, y0=3+branch*4;
     using(var stem=new Pen(Color.FromArgb(127,81,122,85),1.2f))g.DrawLine(stem,origin,y0,origin+direction*len,y0+9);
     for(int j=1;j<9;j++){
      float t=j/9f,x=origin+direction*len*t,y=y0+9*t;
      using(var needle=new Pen(j%2==0?Color.FromArgb(135,104,161,111):Color.FromArgb(145,57,118,85),1.1f)){
       g.DrawLine(needle,x,y,x-direction*6,y-6*(1-t));
       g.DrawLine(needle,x,y,x-direction*8,y+8*(1-t));
      }
     }
    }
   }
   // Layered, softly sagging garland wire.
   int points=Math.Max(16,Width/10);var line=new PointF[points+1];
   for(int i=0;i<=points;i++){float x=w*i/points;line[i]=new PointF(x,WireY(x,w,h));}
   using(var shadow=new Pen(Color.FromArgb(70,5,23,20),4))g.DrawLines(shadow,line);
   using(var wire=new Pen(Color.FromArgb(130,170,126,65),1.1f))g.DrawLines(wire,line);
   int bulbs=Math.Max(1,(Width-12)/42);
   for(int i=0;i<bulbs;i++){
    float x=w*(i+.5f)/bulbs,y=WireY(x,w,h);float drop=3+(i%3)*3;
    float cy=y+drop+h*.18f;float bw=Math.Min(9f,h*.18f),bh=Math.Min(14f,h*.29f);
    float gain=motion?(float)(.78+.22*Math.Sin(phase*.75+i*1.77)):.98f;
    Color c=palette[(i*3+i/5)%palette.Length];
    // Glow is drawn with translucent, broad halos and does not flash.
    for(int k=4;k>=1;k--){float halo=3+k*3;using(var b=new SolidBrush(Color.FromArgb((int)((7+3*(5-k))*gain),c)))g.FillEllipse(b,x-bw/2-halo,cy-bh/2-halo,bw+halo*2,bh+halo*2);}
    using(var stem=new Pen(Color.FromArgb(164,191,147,94),1))g.DrawLine(stem,x,y,x,cy-bh/2);
    using(var cap=new SolidBrush(Color.FromArgb(190,153,110,55)))g.FillRectangle(cap,x-bw*.34f,cy-bh*.61f,bw*.68f,bh*.23f);
    var rect=new RectangleF(x-bw/2,cy-bh/2,bw,bh);
    using(var bulb=new LinearGradientBrush(rect,Mix(c,Color.White,.29f+.18f*gain),Mix(c,Color.FromArgb(65,33,26),.25f-.12f*gain),LinearGradientMode.ForwardDiagonal))g.FillEllipse(bulb,rect);
    using(var outer=new Pen(Color.FromArgb(155,c),.8f))g.DrawEllipse(outer,rect);
    using(var shine=new SolidBrush(Color.FromArgb(190,255,255,235)))g.FillEllipse(shine,rect.X+1.7f,rect.Y+2,bw*.21f,bh*.3f);
   }
   using(var gold=new Pen(Color.FromArgb(110,220,182,107),1))g.DrawLine(gold,0,h-1,w,h-1);
  }
 }
}
