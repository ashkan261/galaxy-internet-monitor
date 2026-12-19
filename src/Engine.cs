using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace Galaxy {
  public sealed class Totals {public long down;public long up;public void Add(long d,long u){down+=d;up+=u;}}
  public sealed class Policy {public string path;public string label;public string service;public string state;}
  public sealed class Row {public string path;public string name;public string state;public long down;public long up;public bool controllable; }
  public sealed class Engine {
    public readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Galaxy Internet Monitor");
    readonly object gate=new object(); readonly Dictionary<string,Totals> day=new Dictionary<string,Totals>(StringComparer.OrdinalIgnoreCase), hour=new Dictionary<string,Totals>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,DateTime> seen=new Dictionary<string,DateTime>(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string,Policy> policy=new Dictionary<string,Policy>(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<string> pending=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    readonly JavaScriptSerializer json=new JavaScriptSerializer{MaxJsonLength=8000000};
    DateTime nextHour;string dayKey,hourKey;bool dirty;string cachedRange,cachedDay;Dictionary<string,Totals> historical;
    public volatile string Status="Starting ETW...";public volatile string Error="";public bool Popups=true;
    public Engine(){Directory.CreateDirectory(Root);Directory.CreateDirectory(Path.Combine(Root,"usage"));dayKey=DateTime.UtcNow.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);hourKey=DateTime.UtcNow.ToString("yyyy-MM-dd-HH",CultureInfo.InvariantCulture);try{LoadInto(day,DayFile(dayKey));LoadInto(hour,HourFile(hourKey));string f=Path.Combine(Root,"policies.json");if(File.Exists(f))foreach(Policy p in json.Deserialize<List<Policy>>(File.ReadAllText(f)))policy[p.path]=p;Popups=!File.Exists(Path.Combine(Root,"quiet"));}catch(Exception e){Error=e.Message;}}
    string DayFile(string d){return Path.Combine(Root,"usage",d+".tsv");} string HourFile(string d){return Path.Combine(Root,"usage","hour-"+d+".tsv");}
    static void Add(Dictionary<string,Totals> target,string key,long d,long u){Totals t;if(!target.TryGetValue(key,out t)){t=new Totals();target[key]=t;}t.Add(d,u);}
    static void LoadInto(Dictionary<string,Totals> target,string file){if(!File.Exists(file))return;foreach(string line in File.ReadLines(file)){string[] parts=line.Split('\t');long d,u;if(parts.Length==3&&long.TryParse(parts[1],out d)&&long.TryParse(parts[2],out u))Add(target,parts[0],d,u);}}
    static void Atomic(string file,string contents){string temp=file+".tmp";File.WriteAllText(temp,contents,new UTF8Encoding(false));if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);}
    static void WriteTotals(string file,Dictionary<string,Totals> values){StringBuilder b=new StringBuilder();foreach(var x in values)b.Append(x.Key).Append('\t').Append(x.Value.down).Append('\t').Append(x.Value.up).AppendLine();Atomic(file,b.ToString());}
    void Rotate(){DateTime now=DateTime.UtcNow;if(now<nextHour)return;string d=DateTime.UtcNow.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture),h=DateTime.UtcNow.ToString("yyyy-MM-dd-HH",CultureInfo.InvariantCulture);if(d!=dayKey||h!=hourKey){SaveLocked();if(d!=dayKey){day.Clear();dayKey=d;LoadInto(day,DayFile(d));historical=null;}if(h!=hourKey){hour.Clear();hourKey=h;LoadInto(hour,HourFile(h));}}nextHour=now.Date.AddHours(now.Hour+1);}
    public void Observe(string path,long down,long up){lock(gate){try{Rotate();Add(day,path,down,up);Add(hour,path,down,up);dirty=true;if(!seen.ContainsKey(path)){seen[path]=DateTime.UtcNow;if(CanControl(path)&&!policy.ContainsKey(path))pending.Add(path);}}catch(Exception e){Error=e.Message;}}}
    void SaveLocked(){if(!dirty)return;WriteTotals(DayFile(dayKey),day);WriteTotals(HourFile(hourKey),hour);dirty=false;}
    public void Save(){lock(gate){try{Rotate();SaveLocked();}catch(Exception e){Error=e.Message;}}}
    public static bool CanControl(string path){if(!Path.IsPathRooted(path)||!path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return false;string n=Path.GetFileName(path).ToLowerInvariant();return n!="svchost.exe"&&n!="lsass.exe"&&n!="services.exe"&&n!="winlogon.exe"&&n!="csrss.exe"&&n!="system"&&n!="galaxy internet monitor.exe";}
    static string Name(string path){return Path.IsPathRooted(path)?Path.GetFileNameWithoutExtension(path):path;}
    public bool IsInitialized{get{return File.Exists(Path.Combine(Root,"initialized"));}}
    public void SetInitialized(){File.WriteAllText(Path.Combine(Root,"initialized"),"1");}
    public void SetPopups(bool value){Popups=value;string f=Path.Combine(Root,"quiet");if(value){if(File.Exists(f))File.Delete(f);}else File.WriteAllText(f,"1");}
    public string NextPending(HashSet<string> dismissed){lock(gate){return pending.FirstOrDefault(x=>!dismissed.Contains(x));}}
    public int PendingCount{get{lock(gate)return pending.Count;}}
    static string Key(string p){using(SHA256 sha=SHA256.Create()){return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(p.ToLowerInvariant()))).Replace("-","").Substring(0,24);}}
    public const string FirewallGroup="Galaxy Internet Monitor";
    static dynamic Firewall(){return Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2"));}
    static void Rule(dynamic fw,Policy p,int dir){dynamic r=Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule"));r.Name="Galaxy-"+Key(p.path)+"-"+dir;r.Description="Managed by Galaxy Internet Monitor";r.Grouping=FirewallGroup;r.ApplicationName=String.IsNullOrEmpty(p.service)?p.path:Path.Combine(Environment.SystemDirectory,"svchost.exe");if(!String.IsNullOrEmpty(p.service))r.ServiceName=p.service;r.Protocol=256;r.Direction=dir;r.Action=0;r.Profiles=7;r.Enabled=true;fw.Rules.Add(r);}
    static void Remove(dynamic fw,string p){for(int i=1;i<=2;i++){string name="Galaxy-"+Key(p)+"-"+i;bool exists=false;foreach(dynamic r in fw.Rules){if((string)r.Name==name&&(string)r.Grouping==FirewallGroup){exists=true;break;}}if(exists)fw.Rules.Remove(name);}}
    public void SetPolicy(string path,string state,bool manual=false){
      if(state!="Allow"&&state!="Deny")throw new ArgumentException("Invalid action");
      lock(gate){Policy p;if(!policy.TryGetValue(path,out p)){if(!CanControl(path)||(!manual&&!pending.Contains(path)&&!day.ContainsKey(path)&&!File.Exists(path)))throw new InvalidOperationException("Program cannot be safely controlled.");p=new Policy{path=path,label=Name(path)};}
        string previous=p.state;dynamic fw=Firewall();Remove(fw,path);
        try{if(state=="Deny"){Rule(fw,p,2);Rule(fw,p,1);}p.state=state;policy[path]=p;Atomic(Path.Combine(Root,"policies.json"),json.Serialize(policy.Values.ToList()));pending.Remove(path);}
        catch{try{Remove(fw,path);if(previous=="Deny"){Rule(fw,p,2);Rule(fw,p,1);}}catch{}p.state=previous;if(previous==null)policy.Remove(path);throw;}
      }
    }
    public void SeedDefaults(bool block){string sys=Environment.SystemDirectory;Policy[] list={new Policy{path="service:wuauserv",label="Windows Update",service="wuauserv"},new Policy{path="service:DoSvc",label="Delivery Optimization",service="DoSvc"},new Policy{path="service:DiagTrack",label="Windows telemetry",service="DiagTrack"},new Policy{path=Path.Combine(sys,"WerFault.exe"),label="Windows Error Reporting"}};
      foreach(Policy p in list){try{if(!String.IsNullOrEmpty(p.service)){using(var key=Microsoft.Win32.Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Services\\"+p.service)){if(key==null)continue;}}else if(!File.Exists(p.path))continue;lock(gate){if(policy.ContainsKey(p.path))continue;policy[p.path]=p;}SetPolicy(p.path,block?"Deny":"Allow",true);}catch(Exception e){lock(gate){if(p.state==null)policy.Remove(p.path);}Error=p.label+": "+e.Message;}}
    }
    public static string FirewallState(){try{dynamic fw=Firewall();int current=fw.CurrentProfileTypes;for(int i=1;i<=4;i*=2)if((current&i)!=0&&!fw.FirewallEnabled[i])return "Firewall disabled on an active profile";return "Windows Firewall enabled";}catch(Exception e){return "Firewall status unavailable: "+e.Message;}}
    Dictionary<string,Totals> History(string range){if(historical!=null&&cachedDay==dayKey&&cachedRange==range)return historical;var result=new Dictionary<string,Totals>(StringComparer.OrdinalIgnoreCase);DateTime today=DateTime.UtcNow.Date;DateTime min=today;if(range=="week")min=today.AddDays(-6);else if(range=="month")min=new DateTime(today.Year,today.Month,1);else if(range=="year")min=new DateTime(today.Year,1,1);else if(range=="all")min=DateTime.MinValue;
      if(range!="hour"&&range!="day")foreach(string file in Directory.GetFiles(Path.Combine(Root,"usage"),"????-??-??.tsv")){DateTime d;if(DateTime.TryParseExact(Path.GetFileNameWithoutExtension(file),"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out d)&&d>=min&&d<today)LoadInto(result,file);}
      cachedDay=dayKey;cachedRange=range;historical=result;return result;}
    public string Snapshot(string range){string firewall=FirewallState();lock(gate){Rotate();var totals=new Dictionary<string,Totals>(StringComparer.OrdinalIgnoreCase);if(range!="hour")foreach(var x in History(range))Add(totals,x.Key,x.Value.down,x.Value.up);foreach(var x in (range=="hour"?hour:day))Add(totals,x.Key,x.Value.down,x.Value.up);foreach(var p in policy)if(!totals.ContainsKey(p.Key))totals[p.Key]=new Totals();foreach(var p in pending)if(!totals.ContainsKey(p))totals[p]=new Totals();
      var rows=totals.Select(x=>{Policy p;policy.TryGetValue(x.Key,out p);return new Row{path=x.Key,name=p==null?Name(x.Key):p.label,state=p==null?(pending.Contains(x.Key)?"Pending":"Observed"):p.state,down=x.Value.down,up=x.Value.up,controllable=p!=null||CanControl(x.Key)};}).OrderByDescending(x=>x.down+x.up).ToList();
      return json.Serialize(new{rows=rows,down=rows.Sum(x=>x.down),up=rows.Sum(x=>x.up),pending=pending.Count,blocked=policy.Values.Count(x=>x.state=="Deny"),allowed=policy.Values.Count(x=>x.state=="Allow"),status=Status,error=Error,popups=Popups,firewall=firewall});}}
  }
}
