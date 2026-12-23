using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace GameSwitch {
    internal sealed class MenuInputGate {
        ulong openingMask;bool ready;int previous,pending;
        public void Reset(ulong mask,int nav){openingMask=mask;previous=nav;pending=0;ready=mask==0&&nav==0;}
        public int Update(ulong mask,int nav){
            int edge=previous!=nav?nav:0;previous=nav;
            // Only the opening chord must be released, not every unrelated button.
            if(!ready){if((mask&openingMask)==0&&nav==0)ready=true;return 0;}
            if(pending!=0){if(nav==pending)return 0;int result=pending;pending=0;return result;}
            if(edge==3||edge==4){pending=edge;return 0;}
            return edge;
        }
    }
    public sealed class PadBinding {
        public string Device {get;set;}
        public string Mask {get;set;}
        public string Label {get;set;}
        [System.Web.Script.Serialization.ScriptIgnore] public ulong Buttons {get { ulong v; return UInt64.TryParse(Mask,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out v)?v:0; }}
        public override string ToString(){return Label??"Не назначено";}
    }
    public sealed class PadRemap {
        public PadBinding Binding {get;set;}
        public int Key {get;set;}
        public int Action {get;set;}
        public static bool Single(ulong mask){return mask!=0&&(mask&(mask-1))==0;}
        public static bool Valid(PadRemap m){return m!=null&&m.Binding!=null&&!String.IsNullOrEmpty(m.Binding.Device)&&Single(m.Binding.Buttons)&&(m.Action>=0&&m.Action<8||m.Action==-1&&m.Key>=8&&m.Key<=254);}
        public override string ToString(){return ControllerInput.Caption(Binding)+"  →  "+(Action<0?((System.Windows.Forms.Keys)Key).ToString():Names[Action]);}
        internal static readonly string[] Names={"Режим ПК","ТВ + наушники","ТВ + динамики","Переключить звук","Быстрое переключение","Аварийный возврат","Быстрое меню","ПК + ТВ"};
        [StructLayout(LayoutKind.Explicit,Size=40)] struct Input {
            [FieldOffset(0)] public uint Type;
            [FieldOffset(8)] public ushort Vk;
            [FieldOffset(12)] public uint Flags;
        }
        [DllImport("user32.dll",SetLastError=true)] static extern uint SendInput(uint count,Input[] inputs,int size);
        internal static void SendKey(int key){
            var down=new Input{Type=1,Vk=(ushort)key};var up=new Input{Type=1,Vk=(ushort)key,Flags=2};
            uint result=SendInput(2,new[]{down,up},Marshal.SizeOf(typeof(Input)));
            if(result!=2){if(result==1)SendInput(1,new[]{up},Marshal.SizeOf(typeof(Input)));throw new InvalidOperationException("Windows не приняла переназначенную клавишу (возможна защита приложения).");}
        }
    }
    internal sealed class ControllerInput : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct RawDevice {public ushort Page,Usage;public uint Flags;public IntPtr Target;}
        [StructLayout(LayoutKind.Sequential)] struct XState { public uint Packet;public ushort Buttons;public byte LT,RT;public short LX,LY,RX,RY; }
        [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint index,out XState state);
        [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterRawInputDevices(RawDevice[] devices,uint count,uint size);
        [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr raw,uint command,IntPtr data,ref uint size,uint header);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern uint GetRawInputDeviceInfo(IntPtr device,uint command,IntPtr data,ref uint size);
        [DllImport("hid.dll")] static extern int HidP_GetUsages(int type,ushort page,ushort collection,[Out] ushort[] usages,ref uint length,IntPtr preparsed,byte[] report,uint reportLength);
        [DllImport("hid.dll")] static extern int HidP_GetUsageValue(int type,ushort page,ushort collection,ushort usage,out uint value,IntPtr preparsed,byte[] report,uint reportLength);
        sealed class State {
            public string Device, Name;public ulong Mask;public DateTime Since,Last,PressedAt;
            public bool Armed,Fired;public int Nav;public readonly MenuInputGate MenuGate=new MenuInputGate();
        }
        sealed class HidDevice {
            public IntPtr Preparsed;public string Device,Name;
        }
        readonly Dictionary<string,State> states=new Dictionary<string,State>();
        readonly Queue<int> menuEvents=new Queue<int>();bool menuActive;
        readonly Dictionary<IntPtr,HidDevice> hids=new Dictionary<IntPtr,HidDevice>();
        bool xinput=true;
        public bool Testing {get;set;}
        public int ExcludedXInputIndex=-1;
        public Action<IntPtr,string,byte[]> SonyReport;
        public Action<IntPtr> DeviceRemoved;
        readonly Dictionary<string,string> testLast=new Dictionary<string,string>();
        readonly Dictionary<string,DateTime> rawTimes=new Dictionary<string,DateTime>();
        readonly List<string> testLines=new List<string>();
        public string TestTrace {get{return String.Join(Environment.NewLine,testLines.ToArray());}}
        public PadBinding LastTestButton {get;private set;}
        public void StartTest(){LastTestButton=null;testLast.Clear();rawTimes.Clear();testLines.Clear();Testing=true;}
        void Trace(string key,string value){
            if(!Testing||!VersionInfo.IsDev)return;if(key.StartsWith("Raw HID")){DateTime last;if(rawTimes.TryGetValue(key,out last)&&(DateTime.UtcNow-last).TotalMilliseconds<100)return;rawTimes[key]=DateTime.UtcNow;}string previous;if(testLast.TryGetValue(key,out previous)&&previous==value)return;testLast[key]=value;
            string line=DateTime.Now.ToString("HH:mm:ss.fff")+" "+key+" "+value;testLines.Add(line);if(testLines.Count>200)testLines.RemoveAt(0);Store.Log("Pad test "+line);
        }
        public bool HasGamepad {get{return states.Values.Any(x=>MenuDevice(x.Device));}}
        public bool RawAvailable {get;private set;}
        public string Status {get;private set;}
        public ControllerInput(IntPtr hwnd){
            RawAvailable=RegisterRawInputDevices(new[]{new RawDevice{Page=1,Usage=4,Flags=0x2100,Target=hwnd},new RawDevice{Page=1,Usage=5,Flags=0x2100,Target=hwnd}},2,(uint)Marshal.SizeOf(typeof(RawDevice)));
        }
        void Set(string key,string device,string name,ulong mask,int nav=0){
            Trace(key+" "+device,"mask=0x"+mask.ToString("X")+" "+DescribeBinding(device,mask,name));
            State s;
            if(!states.TryGetValue(key,out s)){s=new State{Device=device,Name=name,Since=DateTime.UtcNow,Armed=mask==0};states.Add(key,s);s.MenuGate.Reset(mask,nav);}
            if(s.Mask!=mask){
                if(VersionInfo.IsDev&&MenuDevice(device))PadDiagnostics.Record("physical "+device+" mask=0x"+mask.ToString("X")+" nav="+nav+" menu="+menuActive);
                if(Testing&&s.Mask==0&&PadRemap.Single(mask))LastTestButton=new PadBinding{Device=device,Mask=mask.ToString("X",CultureInfo.InvariantCulture),Label=DescribeBinding(device,mask,name)};
                s.Mask=mask;s.Since=DateTime.UtcNow;
            }
            if(mask==0){s.Armed=true;s.Fired=false;}
            s.Last=DateTime.UtcNow;s.Nav=nav;
            if(menuActive&&MenuDevice(device)){int action=s.MenuGate.Update(mask,nav);if(action!=0&&menuEvents.Count<32)menuEvents.Enqueue(action);}
        }
        public void Remove(IntPtr h){
            if(DeviceRemoved!=null)DeviceRemoved(h);
            HidDevice d;if(hids.TryGetValue(h,out d)){if(d.Preparsed!=IntPtr.Zero)Marshal.FreeHGlobal(d.Preparsed);hids.Remove(h);}
            states.Remove("hid"+h.ToInt64());
        }
        HidDevice Open(IntPtr h){
            HidDevice d;if(hids.TryGetValue(h,out d))return d;
            uint n=0;if(GetRawInputDeviceInfo(h,0x20000007,IntPtr.Zero,ref n)==0xffffffff||n==0||n>2048)return null;
            var p=Marshal.AllocHGlobal((int)n*2+2);string path;
            try{if(GetRawInputDeviceInfo(h,0x20000007,p,ref n)==0xffffffff)return null;path=Marshal.PtrToStringUni(p,(int)n).TrimEnd('\0');}finally{Marshal.FreeHGlobal(p);}
            if(path.IndexOf("IG_",StringComparison.OrdinalIgnoreCase)>=0)return null; // XInput devices are already polled.
            string upper=path.ToUpperInvariant();
            uint infoSize=32;var info=Marshal.AllocHGlobal(32);uint vendor=0,product=0;
            try{
                Marshal.WriteInt32(info,32);
                if(GetRawInputDeviceInfo(h,0x2000000b,info,ref infoSize)!=0xffffffff&&Marshal.ReadInt32(info,4)==2){
                    vendor=(uint)Marshal.ReadInt32(info,8);product=(uint)Marshal.ReadInt32(info,12);
                }
            }finally{Marshal.FreeHGlobal(info);}
            string id=vendor!=0?String.Format("HID:{0:X4}:{1:X4}",vendor,product):"HID:"+upper;
            bool sony=vendor==0x054c||upper.Contains("VID_054C")||upper.Contains("VID&0002054C");
            string label=sony?SonyName(id):vendor!=0?String.Format("HID {0:X4}:{1:X4}",vendor,product):"HID-геймпад";
            n=0;if(GetRawInputDeviceInfo(h,0x20000005,IntPtr.Zero,ref n)==0xffffffff||n==0||n>65536)return null;
            p=Marshal.AllocHGlobal((int)n);
            if(GetRawInputDeviceInfo(h,0x20000005,p,ref n)==0xffffffff){Marshal.FreeHGlobal(p);return null;}
            d=new HidDevice{Device=id,Name=label,Preparsed=p};hids.Add(h,d);return d;
        }
        public void Raw(IntPtr lparam){
            uint header=(uint)(IntPtr.Size==8?24:16), size=0;
            if(GetRawInputData(lparam,0x10000003,IntPtr.Zero,ref size,header)==0xffffffff||size<header+8||size>65536)return;
            var p=Marshal.AllocHGlobal((int)size);
            try{
                if(GetRawInputData(lparam,0x10000003,p,ref size,header)==0xffffffff||Marshal.ReadInt32(p)!=2)return;
                IntPtr h=Marshal.ReadIntPtr(p,8);var d=Open(h);if(d==null&&!Testing)return;
                int len=Marshal.ReadInt32(p,(int)header), count=Marshal.ReadInt32(p,(int)header+4);
                if(len<=0||count<=0||((long)len*count+header+8)>size)return;
                var report=new byte[len];var usages=new ushort[128];
                for(int i=0;i<count;i++){
                    Marshal.Copy(IntPtr.Add(p,(int)header+8+i*len),report,0,len);
                    if(Testing)Trace("Raw HID "+(d==null?"XInput/unknown "+h.ToInt64():d.Device),BitConverter.ToString(report,0,Math.Min(report.Length,96)));
                    if(d==null)continue;
                    if(SonyReport!=null&&d.Device.StartsWith("HID:054C:"))SonyReport(h,d.Device,report);
                    uint n=(uint)usages.Length;
                    if(HidP_GetUsages(0,9,0,usages,ref n,d.Preparsed,report,(uint)len)!=0x00110000)continue;
                    ulong mask=0;for(int j=0;j<(int)n&&j<usages.Length;j++)if(usages[j]>=1&&usages[j]<=64)mask|=1UL<<(usages[j]-1);
                    int nav=0;uint hat;if(d.Device.StartsWith("HID:054C:")){if(HidP_GetUsageValue(0,1,0,0x39,out hat,d.Preparsed,report,(uint)len)==0x00110000){if(hat==0||hat==1||hat==7)nav=1;else if(hat==3||hat==4||hat==5)nav=2;}if((mask&2)!=0)nav=3;if((mask&4)!=0)nav=4;}Set("hid"+h.ToInt64(),d.Device,d.Name,mask,nav);
                }
            }finally{Marshal.FreeHGlobal(p);}
        }
        public void Poll(){
            if(xinput)try{
                for(uint i=0;i<4;i++){XState x;string key="x"+i;
                    if((int)i==ExcludedXInputIndex){states.Remove(key);continue;}
                    if(XInputGetState(i,out x)==0){ulong mask=(ulong)x.Buttons;if(x.LT>180)mask|=1UL<<16;if(x.RT>180)mask|=1UL<<17;int nav=(mask&0x1000)!=0?3:(mask&0x2000)!=0?4:(mask&1)!=0?1:(mask&2)!=0?2:0;Set(key,"XINPUT","Xbox / XInput",mask,nav);}
                    else states.Remove(key);
                }
            }catch(DllNotFoundException){xinput=false;}catch(EntryPointNotFoundException){xinput=false;}
            var now=DateTime.UtcNow;
            foreach(string k in states.Keys.Where(k=>!k.StartsWith("x")&&(now-states[k].Last).TotalSeconds>12).ToArray())states.Remove(k);
            Status=states.Count==0?"Геймпад не обнаружен — нажмите кнопку":String.Join(" · ",states.Values.Select(x=>x.Name).Distinct().ToArray());
        }
        static string SonyName(string device){
            if(device=="HID:054C:05C4"||device=="HID:054C:09CC"||device=="HID:054C:0BA0")return "DualShock 4";
            if(device=="HID:054C:0CE6")return "DualSense";
            if(device=="HID:054C:0DF2")return "DualSense Edge";
            return "PlayStation";
        }
        internal static string DescribeBinding(string device,ulong mask,string name=null){
            var labels=new List<string>();
            if(device=="XINPUT"){
                string[] n={"↑","↓","←","→","Start","Back","L3","R3","LB","RB","Guide","?","A","B","X","Y","LT","RT"};
                for(int i=0;i<n.Length;i++)if((mask&(1UL<<i))!=0)labels.Add(n[i]);
                name="Xbox / XInput";
            }else{
                bool sony=device!=null&&device.StartsWith("HID:054C:",StringComparison.OrdinalIgnoreCase);
                string model=sony?SonyName(device):null;
                bool known=sony&&model!="PlayStation";
                string[] buttons={"□ Квадрат","× Крестик","○ Круг","△ Треугольник","L1","R1","L2","R2",model=="DualShock 4"?"Share":"Create","Options","L3","R3","PS","Touchpad","Mute"};
                for(int i=0;i<64;i++)if((mask&(1UL<<i))!=0)labels.Add(known&&i<buttons.Length&&(i!=14||model!="DualShock 4")?buttons[i]:"B"+(i+1));
                if(sony)name=model;
            }
            return (name??"HID")+": "+String.Join(" + ",labels.ToArray());
        }
        const string DefaultQuickDevice="DEFAULT_QUICK";
        public static PadBinding DefaultQuickBinding(){
            return new PadBinding{Device=DefaultQuickDevice,Mask="330",Label="LB + RB + View + Menu / L1 + R1 + Create + Options"};
        }
        static bool DefaultCompatible(string device){
            return device=="XINPUT"||device=="HID:054C:05C4"||device=="HID:054C:09CC"||device=="HID:054C:0BA0"||device=="HID:054C:0CE6"||device=="HID:054C:0DF2";
        }
        public static bool Matches(PadBinding binding,string device,ulong mask){
            if(binding==null||mask==0||binding.Buttons!=mask)return false;
            return binding.Device==DefaultQuickDevice?DefaultCompatible(device):binding.Device==device;
        }
        public static string Caption(PadBinding b){
            if(b==null)return "Не назначено";
            if(b.Device=="XINPUT"||(b.Device??"").StartsWith("HID:054C:"))return DescribeBinding(b.Device,b.Buttons);
            return b.Label??DescribeBinding(b.Device,b.Buttons);
        }
        public string LiveButtons {get{return String.Join(" · ",states.Values.Where(x=>x.Mask!=0).Select(x=>DescribeBinding(x.Device,x.Mask,x.Name)).Distinct().ToArray());}}
        internal static bool MenuDevice(string device){return device=="XINPUT"||(!String.IsNullOrEmpty(device)&&device.StartsWith("HID:054C:",StringComparison.OrdinalIgnoreCase));}
        public void ResetMenu(){menuEvents.Clear();menuActive=true;foreach(var s in states.Values)s.MenuGate.Reset(s.Mask,s.Nav);}
        public void StopMenu(){menuActive=false;menuEvents.Clear();}
        public int MenuAction(){return menuActive&&menuEvents.Count>0?menuEvents.Dequeue():0;}
        public void Reset(){foreach(var s in states.Values){s.Armed=s.Mask==0;s.Fired=false;}}
        public PadBinding Learn(int holdMs){
            var now=DateTime.UtcNow;
            foreach(var s in states.Values)if(s.Armed&&s.Mask!=0&&!s.Fired&&(now-s.Since).TotalMilliseconds>=holdMs){
                s.Fired=true;return new PadBinding{Device=s.Device,Mask=s.Mask.ToString("X",CultureInfo.InvariantCulture),Label=DescribeBinding(s.Device,s.Mask,s.Name)};
            }
            return null;
        }
        public int Action(PadBinding[] bindings,int holdMs){
            if(bindings==null)return -1;
            var now=DateTime.UtcNow;
            foreach(var s in states.Values){
                if(!s.Armed||s.Fired||s.Mask==0||(now-s.Since).TotalMilliseconds<holdMs)continue;
                for(int i=0;i<bindings.Length;i++){var b=bindings[i];if(Matches(b,s.Device,s.Mask)){s.Fired=true;return i;}}
            }
            return -1;
        }
        public PadRemap TakeRemap(List<PadRemap> mappings,PadBinding[] ordinary,int holdMs){
            if(!VersionInfo.IsDev||mappings==null)return null;
            var now=DateTime.UtcNow;
            foreach(var s in states.Values){
                if(!s.Armed||s.Fired||!PadRemap.Single(s.Mask)||ordinary.Any(b=>Matches(b,s.Device,s.Mask)))continue;
                foreach(var m in mappings)if(PadRemap.Valid(m)&&Matches(m.Binding,s.Device,s.Mask)&&(now-s.Since).TotalMilliseconds>=(m.Action<0?50:holdMs)){s.Fired=true;return m;}
            }
            return null;
        }
        public void Dispose(){
            foreach(var h in hids.Keys.ToArray())Remove(h);
            states.Clear();
            if(RawAvailable)RegisterRawInputDevices(new[]{new RawDevice{Page=1,Usage=4,Flags=1},new RawDevice{Page=1,Usage=5,Flags=1}},2,(uint)Marshal.SizeOf(typeof(RawDevice)));
        }
    }
}


