using System;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Text;
using System.Reflection;
[assembly: AssemblyTitle("Teyvat Atlas")]
[assembly: AssemblyVersion("0.7.0.0")]
[assembly: AssemblyFileVersion("0.7.0.0")]
internal class AtlasPC:Form {
    static string Home="http://127.0.0.1:31763/";
    static readonly string Root=AppDomain.CurrentDomain.BaseDirectory;
    static readonly string ServerFile=Path.Combine(Root,"start.mjs");
    static string DataPath(){
        if(checking)return Path.Combine(Path.GetTempPath(),"AtlasQA-"+Guid.NewGuid().ToString("N"),"Data");
        string previous=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"ChatGPT","Genshin","Teyvat-Atlas-PC");
        if(File.Exists(Path.Combine(previous,"podklady-060.ok")))return previous;
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TeyvatAtlas","Data");
    }
    static Process process;
    static bool checking;
    NotifyIcon tray;
    Label state=new Label();
    ProgressBar progress=new ProgressBar();
    Button open=new Button(),web=new Button(),exit=new Button();
    bool online,done,ending;
    static string Node(){
        var exe=Path.Combine(Root,"runtime","node.exe");
        if(!File.Exists(exe)||!File.Exists(ServerFile))throw new IOException("Chybí část instalace. Spusť znovu instalátor Teyvat Atlasu.");
        return exe;
    }
    static string Status(){
        try{
            HttpWebRequest r=(HttpWebRequest)WebRequest.Create(Home+"stav");
            r.Proxy=null;r.AllowAutoRedirect=false;r.Timeout=1800;r.ReadWriteTimeout=1800;r.KeepAlive=false;
            using(WebResponse response=r.GetResponse())using(StreamReader sr=new StreamReader(response.GetResponseStream())){
                string s=sr.ReadToEnd();
                if(!s.Contains("\"app\":\"Teyvat-Atlas-PC1\""))return "busy";
                return s.Contains("\"ready\":true")?(s.Contains("\"offline\":true")?"offline":"ready"):"loading";
            }
        } catch(WebException e){if(e.Response!=null){e.Response.Close();return "busy";}return "";}
    }
    static void Boot(bool offline){
        string existing=Status();
        if(existing=="busy")throw new Exception("Zavři starý Atlas přes ikonu u hodin nebo pomocí Ctrl+C v jeho konzoli a spusť tento znovu. Port 31763 je obsazen.");
        if(existing!=""){if(checking)throw new Exception("Server jiného okna je už aktivní.");return;}
        ProcessStartInfo p=new ProcessStartInfo(Node(),"\""+ServerFile+"\" --test"+(offline?" --offline":"")+(checking?" --selfcheck":""));
        p.WorkingDirectory=Root;p.UseShellExecute=false;p.CreateNoWindow=true;
        p.EnvironmentVariables["TEYVAT_DATA_DIR"]=DataPath();
        p.EnvironmentVariables.Remove("NODE_OPTIONS");p.EnvironmentVariables.Remove("NODE_PATH");
        process=Process.Start(p);
    }
    static void Stop(){
        if(process==null)return;
        try{if(!process.HasExited){process.Kill();process.WaitForExit(2000);}}catch{}
        process.Dispose();process=null;
    }
    static void Launch(bool browser,bool profile,bool updates=false){
        string url=Home+(updates?"#aktualizace":profile?"#propojeni":"#aplikace");
        if(!browser)foreach(string path in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)+@"\Microsoft\Edge\Application\msedge.exe",Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)+@"\Microsoft\Edge\Application\msedge.exe",Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)+@"\Google\Chrome\Application\chrome.exe"}){
            if(File.Exists(path)){Process.Start(new ProcessStartInfo(path,"--app="+url+" --window-size=1520,940"){UseShellExecute=true});return;}
        }
        Process.Start(new ProcessStartInfo(url){UseShellExecute=true});
    }
    void ShowAtlas(bool browser,bool profile){
        if(!done)return;
        try{Launch(browser,profile);Hide();}
        catch{MessageBox.Show("Otevři v prohlížeči "+Home,"Teyvat Atlas");}
    }
    void ShowWindow(){Show();WindowState=FormWindowState.Normal;Activate();}
    void SetButton(Button b,string title,int x,int width,bool primary){
        b.Text=title;b.Location=new Point(x,178);b.Size=new Size(width,40);
        b.FlatStyle=FlatStyle.Flat;b.FlatAppearance.BorderColor=Color.FromArgb(179,154,118);
        b.BackColor=primary?Color.FromArgb(248,215,150):BackColor;b.ForeColor=primary?BackColor:ForeColor;
        b.Font=new Font("Segoe UI",10,FontStyle.Bold);Controls.Add(b);
    }
    AtlasPC(bool offline){
        Text="Teyvat Atlas";ClientSize=new Size(520,247);StartPosition=FormStartPosition.CenterScreen;
        FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;AutoScaleMode=AutoScaleMode.Dpi;
        Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(30,31,61);ForeColor=Color.FromArgb(250,231,196);
        Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var title=new Label(){Text="✦   Teyvat Atlas",Location=new Point(24,22),Size=new Size(470,48),Font=new Font("Georgia",23,FontStyle.Bold)};
        Controls.Add(title);state.Location=new Point(29,80);state.Size=new Size(462,59);state.ForeColor=Color.WhiteSmoke;state.Text="Otevírám Atlas. Při prvním spuštění se mapy stáhnou na pozadí.";Controls.Add(state);
        progress.Location=new Point(30,143);progress.Size=new Size(460,6);progress.Style=ProgressBarStyle.Marquee;Controls.Add(progress);
        SetButton(open,"Otevřít Atlas",30,146,true);SetButton(web,"Výchozí prohlížeč",186,178,false);SetButton(exit,"Ukončit",374,116,false);
        open.Enabled=web.Enabled=false;open.Click+=(s,e)=>ShowAtlas(false,false);web.Click+=(s,e)=>ShowAtlas(true,false);exit.Click+=(s,e)=>{ending=true;Close();};
        var menu=new ContextMenuStrip();
        menu.Items.Add("Otevřít Atlas",null,(s,e)=>ShowAtlas(false,false));
        menu.Items.Add("UID a HoYoLAB",null,(s,e)=>ShowAtlas(false,true));
        menu.Items.Add("Výchozí prohlížeč",null,(s,e)=>ShowAtlas(true,false));
        menu.Items.Add("Aktualizace aplikace",null,(s,e)=>{if(done)Launch(false,false,true);});
        menu.Items.Add("Složka doplňku HoYoLAB",null,(s,e)=>Process.Start(new ProcessStartInfo(Path.Combine(Root,"Atlas-HoYoLAB")){UseShellExecute=true}));
        menu.Items.Add("Složka doplňku Atlas-Mapy",null,(s,e)=>Process.Start(new ProcessStartInfo(Path.Combine(Root,"Atlas-Mapy")){UseShellExecute=true}));
        menu.Items.Add("Správa aplikace",null,(s,e)=>ShowWindow());
        menu.Items.Add("Ukončit Atlas",null,(s,e)=>{ending=true;Close();});
        tray=new NotifyIcon(){Text="Teyvat Atlas",Icon=Icon,ContextMenuStrip=menu,Visible=true};
        tray.DoubleClick+=(s,e)=>{if(done)ShowAtlas(false,false);else ShowWindow();};
        FormClosing+=(s,e)=>{if(!ending&&done&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
        FormClosed+=(s,e)=>{tray.Visible=false;tray.Dispose();Stop();};
        Shown+=delegate{
            ThreadPool.QueueUserWorkItem(delegate{
                try{
                    Boot(offline);
                    for(int i=0;i<600;i++){
                        if(ending){Stop();return;}
                        string status=Status();
                        if(status=="ready"||status=="offline"){
                            online=status=="ready";
                            BeginInvoke((Action)delegate{
                                state.Text=(online?"Atlas je připravený. ":"Atlas běží offline. ")+"Správu najdeš u hodin. Pokud máš profil v jiném prohlížeči, otevři jej tlačítkem níže.";
                                progress.Visible=false;done=open.Enabled=web.Enabled=true;ShowAtlas(false,false);
                            });return;
                        }
                        if(status=="busy"||(process!=null&&process.HasExited))throw new Exception("Server se nespustil. Zavři starší Atlas, zkontroluj port 31763 a zkontroluj instalaci.");
                        Thread.Sleep(500);
                    }
                    throw new Exception("Příprava se nedokončila. Zavři aplikaci a spusť ji znovu.");
                }catch(Exception ex){if(!ending&&IsHandleCreated)BeginInvoke((Action)delegate{progress.Visible=false;state.Text=ex.Message;});}
            });
        };
    }
    [STAThread] static int Main(string[] args){
        checking=Array.IndexOf(args,"--check")>=0;
        if(checking){
            Home="http://127.0.0.1:41869/";
            try{Boot(true);for(int i=0;i<400;i++){Thread.Sleep(400);if(Status()=="offline"){using(WebClient w=new WebClient()){w.Proxy=null;var page=Encoding.UTF8.GetString(w.DownloadData(Home));return page.Contains("Moje artefakty")&&page.Contains("novinky.js")?0:4;}}if(process.HasExited)return 3;}return 2;}catch{return 1;}finally{Stop();}
        }
        bool first;
        using(Mutex mutex=new Mutex(true,@"Local\Teyvat-Atlas-PC1",out first)){
            if(!first){if(Status()=="ready"||Status()=="offline")Launch(false,false);else MessageBox.Show("Probíhá příprava Atlasu. Otevři ho přes ikonu u hodin.","Teyvat Atlas");return 0;}
            Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            try{Application.Run(new AtlasPC(Array.IndexOf(args,"--offline")>=0));}finally{Stop();}
        }
        return 0;
    }
}
