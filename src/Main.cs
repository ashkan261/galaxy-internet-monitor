using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Threading;
using System.Net;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Diagnostics;
using Microsoft.Win32;

namespace Galaxy {
  static class Program {
    internal static EventWaitHandle ActivateSignal;
    [STAThread] static void Main(string[] args) {
      bool fresh;using(Mutex mutex=new Mutex(true,"Local\\GalaxyInternetMonitor",out fresh)){using(EventWaitHandle signal=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\GalaxyInternetMonitorActivate")){ActivateSignal=signal;if(!fresh){signal.Set();return;}
      Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
      Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
      Application.ThreadException+=(s,e)=>MessageBox.Show(e.Exception.Message,"Galaxy Internet Monitor");
      try{using(MainWindow w=new MainWindow(args.Contains("--background")))Application.Run(w);}catch(Exception e){MessageBox.Show(e.ToString(),"Galaxy Internet Monitor");}}}
    }
  }
  [ComVisible(true)] [ClassInterface(ClassInterfaceType.AutoDispatch)] public sealed class Bridge {
    readonly MainWindow window;public Bridge(MainWindow w){window=w;}
    public string Snapshot(string period){try{return window.E.Snapshot(period);}catch(Exception ex){return new JavaScriptSerializer().Serialize(new{rows=new object[0],down=0,up=0,status="Error",error=ex.Message,pending=0,allowed=0,blocked=0,firewall="Unknown",popups=true});}}
    public string Decide(string path,string state){try{window.E.SetPolicy(path,state);window.Dismiss(path);return "";}catch(Exception e){return e.Message;}}
    public void AddProgram(){window.BeginInvoke(new Action(window.AddProgram));}
    public void TogglePopups(bool on){window.E.SetPopups(on);}
    public void Hide(){window.Hide();}
    public void Update(){window.CheckUpdate();}
    public void Website(){Process.Start("https://projects.mahinfallah.com/galaxy-internet-monitor");}
    public void OpenData(){Process.Start(window.E.Root);}
    public void Exit(){window.BeginInvoke(new Action(window.Quit));}
  }
  public sealed class MainWindow:Form {
    public readonly Engine E=new Engine();NetworkTrace trace;NotifyIcon tray;WebBrowser web;System.Windows.Forms.Timer tick,flush;bool exiting,background,loaded;int ticks;Prompt current;string currentPath;readonly HashSet<string> dismissed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    Icon appIcon; const string Version="0.1.0"; const string UpdateUrl="https://projects.mahinfallah.com/galaxy-internet-monitor/update/manifest.json";
    public MainWindow(bool bg){background=bg;Text="Galaxy Internet Monitor";MinimumSize=new Size(850,570);Size=new Size(1120,750);StartPosition=FormStartPosition.CenterScreen;BackColor=Color.FromArgb(8,12,30);
      using(var stream=GetType().Assembly.GetManifestResourceStream("Galaxy.ico")){appIcon=new Icon(stream);Icon=appIcon;}
      using(var key=Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Internet Explorer\\Main\\FeatureControl\\FEATURE_BROWSER_EMULATION"))key.SetValue(Path.GetFileName(Application.ExecutablePath),11001,RegistryValueKind.DWord);
      tray=new NotifyIcon{Icon=appIcon,Text="Galaxy Internet Monitor",Visible=true};
      ContextMenuStrip menu=new ContextMenuStrip();menu.Items.Add("Open Galaxy",null,(s,e)=>ShowDashboard());menu.Items.Add("Check for updates",null,(s,e)=>CheckUpdate());menu.Items.Add("Exit Galaxy",null,(s,e)=>Quit());tray.ContextMenuStrip=menu;tray.DoubleClick+=(s,e)=>ShowDashboard();tray.BalloonTipClicked+=(s,e)=>ShowDashboard();
      web=new WebBrowser{Dock=DockStyle.Fill,ScriptErrorsSuppressed=true,AllowWebBrowserDrop=false,IsWebBrowserContextMenuEnabled=false,WebBrowserShortcutsEnabled=false,ObjectForScripting=new Bridge(this)};
      web.NewWindow+=(s,e)=>e.Cancel=true; web.Navigating+=(s,e)=>{if(e.Url!=null&&e.Url.ToString()!="about:blank")e.Cancel=true;};
      Controls.Add(web);
      Shown+=(s,e)=>Initialize();FormClosing+=(s,e)=>{if(!exiting&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();}};
      tick=new System.Windows.Forms.Timer{Interval=1500};tick.Tick+=(s,e)=>RefreshTick();
      flush=new System.Windows.Forms.Timer{Interval=60000};flush.Tick+=(s,e)=>E.Save();
    }
    void Initialize(){if(!E.IsInitialized){var result=MessageBox.Show(this,"Block Windows Update, Delivery Optimization, telemetry and Windows Error Reporting by default?\n\nBlocking updates can prevent essential security fixes. All Galaxy rules can be reversed at any time. Choose No to keep Windows components allowed.","Default protection",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button1);E.SeedDefaults(result==DialogResult.Yes);E.SetInitialized();}
      trace=new NetworkTrace(E.Observe,s=>E.Status=s);try{trace.Start();}catch(Exception e){E.Status="Monitoring failed: "+e.Message;}
      tick.Start();flush.Start();if(background)Hide();else ShowDashboard();}
    void EnsureWeb(){if(loaded)return;using(var r=new StreamReader(GetType().Assembly.GetManifestResourceStream("Galaxy.html")))web.DocumentText=r.ReadToEnd();loaded=true;}
    void ShowDashboard(){EnsureWeb();Show();WindowState=FormWindowState.Normal;Activate();}
    public void Dismiss(string p){dismissed.Add(p);if(currentPath==p&&current!=null){current.Close();current=null;}}
    void RefreshTick(){ticks++;if(Program.ActivateSignal.WaitOne(0))ShowDashboard();if(Visible&&loaded&&ticks%2==0&&web.Document!=null)try{web.Document.InvokeScript("refresh");}catch{}
      if(!E.Popups||current!=null)return;string path=E.NextPending(dismissed);if(path==null)return;currentPath=path;current=new Prompt(path,(state)=>{if(state!="Later"){try{E.SetPolicy(path,state);}catch(Exception ex){MessageBox.Show(ex.Message,Text);}}dismissed.Add(path);});current.FormClosed+=(s,e)=>{dismissed.Add(path);current=null;};current.Show();}
    public void AddProgram(){using(OpenFileDialog d=new OpenFileDialog{Filter="Applications (*.exe)|*.exe",CheckFileExists=true,Title="Choose a Windows application"}){if(d.ShowDialog(this)!=DialogResult.OK)return;DialogResult a=MessageBox.Show(this,"Deny network access for "+Path.GetFileName(d.FileName)+"?\nYes = Deny, No = Allow, Cancel = no change","Application rule",MessageBoxButtons.YesNoCancel);if(a==DialogResult.Cancel)return;try{E.SetPolicy(d.FileName,a==DialogResult.Yes?"Deny":"Allow",true);}catch(Exception e){MessageBox.Show(e.Message,Text);}}}
    public sealed class Manifest {public string version{get;set;}public string url{get;set;}public string sha256{get;set;}public string notes{get;set;}}
    bool checking;
    public void CheckUpdate(){if(checking)return;checking=true;ThreadPool.QueueUserWorkItem(delegate{try{
        ServicePointManager.SecurityProtocol=(SecurityProtocolType)3072;
        Manifest m;using(WebClient w=new WebClient()){w.Headers["User-Agent"]="Galaxy/"+Version;m=new JavaScriptSerializer().Deserialize<Manifest>(w.DownloadString(UpdateUrl));}
        System.Version remote,local; if(m==null||!System.Version.TryParse(m.version,out remote)||!System.Version.TryParse(Version,out local))throw new Exception("Invalid update manifest.");if(remote<=local){BeginInvoke(new Action(()=>{checking=false;MessageBox.Show("You are up to date.",Text);}));return;}
        Uri uri; if(!Uri.TryCreate(m.url,UriKind.Absolute,out uri)||uri.Scheme!="https"||!String.Equals(uri.Host,"projects.mahinfallah.com",StringComparison.OrdinalIgnoreCase)||!uri.AbsolutePath.StartsWith("/galaxy-internet-monitor/update/",StringComparison.Ordinal)||m.sha256==null||m.sha256.Length!=64)throw new Exception("Untrusted update URL or invalid SHA-256.");
        BeginInvoke(new Action(()=>{if(MessageBox.Show(this,"Galaxy "+m.version+" is available.\n"+m.notes+"\n\nDownload and verify the release archive? It will not be executed automatically.",Text,MessageBoxButtons.YesNo)!=DialogResult.Yes){checking=false;return;}ThreadPool.QueueUserWorkItem(delegate{string dest=null;try{string directory=Path.Combine(E.Root,"updates");Directory.CreateDirectory(directory);dest=Path.Combine(directory,"Galaxy-"+remote+".zip");using(WebClient w=new WebClient())w.DownloadFile(uri,dest+".part");string hash;using(var sha=SHA256.Create())using(var file=File.OpenRead(dest+".part"))hash=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");if(!String.Equals(hash,m.sha256,StringComparison.OrdinalIgnoreCase))throw new Exception("SHA-256 mismatch; download discarded.");if(File.Exists(dest))File.Delete(dest);File.Move(dest+".part",dest);BeginInvoke(new Action(()=>{checking=false;MessageBox.Show("Verified archive downloaded. Extract it and run INSTALL.cmd to update.\n"+dest,Text);Process.Start("explorer.exe","/select,\""+dest+"\"");}));}catch(Exception ex){if(dest!=null&&File.Exists(dest+".part"))File.Delete(dest+".part");BeginInvoke(new Action(()=>{checking=false;MessageBox.Show(ex.Message,Text);}));}});}));
      }catch(Exception e){BeginInvoke(new Action(()=>{checking=false;MessageBox.Show("Update check failed: "+e.Message,Text);}));}});}
    public void Quit(){if(MessageBox.Show("Exit monitoring? Existing Galaxy firewall rules will remain active.","Galaxy Internet Monitor",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;exiting=true;Close();}
    protected override void OnFormClosed(FormClosedEventArgs e){tick.Stop();flush.Stop();if(current!=null)current.Close();if(trace!=null)trace.Dispose();E.Save();tray.Visible=false;tray.Dispose();appIcon.Dispose();base.OnFormClosed(e);}
  }
  sealed class Prompt:Form {
    protected override bool ShowWithoutActivation{get{return true;}}
    public Prompt(string path,Action<string> decision){Text="Galaxy • New network activity";FormBorderStyle=FormBorderStyle.FixedToolWindow;Size=new Size(420,198);ShowInTaskbar=false;TopMost=true;BackColor=Color.FromArgb(16,23,49);ForeColor=Color.White;StartPosition=FormStartPosition.Manual;Rectangle r=Screen.PrimaryScreen.WorkingArea;Location=new Point(r.Right-Width-18,r.Bottom-Height-18);
      var heading=new Label{Text="NEW NETWORK ACTIVITY",ForeColor=Color.FromArgb(173,160,255),Font=new Font("Segoe UI",10,FontStyle.Bold),Location=new Point(16,12),AutoSize=true};
      var app=new Label{Text=Path.GetFileNameWithoutExtension(path),Font=new Font("Segoe UI",16,FontStyle.Bold),Location=new Point(15,35),Size=new Size(375,32),AutoEllipsis=true};
      var details=new Label{Text=path,Location=new Point(16,72),Size=new Size(375,38),Font=new Font("Segoe UI",9),AutoEllipsis=true};
      Controls.AddRange(new Control[]{heading,app,details});string[] actions={"Allow","Deny","Later"};for(int i=0;i<actions.Length;i++){string a=actions[i];Button b=new Button{Text=a,Location=new Point(16+i*126,115),Size=new Size(118,34),FlatStyle=FlatStyle.Flat,ForeColor=Color.White,BackColor=i==0?Color.FromArgb(26,104,96):i==1?Color.FromArgb(149,50,78):Color.FromArgb(49,58,87)};b.FlatAppearance.BorderSize=0;b.Click+=(s,e)=>{decision(a);Close();};Controls.Add(b);}}
  }
}
