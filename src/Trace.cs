using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Galaxy {
  // Native real-time kernel ETW. No third-party driver or package.
  internal sealed class NetworkTrace : IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct Wnode { public uint Size,Provider; public ulong Historical; public long Time; public Guid Guid; public uint Context,Flags; }
    [StructLayout(LayoutKind.Sequential)] struct Props { public Wnode W; public uint BufferSize,Min,Max,MaxFile,Mode,Flush,Enable; public int Age; public uint Number,Free,Lost,Written,LogLost,RealLost; public IntPtr Thread; public uint FileOffset,NameOffset; }
    [StructLayout(LayoutKind.Sequential)] struct ClassicHeader { public ushort Size,Field; public uint Version,Thread,Process; public long Time; public Guid Guid; public ulong Cpu; }
    [StructLayout(LayoutKind.Sequential)] struct ClassicEvent { public ClassicHeader Header; public uint Instance,Parent; public Guid ParentGuid; public IntPtr Data; public uint Length,Context; }
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] struct Zone { public int Bias; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Standard; [MarshalAs(UnmanagedType.ByValArray,SizeConst=8)] public ushort[] StandardDate; public int StandardBias; [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string Daylight; [MarshalAs(UnmanagedType.ByValArray,SizeConst=8)] public ushort[] DaylightDate; public int DaylightBias; }
    [StructLayout(LayoutKind.Sequential)] struct LogHeader { public uint Buffer,Version,Provider,Processors; public long End; public uint Resolution,MaxFile,Mode,Written; public Guid Instance; public IntPtr Logger,File; public Zone TimeZone; public long Boot,Frequency,Start; public uint Flags,Lost; }
    [StructLayout(LayoutKind.Sequential)] struct LogFile { public IntPtr File,Logger; public long CurrentTime; public uint BuffersRead,Mode; public ClassicEvent Current; public LogHeader Header; public IntPtr BufferCallback; public uint BufferSize,Filled,EventsLost; public IntPtr Callback; public uint Kernel; public IntPtr Context; }
    [StructLayout(LayoutKind.Sequential)] struct Descriptor { public ushort Id; public byte Version,Channel,Level,Opcode; public ushort Task; public ulong Keyword; }
    [StructLayout(LayoutKind.Sequential)] struct EventHeader { public ushort Size,Type,Flags,Property; public uint Thread,Process; public long Time; public Guid Provider; public Descriptor Descriptor; public ulong Cpu; public Guid Activity; }
    [StructLayout(LayoutKind.Sequential)] struct Record { public EventHeader Header; public ushort Processor,Logger,ExtCount,DataLength; public IntPtr Extended,Data,Context; }
    [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate void RecordCallback(IntPtr record);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode)] static extern uint StartTrace(out ulong handle,string name,IntPtr properties);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode)] static extern uint ControlTrace(ulong handle,string name,IntPtr properties,uint code);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern ulong OpenTrace(ref LogFile log);
    [DllImport("advapi32.dll")] static extern uint ProcessTrace(ulong[] handles,uint count,IntPtr start,IntPtr end);
    [DllImport("advapi32.dll")] static extern uint CloseTrace(ulong handle);
    [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr OpenProcess(uint access,bool inherit,uint pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool QueryFullProcessImageName(IntPtr process,uint flags,StringBuilder name,ref int length);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    static readonly Guid Tcp=new Guid("9a280ac0-c8e0-11d1-84e2-00c04fb998a2");
    static readonly Guid Udp=new Guid("bf3a50c5-a9c9-4988-a005-2df0b7c80f80");
    static readonly Guid KernelGuid=new Guid("9e814aad-3204-11d2-9a82-006008a86939");
    readonly Action<string,long,long> data; readonly Action<string> status;
    readonly Dictionary<uint,Cache> paths=new Dictionary<uint,Cache>();
    sealed class Cache { public string Path; public DateTime Until; }
    ulong session,consumer=ulong.MaxValue; IntPtr props,logger; Thread worker; RecordCallback callback; volatile bool stopping;
    string name; bool owned; DateTime cleanup=DateTime.UtcNow;
    public NetworkTrace(Action<string,long,long> onData,Action<string> onStatus) {data=onData;status=onStatus;}
    public void Start() {
      bool legacy=Environment.OSVersion.Version.Major==6 && Environment.OSVersion.Version.Minor==1;
      name=legacy?"NT Kernel Logger":"Galaxy Internet Monitor";
      int size=Marshal.SizeOf(typeof(Props)), total=size+2048;
      props=Marshal.AllocHGlobal(total); byte[] zeros=new byte[total]; Marshal.Copy(zeros,0,props,total);
      Props p=new Props(); p.W.Size=(uint)total;p.W.Guid=legacy?KernelGuid:new Guid("3e1535ae-4a60-46dd-928a-9071b83dd0fd");p.W.Context=1;p.W.Flags=0x20000;
      p.BufferSize=64;p.Min=8;p.Max=64;p.Mode=0x100u|(legacy?0u:0x02000000u);p.Flush=1;p.Enable=0x10000;p.NameOffset=(uint)size;
      Marshal.StructureToPtr(p,props,false);
      byte[] bytes=Encoding.Unicode.GetBytes(name+"\0");Marshal.Copy(bytes,0,IntPtr.Add(props,size),bytes.Length);
      uint r=StartTrace(out session,name,props);
      if(r==183&&!legacy) { ControlTrace(0,name,props,1); Marshal.StructureToPtr(p,props,false); Marshal.Copy(bytes,0,IntPtr.Add(props,size),bytes.Length); r=StartTrace(out session,name,props); }
      if(r!=0) {status("ETW could not start (Windows error "+r+"). No usage is being recorded.");return;} owned=true;
      logger=Marshal.StringToHGlobalUni(name); callback=OnRecord;
      LogFile f=new LogFile();f.Logger=logger;f.Mode=0x10000100;f.Callback=Marshal.GetFunctionPointerForDelegate(callback);
      // Fixed arrays are required by the nested native TIME_ZONE_INFORMATION.
      f.Header.TimeZone.StandardDate=new ushort[8];f.Header.TimeZone.DaylightDate=new ushort[8];f.Header.TimeZone.Standard="";f.Header.TimeZone.Daylight="";
      consumer=OpenTrace(ref f);
      if(consumer==ulong.MaxValue) {status("OpenTrace failed ("+Marshal.GetLastWin32Error()+").");return;}
      worker=new Thread(delegate(){status("Monitoring TCP + UDP • IPv4 / IPv6");uint result=ProcessTrace(new ulong[]{consumer},1,IntPtr.Zero,IntPtr.Zero);if(!stopping)status("ETW stopped ("+result+"). Restart Galaxy to resume.");});worker.IsBackground=true;worker.Name="Galaxy ETW";worker.Start();
    }
    void OnRecord(IntPtr pointer) {
      if(stopping)return;
      try {
        // EVENT_HEADER (80 bytes), ETW_BUFFER_CONTEXT, lengths, pointers.
        Guid g=(Guid)Marshal.PtrToStructure(IntPtr.Add(pointer,24),typeof(Guid));
        if(g!=Tcp&&g!=Udp)return;
        byte op=Marshal.ReadByte(pointer,45); bool send=op==10||op==26; bool recv=op==11||op==27;
        if(!send&&!recv)return;
        int length=(ushort)Marshal.ReadInt16(pointer,86); if(length<8)return;
        IntPtr payload=Marshal.ReadIntPtr(pointer,88+IntPtr.Size);if(payload==IntPtr.Zero)return;
        uint pid=unchecked((uint)Marshal.ReadInt32(payload));uint bytes=unchecked((uint)Marshal.ReadInt32(payload,4));if(bytes==0)return;
        bool v6=op>=26;int addr=send?8:(v6?24:12);
        if(!v6&&length>=addr+4&&Marshal.ReadByte(payload,addr)==127)return;
        if(v6&&length>=addr+16){bool loop=true;for(int i=0;i<15;i++)if(Marshal.ReadByte(payload,addr+i)!=0){loop=false;break;}if(loop&&Marshal.ReadByte(payload,addr+15)==1)return;}
        string path=Resolve(pid);data(path,recv?bytes:0,send?bytes:0);
      } catch { }
    }
    string Resolve(uint pid) {
      DateTime now=DateTime.UtcNow;Cache c;
      if(paths.TryGetValue(pid,out c)&&now<c.Until)return c.Path;
      string path=pid==4?"System":pid==0?"Idle":"PID "+pid;
      IntPtr h=OpenProcess(0x1000,false,pid);
      if(h!=IntPtr.Zero){try{StringBuilder b=new StringBuilder(32768);int n=b.Capacity;if(QueryFullProcessImageName(h,0,b,ref n))path=b.ToString();}finally{CloseHandle(h);}}
      paths[pid]=new Cache{Path=path,Until=now.AddSeconds(15)};
      if(now-cleanup>TimeSpan.FromMinutes(5)){cleanup=now;List<uint> old=new List<uint>();foreach(var x in paths)if(x.Value.Until<now)old.Add(x.Key);foreach(uint k in old)paths.Remove(k);}
      return path;
    }
    public void Dispose(){stopping=true;if(owned){ControlTrace(session,name,props,1);owned=false;}if(consumer!=ulong.MaxValue){CloseTrace(consumer);consumer=ulong.MaxValue;}if(worker!=null&&!worker.Join(4000))return;if(logger!=IntPtr.Zero){Marshal.FreeHGlobal(logger);logger=IntPtr.Zero;}if(props!=IntPtr.Zero){Marshal.FreeHGlobal(props);props=IntPtr.Zero;}}
  }
}
