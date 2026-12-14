using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms=System.Windows.Forms;
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]
[assembly: System.Reflection.AssemblyProduct("Spectrum Resource Monitor")]

public class Card {
    public int index, used, total, util, pids;
    public long free_since;
    public string users;
    public GpuProcess[] processes;
}
public sealed class GpuProcess { public string name, user; }
public class Disk { public string mount,kind,error; public long total,used,avail; public int percent; }
public class Snapshot { public long at; public string error; public Card[] cards; public Disk[] disks; }
public class Report { public Snapshot gpu,disk; }
class Feed {
    public readonly Server server;
    public string name {get{return server.Name;}}
    public Snapshot snapshot,storage;
    public bool busy;
    public string error="",diskMessage="";
    public DateTime next;
    public Feed(Server s){server=s;}
}
sealed class Client {
    const string AppId="Spectrum.ResourceMonitor";
    static readonly string Folder=AppDomain.CurrentDomain.BaseDirectory;
    public static Preferences Config;
    readonly JavaScriptSerializer json=new JavaScriptSerializer();
    readonly Forms.NotifyIcon tray=new Forms.NotifyIcon();
    readonly DispatcherTimer timer=new DispatcherTimer();
    readonly EventWaitHandle showEvent;
    Dictionary<string,long> seen=new Dictionary<string,long>(), skipped=new Dictionary<string,long>();
    Feed[] feeds;
    GlassBoard window;
    Forms.ToolStripMenuItem trayNotifications;
    bool disk, muted, quitting, replacing;
    static long Now {get{return DateTimeOffset.UtcNow.ToUnixTimeSeconds();}}
    static void Startup(){
        using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")){
            if(Config.Startup)key.SetValue(AppId,"\""+Forms.Application.ExecutablePath+"\" --tray");
            else key.DeleteValue(AppId,false);
        }
    }
    Client(EventWaitHandle evt){
        showEvent=evt;
        using(var key=Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\"+AppId)){
            key.SetValue("DisplayName","Spectrum Resource Monitor");key.SetValue("ShowInSettings",1,RegistryValueKind.DWord);
        }
        string path=Path.Combine(Preferences.DirectoryPath,"notified.json");
        if(File.Exists(path)){try{seen=json.Deserialize<Dictionary<string,long>>(File.ReadAllText(path))??seen;}catch(ArgumentException){}}
        tray.Icon=System.Drawing.Icon.ExtractAssociatedIcon(Forms.Application.ExecutablePath);
        tray.DoubleClick+=(s,e)=>Show();tray.Visible=true;
        feeds=Config.Servers.Select(s=>new Feed(s)).ToArray();SetupWindow();Startup();
        timer.Interval=TimeSpan.FromSeconds(1);timer.Tick+=(s,e)=>Tick();timer.Start();Tick();
    }
    void SetupWindow(){
        L.Set(Config.Language);
        var menu=new Forms.ContextMenuStrip{ShowItemToolTips=true};
        menu.Items.Add(L.T("Resource monitor"),null,(s,e)=>Show());
        menu.Items.Add(L.T("Settings"),null,(s,e)=>{Show();Settings();});
        trayNotifications=new Forms.ToolStripMenuItem{AutoToolTip=false};
        trayNotifications.Click+=(s,e)=>Command("mute");
        menu.Items.Add(trayNotifications);
        UpdateTrayNotifications();
        menu.Items.Add(L.T("Test notification"),null,(s,e)=>Notify("Spectrum Resource Monitor",L.T("Test notification")));
        menu.Items.Add(L.T("Exit"),null,(s,e)=>Quit());
        var old=tray.ContextMenuStrip;tray.ContextMenuStrip=menu;if(old!=null)old.Dispose();
        window=new GlassBoard(Command);window.Select(disk);
        window.Closing+=(s,e)=>{if(!quitting&&!replacing){e.Cancel=true;window.Hide();}};
    }
    void Command(string cmd){
        if(cmd=="settings"){Settings();return;}
        if(cmd=="mute"){muted=!muted;Draw();return;}
        if(cmd=="gpu" || cmd=="disk"){disk=cmd=="disk";window.Select(disk);Draw();return;}
        if(cmd=="gpu-now" || cmd=="disk-now"){foreach(var f in feeds)Query(f,disk?"disk":"gpu");return;}
        int split=cmd.IndexOf('-');if(split<0)return;
        var target=feeds.FirstOrDefault(f=>f.server.Id==cmd.Substring(split+1));
        if(target!=null)Query(target,cmd.StartsWith("repair-")?(disk?"disk-repair":"repair"):(disk?"disk":"gpu"));
    }
    bool settingsOpen;
    void Settings(){
        if(settingsOpen)return;settingsOpen=true;
        try{
            var draft=Config.Clone();var form=new SettingsWindow(draft){Owner=window};
            if(form.ShowDialog()!=true){window.Tint(Config.Transparency);return;}
            var position=new Rect(window.Left,window.Top,window.Width,window.Height);var state=window.WindowState;
            Config=draft;Startup();
            feeds=Config.Servers.Select(s=>new Feed(s)).ToArray();
            replacing=true;window.Close();replacing=false;SetupWindow();
            window.WindowStartupLocation=WindowStartupLocation.Manual;window.Left=position.Left;window.Top=position.Top;
            window.Width=position.Width;window.Height=position.Height;window.WindowState=state;
            Show();Tick();
        } finally {settingsOpen=false;}
    }
    static bool Notify(string title,string body){
        var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe"),
            "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \""+Path.Combine(Folder,"Notify.ps1")+"\""){
            UseShellExecute=false,CreateNoWindow=true};
        psi.EnvironmentVariables["SPECTRUM_TOAST_TITLE"]=title;psi.EnvironmentVariables["SPECTRUM_TOAST_BODY"]=body;
        try{using(var p=Process.Start(psi)){if(!p.WaitForExit(8000)){p.Kill();return false;}return p.ExitCode==0;}}
        catch(System.ComponentModel.Win32Exception){return false;}
    }
    void Alert(Feed f){
        var pending=new List<Card>();
        foreach(var card in f.snapshot.cards.Where(c=>c.free_since>0)){
            string key=f.server.Id+"/"+card.index;long prior;
            if(muted){skipped[key]=card.free_since;continue;}
            if(seen.TryGetValue(key,out prior)&&prior==card.free_since)continue;
            if(skipped.TryGetValue(key,out prior)&&prior==card.free_since)continue;
            pending.Add(card);
        }
        if(pending.Count==0 || !Notify(f.name,L.F("idleAlert",String.Join(", ",pending.Select(c=>c.index)))))return;
        foreach(var c in pending)seen[f.server.Id+"/"+c.index]=c.free_since;
        Preferences.Write("notified.json",json.Serialize(seen));
    }
    static string Quote(string arg){
        // Windows paths validated in Settings cannot contain a quote. File paths end in a filename.
        if(arg.Contains("\""))throw new ArgumentException("Invalid SSH argument");
        return "\""+arg+"\"";
    }
    static string Fetch(Server s,string mode,int gpu,int storage){
        string host,port;
        if(!s.Endpoint(out host,out port)||!s.Valid())throw new InvalidDataException(L.T("invalid"));
        string args="-T -o BatchMode=yes -o StrictHostKeyChecking=yes -o UpdateHostKeys=no -o ConnectTimeout=8 -o ServerAliveInterval=10 -o ServerAliveCountMax=2 ";
        if(port!="")args+="-p "+port+" ";
        if(s.User!="")args+="-l "+Quote(s.User)+" ";
        if(s.Key!="")args+="-i "+Quote(s.Key)+" ";
        if(s.KnownHosts!="")args+="-o "+Quote("UserKnownHostsFile='"+s.KnownHosts.Replace('\\','/')+"'")+" ";
        bool install=mode=="repair"||mode=="disk-repair";
        string remote="set -eu; umask 077; d=\"$HOME/.local/share/spectrum-resource-monitor\"; ";
        if(install)remote+="mkdir -p \"$d\"; t=$(mktemp \"$d/agent.XXXXXXXX\"); trap 'rm -f \"$t\"' EXIT; cat > \"$t\"; python3 -B -c 'import ast,sys;ast.parse(open(sys.argv[1]).read())' \"$t\"; mv -f \"$t\" \"$d/agent.py\"; ";
        remote+="test -f \"$d/agent.py\" || exit 44; exec python3 -B \"$d/agent.py\" "+mode+" "+gpu+" "+storage;
        // ssh receives one remote shell command; quote it for Windows argv parsing.
        args+=Quote(host)+" \""+remote.Replace("\"","\\\"")+"\"";
        var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"OpenSSH\ssh.exe"),args){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
            StandardOutputEncoding=System.Text.Encoding.UTF8,StandardErrorEncoding=System.Text.Encoding.UTF8};
        using(var p=Process.Start(psi)){
            var output=p.StandardOutput.ReadToEndAsync();var errors=p.StandardError.ReadToEndAsync();
            var input=Task.Run(()=>{try{if(install){byte[] script=File.ReadAllBytes(Path.Combine(Folder,"agent.py"));p.StandardInput.BaseStream.Write(script,0,script.Length);}}finally{p.StandardInput.Close();}});
            if(!p.WaitForExit(60000)){p.Kill();throw new TimeoutException(L.T("Timed out"));}
            if(p.ExitCode==44)throw new IOException(L.T("Install required"));
            if(p.ExitCode!=0)throw new IOException(errors.Result.Trim().Split('\n').LastOrDefault());
            input.GetAwaiter().GetResult();return output.Result;
        }
    }
    bool Fresh(Snapshot s){return s!=null&&s.cards!=null&&s.error==null&&Math.Abs(Now-s.at)<=Config.GpuSeconds*2+30;}
    async void Query(Feed f,string mode){
        if(f.busy)return;f.busy=true;Draw();
        int gpu=Config.GpuSeconds,storage=Config.DiskSeconds;
        f.next=DateTime.UtcNow.AddSeconds(Math.Min(gpu,storage));
        try{
            string raw=await Task.Run(()=>Fetch(f.server,mode,gpu,storage));
            if(quitting||!feeds.Contains(f))return;
            var data=json.Deserialize<Report>(raw);if(data==null)throw new InvalidDataException(L.T("Query failed"));
            f.snapshot=data.gpu;f.storage=data.disk;
            f.error=Fresh(data.gpu)?"":(data.gpu==null?L.T("Waiting"):data.gpu.error??L.T("Stale"));
            f.diskMessage=data.disk==null?L.T("Waiting"):data.disk.error??(Math.Abs(Now-data.disk.at)>storage*2+30?L.T("Stale"):"");
            if(Fresh(f.snapshot))Alert(f);
        }catch(Exception ex){
            if(quitting||!feeds.Contains(f))return;
            string message=L.T("Query failed")+" · "+ex.Message;
            if(mode!="disk"&&mode!="disk-repair"){f.snapshot=null;f.error=message;}
            if(mode!="gpu"&&mode!="repair"){f.storage=null;f.diskMessage=message;}
        }finally{f.busy=false;if(!quitting && feeds.Contains(f))Draw();}
    }
    void Tick(){
        if(showEvent.WaitOne(0))Show();
        foreach(var f in feeds)if(DateTime.UtcNow>=f.next)Query(f,"read");
        Draw();
    }
    void UpdateTrayNotifications(){
        string caption=L.T(muted?"Tray unmute":"Tray mute");
        string hint=L.T(muted?"resumeHint":"muteHint");
        if(trayNotifications.Text!=caption)trayNotifications.Text=caption;
        if(trayNotifications.ToolTipText!=hint)trayNotifications.ToolTipText=hint;
        trayNotifications.AccessibleDescription=hint;
    }
    void Draw(){
        UpdateTrayNotifications();
        var fresh=feeds.Select(f=>Fresh(f.snapshot)).ToArray();
        string summary=L.F("summary",fresh.Count(x=>x),feeds.Length,feeds.Where((f,i)=>fresh[i]).Sum(f=>f.snapshot.cards.Count(c=>c.free_since>0)));
        tray.Text=summary.Substring(0,Math.Min(63,summary.Length));if(!window.IsVisible)return;
        string key=String.Join("|",feeds.Select((f,i)=>f.name+f.busy+f.error+f.diskMessage+fresh[i]+json.Serialize(disk?f.storage:f.snapshot)));
        window.UpdateView(feeds,fresh,muted,key);
    }
    void Show(){window.Show();if(window.WindowState==WindowState.Minimized)window.WindowState=WindowState.Normal;window.Activate();Draw();}
    void Quit(){quitting=true;timer.Stop();tray.Visible=false;tray.Dispose();window.Close();Application.Current.Shutdown();}
    [STAThread] static int Main(string[] args){
        bool first;
        using(var mutex=new Mutex(true,@"Local\Spectrum.ResourceMonitor.Tray",out first))
        using(var evt=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Spectrum.ResourceMonitor.Show")){
            if(!first){if(!args.Contains("--tray"))evt.Set();return 0;}
            try{
                Config=Preferences.Load(); Forms.Application.EnableVisualStyles();
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
                var client=new Client(evt);if(!args.Contains("--tray") || Config.Servers.Count==0)client.Show();
                app.Run();GC.KeepAlive(client);
            }catch(Exception ex){MessageBox.Show(ex.Message,"Spectrum Resource Monitor");return 1;}
        }
        return 0;
    }
}

