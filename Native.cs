using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace GameSwitch {
    // Win32 CCD structure sizes are fixed for the non-virtual-aware x64 ABI.
    internal sealed class DisplayProfile {
        public const int PathSize = 72, ModeSize = 64;
        public byte[] Paths, Modes;
        public Dictionary<string,DisplayIdentity> Identities;
        public int Count { get { return Paths.Length / PathSize; } }
        public string[] Targets {
            get {
                var ids = new List<string>();
                for (int i = 0; i < Count; ++i)
                    ids.Add(BitConverter.ToString(Paths, i * PathSize + 20, 12));
                return ids.OrderBy(s => s, StringComparer.Ordinal).ToArray();
            }
        }
        public bool SameTargets(DisplayProfile other) {
            return other != null && Targets.SequenceEqual(other.Targets);
        }
        // Compare semantic source geometry and refresh instead of raw CCD mode indices.
        public bool SameDesktop(DisplayProfile other) {
            if(!SameTargets(other)||Modes.Length==0||other.Modes.Length==0)return false;
            foreach(string id in Targets){
                int a=FindTarget(id),b=other.FindTarget(id);
                int ma=BitConverter.ToInt32(Paths,a+12),mb=BitConverter.ToInt32(other.Paths,b+12);
                if(ma<0||mb<0||ma>=Modes.Length/ModeSize||mb>=other.Modes.Length/ModeSize)return false;
                ma*=ModeSize;mb*=ModeSize;
                if(BitConverter.ToInt32(Modes,ma)!=1||BitConverter.ToInt32(other.Modes,mb)!=1)return false;
                for(int off=16;off<=32;off+=4)if(BitConverter.ToInt32(Modes,ma+off)!=BitConverter.ToInt32(other.Modes,mb+off))return false;
                uint an=BitConverter.ToUInt32(Paths,a+48),ad=BitConverter.ToUInt32(Paths,a+52),bn=BitConverter.ToUInt32(other.Paths,b+48),bd=BitConverter.ToUInt32(other.Paths,b+52);
                if(ad==0||bd==0||Math.Abs((double)an/ad-(double)bn/bd)>0.1)return false;
                if(BitConverter.ToInt32(Paths,a+40)!=BitConverter.ToInt32(other.Paths,b+40))return false;
            }
            return true;
        }
        int FindTarget(string id){for(int i=0;i<Count;i++)if(BitConverter.ToString(Paths,i*PathSize+20,12)==id)return i*PathSize;throw new InvalidOperationException("Экран не найден.");}
        public bool SharesTarget(DisplayProfile other) {
            return other != null && Targets.Intersect(other.Targets).Any();
        }
        public void Save(string path) {
            // Bind metadata to the exact binary snapshot; older releases can still read it.
            if(Identities==null)try{Discovery.Remember(this,Discovery.Detect());}catch{}

            Store.Atomic(path, stream => {
                using (var w = new BinaryWriter(stream, System.Text.Encoding.UTF8, true)) {
                    w.Write(0x47535731); w.Write(Paths.Length); w.Write(Paths);
                    w.Write(Modes.Length); w.Write(Modes);
                }
            });
            if(Identities!=null&&Identities.Count>0){
                string metadata=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new ScreenMetadata{Hash=Fingerprint(),Identities=Identities});
                Store.Atomic(path+".identity.json",f=>{var b=System.Text.Encoding.UTF8.GetBytes(metadata);f.Write(b,0,b.Length);});
            }
        }
        string Fingerprint(){
            using(var sha=System.Security.Cryptography.SHA256.Create())return Convert.ToBase64String(sha.ComputeHash(Paths.Concat(Modes).ToArray()));
        }
        public static DisplayProfile Load(string path) {
            if (!File.Exists(path)) return null;
            using (var r = new BinaryReader(File.OpenRead(path))) {
                if (r.ReadInt32() != 0x47535731) throw new InvalidDataException("Неверный формат профиля.");
                int p = r.ReadInt32();
                if (p < PathSize || p > PathSize * 128 || p % PathSize != 0) throw new InvalidDataException("Пути дисплеев повреждены.");
                byte[] paths = r.ReadBytes(p);
                int m = r.ReadInt32();
                if (m < 0 || m > ModeSize * 512 || m % ModeSize != 0) throw new InvalidDataException("Режимы дисплеев повреждены.");
                byte[] modes = r.ReadBytes(m);
                if (paths.Length != p || modes.Length != m || r.BaseStream.Position != r.BaseStream.Length)
                    throw new InvalidDataException("Профиль неполный.");
                var result=new DisplayProfile { Paths = paths, Modes = modes };
                try{if(File.Exists(path+".identity.json")){
                    var meta=new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<ScreenMetadata>(File.ReadAllText(path+".identity.json"));
                    if(meta!=null&&meta.Hash==result.Fingerprint())result.Identities=meta.Identities;
                }}catch(Exception ex){Store.Log("Screen identity: "+ex.Message);}
                return result;
            }
        }
    }

    internal static class Displays {
        const uint ONLY_ACTIVE = 2, SUPPLIED = 0x20, VALIDATE = 0x40, APPLY = 0x80, SAVE_TO_DATABASE = 0x200, DATABASE_CURRENT = 0xF;
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint numPaths, IntPtr paths, ref uint numModes, IntPtr modes, IntPtr topology);
        [DllImport("user32.dll")] static extern int SetDisplayConfig(uint numPaths, IntPtr paths, uint numModes, IntPtr modes, uint flags);
        public static DisplayProfile Capture() { return Query(ONLY_ACTIVE); }
        public static DisplayProfile QueryAll() { return Query(1); }
        static DisplayProfile Query(uint flags) {
            for (int attempt = 0; attempt < 5; attempt++) {
                uint p, m; int rc = GetDisplayConfigBufferSizes(flags, out p, out m);
                if (rc != 0) throw new Win32Exception(rc);
                if (p == 0 || p > (flags==1 ? 4096 : 128) || (flags!=1 && m == 0) || m > 4096) throw new InvalidOperationException("Не удалось получить активные дисплеи.");
                IntPtr bp = IntPtr.Zero, bm = IntPtr.Zero;
                try {
                    bp = Marshal.AllocHGlobal(checked((int)p * DisplayProfile.PathSize));
                    bm = Marshal.AllocHGlobal(Math.Max(1,checked((int)m * DisplayProfile.ModeSize)));
                    rc = QueryDisplayConfig(flags, ref p, bp, ref m, bm, IntPtr.Zero);
                    if (rc == 122) continue;
                    if (rc != 0) throw new Win32Exception(rc);
                    if (p == 0 || (flags!=1 && m == 0)) throw new InvalidOperationException("Нет активных дисплеев.");
                    var paths = new byte[checked((int)p * DisplayProfile.PathSize)];
                    var modes = new byte[checked((int)m * DisplayProfile.ModeSize)];
                    Marshal.Copy(bp, paths, 0, paths.Length); if(modes.Length>0)Marshal.Copy(bm, modes, 0, modes.Length);
                    return new DisplayProfile { Paths = paths, Modes = modes };
                } finally { if (bp != IntPtr.Zero) Marshal.FreeHGlobal(bp); if (bm != IntPtr.Zero) Marshal.FreeHGlobal(bm); }
            }
            throw new InvalidOperationException("Конфигурация меняется. Повторите через несколько секунд.");
        }
        public static void ValidateProfile(DisplayProfile profile){
            IntPtr p=IntPtr.Zero,m=IntPtr.Zero;
            try{
                p=Marshal.AllocHGlobal(profile.Paths.Length);Marshal.Copy(profile.Paths,0,p,profile.Paths.Length);
                if(profile.Modes.Length>0){m=Marshal.AllocHGlobal(profile.Modes.Length);Marshal.Copy(profile.Modes,0,m,profile.Modes.Length);}
                uint np=(uint)profile.Count,nm=(uint)(profile.Modes.Length/DisplayProfile.ModeSize);
                int rc=SetDisplayConfig(np,p,nm,m,(nm==0?0x10u:SUPPLIED)|VALIDATE);
                if(rc!=0&&nm==0)rc=SetDisplayConfig(np,p,nm,m,SUPPLIED|0x400|VALIDATE);
                if(rc!=0)throw new Win32Exception(rc,"Windows не подтвердила новый путь дисплея (код "+rc+").");
            }finally{if(p!=IntPtr.Zero)Marshal.FreeHGlobal(p);if(m!=IntPtr.Zero)Marshal.FreeHGlobal(m);}
        }
        internal static void VerifyTargets(DisplayProfile expected,DisplayProfile actual) {
            if(expected==null||actual==null||expected.Count==0||!actual.SameTargets(expected))
                throw new InvalidOperationException("Активные дисплеи не совпали с профилем.");
        }
        // Drivers can expose the requested targets briefly and then renegotiate HDMI/DP.
        // Require three consecutive matching samples, including after any subsequent mode changes.
        internal static DisplayProfile WaitForStable(DisplayProfile expected,bool desktop,Func<DisplayProfile> capture,Action<int> wait,int attempts=24){
            int streak=0;string previous=null;
            for(int i=0;i<attempts;i++){
                wait(250);
                DisplayProfile current=null;string state;
                try{current=capture();state=current==null?"none":String.Join(",",current.Targets);}
                catch(Exception ex){state="query error: "+ex.Message;}
                if(state!=previous){if(VersionInfo.IsDev)Store.Log("Display settle: expected="+String.Join(",",expected.Targets)+" actual="+state);previous=state;}
                if(current!=null&&(desktop?current.SameDesktop(expected):current.SameTargets(expected))){
                    if(++streak>=3)return current;
                }else streak=0;
            }
            throw new InvalidOperationException("Активные дисплеи не совпали с профилем.");
        }
        public static DisplayProfile WaitForTargets(DisplayProfile expected){return WaitForStable(expected,false,Capture,Thread.Sleep);}
        internal static uint ApplyFlags(uint chosen,bool persist) {
            if(persist&&chosen!=SUPPLIED)throw new InvalidOperationException("Для системного сохранения нужен полный режим дисплеев.");
            return chosen|APPLY|(persist?SAVE_TO_DATABASE:0u);
        }
        internal static bool CanPersistPc(DisplayProfile active,DisplayProfile pc,DisplayProfile tv) {
            return active!=null&&pc!=null&&active.Count>0&&active.Modes.Length>0&&active.SameTargets(pc)&&!active.SharesTarget(tv);
        }
        public static void SaveActivePc(DisplayProfile pc,DisplayProfile tv) {
            var active=Capture();
            if(!CanPersistPc(active,pc,tv))throw new InvalidOperationException("Активные экраны не совпадают с режимом ПК; системный профиль не изменён.");
            Apply(active,true);
            Store.Log("PC display layout saved to Windows persistence database.");
        }
        public static void Apply(DisplayProfile profile,bool persist=false) {
            if (profile == null) throw new InvalidOperationException("Сначала сохраните профиль.");
            if(persist&&profile.Modes.Length==0)throw new InvalidOperationException("Для системного сохранения нужен полный режим дисплеев.");
            IntPtr p = IntPtr.Zero, m = IntPtr.Zero;
            try {
                p = Marshal.AllocHGlobal(profile.Paths.Length); if(profile.Modes.Length>0)m = Marshal.AllocHGlobal(profile.Modes.Length);
                Marshal.Copy(profile.Paths, 0, p, profile.Paths.Length);
                if(profile.Modes.Length>0)Marshal.Copy(profile.Modes, 0, m, profile.Modes.Length);
                uint np = (uint)profile.Count, nm = (uint)(profile.Modes.Length / DisplayProfile.ModeSize);
                uint chosen=SUPPLIED;
                if(nm==0)chosen=0x10;
                int rc = SetDisplayConfig(np, p, nm, m, chosen | VALIDATE);
                if(rc!=0&&nm==0){chosen=SUPPLIED|0x400;rc=SetDisplayConfig(np,p,nm,m,chosen|VALIDATE);}
                if (rc != 0) throw new Win32Exception(rc, "Windows не приняла сохранённую конфигурацию. Проверьте подключения и пересохраните профиль (код " + rc + ").");
                rc = SetDisplayConfig(np, p, nm, m, ApplyFlags(chosen,persist));
                if (rc != 0) throw new Win32Exception(rc, "Не удалось переключить дисплеи (код " + rc + ").");
                WaitForStable(profile,persist,Capture,Thread.Sleep);
            } finally { if (p != IntPtr.Zero) Marshal.FreeHGlobal(p); if (m != IntPtr.Zero) Marshal.FreeHGlobal(m); }
        }
        public static void RestoreDatabase() {
            int rc = SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, APPLY | DATABASE_CURRENT);
            if (rc != 0) throw new Win32Exception(rc);
        }
    }

    internal sealed class AudioDevice {
        public string Id, Name, Container;
        public uint State;
        public int FormFactor=-1;
        public bool IsHdmi { get { return FormFactor==9 || Name.IndexOf("HDMI",StringComparison.OrdinalIgnoreCase)>=0 || Name.IndexOf("Display Audio",StringComparison.OrdinalIgnoreCase)>=0 || Name.IndexOf("NVIDIA High Definition Audio",StringComparison.OrdinalIgnoreCase)>=0; } }
        public bool IsHeadphones { get { return FormFactor==3||FormFactor==5||Name.IndexOf("headphone",StringComparison.OrdinalIgnoreCase)>=0||Name.IndexOf("headset",StringComparison.OrdinalIgnoreCase)>=0||Name.IndexOf("наушник",StringComparison.OrdinalIgnoreCase)>=0||Name.IndexOf("гарнитур",StringComparison.OrdinalIgnoreCase)>=0; } }
        public override string ToString() { return Name + (State == 1 ? "" : "  (отключено)"); }
    }

    [StructLayout(LayoutKind.Sequential)] internal struct PropertyKey {
        public Guid Format; public uint Id;
    }
    [StructLayout(LayoutKind.Explicit, Size=24)] internal struct PropVariant {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public IntPtr Value;
    }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator {
        [PreserveSig] int EnumAudioEndpoints(int flow, uint mask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr callback);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr callback);
    }
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceCollection {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice item);
    }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice {
        [PreserveSig] int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams, out IntPtr obj);
        [PreserveSig] int OpenPropertyStore(uint access, out IPropertyStore props);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out uint state);
    }
    [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        [PreserveSig] int Commit();
    }
    // Windows has no documented public API to set all default endpoint roles.
    // These placeholders reserve the exact vtable slots; only SetDefaultEndpoint is called.
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPolicyConfig {
        [PreserveSig] int Slot00(); [PreserveSig] int Slot01(); [PreserveSig] int Slot02();
        [PreserveSig] int Slot03(); [PreserveSig] int Slot04(); [PreserveSig] int Slot05();
        [PreserveSig] int Slot06(); [PreserveSig] int Slot07(); [PreserveSig] int Slot08(); [PreserveSig] int Slot09();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
        [PreserveSig] int Slot11();
    }
    internal static class Audio {
        static readonly Guid EnumeratorClass = new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E");
        static readonly Guid PolicyClass = new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant pv);
        static void Check(int hr) { Marshal.ThrowExceptionForHR(hr); }
        static void Release(object obj) { if (obj != null && Marshal.IsComObject(obj)) Marshal.ReleaseComObject(obj); }
        static IMMDeviceEnumerator Enumerator() { return (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(EnumeratorClass)); }
        static AudioDevice Read(IMMDevice device) {
            string id; uint state; Check(device.GetId(out id)); Check(device.GetState(out state));
            string name = id, container=null; int form=-1; IPropertyStore props = null;
            try {
                Check(device.OpenPropertyStore(0, out props));
                var key = new PropertyKey { Format = new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"), Id = 14 };
                PropVariant pv; Check(props.GetValue(ref key, out pv));
                try { if (pv.Type == 31 && pv.Value != IntPtr.Zero) name = Marshal.PtrToStringUni(pv.Value); }
                finally { PropVariantClear(ref pv); }
                var fkey=new PropertyKey{Format=new Guid("1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E"),Id=0};
                if(props.GetValue(ref fkey,out pv)==0){try{if(pv.Type==19)form=(int)pv.Value.ToInt64();}finally{PropVariantClear(ref pv);}}
                var ckey=new PropertyKey{Format=new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"),Id=2};
                if(props.GetValue(ref ckey,out pv)==0){try{if(pv.Type==72&&pv.Value!=IntPtr.Zero)container=((Guid)Marshal.PtrToStructure(pv.Value,typeof(Guid))).ToString();}finally{PropVariantClear(ref pv);}}
            } catch { } finally { Release(props); }
            return new AudioDevice { Id = id, Name = name, State = state, FormFactor=form, Container=container };
        }
        public static List<AudioDevice> List(int flow=0) {
            var result = new List<AudioDevice>(); IMMDeviceEnumerator e = null; IMMDeviceCollection c = null;
            try {
                e = Enumerator(); Check(e.EnumAudioEndpoints(flow, 0xF, out c));
                uint count; Check(c.GetCount(out count));
                for (uint i = 0; i < count; i++) {
                    IMMDevice d = null;
                    try { Check(c.Item(i, out d)); result.Add(Read(d)); } catch { } finally { Release(d); }
                }
            } finally { Release(c); Release(e); }
            return result.OrderByDescending(x => x.State == 1).ThenBy(x => x.Name).ToList();
        }
        public static AudioDevice Default(int flow=0,int role=1) {
            IMMDeviceEnumerator e = null; IMMDevice d = null;
            try { e = Enumerator(); Check(e.GetDefaultAudioEndpoint(flow, role, out d)); return Read(d); }
            finally { Release(d); Release(e); }
        }
        public static void Set(string id) { SetEndpoint(id,0); }
        public static void SetAvailable(string id){SetEndpoint(id,0,1);}
        public static void SetInput(string id) { SetEndpoint(id,1); }
        static void SetEndpoint(string id,int flow,int attempts=12) {
            var watch=System.Diagnostics.Stopwatch.StartNew();if(VersionInfo.IsDev)Store.Log("Audio start flow="+flow+" id="+id+" attempts="+attempts);
            if (String.IsNullOrWhiteSpace(id)) throw new InvalidOperationException("Выберите устройство звука в настройках.");
            Exception last = null;
            for (int tries = 0; tries < attempts; ++tries) {
                IMMDeviceEnumerator e = null; IMMDevice d = null; IPolicyConfig policy = null;
                try {
                    e = Enumerator(); Check(e.GetDevice(id, out d));
                    uint state; Check(d.GetState(out state));
                    if (state != 1) throw new InvalidOperationException("Устройство звука ещё недоступно.");
                    policy = (IPolicyConfig)Activator.CreateInstance(Type.GetTypeFromCLSID(PolicyClass));
                    // Console and multimedia; communication stays untouched to preserve voice chat routing.
                    Check(policy.SetDefaultEndpoint(id, 0)); Check(policy.SetDefaultEndpoint(id, 1));
                    if(flow==1)Check(policy.SetDefaultEndpoint(id, 2));
                    if (Default(flow).Id == id && (flow==0||Default(flow,2).Id==id)){if(VersionInfo.IsDev)Store.Log("Audio OK flow="+flow+" elapsed="+watch.ElapsedMilliseconds+"ms");return;}
                    last = new InvalidOperationException("Windows не подтвердила смену звука.");
                } catch (Exception ex) { last = ex;if(VersionInfo.IsDev)Store.Log("Audio attempt "+(tries+1)+": "+ex.Message); }
                finally { Release(policy); Release(d); Release(e); }
                if(tries+1<attempts)Thread.Sleep(500);
            }
            throw new InvalidOperationException("Не удалось переключить звук: " + (last == null ? "устройство недоступно" : last.Message));
        }
    }
}


