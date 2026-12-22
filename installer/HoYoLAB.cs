using System;
using System.IO;
using System.Drawing;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal sealed class ChronicleWindow : Form {
    const string RecordUrl="https://act.hoyolab.com/app/community-game-records-sea/index.html?lang=en-us#/ys";
    readonly WebView2 web=new WebView2();
    readonly Button connect=new Button();
    readonly TextBox role=new TextBox();
    readonly Label hint=new Label();
    readonly Timer limit=new Timer(){Interval=55000};
    string transaction=null;
    bool complete=false;
    static bool smoke,refresh;
    readonly Timer deadline=new Timer(){Interval=82000};
    protected override bool ShowWithoutActivation { get {return refresh||smoke;} }
    void StopRefresh(){
        if(complete)return;
        complete=true;transaction=null;
        Output("{\"error\":\"Obnov přihlášení v HoYoLABu a ověř vybrané UID.\"}");
        BeginInvoke(new Action(Close));
    }
    void FinishSmoke(bool ok){
        if(complete)return;
        complete=true;
        Output(ok?"{\"webview\":true}":"{\"webview\":false}");
        BeginInvoke(new Action(Close));
    }
    static bool IsRecord(string link){
        Uri u;
        return Uri.TryCreate(link,UriKind.Absolute,out u)&&u.Scheme=="https"&&u.IsDefaultPort&&u.Host=="act.hoyolab.com"&&u.AbsolutePath.StartsWith("/app/community-game-records-sea/",StringComparison.Ordinal);
    }
    static bool Allowed(string link){
        Uri u;
        if(!Uri.TryCreate(link,UriKind.Absolute,out u)||u.Scheme!="https"||!u.IsDefaultPort||u.UserInfo.Length!=0)return false;
        return u.Host=="hoyolab.com"||u.Host.EndsWith(".hoyolab.com",StringComparison.Ordinal)||u.Host=="hoyoverse.com"||u.Host.EndsWith(".hoyoverse.com",StringComparison.Ordinal);
    }
    static string ReadSource(){
        using(var reader=new StreamReader(typeof(ChronicleWindow).Assembly.GetManifestResourceStream("Chronicle.js"),Encoding.UTF8)){
            string src=reader.ReadToEnd();
            int b=src.IndexOf("async function readChronicle(",StringComparison.Ordinal),e=src.IndexOf("function readMaterial(",StringComparison.Ordinal);
            if(b<0||e<=b)throw new IOException();
            return src.Substring(b,e-b);
        }
    }
    static void Output(string result){
        byte[] data=Encoding.UTF8.GetBytes(result);
        var stream=Console.OpenStandardOutput();
        stream.Write(data,0,data.Length);stream.Flush();
    }
    void ResetCall(string text){
        if(refresh){StopRefresh();return;}
        limit.Stop();transaction=null;hint.Text=text;connect.Enabled=web.CoreWebView2!=null&&IsRecord(web.CoreWebView2.Source);
    }
    async void Read(object sender,EventArgs args){
        var core=web.CoreWebView2;
        if(core==null||!IsRecord(core.Source)||transaction!=null)return;
        string uid=role.Text.Trim();
        if(uid!=""&&!Regex.IsMatch(uid,@"^[1-9][0-9]{8,9}$")){hint.Text="Zkontroluj UID ze hry (9 až 10 číslic).";return;}
        connect.Enabled=false;hint.Text="Načítám postavy, výbavu, Resin a dostupné zásoby…";limit.Start();
        transaction=Guid.NewGuid().ToString("N");
        string script="(async()=>{if(location.origin!=='https://act.hoyolab.com'||!location.pathname.startsWith('/app/community-game-records-sea/'))return;\n"+ReadSource()+
            "\nconst data=await readChronicle('"+uid+"','',"+(refresh?"true":"false")+");window.chrome.webview.postMessage('"+transaction+"'+JSON.stringify(data))})().catch(()=>{});";
        try{await core.ExecuteScriptAsync(script);}catch{ResetCall("Načtení se přerušilo. Otevři přehled a zkus to znovu.");}
    }
    void Received(object sender,CoreWebView2WebMessageReceivedEventArgs e){
        if(transaction==null||!IsRecord(e.Source)||!IsRecord(web.CoreWebView2.Source))return;
        string msg;
        try{msg=e.TryGetWebMessageAsString();}catch{return;}
        if(msg==null||!msg.StartsWith(transaction,StringComparison.Ordinal)||msg.Length>1600000)return;
        string json=msg.Substring(transaction.Length);
        if(json.StartsWith("{\"error\":\"",StringComparison.Ordinal)){
            ResetCall(json.Substring(10,Math.Max(0,json.Length-12)));return;
        }
        if(!json.StartsWith("{\"uid\":\"",StringComparison.Ordinal))return;
        transaction=null;complete=true;Output(json);BeginInvoke(new Action(Close));
    }
    async void Start(object sender,EventArgs e){
        try{
            if(refresh){deadline.Tick+=(s,ev)=>StopRefresh();deadline.Start();limit.Interval=63000;}
            if(smoke){limit.Interval=40000;limit.Tick+=(s,ev)=>FinishSmoke(false);limit.Start();}
            web.CreationProperties=new CoreWebView2CreationProperties{UserDataFolder=smoke?Path.Combine(Path.GetTempPath(),"AtlasView-"+Guid.NewGuid().ToString("N")):Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TeyvatAtlas","HoYoLAB")};
            await web.EnsureCoreWebView2Async();
            var core=web.CoreWebView2;
            core.Settings.AreHostObjectsAllowed=false;
            core.Settings.IsWebMessageEnabled=true;
            core.PermissionRequested+=(s,a)=>a.State=CoreWebView2PermissionState.Deny;
            core.DownloadStarting+=(s,a)=>a.Cancel=true;
            core.NewWindowRequested+=(s,a)=>{a.Handled=true;if(!refresh&&Allowed(a.Uri))core.Navigate(a.Uri);};
            core.NavigationStarting+=(s,a)=>{if(smoke){a.Cancel=!Allowed(a.Uri);return;}a.Cancel=!Allowed(a.Uri);if(refresh&&(!IsRecord(a.Uri)||a.Cancel)){a.Cancel=true;StopRefresh();return;}if(!a.Cancel){limit.Stop();transaction=null;connect.Enabled=false;}};
            core.NavigationCompleted+=async(s,a)=>{
                if(smoke){
                    if(!a.IsSuccess||!IsRecord(core.Source)){FinishSmoke(false);return;}
                    try{
                        var check=await core.ExecuteScriptAsync("(()=>{"+ReadSource()+"\n return typeof readChronicle==='function'&&location.origin==='https://act.hoyolab.com' && document.body!=null})()");
                        FinishSmoke(check=="true");
                    }catch{FinishSmoke(false);}
                    return;
                }
                if(refresh){
                    if(!a.IsSuccess||!IsRecord(core.Source)){StopRefresh();return;}
                    // Wait for the account overview, never prompt or automate sign-in.
                    try{
                        for(int i=0;i<16&&!complete;i++){
                            if(!IsRecord(core.Source))break;
                            var ready=await core.ExecuteScriptAsync(@"!!document.body&&/\bUID\s*[:：]?\s*[1-9]\d{8,9}\b/i.test(document.body.innerText)");
                            if(ready=="true")break;
                            await System.Threading.Tasks.Task.Delay(500);
                        }
                        if(!complete&&IsRecord(core.Source))Read(this,EventArgs.Empty);
                        else StopRefresh();
                    }catch{StopRefresh();}
                    return;
                }
                connect.Enabled=a.IsSuccess&&IsRecord(core.Source);
                Text="Teyvat Atlas  ·  "+(Allowed(core.Source)?new Uri(core.Source).Host:"HoYoLAB");
                hint.Text=connect.Enabled?"Přihlas se u HoYoLABu, vyber Genshin Impact a klikni na Načíst účet.":a.IsSuccess?"Po přihlášení se vrať do přehledu.":"Přehled se nepodařilo otevřít. Zkontroluj internet nebo použij doplněk.";
            };
            core.WebMessageReceived+=Received;core.Navigate(RecordUrl);
        }catch{complete=true;Output("{\"error\":\"Pro toto okno je potřeba Microsoft Edge WebView2 Runtime. Použij doplněk nebo oprav instalaci WebView2.\"}");Close();}
    }
    ChronicleWindow(string uid){
        Text="Teyvat Atlas  ·  HoYoLAB";MinimumSize=new Size(880,620);Size=new Size(1140,820);StartPosition=FormStartPosition.CenterScreen;
        if(refresh||smoke){Opacity=0;ShowInTaskbar=false;}
        Font=new Font("Segoe UI",10);BackColor=Color.FromArgb(25,26,52);ForeColor=Color.White;
        var panel=new Panel{Dock=DockStyle.Top,Height=94};
        var home=new Button{Text="Battle Chronicle",Location=new Point(16,12),Size=new Size(162,36),FlatStyle=FlatStyle.Flat};
        home.Click+=(s,e)=>{if(web.CoreWebView2!=null)web.CoreWebView2.Navigate(RecordUrl);};
        var label=new Label{Text="UID ze hry (volitelné)",Location=new Point(202,19),AutoSize=true};
        role.Text=uid;role.ReadOnly=uid.Length>0;role.MaxLength=10;role.SetBounds(385,17,144,31);
        connect.Text="Načíst účet";connect.SetBounds(554,12,175,36);connect.BackColor=Color.Wheat;connect.ForeColor=BackColor;connect.FlatStyle=FlatStyle.Flat;connect.Enabled=false;connect.Click+=Read;
        hint.Text="Otevírám oficiální přehled HoYoLABu…";hint.SetBounds(16,52,824,42);hint.Anchor=AnchorStyles.Left|AnchorStyles.Right|AnchorStyles.Top;
        panel.Controls.AddRange(new Control[]{home,label,role,connect,hint});web.Dock=DockStyle.Fill;Controls.Add(web);Controls.Add(panel);
        limit.Tick+=(s,e)=>ResetCall("HoYoLAB neodpověděl. Zkontroluj přihlášení a zkus znovu.");
        Shown+=Start;FormClosed+=(s,e)=>{deadline.Dispose();limit.Dispose();if(!complete)Output("{\"cancelled\":true}");};
    }
    [STAThread] static int Main(string[] args){
        if(args.Length==2&&args[0]=="--refresh"){
            if(!Regex.IsMatch(args[1],@"^[1-9][0-9]{8,9}\z"))return 2;
            refresh=true;args=new string[]{args[1]};
        }
        if(args.Length!=1)return 2;
        if(args[0]=="--supports-sync"){Output("atlas-hoyo-sync-1");return 0;}
        if(args[0]=="--check"){
            if(!ReadSource().Contains("return {uid,nickname")||!IsRecord(RecordUrl)||Allowed("https://example.org/")||IsRecord("https://example.org/app/community-game-records-sea/"))return 3;
            Output("{\"ok\":true}");return 0;
        }
        if(args[0]=="--check-view"){smoke=true;args[0]="auto";}
        if(args[0]!="auto"&&!Regex.IsMatch(args[0],@"^[1-9][0-9]{8,9}$"))return 2;
        Application.EnableVisualStyles();
        Application.Run(new ChronicleWindow(args[0]=="auto"?"":args[0]));
        return 0;
    }
}
