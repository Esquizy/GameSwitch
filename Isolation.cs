using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GameSwitch {
    internal static class PadDiagnostics {
        static readonly object Sync=new object();
        static readonly Queue<string> Lines=new Queue<string>();
        public static void Record(string line){
            if(!VersionInfo.IsDev)return;
            lock(Sync){Lines.Enqueue(DateTime.Now.ToString("HH:mm:ss.fff")+" "+line);while(Lines.Count>1800)Lines.Dequeue();}
        }
        public static void Event(string line){Record(line);if(VersionInfo.ControllerIsolation)Store.Log("Pad isolation: "+line);}
        public static string Snapshot(){lock(Sync)return String.Join(Environment.NewLine,Lines.ToArray());}
    }
    [StructLayout(LayoutKind.Sequential)] internal struct PadReport {
        public ushort Buttons; public byte LT,RT; public short LX,LY,RX,RY;
        public bool Neutral {get{return Buttons==0&&LT<20&&RT<20&&Math.Abs((int)LX)<8000&&Math.Abs((int)LY)<8000&&Math.Abs((int)RX)<8000&&Math.Abs((int)RY)<8000;}}
        public bool Zero {get{return Buttons==0&&LT==0&&RT==0&&LX==0&&LY==0&&RX==0&&RY==0;}}
        // Observed XInput reports may round stick centers; never accept buttons or trigger input.
        public bool ObservedNeutral {get{return Buttons==0&&LT==0&&RT==0&&Math.Abs((int)LX)<=128&&Math.Abs((int)LY)<=128&&Math.Abs((int)RX)<=128&&Math.Abs((int)RY)<=128;}}
        public string Summary(){return String.Format("buttons={0:X4} LT={1} RT={2} LX={3} LY={4} RX={5} RY={6}",Buttons,LT,RT,LX,LY,RX,RY);}
        static short Axis(byte b,bool invert){int v=(b-128)*256;return (short)Math.Max(-32768,Math.Min(32767,invert?-v:v));}
        public static bool Sony(string device,byte[] b,out PadReport r){
            r=new PadReport();if(b==null||b.Length<10)return false;
            bool ds4=device=="HID:054C:05C4"||device=="HID:054C:09CC"||device=="HID:054C:0BA0";
            bool ds5=device=="HID:054C:0CE6"||device=="HID:054C:0DF2";
            if(!ds4&&!ds5)return false;
            int a,k,t;
            if(ds4&&b[0]==1){a=1;k=5;t=8;}
            else if(ds4&&b[0]==0x11){a=3;k=7;t=10;}
            else if(ds5&&b[0]==0x31){a=2;k=9;t=6;}
            else if(ds5&&b[0]==1&&b.Length>=64){a=1;k=8;t=5;}
            else if(ds5&&b[0]==1&&b.Length==10){a=1;k=5;t=8;}
            else return false;
            if(b.Length<=Math.Max(k+2,t+1))return false;
            r.LX=Axis(b[a],false);r.LY=Axis(b[a+1],true);r.RX=Axis(b[a+2],false);r.RY=Axis(b[a+3],true);
            r.LT=b[t];r.RT=b[t+1];
            ushort[] hats={1,9,8,10,2,6,4,5,0};int hat=b[k]&15;if(hat<9)r.Buttons=hats[hat];
            r.Buttons|=(ushort)((b[k]&0x10)!=0?0x4000:0);r.Buttons|=(ushort)((b[k]&0x20)!=0?0x1000:0);
            r.Buttons|=(ushort)((b[k]&0x40)!=0?0x2000:0);r.Buttons|=(ushort)((b[k]&0x80)!=0?0x8000:0);
            r.Buttons|=(ushort)((b[k+1]&3)<<8);r.Buttons|=(ushort)((b[k+1]&0x10)!=0?0x20:0);r.Buttons|=(ushort)((b[k+1]&0x20)!=0?0x10:0);
            r.Buttons|=(ushort)((b[k+1]&0xc0));r.Buttons|=(ushort)((b[k+2]&1)!=0?0x400:0);
            return true;
        }
    }
    internal sealed class IsolationGate {
        bool muted,awaitNeutral=true;
        public string Phase {get{return muted?"menu-muted":awaitNeutral?"waiting-release":"forwarding";}}
        public void SetMuted(bool value){muted=value;awaitNeutral=true;}
        public PadReport Filter(PadReport input){
            if(muted)return new PadReport();
            if(awaitNeutral){if(input.Neutral)awaitNeutral=false;return new PadReport();}
            return input;
        }
    }
    internal sealed class VirtualPad : IDisposable {
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr LoadLibrary(string path);
        [DllImport("kernel32.dll",CharSet=CharSet.Ansi,ExactSpelling=true)] static extern IntPtr GetProcAddress(IntPtr lib,string name);
        [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr lib);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr Alloc();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate uint Connect(IntPtr c);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void Release(IntPtr c);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate uint Target(IntPtr c,IntPtr t);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate uint Update(IntPtr c,IntPtr t,PadReport report);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate uint Index(IntPtr c,IntPtr t,out uint index);
        IntPtr lib,client,target;string folder;bool added,connected;
        Release disconnect,freeClient,freeTarget;Target remove;Update update;Index index;
        T Bind<T>(string name) where T:class {
            IntPtr p=GetProcAddress(lib,"vigem_"+name);if(p==IntPtr.Zero)throw new InvalidOperationException("ViGEm: "+name);
            return (T)(object)Marshal.GetDelegateForFunctionPointer(p,typeof(T));
        }
        static void Check(uint code){if(code!=0x20000000)throw new InvalidOperationException("ViGEmBus: 0x"+code.ToString("X8"));}
        public int Slot {get;private set;}
        public VirtualPad(){
            try{
                folder=Path.Combine(Store.Root,"bridge-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
                string path=Path.Combine(folder,"ViGEmClient.dll");
                using(var stream=typeof(VirtualPad).Assembly.GetManifestResourceStream("GameSwitch.ViGEmClient"))
                using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write)){if(stream==null)throw new InvalidOperationException("ViGEmClient resource missing");stream.CopyTo(file);}
                lib=LoadLibrary(path);if(lib==IntPtr.Zero)throw new InvalidOperationException("Не удалось загрузить ViGEmClient: "+Marshal.GetLastWin32Error());
                disconnect=Bind<Release>("disconnect");freeClient=Bind<Release>("free");freeTarget=Bind<Release>("target_free");remove=Bind<Target>("target_remove");
                update=Bind<Update>("target_x360_update");index=Bind<Index>("target_x360_get_user_index");
                client=Bind<Alloc>("alloc")();if(client==IntPtr.Zero)throw new InvalidOperationException("ViGEm alloc");
                Check(Bind<Connect>("connect")(client));connected=true;
                target=Bind<Alloc>("target_x360_alloc")();if(target==IntPtr.Zero)throw new InvalidOperationException("ViGEm target");
                Check(Bind<Target>("target_add")(client,target));added=true;
                uint n;Check(index(client,target,out n));if(n>3)throw new InvalidOperationException("Виртуальный XInput недоступен");Slot=(int)n;
                Send(new PadReport());
            }catch{Dispose();throw;}
        }
        public void Send(PadReport value){Check(update(client,target,value));}
        // ViGEm's cached initial XUSB report is zero while the visible startup report can contain
        // seeded axis values. A distinct (one-count, no buttons/triggers) report forces an update.
        internal static void PrimeReports(Action<PadReport> send,Action<int> wait){
            try{send(new PadReport{LX=1});wait(20);}
            finally{send(new PadReport());}
            wait(20);
        }
        public void Prime(){PrimeReports(Send,Thread.Sleep);}
        public void Dispose(){
            if(added){try{Send(new PadReport());}catch{}try{remove(client,target);}catch{}added=false;}
            if(target!=IntPtr.Zero){freeTarget(target);target=IntPtr.Zero;}
            if(connected){disconnect(client);connected=false;}
            if(client!=IntPtr.Zero){freeClient(client);client=IntPtr.Zero;}
            if(lib!=IntPtr.Zero){FreeLibrary(lib);lib=IntPtr.Zero;}
            if(folder!=null)try{Directory.Delete(folder,true);}catch{}
        }
    }
    internal sealed class InitialReconnectGate {
        readonly DateTime deadline;
        bool removed;
        public InitialReconnectGate(DateTime now){deadline=now.AddSeconds(45);}
        public bool Expired(DateTime now){return now>=deadline;}
        public bool Ready(bool allNodesAbsent,bool controllerReady){
            if(allNodesAbsent){removed=true;return false;}
            return removed&&controllerReady;
        }
    }
    internal sealed class PadBridge : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct XState {public uint Packet;public PadReport Report;}
        [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint index,out XState state);
        // ViGEm's reported user index is not necessarily the index in this whitelisted process.
        // Query the process-local XInput view without generating artificial inputs.
        [StructLayout(LayoutKind.Explicit,Size=32)] struct XCapabilitiesEx {
            [FieldOffset(0)] public byte Type;
            [FieldOffset(1)] public byte SubType;
            [FieldOffset(2)] public ushort Flags;
            [FieldOffset(20)] public ushort Vendor;
            [FieldOffset(22)] public ushort Product;
            [FieldOffset(24)] public ushort Version;
        }
        [UnmanagedFunctionPointer(CallingConvention.Winapi)] delegate uint GetCapabilitiesEx(uint reserved,uint index,uint flags,out XCapabilitiesEx caps);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll",ExactSpelling=true)] static extern IntPtr GetProcAddress(IntPtr lib,IntPtr ordinal);
        internal static string Fingerprint(int slot){
            IntPtr library=GetModuleHandle("xinput1_4.dll");
            IntPtr function=library==IntPtr.Zero?IntPtr.Zero:GetProcAddress(library,new IntPtr(108));
            if(function==IntPtr.Zero)return null;
            var get=(GetCapabilitiesEx)Marshal.GetDelegateForFunctionPointer(function,typeof(GetCapabilitiesEx));
            XCapabilitiesEx caps;
            if(get(1,(uint)slot,0,out caps)!=0||caps.Vendor==0||caps.Product==0)return null;
            return String.Format("{0:X4}:{1:X4}:{2:X4}:{3:X4}:{4:X2}:{5:X2}",caps.Vendor,caps.Product,caps.Version,caps.Flags,caps.Type,caps.SubType);
        }
        static Dictionary<int,string> LocalSlots(){
            var result=new Dictionary<int,string>();
            for(uint i=0;i<4;i++){XState x;if(XInputGetState(i,out x)==0)result[(int)i]=Fingerprint((int)i);}
            return result;
        }
        internal static bool ResolveSlots(IDictionary<int,string> local,string source,bool sony,out int physicalSlot,out int virtualSlot){
            physicalSlot=-1;virtualSlot=-1;
            if(sony){if(local.Count!=1)return false;virtualSlot=local.Keys.First();return true;}
            if(local.Count!=2||String.IsNullOrEmpty(source))return false;
            var matching=local.Where(k=>String.Equals(k.Value,source,StringComparison.Ordinal)).ToArray();
            if(matching.Length!=1)return false;
            int match=matching[0].Key;physicalSlot=match;virtualSlot=local.Keys.Single(k=>k!=match);
            if(String.IsNullOrEmpty(local[virtualSlot]))return false;
            return true;
        }
        static string SlotSummary(IDictionary<int,string> slots){return String.Join(" | ",slots.Select(k=>k.Key+"="+(k.Value??"unknown")));}
        public static bool ExactlyOneNeutral(out string detail){
            var states=new List<string>();bool neutral=false;
            for(uint slot=0;slot<4;slot++){
                XState state;uint status=XInputGetState(slot,out state);
                if(status!=0)continue;
                states.Add("slot "+slot+" "+(Fingerprint((int)slot)??"unknown")+" "+state.Report.Summary());
                neutral=state.Report.ObservedNeutral;
            }
            detail=states.Count==0?"no XInput":String.Join(" | ",states);
            return states.Count==1&&neutral;
        }
        readonly object sync=new object();readonly IsolationGate gate=new IsolationGate();
        VirtualPad pad;Thread worker;bool stop;string failure;bool disconnected;
        readonly int physical,localVirtual;readonly string sourceIdentity,virtualIdentity;readonly IntPtr sony;PadReport latest;long last;
        string priorPhase,priorIn,priorOut;ushort priorButtons;long priorSample,priorSlotCheck;bool reportedFailure;
        public static int SingleXInput(){int slot=-1;for(uint i=0;i<4;i++){XState x;if(XInputGetState(i,out x)==0){if(slot>=0)throw new InvalidOperationException("Оставьте подключённым только один физический XInput-геймпад.");slot=(int)i;}}return slot;}
        public int VirtualSlot {get{return localVirtual;}}
        public string Failure {get{lock(sync)return failure;}}
        public bool Disconnected {get{lock(sync)return disconnected;}}
        public string SourceIdentity {get{return sourceIdentity;}}
        internal static bool OnlyVirtualRemains(IDictionary<int,string> slots,string virtualId){
            return slots.Count==1&&!String.IsNullOrEmpty(virtualId)&&String.Equals(slots.Values.First(),virtualId,StringComparison.Ordinal);
        }
        internal static bool SameReconnectCandidate(HideCandidate previous,HideCandidate current){
            return previous!=null&&current!=null&&previous.Ids!=null&&current.Ids!=null&&previous.Ids.Length>0&&
                new HashSet<string>(previous.Ids,StringComparer.OrdinalIgnoreCase).SetEquals(current.Ids);
        }
        public PadBridge(int slot,IntPtr sonyHandle,PadReport report,string expectedSource=null){
            if(slot<0&&sonyHandle==IntPtr.Zero)throw new InvalidOperationException("Нажмите кнопку на подключённом геймпаде и повторите.");
            sony=sonyHandle;latest=report;last=Stopwatch.GetTimestamp();
            var before=LocalSlots();
            sourceIdentity=slot>=0&&before.ContainsKey(slot)?before[slot]:null;
            PadDiagnostics.Event("bridge local slots before: "+SlotSummary(before));
            if(slot>=0&&(before.Count!=1||String.IsNullOrEmpty(sourceIdentity)||(expectedSource!=null&&!String.Equals(sourceIdentity,expectedSource,StringComparison.Ordinal))))throw new InvalidOperationException("Не удалось однозначно определить физический XInput.");
            int p=-1,v=-1;Dictionary<int,string> after=null;
            pad=new VirtualPad();
            try{
                bool mapped=false;
                for(int attempt=0;attempt<80;attempt++){
                    after=LocalSlots();
                    if(ResolveSlots(after,sourceIdentity,slot<0,out p,out v)){mapped=true;break;}
                    Thread.Sleep(25);
                }
                PadDiagnostics.Event("bridge local slots after: "+SlotSummary(after)+" ViGEm index="+pad.Slot+" physical="+p+" virtual="+v);
                if(!mapped)throw new InvalidOperationException("Не удалось безопасно разделить физический и виртуальный XInput в GameSwitch.");
                physical=p;localVirtual=v;virtualIdentity=after[v];
                XState observed;uint query=XInputGetState((uint)v,out observed);
                PadDiagnostics.Event("bridge virtual before prime: status="+query+" "+observed.Report.Summary());
                pad.Prime();
                query=XInputGetState((uint)v,out observed);
                PadDiagnostics.Event("bridge virtual after prime: status="+query+" "+observed.Report.Summary());
                // Verify from a process outside the physical controller whitelist, not the cached view of this process.
                IsolationSystem.VerifyVirtualNeutral();
                PadDiagnostics.Event("bridge created: source="+(physical>=0?"XInput slot "+physical:"Sony HID")+" local virtual slot="+localVirtual+" ViGEm index="+pad.Slot);
                worker=new Thread(Run){IsBackground=true,Name="GameSwitch virtual pad"};worker.Start();
            }catch{pad.Dispose();throw;}
        }
        public void Raw(IntPtr handle,PadReport report){if(handle!=sony||physical>=0)return;lock(sync){latest=report;last=Stopwatch.GetTimestamp();}}
        public void Removed(IntPtr handle){if(physical<0&&handle==sony)lock(sync){last=0;disconnected=true;failure="PlayStation отключён.";}}
        public bool Mute(bool yes){
            lock(sync){
                gate.SetMuted(yes);
                try{
                    if(failure!=null)return false;
                    if(yes){
                        for(uint i=0;i<4;i++){XState x;if((int)i!=physical&&(int)i!=localVirtual&&XInputGetState(i,out x)==0)throw new InvalidOperationException("Обнаружен ещё один XInput-контроллер.");}
                    }
                    pad.Send(new PadReport());
                    if(yes){
                        var current=LocalSlots();int p,v;
                        if(!ResolveSlots(current,sourceIdentity,physical<0,out p,out v)||p!=physical||v!=localVirtual||!String.Equals(current[v],virtualIdentity,StringComparison.Ordinal))throw new InvalidOperationException("XInput-слоты изменились. Перезапустите изоляцию.");
                        // The public XInput view is what Steam and games consume. A cached or differently
                        // indexed local state is diagnostic only, never the authority for isolation.
                        XState local;uint status=XInputGetState((uint)localVirtual,out local);
                        PadDiagnostics.Event("menu local virtual sample: status="+status+" "+local.Report.Summary());
                        IsolationSystem.VerifyVirtualNeutral();
                    }
                    PadDiagnostics.Event("mute="+yes+" virtual neutral update OK; phase="+gate.Phase);return true;
                }catch(Exception ex){failure=ex.Message;PadDiagnostics.Event("mute verification failed: "+ex.Message);return false;}
            }
        }
        void Run(){
            while(true){
                lock(sync){
                    if(stop)return;
                    try{
                        PadReport value=new PadReport();
                        if(failure==null){
                            long now=Stopwatch.GetTimestamp();
                            if((now-priorSlotCheck)*1000.0/Stopwatch.Frequency>=250){
                                priorSlotCheck=now;var slots=LocalSlots();int p,v;
                                if(!ResolveSlots(slots,sourceIdentity,physical<0,out p,out v)||p!=physical||v!=localVirtual||!String.Equals(slots[v],virtualIdentity,StringComparison.Ordinal)){
                                    disconnected=physical>=0&&OnlyVirtualRemains(slots,virtualIdentity);
                                    failure=disconnected?"XInput отключён.":"XInput-слоты изменились. Перезапустите изоляцию.";
                                }
                            }
                            if(failure==null&&physical>=0){XState x;if(XInputGetState((uint)physical,out x)!=0){disconnected=OnlyVirtualRemains(LocalSlots(),virtualIdentity);failure="XInput отключён.";}else value=x.Report;}
                            else if(last!=0&&(Stopwatch.GetTimestamp()-last)*1000.0/Stopwatch.Frequency<300)value=latest;
                        }
                        var output=failure==null?gate.Filter(value):new PadReport();
                        pad.Send(output);
                        string phase=failure==null?gate.Phase:"failed";
                        if(phase!=priorPhase){priorPhase=phase;PadDiagnostics.Event("bridge phase="+phase);}
                        if(failure!=null&&!reportedFailure){reportedFailure=true;PadDiagnostics.Event("bridge fault: "+failure);}
                        if(VersionInfo.IsDev){
                            long time=Stopwatch.GetTimestamp();
                            if(value.Buttons!=priorButtons||(time-priorSample)*1000.0/Stopwatch.Frequency>=100){
                                string inputText=value.Summary(),outputText=output.Summary();
                                if(inputText!=priorIn||outputText!=priorOut){PadDiagnostics.Record("bridge "+phase+" IN "+inputText+" OUT "+outputText);priorIn=inputText;priorOut=outputText;}
                                priorButtons=value.Buttons;priorSample=time;
                            }
                        }
                    }catch(Exception ex){disconnected=false;failure=ex.Message;PadDiagnostics.Event("bridge send failed: "+ex.Message);try{pad.Send(new PadReport());}catch{}return;}
                }
                Thread.Sleep(4);
            }
        }
        public void Dispose(){lock(sync){stop=true;}worker.Join();lock(sync){pad.Dispose();}}
    }
    internal sealed partial class MainForm {
        PadBridge bridge;IntPtr lastSony;PadReport lastSonyReport;DateTime lastSonyTime;
        bool isolationPreparing,autoAttempted,isolationRebootRequired,isolationSettingsOpen;
        DateTime detectedSince=DateTime.MinValue;
        HideCandidate activeCandidate,reconnectCandidate;
        string reconnectSource;
        DateTime reconnectSince=DateTime.MinValue;
        InitialReconnectGate initialReconnect;
        DateTime initialProbeAt=DateTime.MinValue;
        string lastIsolationStatus="Ожидание геймпада";
        void ObserveSony(IntPtr handle,string device,byte[] bytes){
            PadReport value;if(!PadReport.Sony(device,bytes,out value))return;
            if(lastSony!=handle)PadDiagnostics.Event("Sony report: "+device+" transport="+(bytes[0]==0x11||bytes[0]==0x31?"Bluetooth":"USB/basic")+" report="+bytes[0].ToString("X2"));
            lastSony=handle;lastSonyReport=value;lastSonyTime=DateTime.UtcNow;
            if(bridge!=null)bridge.Raw(handle,value);
        }
        bool SonyRecent {get{return lastSony!=IntPtr.Zero&&(DateTime.UtcNow-lastSonyTime).TotalSeconds<10;}}
        void StopIsolation(){
            activeCandidate=reconnectCandidate=null;reconnectSource=null;reconnectSince=DateTime.MinValue;initialReconnect=null;initialProbeAt=DateTime.MinValue;
            if(bridge!=null){var previous=bridge;bridge=null;try{previous.Dispose();}catch(Exception ex){PadDiagnostics.Event("bridge dispose: "+ex.Message);}}
            if(controllers!=null)controllers.ExcludedXInputIndex=-1;
            if(IsolationSystem.Pending)try{IsolationSystem.Restore();PadDiagnostics.Event("physical input restored");}catch(Exception ex){PadDiagnostics.Event("restore failed: "+ex.Message);if(!IsDisposed)Report("Не удалось восстановить геймпад. Повторите в настройках компонентов.",true);}
        }
        bool MuteIsolation(bool value){return bridge!=null&&bridge.Mute(value);}
        void HandleBridgeFailure(){
            var previous=bridge;if(previous==null)return;
            string error=previous.Failure;if(error==null)return;
            bool recover=previous.Disconnected&&activeCandidate!=null&&IsolationSystem.Pending&&cfg.PadEnabled;
            if(recover){
                // Keep the already verified HidHide configuration and its watchdog. Restoring it
                // here would let Steam open the physical device before the next hide operation.
                reconnectCandidate=activeCandidate;reconnectSource=previous.SourceIdentity;activeCandidate=null;
                reconnectSince=DateTime.MinValue;bridge=null;
                try{previous.Dispose();}catch(Exception ex){PadDiagnostics.Event("reconnect dispose failed: "+ex.Message);recover=false;}
                controllers.ExcludedXInputIndex=-1;controllers.Reset();
            }
            if(quickMenu!=null&&!quickMenu.IsDisposed)quickMenu.Close();
            autoAttempted=true;
            if(recover){
                lastIsolationStatus="Геймпад отключён. Ожидаем автоматическое подключение.";
                PadDiagnostics.Event("reconnect waiting: "+error);Report(lastIsolationStatus);
            }else{
                StopIsolation();lastIsolationStatus="Перехват отключён: "+error;
                PadDiagnostics.Event("bridge disconnected: "+error);Report(lastIsolationStatus,true);
            }
        }
        async void ResumeIsolation(){
            var expected=reconnectCandidate;var source=reconnectSource;
            if(expected==null||isolationPreparing)return;
            isolationPreparing=true;
            PadBridge next=null;
            try{
                PadDiagnostics.Event("reconnect verification: "+expected.Name);
                var actual=await Task.Run(()=>IsolationSystem.VerifyRetained(expected));
                if(IsDisposed||!cfg.PadEnabled||!Object.ReferenceEquals(expected,reconnectCandidate)){StopIsolation();return;}
                int physical=PadBridge.SingleXInput();IntPtr sony=IntPtr.Zero;
                if(source==null){if(physical>=0||!SonyRecent)throw new InvalidOperationException("Исходный PlayStation не обнаружен.");sony=lastSony;}
                else if(physical<0)throw new InvalidOperationException("Исходный XInput не обнаружен.");
                if(source==null)await Task.Run(()=>IsolationSystem.VerifySonyAccess(actual,true));
                else await Task.Run(()=>IsolationSystem.VerifyXInputHidden());
                if(IsDisposed||!cfg.PadEnabled||!Object.ReferenceEquals(expected,reconnectCandidate)){StopIsolation();return;}
                // Recheck the physical slot after the independent probe. The constructor also
                // matches the previous XInput fingerprint and verifies one public neutral pad.
                physical=PadBridge.SingleXInput();
                if(source==null){if(physical>=0||!SonyRecent||lastSony!=sony)throw new InvalidOperationException("PlayStation изменился при восстановлении.");}
                else if(physical<0)throw new InvalidOperationException("XInput отключился при восстановлении.");
                var report=lastSonyReport;
                next=await Task.Run(()=>new PadBridge(physical,sony,report,source));
                if(IsDisposed||!cfg.PadEnabled||!Object.ReferenceEquals(expected,reconnectCandidate)){next.Dispose();next=null;StopIsolation();return;}
                bridge=next;next=null;controllers.ExcludedXInputIndex=bridge.VirtualSlot;controllers.Reset();
                if(!bridge.Mute(false))throw new InvalidOperationException("Виртуальный контроллер не готов.");
                activeCandidate=actual;reconnectCandidate=null;reconnectSource=null;reconnectSince=DateTime.MinValue;initialReconnect=null;initialProbeAt=DateTime.MinValue;
                lastIsolationStatus="Геймпад подключён: перехват автоматически восстановлен";
                PadDiagnostics.Event("reconnect succeeded");Report(lastIsolationStatus);
            }catch(Exception ex){
                if(next!=null)try{next.Dispose();}catch{}
                StopIsolation();autoAttempted=true;lastIsolationStatus="Автовосстановление не удалось: "+ex.Message;
                PadDiagnostics.Event("reconnect failed: "+ex.Message);if(!IsDisposed)Report(lastIsolationStatus,true);
            }finally{isolationPreparing=false;}
        }
        void PollAutomaticIsolation(){
            if(!VersionInfo.ControllerIsolation||isolationPreparing)return;
            if(initialReconnect!=null&&(!cfg.PadEnabled||initialReconnect.Expired(DateTime.UtcNow))){
                StopIsolation();autoAttempted=true;lastIsolationStatus="Подготовка отменена: обычный ввод восстановлен.";Report(lastIsolationStatus,true);return;
            }
            if(isolationSettingsOpen||busy||menuTransition||testingController||padLearn>=0||(quickMenu!=null&&!quickMenu.IsDisposed))return;
            if(!cfg.PadEnabled){if(bridge!=null||reconnectCandidate!=null)StopIsolation();return;}
            if(bridge!=null)return;
            if(reconnectCandidate!=null){
                // The old virtual pad has been removed. Wait for a stable physical connection,
                // even while Steam is running; never start the initial modal setup path.
                if(!IsolationSystem.Pending||!IsolationSystem.Consent||!IsolationSystem.DriversReady){StopIsolation();return;}
                bool ready=controllers.HasGamepad&&(reconnectSource!=null||SonyRecent);
                if(initialReconnect!=null){
                    // Old handles are invalidated only when the exact game interfaces disappear.
                    // A sleeping XInput pad alone does not prove that Steam released them.
                    var now=DateTime.UtcNow;if(now<initialProbeAt)return;initialProbeAt=now.AddMilliseconds(200);
                    try{ready=initialReconnect.Ready(IsolationSystem.AllNodesAbsent(reconnectCandidate),ready);}
                    catch(Exception ex){StopIsolation();autoAttempted=true;lastIsolationStatus="Проверка переподключения: "+ex.Message;Report(lastIsolationStatus,true);return;}
                }
                if(!ready){reconnectSince=DateTime.MinValue;return;}
                if(reconnectSince==DateTime.MinValue)reconnectSince=DateTime.UtcNow;
                if((DateTime.UtcNow-reconnectSince).TotalSeconds>=2)ResumeIsolation();
                return;
            }
            if(!controllers.HasGamepad){autoAttempted=false;detectedSince=DateTime.MinValue;return;}
            if(detectedSince==DateTime.MinValue)detectedSince=DateTime.UtcNow;
            if(autoAttempted||(DateTime.UtcNow-detectedSince).TotalSeconds<2||!IsolationSystem.Consent||isolationRebootRequired||!IsolationSystem.DriversReady||IsolationSystem.Pending)return;
            autoAttempted=true;PrepareAutomaticIsolation();
        }
        async void PrepareAutomaticIsolation(){await EnsureIsolation(false);}
        Form isolationQuestion;
        void CancelIsolationQuestion(){var dialog=isolationQuestion;if(dialog!=null&&!dialog.IsDisposed)dialog.Close();}
        // Modeless, cancellable prompt: global hotkeys remain usable even when the gamepad
        // is physically disconnected or Steam is running on the TV.
        Task<bool> AskIsolation(string title,string message,string accept,string cancel){
            var result=new TaskCompletionSource<bool>();
            if(menuCancelRequested||IsDisposed){result.SetResult(false);return result.Task;}
            var dialog=new Form{Text=title,ClientSize=new Size(500,225),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,TopMost=true,BackColor=Theme.Bg,ForeColor=Theme.Ink,StartPosition=FormStartPosition.Manual};
            var area=Screen.FromHandle(GetForegroundWindow()).WorkingArea;
            dialog.Location=new Point(area.Left+(area.Width-dialog.Width)/2,area.Top+(area.Height-dialog.Height)/2);
            var label=Theme.Label(message,11);label.AutoSize=false;label.SetBounds(18,18,464,150);dialog.Controls.Add(label);
            var ok=Theme.Button(accept,true);ok.SetBounds(18,176,220,36);dialog.Controls.Add(ok);
            bool accepted=false;ok.Click+=(o,e)=>{accepted=true;dialog.Close();};dialog.AcceptButton=ok;
            if(cancel!=null){var no=Theme.Button(cancel);no.SetBounds(260,176,222,36);no.Click+=(o,e)=>dialog.Close();dialog.Controls.Add(no);dialog.CancelButton=no;}
            isolationQuestion=dialog;
            dialog.FormClosed+=(o,e)=>{isolationQuestion=null;bool answer=accepted&&!menuCancelRequested;if(!IsDisposed)BeginInvoke(new Action(()=>result.TrySetResult(answer)));else result.TrySetResult(false);};
            try{dialog.Show();}catch{isolationQuestion=null;dialog.Dispose();throw;}
            return result.Task;
        }
        async Task<bool> EnsureIsolation(bool interactive){
            if(!VersionInfo.ControllerIsolation)return true;
            if(bridge!=null&&bridge.Failure==null)return true;
            if(isolationPreparing||reconnectCandidate!=null)return false;
            isolationPreparing=true;autoAttempted=true;
            string stage="start";
            try{
                if(bridge!=null)StopIsolation();
                if(IsolationSystem.Pending)throw new InvalidOperationException("Сначала восстановите обычное управление в настройках компонентов.");
                if(isolationRebootRequired)throw new InvalidOperationException("Перезагрузите компьютер после установки компонентов.");
                bool drivers=IsolationSystem.DriversReady;
                PadDiagnostics.Event("automatic preparation: interactive="+interactive+" drivers="+drivers+" consent="+IsolationSystem.Consent);
                if(!IsolationSystem.Consent||!drivers){
                    if(!interactive)return false;
                    string msg="GameSwitch будет автоматически отделять физический геймпад от игр и Steam, создавая виртуальный Xbox. Это необходимо для управления быстрым меню без двойных нажатий. Вибрация и дополнительные функции PlayStation пока не передаются. ";
                    if(!drivers)msg+="GameSwitch установит HidHide и ViGEmBus (устаревший системный компонент), потребуется подтверждение Windows и перезагрузка. ";
                    msg+="Продолжить?";
                    if(!await AskIsolation("Подготовка управления геймпадом",msg,"Продолжить","Отмена")){PadDiagnostics.Event("user declined component setup");return false;}
                    IsolationSystem.GrantConsent();
                    if(!drivers){
                        stage="install";Report("Устанавливаем компоненты геймпада…");
                        await Task.Run(()=>IsolationSystem.Install());isolationRebootRequired=true;
                        lastIsolationStatus="Требуется перезагрузка";PadDiagnostics.Event("driver setup completed; reboot required");
                        await AskIsolation("GameSwitch","Компоненты установлены. Перезагрузите компьютер. После этого GameSwitch подготовит управление автоматически.","OK",null);
                        return false;
                    }
                }
                // An existing Steam session can hold a physical device handle opened before cloaking.
                bool steamRunning=false;foreach(var process in Process.GetProcessesByName("steam")){steamRunning=true;process.Dispose();}
                stage="detect";
                var candidate=await Task.Run(()=>IsolationSystem.Detect());
                int before=PadBridge.SingleXInput();
                bool useSony=before<0;
                string source=useSony?null:PadBridge.Fingerprint(before);
                if(!useSony&&String.IsNullOrEmpty(source))throw new InvalidOperationException("Не удалось однозначно определить физический XInput.");
                if(useSony&&!SonyRecent)throw new InvalidOperationException("Нажмите кнопку на PlayStation-геймпаде и повторите.");
                PadDiagnostics.Event("candidate="+candidate.Name+" interfaces="+candidate.Ids.Length+" transport="+candidate.Transport+" source="+(useSony?"Sony HID":"XInput slot "+before));
                if(useSony){stage="preflight HID";await Task.Run(()=>IsolationSystem.VerifySonyAccess(candidate,false));}
                if(interactive&&menuCancelRequested)return false;
                stage="hide";await Task.Run(()=>IsolationSystem.Begin(candidate));
                if(interactive&&menuCancelRequested){StopIsolation();return false;}
                stage="verify";
                Exception first=null;
                try{
                    if(!steamRunning)foreach(var process in Process.GetProcessesByName("steam")){steamRunning=true;process.Dispose();}
                    if(steamRunning)throw new InvalidOperationException("Steam уже открыт: необходимо переподключение игровых интерфейсов.");
                    if(useSony)await Task.Run(()=>IsolationSystem.VerifySonyAccess(candidate,true));
                    else await Task.Run(()=>IsolationSystem.VerifyXInputHidden());
                }catch(Exception ex){first=ex;}
                if(first!=null){
                    PadDiagnostics.Event("initial hide verification failed: "+first.Message);
                    if(!cfg.PadEnabled||IsDisposed||(interactive&&menuCancelRequested)){StopIsolation();return false;}
                    // Keep the watchdog-protected filter active for a bounded, non-modal wait.
                    // Do not restart Steam, disable hardware, or accept an unverified physical pad.
                    reconnectCandidate=candidate;reconnectSource=source;reconnectSince=DateTime.MinValue;
                    initialReconnect=new InitialReconnectGate(DateTime.UtcNow);initialProbeAt=DateTime.MinValue;
                    lastSony=IntPtr.Zero;
                    lastIsolationStatus="Переподключите радиоприёмник, кабель или Bluetooth. Подтверждение не нужно; ожидание 45 секунд.";
                    PadDiagnostics.Event("initial reconnect waiting in background");Report(lastIsolationStatus,true);
                    return false;
                }
                if(interactive&&menuCancelRequested){StopIsolation();return false;}
                int physical=PadBridge.SingleXInput();IntPtr sony=IntPtr.Zero;
                if(useSony){if(physical>=0||!SonyRecent)throw new InvalidOperationException("Физический PlayStation не обнаружен после подготовки.");sony=lastSony;}
                else if(physical<0)throw new InvalidOperationException("Физический XInput недоступен GameSwitch.");
                stage="bridge";
                bridge=new PadBridge(physical,sony,lastSonyReport,source);controllers.ExcludedXInputIndex=bridge.VirtualSlot;controllers.Reset();
                if(!bridge.Mute(false))throw new InvalidOperationException("Не удалось подготовить виртуальный контроллер.");
                activeCandidate=candidate;lastIsolationStatus="Готово: быстрое меню перехватывает геймпад";PadDiagnostics.Event(lastIsolationStatus);Report(lastIsolationStatus);return true;
            }catch(Exception ex){
                StopIsolation();lastIsolationStatus="Не готово: "+ex.Message;PadDiagnostics.Event("preparation failed at "+stage+": "+ex.Message);
                if(!IsDisposed){Report(lastIsolationStatus,true);if(interactive&&!menuCancelRequested)Report(lastIsolationStatus+" Меню не откроется без изоляции. Экспортируйте диагностику из настроек.",true);}
                return false;
            }finally{isolationPreparing=false;}
        }
        void ShowIsolationSettings(){
            if(!VersionInfo.ControllerIsolation||busy||isolationPreparing)return;
            using(var f=new Form{Text="GameSwitch · Компоненты геймпада",StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(650,320),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Theme.Bg,ForeColor=Theme.Ink}){
                var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(20),AutoScroll=true};f.Controls.Add(flow);
                flow.Controls.Add(Theme.Label("Компоненты геймпада",18,true));
                var desc=Theme.Label("Перехват теперь автоматический. При первом вызове быстрого меню программа предложит установить необходимые системные компоненты. Отдельно включать изоляцию не нужно.",10);desc.MaximumSize=new Size(590,0);flow.Controls.Add(desc);
                var status=Theme.Label(lastIsolationStatus,10,true);status.MaximumSize=new Size(590,0);flow.Controls.Add(status);
                var restore=Theme.Button("Аварийно восстановить управление");restore.Width=330;restore.Click+=(s,e)=>{if(quickMenu!=null&&!quickMenu.IsDisposed)quickMenu.Close();StopIsolation();autoAttempted=true;lastIsolationStatus="Обычное управление восстановлено";status.Text=lastIsolationStatus;};flow.Controls.Add(restore);
                var remove=Theme.Button("Удалить установленные компоненты");remove.Width=330;remove.Enabled=IsolationSystem.OwnDrivers&&bridge==null&&!IsolationSystem.Pending;flow.Controls.Add(remove);
                var close=Theme.Button("Закрыть");close.Width=150;close.Click+=(s,e)=>f.Close();flow.Controls.Add(close);
                bool working=false;f.FormClosing+=(s,e)=>{if(working)e.Cancel=true;};
                remove.Click+=async(s,e)=>{
                    if(MessageBox.Show(f,"Удалить только компоненты, установленные GameSwitch? Другие приложения могут их использовать.","Удаление",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
                    working=true;isolationPreparing=true;remove.Enabled=false;restore.Enabled=false;close.Enabled=false;
                    try{await Task.Run(()=>IsolationSystem.RemoveInstalled());IsolationSystem.RevokeConsent();isolationRebootRequired=true;status.Text="Компоненты удалены. Перезагрузите компьютер.";}catch(Exception ex){status.Text=ex.Message;PadDiagnostics.Event("remove failed: "+ex.Message);}
                    finally{working=false;isolationPreparing=false;restore.Enabled=true;close.Enabled=true;}
                };
                isolationSettingsOpen=true;try{f.ShowDialog(this);}finally{isolationSettingsOpen=false;}
            }
        }
    }
}


