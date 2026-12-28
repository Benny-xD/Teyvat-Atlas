// LIVE 3.2. The render thread only reads snapshots. Its predictions have no
// path back into the measurement stream, map anchors, route or loot logic.
using System;
using System.IO;
using System.Threading;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Box=System.Drawing.Rectangle;

internal sealed partial class AtlasLive {
 sealed class View580 {
  public double[] scene;
  public string background,caption;
  public string[] icons;
  public double[][] pins;
  public double zoom;
  public Box bounds;
  public IntPtr game;
  public int epoch,serial,limit;
  public bool protect,measured,untrusted,hold;
  public long stamp;
 }
 sealed class Motion580 {
  public double x,y,body,cam,yaw;
  public double speed,lead,dx,dy,tx,ty;
  double vx,vy,ax,ay,last;
  int epoch=-1,serial=-1,consistent;
  long fixedAt;
  
  public void Clear(){epoch=-1;serial=-1;}
  public bool Step(View580 v,double now){
   var s=v.scene;
   bool fresh=v.serial!=serial;
   bool resume=fresh&&v.measured&&v.stamp-fixedAt>=300&&
     ((s[0]-x)*(s[0]-x)+(s[1]-y)*(s[1]-y))*s[4]*s[4]>9;
   bool reset=epoch!=v.epoch||last>now||now-last>350||resume||fresh&&s[11]>0||
     Math.Pow(x-s[0],2)+Math.Pow(y-s[1],2)>2025;
   if(reset){
    x=tx=ax=s[0];y=ty=ay=s[1];yaw=s[5];body=s[6];cam=s[7];
    vx=vy=dx=dy=speed=lead=0;consistent=0;fixedAt=v.measured?v.stamp:-1000;
    last=now;serial=v.serial;epoch=v.epoch;return true;
   }
   double dt=Math.Max(.001,Math.Min(.05,(now-last)/1000.0));last=now;
   double k=s[4];
   if(fresh){
    serial=v.serial;
    if(v.untrusted){consistent=0;dx=dy=speed=0;fixedAt=-1000;}
    if(v.measured&&v.stamp>fixedAt){
     double gap=v.stamp-fixedAt,mx=s[0]-ax,my=s[1]-ay;
     double dist=Math.Sqrt(mx*mx+my*my)*k;
     if(gap>150||dist>12||dist<.17||gap<6||Math.Pow(s[0]-tx,2)*k*k+Math.Pow(s[1]-ty,2)*k*k<.0484){
      dx=dy=speed=0;consistent=0;
     }else{
      double a=mx*1000/gap,b=my*1000/gap;
      double rate=Math.Sqrt(a*a+b*b)*k;
      double cosine=(a*dx+b*dy)/Math.Max(.000001,Math.Sqrt((a*a+b*b)*(dx*dx+dy*dy)));
      if(cosine<.72||rate>180){dx=dy=0;consistent=0;}
      if(rate<=180){
       double blend=consistent==0?1:1-Math.Exp(-gap*.024);
       dx+=(a-dx)*blend;dy+=(b-dy)*blend;consistent=Math.Min(8,consistent+1);
      }
      speed=Math.Sqrt(dx*dx+dy*dy)*k;
     }
     ax=s[0];ay=s[1];fixedAt=v.stamp;
    }
    // Dead band anchored at the last accepted target, so slow motion
    // accumulates instead of disappearing into successive small steps.
    if(!v.hold&&(speed>3||((s[0]-tx)*(s[0]-tx)+(s[1]-ty)*(s[1]-ty))*k*k>.22*.22)){
     tx=s[0];ty=s[1];
    }
   }
   double age=Math.Max(0,now-fixedAt);
   // Cap extrapolation to 3 logical pixels. Ease it back to zero by 300 ms.
   double t=Math.Max(0,Math.Min(1,(age-150)/150));
   double horizon=consistent>=2&&speed>3?Math.Min(.060,Math.Min(3/speed,(age+16)/1000))*(1-t*t*(3-2*t)):0;
   lead=horizon*speed;
   double goalX=tx+dx*horizon,goalY=ty+dy*horizon;
   if(Math.Abs(s[2]-goalX)*k>32||Math.Abs(s[3]-goalY)*k>32){
    goalX=tx;goalY=ty;lead=0;
   }
   double ox=x,oy=y,oa=yaw,ob=body,oc=cam;
   double w=Damping571(speed);
   if((!v.untrusted&&age>=300)||((x-goalX)*(x-goalX)+(y-goalY)*(y-goalY))*k*k<.0064&&(vx*vx+vy*vy)*k*k<9){
    x=goalX;y=goalY;vx=vy=0;
   }else{
    x=Spring570(x,goalX,ref vx,dt,w);y=Spring570(y,goalY,ref vy,dt,w);
   }
   double alpha=1-Math.Exp(-30*dt);
   yaw=Angle563(yaw,s[5],alpha);body=Angle563(body,s[6],alpha);cam=Angle563(cam,s[7],alpha);
   return fresh||x!=ox||y!=oy||oa!=yaw||ob!=body||oc!=cam;
  }
 }
 static int Limit580(int request,int refresh,int cadence){
  int cap=request==0?(cadence>=33?60:cadence>=22?90:120):request;
  if(cap!=30&&cap!=60&&cap!=90&&cap!=120)cap=60;
  return Math.Min(cap,refresh<24||refresh>1000?60:refresh);
 }
 // A one-shot high resolution waitable timer avoids the 15.6 ms quantum of
 // the thread-pool timer on Windows. Older systems keep the managed fallback.
 sealed class Pulse580:IDisposable {
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
  static extern IntPtr CreateWaitableTimerExW(IntPtr a,string name,uint flags,uint access);
  [DllImport("kernel32.dll")]
  static extern bool SetWaitableTimer(IntPtr h,ref long at,int period,IntPtr cb,IntPtr arg,bool resume);
  readonly Timer fallback;
  EventWaitHandle alarm;
  RegisteredWaitHandle subscription;
  public Pulse580(TimerCallback callback){
   fallback=new Timer(callback,null,Timeout.Infinite,Timeout.Infinite);
   try{
    IntPtr h=CreateWaitableTimerExW(IntPtr.Zero,null,2,0x100002);
    if(h!=IntPtr.Zero){
     alarm=new AutoResetEvent(false);
     alarm.SafeWaitHandle=new Microsoft.Win32.SafeHandles.SafeWaitHandle(h,true);
     subscription=ThreadPool.RegisterWaitForSingleObject(alarm,delegate(object state,bool timeout){callback(null);},null,Timeout.Infinite,false);
    }
   }catch{if(alarm!=null)alarm.Dispose();alarm=null;}
   Schedule(1);
  }
  public void Schedule(double ms){
   long at=-(long)Math.Max(5000,ms*10000);
   if(alarm==null||!SetWaitableTimer(alarm.SafeWaitHandle.DangerousGetHandle(),ref at,0,IntPtr.Zero,IntPtr.Zero,false))
    fallback.Change(Math.Max(1,(int)Math.Ceiling(ms)),Timeout.Infinite);
  }
  public void Dispose(){
   if(subscription!=null)subscription.Unregister(null);
   if(alarm!=null)alarm.Dispose();fallback.Dispose();
  }
 }
 // A monitor or Auto can change the active cap. Keep only matching
 // observations in each percentile, including when Auto switches back.
 sealed class Samples580 {
  readonly int[] values=new int[180],rates=new int[180],work=new int[180];
  int next;
  public void Add(int hz,int value){
   rates[next]=hz;values[next]=value;
   next=(next+1)%values.Length;
  }
  public int P95(int hz){
   int n=0;
   for(int i=0;i<values.Length;i++)if(rates[i]==hz)work[n++]=values[i];
   if(n==0)return 0;
   Array.Sort(work,0,n);
   return work[(n*95-1)/100];
  }
 }
 sealed class Render580 : IDisposable {
  readonly Stopwatch time;
  volatile View580 current;
  volatile bool stopping;
  public volatile bool failed,visible;
  public volatile int tier,frames,age,p95,gap95,hz,late,bridging;
  int posted,measured=-1;
  double due,previous;
  readonly Samples580 ages=new Samples580(),gaps=new Samples580();
  Dispatcher dispatcher;
  Pulse580 timer;
  HwndSource window;
  DrawingVisual visual;
  Box bounds;
  bool protectedWindow;
  readonly Motion580 motion=new Motion580();
  readonly bool bench;
  public Render580(Stopwatch sw,bool offline=false){time=sw;bench=offline;}
  public void Start(){
   var thread=new Thread(Run){IsBackground=true,Name="Atlas Radar 3.2"};
   thread.SetApartmentState(ApartmentState.STA);thread.Start();
  }
  public void Publish(View580 frame){current=frame;}
  public void Dispose(){
   current=null;stopping=true;
   var d=dispatcher;if(d!=null)try{d.BeginInvokeShutdown(DispatcherPriority.Send);}catch{}
  }
  void Run(){
   try{
    dispatcher=Dispatcher.CurrentDispatcher;
    tier=RenderCapability.Tier>>16;
    var param=new HwndSourceParameters("Atlas LIVE 3.2"){
     Width=2,Height=2,PositionX=-5000,PositionY=-5000,
     WindowStyle=unchecked((int)0x80000000),ExtendedWindowStyle=0x08000000|0x80|0x20|0x80000,
     UsesPerPixelOpacity=true
    };
    using(window=new HwndSource(param)){
     visual=new DrawingVisual();
     RenderOptions.SetBitmapScalingMode(visual,BitmapScalingMode.LowQuality);
     window.RootVisual=visual;
     window.CompositionTarget.RenderMode=RenderMode.Default;
     if(stopping)return;
     using(timer=new Pulse580(Wake)){
      if(!stopping)Dispatcher.Run();
     }
    }
   }catch{failed=true;}
   finally{visible=false;if(!stopping)failed=true;}
  }
  void Wake(object state){
   if(stopping||Interlocked.Exchange(ref posted,1)!=0)return;
   try{dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(Tick));}catch{failed=true;}
  }
  [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd,int flag);
  void Hide(){
   if(visible)ShowWindow(window.Handle,0);
   visible=false;motion.Clear();previous=due=0;bridging=0;
  }
  void Tick(){
   Interlocked.Exchange(ref posted,0);
   if(stopping)return;
   double wait=16;
   try{
    var v=current;double now=time.Elapsed.TotalMilliseconds;
    if(v==null||!bench&&(v.game==IntPtr.Zero||GetForegroundWindow()!=v.game)||now-v.stamp>750){
     Hide();return;
    }
    bool changedRate=hz!=v.limit;
    if(changedRate){
     due=previous=0;
     p95=ages.P95(v.limit);gap95=gaps.P95(v.limit);
     hz=v.limit;
    }
    double period=1000.0/hz;
    if(due<=0||now-due>period)due=now;
    due+=period;
    if(v.protect!=protectedWindow){
     if(!SetWindowDisplayAffinity(window.Handle,v.protect?17u:0u))throw new InvalidOperationException();
     protectedWindow=v.protect;
    }
    bool changed=motion.Step(v,now);
    bool repaint=changed||v!=drawn||bounds!=v.bounds||!visible;
    bridging=motion.lead>0?1:0;
    if(repaint){
     using(var g=visual.RenderOpen()){
      g.PushTransform(new MatrixTransform(window.CompositionTarget.TransformFromDevice));
      Draw(g,v,motion);g.Pop();
     }
     var latest=current;
     if(latest==null||latest.epoch!=v.epoch||!bench&&v.game!=GetForegroundWindow()){Hide();return;}
     if(!visible||bounds!=v.bounds){
      bounds=v.bounds;
      if(!bench&&!SetWindowPos(window.Handle,new IntPtr(-1),bounds.X,bounds.Y,bounds.Width,bounds.Height,0x0050))throw new InvalidOperationException();
     }
     visible=true;drawn=v;frames++;
     double done=time.Elapsed.TotalMilliseconds;
     if(v.serial!=measured){
      measured=v.serial;age=(int)Math.Max(0,done-v.stamp);ages.Add(hz,age);
     }
     if(previous>0&&done-previous<250){
      int gap=(int)Math.Round(done-previous);
      gaps.Add(hz,gap);
      if(gap>period*1.65)late++;
     }
     if(frames%30==1||changedRate||gap95==0){p95=ages.P95(hz);gap95=gaps.P95(hz);}
     previous=done;
    }else previous=0;
    wait=Math.Max(.5,due-time.Elapsed.TotalMilliseconds);
   }catch{failed=true;Hide();dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);}
   finally{if(!stopping&&!failed)timer.Schedule(wait);}
  }
  View580 drawn;
  string texture;
  readonly string[] sources=new string[2];
  readonly BitmapSource[] images=new BitmapSource[2];
  BitmapSource map;
  static BitmapSource Decode580(string base64){
   if(String.IsNullOrEmpty(base64))return null;
   using(var stream=new MemoryStream(Convert.FromBase64String(base64))){
    var src=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
    src.Freeze();return src;
   }
  }
  static Brush Color580(uint rgb){
   var b=new SolidColorBrush(Color.FromArgb((byte)(rgb>>24),(byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb));
   b.Freeze();return b;
  }
  static readonly Point zero=new Point();
  static readonly Geometry arrow=Shape("M0,-11 L8,6 0,3.8 -8,6 Z"),target=Shape("M10,0 L-7,-8 -4,0 -7,8 Z"),
   fan=Shape("M0,0 L-67.103,-99.485 A120,120 0 0 1 67.103,-99.485 Z");
  static Geometry Shape(string s){var x=Geometry.Parse(s);x.Freeze();return x;}
  static readonly Brush cyan=Color580(0xff64fbff),gold=Color580(0xffffe19b),dark=Color580(0xff101b31),rim=Color580(0xd6edfbff),
   halo=Color580(0x5539d4f7),lit=Color580(0x6ef3b22a);
  static readonly Pen outline=new Pen(dark,2.4){LineJoin=PenLineJoin.Round};
  static readonly Typeface font=new Typeface("Segoe UI Semibold");
  static Render580(){outline.Freeze();}
  string savedLabel;
  Geometry caption;
  static Geometry Label(string text,double size,double max){
   var fmt=new FormattedText(text,System.Globalization.CultureInfo.CurrentUICulture,FlowDirection.LeftToRight,font,size,Brushes.White,1.0);
   fmt.TextAlignment=TextAlignment.Center;fmt.MaxLineCount=1;fmt.Trimming=TextTrimming.CharacterEllipsis;fmt.MaxTextWidth=max;
   var geo=fmt.BuildGeometry(new Point(-max/2,-fmt.Height/2));geo.Freeze();return geo;
  }
  static readonly Geometry north=Label("N",15,30),floor=Label("Jiné patro",9,54);
  static void Mark(DrawingContext dc,Geometry item,double x,double y,Brush b){
   dc.PushTransform(new TranslateTransform(x,y));dc.DrawGeometry(dark,outline,item);dc.DrawGeometry(b,null,item);dc.Pop();
  }
  public void Draw(DrawingContext dc,View580 v,Motion580 m){
   if(texture!=v.background){map=Decode580(v.background);texture=v.background;}
   if(map==null)throw new InvalidOperationException();
   for(int i=0;i<2;i++)if(v.icons!=null&&v.icons.Length==2&&sources[i]!=v.icons[i]){
    images[i]=Decode580(v.icons[i]);sources[i]=v.icons[i];
   }
   var s=v.scene;
   double unit=v.bounds.Width/336.0,k=s[4],ox=(s[2]-m.x)*k,oy=(s[3]-m.y)*k;
   if(ox*ox+oy*oy>33*33){m.Clear();m.Step(v,v.stamp);ox=(s[2]-m.x)*k;oy=(s[3]-m.y)*k;}
   dc.PushTransform(new MatrixTransform(unit,0,0,unit,168*unit,168*unit));
   dc.PushClip(new EllipseGeometry(zero,132,132));
   dc.PushTransform(new RotateTransform(-m.yaw));
   dc.DrawImage(map,new Rect(ox-168,oy-168,336,336));
   if(m.cam>=0){
    var cone=new RadialGradientBrush(Color.FromArgb(106,82,229,255),Color.FromArgb(0,169,253,255)){
     MappingMode=BrushMappingMode.Absolute,Center=zero,GradientOrigin=zero,RadiusX=120,RadiusY=120};
    dc.PushTransform(new RotateTransform(m.cam));dc.DrawGeometry(cone,null,fan);dc.Pop();
   }
   double gx=(s[8]-m.x)*k,gy=(s[9]-m.y)*k,len=Math.Sqrt(gx*gx+gy*gy);
   if(s[10]>0&&len>38){
    double a=17/len,b=Math.Min(92,len-15)/len;
    dc.DrawLine(new Pen(gold,1.75){DashStyle=DashStyles.Dash},new Point(a*gx,a*gy),new Point(b*gx,b*gy));
   }
   bool selected=false;
   if(v.pins!=null){
    double[] closest=null;double best=44*44;
    foreach(var pin in v.pins){
     if(pin==null||pin.Length!=6||pin[3]<=0||pin[5]>0)continue;
     double dx=(pin[0]-m.x)*k,dy=(pin[1]-m.y)*k,dist=dx*dx+dy*dy;
     if(dist<best){closest=pin;best=dist;}
    }
    foreach(var pin in v.pins){
     if(pin==null||pin.Length!=6||pin[2]!=2&&pin[2]!=3)continue;
     double x=(pin[0]-m.x)*k,y=(pin[1]-m.y)*k,d=x*x+y*y;
     if(d>144*144)continue;
     bool focus=pin[5]>0;
     if(focus&&d>=256&&d<=114*114)selected=true;
     double r=(pin[2]==2?19:15)*v.zoom*(focus?1.18:1);
     dc.PushTransform(new TranslateTransform(x,y));dc.PushTransform(new RotateTransform(m.yaw));
     if(focus||pin==closest){
      double rad=r+(focus?3:1.5);
      dc.DrawEllipse(focus?lit:halo,new Pen(focus?Brushes.Gold:Brushes.PaleTurquoise,focus?2:1.2),zero,rad,rad);
     }
     var icon=images[(int)pin[2]-2];
     bool pale=pin[3]<=0&&!focus;
     if(pale)dc.PushOpacity(.42);
     if(icon==null)dc.DrawEllipse(dark,new Pen(Brushes.Cyan,2),zero,7,7);
     else dc.DrawImage(icon,new Rect(-r,-r,2*r,2*r));
     if(pale)dc.Pop();
     if(pin[4]>0){
      double t=r*.58;dc.DrawEllipse(dark,null,new Point(t,t),5,5);
      dc.DrawLine(new Pen(Brushes.White,1),new Point(t-2,t-1),new Point(t,t+1));
      dc.DrawLine(new Pen(Brushes.White,1),new Point(t,t+1),new Point(t+2,t-1));
     }
     if(focus&&pin[3]<=0)Mark(dc,floor,0,r+11,Brushes.Gold);
     dc.Pop();dc.Pop();
    }
   }
   if(s[10]>0&&!selected){
    if(len>114){
     dc.PushTransform(new RotateTransform(Math.Atan2(gy,gx)*180/Math.PI));
     dc.PushTransform(new TranslateTransform(105,0));dc.DrawGeometry(gold,outline,target);dc.Pop();dc.Pop();
    }else if(len>=16){
     dc.DrawEllipse(gold,outline,new Point(gx,gy),8,8);dc.DrawEllipse(Brushes.White,null,new Point(gx,gy),3,3);
    }else dc.DrawEllipse(null,new Pen(gold,3),zero,15,15);
   }
   if(m.body>=0){dc.PushTransform(new RotateTransform(m.body));dc.DrawGeometry(cyan,outline,arrow);dc.Pop();}
   else dc.DrawEllipse(cyan,outline,zero,7,7);
   dc.Pop();
   dc.DrawEllipse(null,new Pen(rim,2),zero,130,130);
   double angle=m.yaw*Math.PI/180;
   Mark(dc,north,-118*Math.Sin(angle),-118*Math.Cos(angle),Brushes.White);
   if(!String.IsNullOrEmpty(v.caption)){
    if(savedLabel!=v.caption){caption=Label(v.caption,14,184);savedLabel=v.caption;}
    Mark(dc,caption,0,76,Brushes.White);
   }
   dc.Pop();dc.Pop();
  }
 }

 [StructLayout(LayoutKind.Explicit,Size=220)]
 struct Display580 {
  [FieldOffset(68)] public ushort size;
  [FieldOffset(184)] public uint refresh;
 }
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]
 static extern bool EnumDisplaySettingsW(string name,int current,ref Display580 mode);
 static int Refresh580(Box box){
  var dm=new Display580{size=220};
  try{if(EnumDisplaySettingsW(System.Windows.Forms.Screen.FromRectangle(box).DeviceName,-1,ref dm))return (int)dm.refresh;}catch{}
  return 60;
 }
 Render580 render580;
 int target580=60,monitor580=60,epoch580,late580,calibrations580;
 string image580;
 long nextRefresh580;

 readonly byte[] valid580=new byte[64];
 readonly Motion580 fallback580=new Motion580();
 View580 view580;
 bool hold580;
 bool Independent580(){return render580!=null&&!render580.failed&&render580.visible&&view580!=null&&!adjusting;}
 void Reset580(){
  epoch580++;view580=null;fallback580.Clear();
  if(render580!=null)render580.Publish(null);
 }
 void Frame580(){
  if(!active||!Visible||adjusting||big||menu221||scene563==null||radar==null||String.IsNullOrEmpty(image580)){
   if(view580!=null)Reset580();
   return;
  }
  var now=clock.ElapsedMilliseconds;
  var box=RadarBox();box.Offset(Left,Top);
  if(now>=nextRefresh580){monitor580=Refresh580(box);nextRefresh580=now+5000;}
  int limit=Limit580(target580,monitor580,cadence571);
  if(target580==0&&render580!=null&&render580.tier==0)limit=Math.Min(60,limit);
  int n=Math.Max(motionSource570,displaySeq566);
  bool timed=n>0&&n>=base570&&n<=seq&&seq-n<64;
  int quality=timed?valid580[n%64]:0;
  bool snap=scene563[11]>0&&n==displaySeq566;
  if(snap||view580==null||Math.Abs(view580.scene[4]-scene563[4])>.08*scene563[4])epoch580++;
  var a=(double[])scene563.Clone();a[11]=snap?1:0;
  var v=new View580{scene=a,serial=n,epoch=epoch580,stamp=timed?clocks570[n%64]:now,
   hold=hold580,measured=quality==2&&!hold580,untrusted=quality==0&&!hold580,background=image580,caption=caption563,zoom=zoom566,icons=(string[])sources565.Clone(),
   pins=waypoints565,game=game,bounds=box,protect=discreet14,limit=limit};
  view580=v;
  if(render580!=null&&!render580.failed)render580.Publish(v);
 }
 bool Keep580(Cmd cmd){
  // Motion and texture have separate sequence numbers. A late texture
  // may update pins, but never roll back x/y or either heading.
  if(cmd.seq>=motionSource570)return false;
  late580++;
  var s=cmd.scene563;var prev=scene563;
  if(prev!=null&&s!=null&&s.Length==12&&cmd.world==viewWorld&&s[11]<=0&&
     ((prev[0]-s[2])*(prev[0]-s[2])+(prev[1]-s[3])*(prev[1]-s[3]))*s[4]*s[4]<1024){
   foreach(int i in new[]{0,1,5,6,7})s[i]=prev[i];
   cmd.turn=turn;cmd.range=distance;
   return false;
  }
  return true;
 }
 object Stats580(){
  var r=render580;
  bool on=Independent580();
  return new {hz=on?r.hz:Math.Min(60,target580==0?60:target580),refresh=monitor580,
   tier=on?r.tier:-1,late=late580,age=on?r.p95:0,gap=on?r.gap95:0,
   slow=on?r.late:0,lead=on?r.bridging:0,cal=calibrations580};
 }

 // Deterministic reference motion only. Identical sample stream, no external process.
 static int Compare580(){
  foreach(int hz in new[]{60,120}){
   foreach(double pace in new[]{5.0,20.0,30.0,50.0}){
    var v=new View580{scene=new double[12],epoch=1,stamp=1000,measured=true};
    var m=new Motion580();v.scene[4]=1;m.Step(v,1000);
    double reference=0,vel=0,prev=0,prevRef=0,lag=0,lagRef=0,noise=0,noiseRef=0;
    for(int i=1;i<=hz*10;i++){
     double t=1000.0*i/hz;
     if(i%(hz/20)==0){
      v.scene[0]=v.scene[2]=pace*t/1000;v.stamp=1000+(long)Math.Round(t);v.serial++;
     }
     double want=v.scene[0];m.Step(v,1000+t);
     if(Math.Abs(reference-want)<.22&&Math.Abs(vel)<1.5)vel=0;
     else {
      double z=reference-want,g=vel+13.5*z,b=Math.Exp(-13.5/hz);
      reference=want+(z+g/hz)*b;vel=(vel-13.5*g/hz)*b;
     }
     if(i>hz*5){
      lag+=pace*t/1000-m.x;lagRef+=pace*t/1000-reference;
      noise+=Math.Pow((m.x-prev)*hz-pace,2);noiseRef+=Math.Pow((reference-prevRef)*hz-pace,2);
     }
     prev=m.x;prevRef=reference;
    }
    int count=hz*5;
    Send(new {hz=hz,speed=pace,lag=Math.Round(1000*lag/(count*pace),2),reference=Math.Round(1000*lagRef/(count*pace),2),
     variation=Math.Round(Math.Sqrt(noise/count),4),referenceVariation=Math.Round(Math.Sqrt(noiseRef/count),4)});
    if(pace>=20&&lag>lagRef||lag<0)return 121;
   }
  }
  var scene=new View580{scene=new double[12],epoch=2,measured=true};
  var motion=new Motion580();scene.scene[4]=1;
  int snaps=0;
  // 30 minutes of virtual time, clockwise wrap, loading, heading-only and lost observations.
  for(int n=0;n<216000;n++){
   if(n%6==0){
    scene.serial++;scene.stamp=1000+n/6*50;
    int tick=n%3600;
    scene.hold=tick>=1320&&tick<1368;
    scene.measured=!scene.hold&&tick%30!=6;
    scene.scene[11]=tick==0?1:0;
    if(scene.scene[11]>0){snaps++;scene.epoch++;}
    if(scene.measured){
     scene.scene[0]=scene.scene[2]=((n/3600)%2)*900+32*Math.Sin(n*.013);
     scene.scene[6]=scene.scene[7]=(n/6)%360;
    }
   }
   motion.Step(scene,1000+n*1000.0/120);
   if(Double.IsNaN(motion.x)||Math.Abs(motion.x-scene.scene[0])>18||motion.lead>3.001){Send(new {index=n,actual=motion.x,want=scene.scene[0],lead=motion.lead});return 122;}
   if(n%3600==0&&motion.x!=scene.scene[0]||n%3600==1362&&motion.lead!=0)return 123;
  }
  Send(new {tested=216000,virtualMinutes=30,snaps=snaps});return 0;
 }
 static int Bench580(){
  var sw=Stopwatch.StartNew();
  var render=new Render580(sw,true);bool timing=timeBeginPeriod(1)==0;
  try{
   string image;
   using(var b=new System.Drawing.Bitmap(672,672))
   using(var g=System.Drawing.Graphics.FromImage(b))
   using(var mem=new MemoryStream()){
    g.Clear(System.Drawing.Color.Navy);
    for(int i=1;i<600;i+=16)g.DrawLine(System.Drawing.Pens.Gold,i,0,672-i,672);
    b.Save(mem,System.Drawing.Imaging.ImageFormat.Jpeg);
    image=Convert.ToBase64String(mem.ToArray());
   }
   render.Start();
   int n=0;
   foreach(int fps in new[]{30,60,90,120}){
    long start=sw.ElapsedMilliseconds;
    var pins=new double[30][];
    for(int i=0;i<30;i++)pins[i]=new double[]{(i%6-3)*34,(i/6-2)*34,2+i%2,1,0,i==3?1:0};
    for(int pass=0;pass<2;pass++){
     int before=render.frames;
     start=sw.ElapsedMilliseconds;
     long next=start;
     while(sw.ElapsedMilliseconds-start<(pass==0?550:2800)){
      double x=20*Math.Sin(sw.Elapsed.TotalSeconds*2),y=8*Math.Cos(sw.Elapsed.TotalSeconds*2);
      render.Publish(new View580{scene=new double[]{x,y,0,0,1,0,n%360,n%360,60,40,1,0},
       epoch=fps,serial=++n,limit=fps,stamp=sw.ElapsedMilliseconds,measured=true,background=image,
       pins=pins,caption="LIVE",bounds=new Box(-16000,-16000,404,404),zoom=1});
      next+=50;Thread.Sleep((int)Math.Max(1,next-sw.ElapsedMilliseconds));
     }
     if(render.failed)return 116;
     if(pass==1){
      double actual=(render.frames-before)*1000.0/(sw.ElapsedMilliseconds-start);
      Send(new {requested=fps,prepared=Math.Round(actual,1),p95=render.p95,gap95=render.gap95,tier=render.tier});
      if(actual<fps*.75||actual>fps*1.1)return 117;
     }
    }
   }
   render.Publish(null);Thread.Sleep(120);if(render.visible)return 118;
   return 0;
  }finally{render.Dispose();if(timing)timeEndPeriod(1);}
 }
 static int Check580(){
  try{
   var v=new View580{scene=new double[]{0,0,0,0,1,0,359,359,68,25,1,0},epoch=1,stamp=1000,measured=true,zoom=1,bounds=new Box(0,0,336,336)};
   var m=new Motion580();m.Step(v,1000);
   for(int i=1;i<=20;i++){
    v.serial++;v.stamp+=50;v.scene[0]=i%2==0?.14:-.14;
    m.Step(v,v.stamp);
    if(Math.Abs(m.x)>.01)return 101;
   }
   for(int i=0;i<8;i++){
    v.serial++;v.scene[0]=i*2;v.stamp+=50;
    m.Step(v,v.stamp);
   }
   if(m.lead<=0||m.lead>3||v.scene[0]!=14)return 102;
   for(int t=1;t<=300;t++){
    m.Step(v,v.stamp+t);if(m.lead>3.001||m.x>17.001)return 103;
   }
   if(m.lead!=0||m.x!=14)return 104;
   v.serial++;v.scene[11]=1;v.scene[0]=v.scene[2]=822;v.stamp+=305;m.Step(v,v.stamp);
   if(m.lead!=0||m.x!=822||m.speed!=0)return 105;
   if(Limit580(120,240,16)!=120||Limit580(90,144,16)!=90||Limit580(0,165,33)!=60||Limit580(120,60,16)!=60)return 106;
   var timing=new Samples580();
   for(int i=0;i<100;i++){timing.Add(30,33);timing.Add(120,8);}
   if(timing.P95(30)!=33||timing.P95(120)!=8||timing.P95(90)!=0)return 124;
   for(int i=0;i<180;i++)timing.Add(60,i<171?17:50);
   if(timing.P95(60)!=17||timing.P95(30)!=0)return 125;
   using(var host=new AtlasLive()){
    host.scene563=(double[])v.scene.Clone();host.scene563[11]=0;host.motionSource570=103;
    var c=new Cmd{world=host.viewWorld,seq=101,scene563=(double[])host.scene563.Clone()};
    c.scene563[0]=820;c.scene563[6]=11;
    if(host.Keep580(c)||c.scene563[0]!=822||c.scene563[6]!=359)return 107;
    c.world++;if(!host.Keep580(c))return 108;
    c.seq=104;if(host.Keep580(c))return 109;
   }
   // A delayed direct packet must not rewind the position either.
   using(var host=new AtlasLive()){
    host.scene563=(double[])v.scene.Clone();host.scene563[11]=0;host.active=true;
    host.motionSource570=103;host.seq=104;host.viewWorld=2;
    var packet=new Cmd{world=2,seq=104,source570=102,move565=new double[]{821,0,45,46}};
    if(host.Move565(packet)||host.scene563[0]!=822)return 119;
    packet.source570=104;
    if(!host.Move565(packet)||host.scene563[0]!=821)return 120;
   }
   var render=new Render580(Stopwatch.StartNew());
   var dv=new DrawingVisual();
   var source=new WriteableBitmap(48,48,96,96,PixelFormats.Bgra32,null);
   using(var stream=new MemoryStream()){
    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(source));encoder.Save(stream);
    v.background=Convert.ToBase64String(stream.ToArray());
   }
   v.pins=new[]{new double[]{847,15,2,1,0,0},new double[]{860,15,3,0,1,1}};
   v.caption="Test LIVE";v.scene[8]=878;
   using(var ctx=dv.RenderOpen())render.Draw(ctx,v,m);
   var frame=new RenderTargetBitmap(336,336,96,96,PixelFormats.Pbgra32);
   frame.Render(dv);var bytes=new byte[336*336*4];frame.CopyPixels(bytes,336*4,0);
   if(bytes[3]!=0||bytes[4*(168*336+168)+3]<100)return 110;
   render.Start();Thread.Sleep(250);
   bool broken=render.failed;render.Dispose();
   if(broken)return 111;
   Send(new {ok=true,mode="LIVE 3.2",tier=RenderCapability.Tier>>16,stale=false,Hz=new[]{30,60,90,120},leadMax=3});
   return 0;
  }catch(Exception e){Console.Error.WriteLine(e.ToString());return 112;}
 }
}
