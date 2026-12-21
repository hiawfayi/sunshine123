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
  static float WireY(float x,float width,float height){return height*(.19f+.09f*(float)Math.Sin(x/Math.Max(1,width)*Math.PI*6.0));}
  static Color Mix(Color a,Color b,float t){return Color.FromArgb((int)(a.R+(b.R-a.R)*t),(int)(a.G+(b.G-a.G)*t),(int)(a.B+(b.B-a.B)*t));}
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);if(Width<1||Height<1)return;
   var g=e.Graphics;g.SmoothingMode=SmoothingMode.AntiAlias;g.PixelOffsetMode=PixelOffsetMode.HighQuality;
   float w=Width,h=Height;
   using(var bg=new LinearGradientBrush(ClientRectangle,Color.FromArgb(10,37,35),Color.FromArgb(35,84,65),LinearGradientMode.Vertical))g.FillRectangle(bg,ClientRectangle);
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
   int bulbs=Math.Max(1,(Width-12)/48);
   for(int i=0;i<bulbs;i++){
    float x=w*(i+.5f)/bulbs,y=WireY(x,w,h);float drop=4+(i%3)*4;
    float cy=y+drop+h*.19f;float bw=Math.Min(12f,h*.18f),bh=Math.Min(19f,h*.29f);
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
   // Small champagne-gold and cranberry glass ornaments alternate with the lights.
   for(int i=0;i<bulbs-1;i++){
    if(i%4!=1)continue;
    float x=w*(i+1f)/bulbs, y=WireY(x,w,h),cy=h*.73f, r=Math.Min(7.5f,h*.12f);
    if(cy-r<y+3)continue;
    using(var thread=new Pen(Color.FromArgb(180,218,181,106),1))g.DrawLine(thread,x,y,x,cy-r);
    Color tint=i%8==1?Color.FromArgb(213,174,100):Color.FromArgb(167,58,76);
    var ornament=new RectangleF(x-r,cy-r,r*2,r*2);
    using(var glass=new LinearGradientBrush(ornament,Mix(tint,Color.White,.38f),Mix(tint,Color.FromArgb(58,24,31),.45f),LinearGradientMode.ForwardDiagonal))g.FillEllipse(glass,ornament);
    using(var rim=new Pen(Color.FromArgb(175,236,209,154),.8f))g.DrawEllipse(rim,ornament);
    using(var cap=new SolidBrush(Color.FromArgb(223,189,118)))g.FillRectangle(cap,x-r*.35f,cy-r-2,r*.7f,3);
    using(var shine=new SolidBrush(Color.FromArgb(150,255,249,221)))g.FillEllipse(shine,x-r*.5f,cy-r*.55f,r*.42f,r*.30f);
   }
   // Sparse four-point star glints, slow breathing rather than rapid flashing.
   for(int i=0;i<Math.Max(1,Width/180);i++){
    float x=w*(i+.38f)/Math.Max(1,Width/180), y=h*(i%2==0?.76f:.44f);
    float r=3.2f;int a=motion?(int)(105+45*Math.Sin(phase*.5+i)):140;
    var star=new PointF[]{new PointF(x,y-r*1.5f),new PointF(x+.8f,y-.8f),new PointF(x+r,y),new PointF(x+.8f,y+.8f),new PointF(x,y+r*1.5f),new PointF(x-.8f,y+.8f),new PointF(x-r,y),new PointF(x-.8f,y-.8f)};
    using(var b=new SolidBrush(Color.FromArgb(a,255,231,171)))g.FillPolygon(b,star);
   }
   using(var gold=new Pen(Color.FromArgb(175,220,182,107),1))g.DrawLine(gold,0,h-2,w,h-2);
   using(var shadow=new Pen(Color.FromArgb(100,6,30,25),1))g.DrawLine(shadow,0,h-1,w,h-1);
  }
 }
}
