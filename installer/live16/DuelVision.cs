using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Diagnostics;

internal sealed partial class AtlasLive {
 internal sealed class Coach {
  public string label {get;set;} public int[] target {get;set;} public string[] seen {get;set;}
 }
 internal sealed class DuelScan {
  public int? dice,hand,deck,round;
  public string phase="unknown";
  public int[][] xy;
  public bool[] lit=new bool[3];
  public bool cards,fault;
 }
 // Coordinates in a 16:9 play area. A user correction is in full-client units,
 // so a screenshot need not have the same resolution as the live window.
 static int[][] DuelPoints(Size s,int[][] overrides){
  double width=Math.Min(s.Width,s.Height*16.0/9),height=Math.Min(s.Height,s.Width*9.0/16);
  double[,] centers={{.972,.125},{.065,.90},{.043,.782},{.50,.557},
   {.844,.889},{.896,.889},{.948,.889},{.068,.5},{.042,.50},{.50,.962}};
  var xy=new int[10][];
  for(int i=0;i<xy.Length;i++){
   if(overrides!=null&&i<overrides.Length&&overrides[i]!=null&&overrides[i].Length==2){
    xy[i]=overrides[i];continue;
   }
   double x=.5+(centers[i,0]-.5)*width/s.Width;
   double y=centers[i,1];
   if(i==0)y*=height/s.Height;
   else if(i>=4&&i<=6)y=1-(1-y)*height/s.Height;
   xy[i]=new[]{(int)Math.Round(x*10000),(int)Math.Round(y*10000)};
  }
  return xy;
 }
 static Point At(Size s,int[] pos){
  return new Point((int)(pos[0]*s.Width/10000.0),(int)(pos[1]*s.Height/10000.0));
 }
 static Rectangle NearPoint(Size s,int[] pos,int w,int h){
  var c=At(s,pos);
  return Rectangle.Intersect(new Rectangle(Point.Empty,s),new Rectangle(c.X-w/2,c.Y-h/2,w,h));
 }
 static bool SetPoint(DuelView v,int i){return v.places!=null&&v.places.Length>i&&v.places[i]!=null;}
 static int? ReadDigits(List<Word> words,int y,int max){
  int? value=null;
  foreach(var word in words){
   if(Math.Abs(word.y+word.h/2-y)>43||word.x+word.w/2<140||word.x+word.w/2>300)continue;
   var n=word.t.Trim(' ','.',':','|','(',')');
   int val;
   if(!Regex.IsMatch(n,@"^[0-9]{1,2}$")||!Int32.TryParse(n,out val)||val>max||value!=null)return null;
   value=val;
  }
  return value;
 }
 // A second, offline reader for isolated white numerals that the Windows
 // word recognizer omits. Compare normalized connected components, not OCR text.
 sealed class Glyph {
  public int value;
  public float[] grid=new float[16*22];
  public double aspect;
  public Glyph(bool[,] ink,Rectangle box,int n){
   value=n;aspect=box.Width/(double)box.Height;
   for(int y=0;y<66;y++)for(int x=0;x<48;x++){
    int px=box.X+(int)((x+.5)*box.Width/48),py=box.Y+(int)((y+.5)*box.Height/66);
    if(ink[px,py])grid[(y/3)*16+x/3]+=1f/9f;
   }
  }
  public double Delta(Glyph g){
   double total=0;
   for(int i=0;i<grid.Length;i++){
    double d=grid[i]-g.grid[i];total+=d*d;
   }
   return total/grid.Length+.12*Math.Abs(g.aspect-aspect);
  }
  public static readonly Lazy<List<Glyph>> Samples=new Lazy<List<Glyph>>(Examples);
  static List<Glyph> Examples(){
   var list=new List<Glyph>();
   using(var b=new Bitmap(92,88))using(var g=Graphics.FromImage(b)){
    g.TextRenderingHint=System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
    foreach(string face in new[]{"Georgia","Arial","Segoe UI","Trebuchet MS","Times New Roman","Verdana","Cambria"})
    foreach(FontStyle style in new[]{FontStyle.Bold,FontStyle.Regular})
    using(var font=new Font(face,54,style,GraphicsUnit.Pixel))
    for(int n=0;n<10;n++){
     g.Clear(Color.Black);g.DrawString(n.ToString(),font,Brushes.White,7,5);
     int l=92,t=88,r=0,d=0;
     var ink=new bool[92,88];
     for(int y=0;y<88;y++)for(int x=0;x<92;x++)if(b.GetPixel(x,y).R>=136){
      ink[x,y]=true;l=Math.Min(l,x);r=Math.Max(r,x);t=Math.Min(t,y);d=Math.Max(d,y);
     }
     if(r>l&&d>t)list.Add(new Glyph(ink,Rectangle.FromLTRB(l,t,r+1,d+1),n));
    }
   }
   return list;
  }
 }
 static int? Shapes(bool[,] fg,int max){
  int w=fg.GetLength(0),h=fg.GetLength(1);
  var used=new bool[w,h];var todo=new Queue<Point>();var boxes=new List<Rectangle>();
  for(int sy=0;sy<h;sy++)for(int sx=0;sx<w;sx++){
   if(!fg[sx,sy]||used[sx,sy])continue;
   int l=sx,t=sy,r=sx,d=sy,area=0;
   used[sx,sy]=true;todo.Enqueue(new Point(sx,sy));
   while(todo.Count>0){
    var p=todo.Dequeue();area++;
    l=Math.Min(l,p.X);r=Math.Max(r,p.X);d=Math.Max(d,p.Y);
    for(int y=Math.Max(p.Y-1,0);y<=Math.Min(p.Y+1,h-1);y++)
    for(int x=Math.Max(p.X-1,0);x<=Math.Min(p.X+1,w-1);x++){
     if(used[x,y]||!fg[x,y])continue;
     used[x,y]=true;todo.Enqueue(new Point(x,y));
    }
   }
   if(d-t<17||d-t>75||area<67||r-l<4||r-l>1.3*(d-t)+3||Math.Abs((d+t)/2-h/2)>18)continue;
   if(l<3||r>w-4||t<2||d>h-3)continue;
   boxes.Add(Rectangle.FromLTRB(l,t,r+1,d+1));
  }
  if(boxes.Count==0||boxes.Count>2)return null;
  boxes.Sort((a,b)=>a.X.CompareTo(b.X));
  if(Math.Abs((boxes[0].Left+boxes[boxes.Count-1].Right)/2-w/2)>15)return null;
  if(boxes.Count==2&&(Math.Abs(boxes[0].Height-boxes[1].Height)>10||boxes[1].Left-boxes[0].Right>19))return null;
  int answer=0;
  foreach(var box in boxes){
   var glyph=new Glyph(fg,box,0);
   var costs=new double[10];for(int i=0;i<10;i++)costs[i]=2;
   foreach(var sample in Glyph.Samples.Value)costs[sample.value]=Math.Min(costs[sample.value],glyph.Delta(sample));
   int best=0;
   for(int i=1;i<10;i++)if(costs[i]<costs[best])best=i;
   if(costs[best]>.125)return null;
   for(int i=0;i<10;i++)if(i!=best&&costs[i]-costs[best]<.014)return null;
   answer=answer*10+best;
  }
  if(answer>max)return null;
  return answer;
 }
 // Place small isolated numbers on labelled lines to improve recognition
 // of single glyphs. The second pass is an inverted high-contrast rendering.
 static int?[] ReadCounters(Bitmap b,DuelView v,int[][] xy){
  var values=new int?[4];var shapes=new int?[4];
  int scale=Math.Max(18,(int)Math.Round(Math.Min(b.Width/1.77778,b.Height)*.043));
  using(var strip=new Bitmap(458,880))
  using(var g=Graphics.FromImage(strip))
  using(var font=new Font("Arial",43,FontStyle.Bold,GraphicsUnit.Pixel)){
   g.Clear(Color.White);g.InterpolationMode=InterpolationMode.HighQualityBicubic;
   for(int i=0;i<4;i++){
    if(i==3&&!SetPoint(v,i))continue;
    int h=SetPoint(v,i)?(int)(scale*.83):scale;
    var src=NearPoint(b.Size,xy[i],(int)(h*1.52),h);
    if(src.Width<5||src.Height<5)continue;
    using(var clip=new Bitmap(134,88)){
     using(var cg=Graphics.FromImage(clip)){
      cg.InterpolationMode=InterpolationMode.HighQualityBicubic;
      cg.DrawImage(b,new Rectangle(0,0,clip.Width,clip.Height),src,GraphicsUnit.Pixel);
     }
     var fg=new bool[clip.Width,clip.Height];
     for(int pass=0;pass<2;pass++){
      int y=(i+pass*4)*110+55;
      g.DrawString("Val",font,Brushes.Black,25,y-26);
      g.DrawString("pts",font,Brushes.Black,324,y-26);
      if(pass==1)for(int cy=0;cy<clip.Height;cy++)for(int cx=0;cx<clip.Width;cx++){
       var c=clip.GetPixel(cx,cy);int m=Math.Min(c.R,Math.Min(c.G,c.B));
       int k=Math.Max(0,Math.Min(255,(214-m)*5));
       fg[cx,cy]=m>=136;clip.SetPixel(cx,cy,Color.FromArgb(k,k,k));
      }
      if(pass==1)shapes[i]=Shapes(fg,new[]{16,10,60,99}[i]);
      g.DrawImageUnscaled(clip,148,y-44);
     }
    }
   }
   var words=new List<Word>();Recognize(strip,words);
   for(int i=0;i<4;i++){
    int max=new[]{16,10,60,99}[i];
    int? a=ReadDigits(words,i*110+55,max),d=ReadDigits(words,i*110+495,max);
    if(a==null||d==null||a==d)values[i]=a??d;
    if(shapes[i]!=null){
     if(values[i]==null||shapes[i]==values[i])values[i]=shapes[i];else values[i]=null;
    }
   }
  }
  return values;
 }
 static string DuelWords(Bitmap b){
  using(var sheet=new Bitmap(920,510))
  using(var g=Graphics.FromImage(sheet)){
   g.Clear(Color.Black);g.InterpolationMode=InterpolationMode.HighQualityBicubic;
   // Only the turn notice, the phase banner and the short opening prompt.
   double[,] regions={{.0,.41,.275,.18},{.31,.41,.38,.19},{.32,.0,.36,.15}};
   for(int i=0;i<3;i++){
    int width=(int)Math.Min(b.Width,b.Height*16.0/9);
    var src=new Rectangle((b.Width-width)/2+(int)(width*regions[i,0]),(int)(b.Height*regions[i,1]),
     (int)(width*regions[i,2]),(int)(b.Height*regions[i,3]));
    int targetWidth=Math.Min(910,(int)(164*src.Width/(double)src.Height));
    g.DrawImage(b,new Rectangle(4,170*i,targetWidth,164),src,GraphicsUnit.Pixel);
   }
   return Regex.Replace(Recognize(sheet).ToLowerInvariant(),@"\s+"," ");
  }
 }
 static bool LitButton(Bitmap b,int[] xy){
  var c=At(b.Size,xy);
  double r=Math.Min(b.Width/1.77778,b.Height)*.039;
  int sectors=0,detail=0;
  for(int i=0;i<24;i++){
   var a=i*Math.PI/12;int hi=0,lo=255;
   for(int j=3;j<=14;j++){
    int x=c.X+(int)(Math.Cos(a)*r*j/10),y=c.Y+(int)(Math.Sin(a)*r*j/10);
    if(x<0||y<0||x>=b.Width||y>=b.Height)continue;
    Color p=b.GetPixel(x,y);int l=Light(p);
    if(j>=7&&l>168&&p.R>125&&p.G>118)hi=Math.Max(hi,l);
    if(j<=6&&l>183)detail++;
    lo=Math.Min(lo,l);
   }
   if(hi-lo>45)sectors++;
  }
  return sectors>=14&&detail>=6;
 }
 // The white/gold top rims of the cards form regularly spaced, centered
 // runs. Reject lone edges and irregular gaps (motion, tips, opened hands).
 static int? FanCount(Bitmap b){
  int w=800,h=68;
  using(var strip=new Bitmap(w,h)){
   using(var g=Graphics.FromImage(strip)){
    int ww=(int)(Math.Min(b.Width,b.Height*16.0/9)*.58);
    g.DrawImage(b,new Rectangle(0,0,w,h),new Rectangle((b.Width-ww)/2,(int)(b.Height*.91),ww,(int)(b.Height*.089)),GraphicsUnit.Pixel);
   }
   var peaks=new List<int>();int first=-1,last=-1;
   for(int x=0;x<w;x++){
    int support=0;
    for(int y=3;y<h-2;y++){
     Color p=strip.GetPixel(x,y);
     if(p.R>190&&p.G>155&&p.B>91&&p.R+14>=p.B&&Light(p)-Light(strip.GetPixel(x,y-3))>48)support++;
    }
    if(support>0){
     if(first<0)first=x;
     last=x;
    }
    if(first>=0&&(x-last>4||x==w-1)){
     if(last-first>=24&&last-first<130)peaks.Add((first+last)/2);
     first=-1;
    }
   }
   if(peaks.Count<2||peaks.Count>10||Math.Abs(peaks[0]+peaks[peaks.Count-1]-w)>42)return null;
   double dx=(peaks[peaks.Count-1]-peaks[0])/(double)(peaks.Count-1);
   if(dx<35||dx>146)return null;
   for(int i=1;i<peaks.Count;i++)if(Math.Abs(peaks[i]-peaks[i-1]-dx)>.22*dx)return null;
   return peaks.Count;
  }
 }
 static DuelScan AnalyzeDuel(Bitmap b,DuelView v){
  var o=new DuelScan{xy=DuelPoints(b.Size,v.places)};
  string words=DuelWords(b);
  var round=Regex.Match(words,@"\bround\s*[:.\-]?\s*([1-9]\d?)\b");
  if(round.Success)o.round=Int32.Parse(round.Groups[1].Value);
  if(Regex.IsMatch(words,@"\b(initial hand|starting hand|select .{0,16}replace)\b")){o.phase="opening";return o;}
  if(Regex.IsMatch(words,@"\b(roll phase|select dice|dice to reroll|reroll dice|re-roll dice)\b")){o.phase="roll";return o;}
  bool wait=Regex.IsMatch(words,@"\b(opponent.s turn|opponent is acting|now waiting|opponent.s action|waiting for (your )?opponent|opponent is choosing)\b");
  bool act=Regex.IsMatch(words,@"\b(my turn|your turn|now acting|end round|declare (the )?end|end my round|your action)\b");
  if(wait){o.phase="wait";return o;}
  int lit=0;
  for(int i=0;i<3;i++){o.lit[i]=LitButton(b,o.xy[4+i]);if(o.lit[i])lit++;}
  var d=ReadCounters(b,v,o.xy);
  if(!o.round.HasValue&&d[3]>0)o.round=d[3];
  bool flow=false;
  var turn=NearPoint(b.Size,o.xy[8],(int)(b.Width*.014),(int)(b.Height*.041));
  int turquoise=0,red=0;
  for(int y=turn.Top;y<turn.Bottom;y+=2)for(int x=turn.Left;x<turn.Right;x+=2){
   Color c=b.GetPixel(x,y);
   if(c.G>140&&c.B>120&&c.G-c.R>25)turquoise++;
   if(c.R>170&&c.R-c.G>50)red++;
  }
  flow=turquoise>turn.Width*turn.Height*.018;
  if(!act&&red>turn.Width*turn.Height*.03&&d[0].HasValue){o.phase="wait";return o;}
  if(!act&&!(d[0].HasValue&&(lit>=2||flow&&lit>=1))){
   if(o.round.HasValue&&round.Success)o.phase="round";
   return o;
  }
  o.phase="act";o.dice=d[0];
  o.hand=SetPoint(v,1)?d[1]:FanCount(b);
  o.cards=o.hand>0;
  if(SetPoint(v,2))o.deck=d[2];
  return o;
 }
 static int InspectDuel(){
  try{
   var v=json.Deserialize<DuelView>(Console.ReadLine());
   var raw=Console.ReadLine();if(raw==null||raw.Length>460000)return 2;
   using(var input=new MemoryStream(Convert.FromBase64String(raw)))
   using(var b=new Bitmap(input)){
    if(b.Width<480||b.Height<320||b.Width>2200||b.Height>2200)return 3;
    Send(new {scan=AnalyzeDuel(b,v)});return 0;
   }
  }catch{Send(new {error="TCG"});return 1;}
 }
 sealed class DuelPointer:Form {
  public DuelPointer(){
   StartPosition=FormStartPosition.Manual;FormBorderStyle=FormBorderStyle.None;
   ShowInTaskbar=false;TopMost=true;DoubleBuffered=true;AutoScaleMode=AutoScaleMode.None;
   BackColor=TransparencyKey=Color.Magenta;
  }
  protected override bool ShowWithoutActivation {get{return true;}}
  protected override CreateParams CreateParams {get{var p=base.CreateParams;p.ExStyle|=0x080800A0;return p;}}
  protected override void OnPaint(PaintEventArgs e){
   base.OnPaint(e);DrawRing(e.Graphics,ClientSize.Width);
  }
  public static void DrawRing(Graphics g,int side){
   g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(side/130f,side/130f);
   using(var shadow=new Pen(Color.FromArgb(22,28,52),7))
   using(var edge=new Pen(Color.FromArgb(255,221,141),3))
   using(var mint=new SolidBrush(Color.FromArgb(115,255,225))){
    for(int q=0;q<4;q++){
     g.DrawArc(shadow,14,14,102,102,q*90+10,70);
     g.DrawArc(edge,14,14,102,102,q*90+10,70);
    }
    Point[] arrow={new Point(53,3),new Point(77,3),new Point(65,19)};
    g.DrawPolygon(shadow,arrow);g.FillPolygon(mint,arrow);
   }
  }
 }
 sealed partial class CardPanel {
  readonly Stopwatch visionClock=Stopwatch.StartNew();
  long nextSample,validUntil,retryAt;
  bool analyzing;
  int generation,empty;
  Native16 capture;
  DuelPointer pointer;
  Rectangle client;
  void ClearScan(){
   if(pointer!=null&&pointer.Visible)pointer.Hide();
   if(capture!=null){capture.Dispose();capture=null;}
   if(!client.IsEmpty){generation++;client=Rectangle.Empty;}
   validUntil=0;empty=0;
  }
  void VisionTick(IntPtr w,Rectangle rect){
   if(!view.auto){ClearScan();return;}
   if(client!=rect){client=rect;generation++;validUntil=0;}
   long now=visionClock.ElapsedMilliseconds;
   int[] pos=view.coach==null?null:view.coach.target;
   if(view.hints&&pos!=null&&pos.Length==2&&validUntil>now){
    if(pointer==null)pointer=new DuelPointer();
    int side=Math.Max(54,(int)(Math.Min(rect.Height,rect.Width/1.7778)*.122));
    Point at=At(rect.Size,pos);
    var box=new Rectangle(rect.X+at.X-side/2,rect.Y+at.Y-side/2,side,side);
    if(pointer.Bounds!=box)pointer.Bounds=box;
    if(!pointer.Visible){pointer.Show();SetWindowPos(pointer.Handle,new IntPtr(-1),0,0,0,0,0x0053);}
   }else if(pointer!=null&&pointer.Visible)pointer.Hide();
   if(analyzing||now<nextSample||rect.Width>7680||rect.Height>4320)return;
   nextSample=now+525;
   Bitmap frame=null;
   try{
    if(GetForegroundWindow()!=w)return;
    frame=new Bitmap(rect.Width,rect.Height,PixelFormat.Format32bppArgb);
    bool got=false;
    if(now>=retryAt){
     try{
      if(capture==null)capture=new Native16(false);
      int status=capture.Read(w,rect,rect,frame);
      if(status==0&&++empty<6){nextSample=now+160;frame.Dispose();return;}
      empty=0;got=status>0;
     }catch{}
     if(!got){if(capture!=null)capture.Dispose();capture=null;retryAt=now+30000;}
    }
    if(!got){
     if(GetForegroundWindow()!=w){frame.Dispose();return;}
     using(var g=Graphics.FromImage(frame))g.CopyFromScreen(rect.Location,Point.Empty,rect.Size,CopyPixelOperation.SourceCopy);
    }
    if(GetForegroundWindow()!=w){frame.Dispose();return;}
   }catch{
    if(frame!=null)frame.Dispose();Send(new {epoch=view.epoch,scan=new DuelScan{fault=true}});return;
   }
   analyzing=true;
   var spec=view;int token=generation;
   ThreadPool.QueueUserWorkItem(delegate(object unused){
    DuelScan observation;
    try{using(frame)observation=AnalyzeDuel(frame,spec);}
    catch{observation=new DuelScan{fault=true};}
    try{BeginInvoke(new Action(delegate{
     analyzing=false;
     if(running&&linked&&!view.hidden&&view.auto&&token==generation&&spec.epoch==view.epoch&&
        GetForegroundWindow()==w&&visionClock.ElapsedMilliseconds-now<2100){
      validUntil=visionClock.ElapsedMilliseconds+1700;
      Send(new {epoch=spec.epoch,scan=observation});
     }
    }));}catch{}
   });
  }
 }
}
