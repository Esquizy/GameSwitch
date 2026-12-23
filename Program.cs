using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;

namespace GameSwitch {
    public sealed class DisplayIdentity {
        public string Path {get;set;}
        public string Model {get;set;}
        public string Serial {get;set;}
        public string Name {get;set;}
    }
    public sealed class ScreenMetadata {
        public string Hash {get;set;}
        public Dictionary<string,DisplayIdentity> Identities {get;set;}
    }
    internal sealed class Config {
        public string LastUpdateCheckUtc {get;set;}
        public string LastUpdateResult {get;set;}
        public string LastNotifiedTag {get;set;}
        public List<PadRemap> Remaps {get;set;}
        public DisplayIdentity TvIdentity {get;set;}
        public int StartupDelay {get;set;}
        public bool ExtraModes {get;set;}
        public bool PreferPcAtBoot {get;set;}
        public bool HolidayEffects {get;set;}
        public string Headphones { get; set; }
        public string TvAudio { get; set; }
        public bool Steam { get; set; }
        public bool Tray { get; set; }
        public bool Startup { get; set; }
        public bool AutoUpdate { get; set; }
        public int Delay { get; set; }
        public bool PcTrusted { get; set; }
        public bool TvTrusted { get; set; }
        public int[] Keys { get; set; }
        public string TvName { get; set; }
        public int LastTvMode { get; set; }
        public bool PadEnabled { get; set; }
        public PadBinding[] Pads { get; set; }
        public int CloseAction { get; set; }
        public string[] Outputs { get; set; }
        public bool FocusGames {get;set;}
        public bool CombinedTrusted {get;set;}
        public string CombinedPrimary {get;set;}
        public int TvHz {get;set;}
        public int TvWidth {get;set;}
        public int TvHeight {get;set;}
        public bool ToastEnabled {get;set;}
        public int ToastSeconds {get;set;}
        public int ToastPosition {get;set;}
        public int PadHoldMs { get; set; }
        public string[] Microphones { get; set; }
        public List<CustomScreenProfile> CustomProfiles {get;set;}
        public Config() { Remaps=new List<PadRemap>(); HolidayEffects=true; PreferPcAtBoot=true; StartupDelay=12; CustomProfiles=new List<CustomScreenProfile>(); Steam = true; Tray = true; AutoUpdate = true; Delay = 5; LastTvMode=1; PadEnabled=true; PadHoldMs=2000; Microphones=new[]{"auto","auto","auto","auto"}; FocusGames=true;ToastEnabled=true;ToastSeconds=5;ToastPosition=8;Outputs=new string[4]; Pads=new PadBinding[8]; Pads[4]=ControllerInput.DefaultQuickBinding(); Keys = new int[] { 0, 0, 0, 0, 0x00030076, 0x00030077, 0x00030075, 0 }; }
    }
    internal static class Store {
        public static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), VersionInfo.DataFolder);
        public static string Pc { get { return Path.Combine(Root, "pc.gsprofile"); } }
        public static string Tv { get { return Path.Combine(Root, "tv.gsprofile"); } }
        public static string Combined { get { return Path.Combine(Root, "combined.gsprofile"); } }
        public static string Pending { get { return Path.Combine(Root, "rollback.gsprofile"); } }
        static readonly string Settings = Path.Combine(Root, "settings.json");
        static readonly object LogLock = new object();
        public static void Atomic(string dest, Action<FileStream> write) {
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            string tmp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { write(f); f.Flush(); }
                if (File.Exists(dest)) File.Replace(tmp, dest, null); else File.Move(tmp, dest);
            } finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }
        public static Config Load() {
            if (!File.Exists(Settings)) return new Config();
            try {
                var c = new JavaScriptSerializer().Deserialize<Config>(File.ReadAllText(Settings));
                if(c==null)return new Config();
                Normalize(c);
                return c;
            } catch (Exception ex) { Log("Settings: " + ex.Message); return new Config(); }
        }
        public static void Normalize(Config c){
            var defaults=new Config();
            var keys=c.Keys; c.Keys=(int[])defaults.Keys.Clone();
            if(keys!=null)Array.Copy(keys,c.Keys,Math.Min(keys.Length,8));
            var pads=c.Pads;c.Pads=new PadBinding[8];if(pads!=null)Array.Copy(pads,c.Pads,Math.Min(pads.Length,8));
            c.Remaps=(VersionInfo.IsDev?c.Remaps??new List<PadRemap>():new List<PadRemap>()).Where(PadRemap.Valid).GroupBy(x=>x.Binding.Device+":"+x.Binding.Buttons).Select(x=>x.First()).Take(32).ToList();
            var oldOutputs=c.Outputs;c.Outputs=new string[4];if(oldOutputs!=null)Array.Copy(oldOutputs,c.Outputs,Math.Min(4,oldOutputs.Length));
            var oldMics=c.Microphones;c.Microphones=new[]{"auto","auto","auto","auto"};if(oldMics!=null)Array.Copy(oldMics,c.Microphones,Math.Min(4,oldMics.Length));
            for(int i=0;i<4;i++)if(String.IsNullOrEmpty(c.Microphones[i]))c.Microphones[i]="auto";
            if(c.Keys[7]!=0&&c.Keys.Take(7).Contains(c.Keys[7])){for(int key=0x70;key<=0x87;key++){int v=0x00030000|key;if(!c.Keys.Take(7).Contains(v)){c.Keys[7]=v;break;}}}
            if(c.Keys[5]==0)c.Keys[5]=defaults.Keys[5];
            if(c.CustomProfiles==null)c.CustomProfiles=new List<CustomScreenProfile>();
            c.CustomProfiles=c.CustomProfiles.Where(x=>x!=null&&!String.IsNullOrEmpty(x.Name)).Take(16).ToList();
            c.ToastSeconds=Math.Max(2,Math.Min(15,c.ToastSeconds<=0?5:c.ToastSeconds));c.ToastPosition=Math.Max(0,Math.Min(8,c.ToastPosition));
            if(c.TvHz<-1||c.TvHz>1000)c.TvHz=0;if(c.TvWidth<0||c.TvHeight<0||c.TvWidth>16384||c.TvHeight>16384||(c.TvWidth==0)!=(c.TvHeight==0)){c.TvWidth=0;c.TvHeight=0;}
            c.StartupDelay=Math.Max(0,Math.Min(30,c.StartupDelay));
            c.Delay=Math.Max(1,Math.Min(15,c.Delay));c.PadHoldMs=Math.Max(500,Math.Min(5000,((c.PadHoldMs<=0?2000:c.PadHoldMs)+250)/500*500));
            c.LastTvMode=c.LastTvMode==2?2:1;
            if(c.CloseAction<0||c.CloseAction>2)c.CloseAction=0;
        }
        public static void Save(Config c) {
            Atomic(Settings, f => { var b = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(c)); f.Write(b,0,b.Length); });
        }
        public static void Log(string message) {
            try { lock (LogLock) { Directory.CreateDirectory(Root); string log=Path.Combine(Root,"GameSwitch.log");if(File.Exists(log)&&new FileInfo(log).Length>2*1024*1024){string old=log+".old";if(File.Exists(old))File.Delete(old);File.Move(log,old);}File.AppendAllText(log, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message + Environment.NewLine, Encoding.UTF8); } } catch { }
        }
    }
    internal static class Program {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        // Application.Run(Form) always makes its main form visible.
        // A tray session owns its message loop without assigning MainForm.
        internal static void RunWindow(Form window,bool hidden){
            if(!hidden){Application.Run(window);return;}
            using(var context=new ApplicationContext()){
                bool stopping=false;
                FormClosedEventHandler closed=(s,e)=>{if(!stopping){stopping=true;context.ExitThread();}};
                EventHandler disposed=(s,e)=>{if(!stopping){stopping=true;context.ExitThread();}};
                window.FormClosed+=closed;window.Disposed+=disposed;
                try{Application.Run(context);}
                finally{window.FormClosed-=closed;window.Disposed-=disposed;}
            }
        }
        [STAThread] static void Main(string[] args) {
            if(VersionInfo.ControllerIsolation&&args.Length==1&&args[0]=="--isolation-probe"){Environment.Exit(IsolationSystem.Probe());return;}
            if(VersionInfo.ControllerIsolation&&args.Length>0&&args[0]=="--isolation-watch"){IsolationSystem.Watch(args);return;}
            if(args.Length==1&&args[0]=="--self-test"){Environment.Exit(SelfTests.Run());return;}
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.ThreadException+=(s,e)=>{Store.Log("UI exception: "+e.Exception);MessageBox.Show(e.Exception.Message,"GameSwitch: ошибка",MessageBoxButtons.OK,MessageBoxIcon.Warning);};AppDomain.CurrentDomain.UnhandledException+=(s,e)=>Store.Log("Fatal: "+e.ExceptionObject);
            if(args.Length>0&&args[0]=="--apply-update"){Updates.Apply(args);return;}
            if (args.Length != 0 && args[0] == "--restore-pc") {
                bool recoveryOwner;
                using (var recoveryMutex = new Mutex(true, "Local\\GameSwitch_V1", out recoveryOwner)) {
                if (!recoveryOwner) { MessageBox.Show("GameSwitch уже открыт. Используйте Ctrl + Alt + F8 или закройте программу перед отдельным восстановлением.", "GameSwitch"); return; }
                try {
                    var p = DisplayProfile.Load(Store.Pc);
                    if(p!=null){Dictionary<string,string> ids;var rebound=Discovery.Rebind(p,Discovery.Detect(),out ids);if(rebound==null)throw new InvalidOperationException("Мониторы не найдены однозначно. Включите их и повторите.");Displays.Apply(rebound);}else Displays.RestoreDatabase();
                    Store.Log("Manual emergency recovery OK");
                    if (File.Exists(Store.Pending)) File.Delete(Store.Pending);
                    try { var c = Store.Load(); if (!String.IsNullOrEmpty(c.Headphones)) Audio.Set(c.Headphones); } catch (Exception ex) { Store.Log("Recovery audio: " + ex.Message); }
                    MessageBox.Show("Дисплеи восстановлены.", "GameSwitch");
                } catch (Exception ex) { Store.Log(ex.ToString()); MessageBox.Show(ex.Message, "GameSwitch: восстановление", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                return;
                }
            }
            bool first;
            using (var mutex = new Mutex(true, "Local\\GameSwitch_V1", out first)) {
                if (!first) { MessageBox.Show("GameSwitch уже работает. Откройте его через значок рядом с часами.", "GameSwitch"); return; }
                try { bool boot=args.Length>0&&args[0]=="--startup";bool hidden=boot||(args.Length>0&&args[0]=="--tray");if(boot)Thread.Sleep(Store.Load().StartupDelay*1000); Updates.Cleanup(); if(VersionInfo.ControllerIsolation)IsolationSystem.RecoverStartup(); using(var window=new MainForm(hidden,boot))RunWindow(window,hidden); }
                catch (Exception ex) { Store.Log(ex.ToString()); MessageBox.Show(ex.ToString(), "GameSwitch: ошибка", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }
    }
}




