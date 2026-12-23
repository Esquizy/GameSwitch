using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Net;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using Microsoft.Win32;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GameSwitch {
    public sealed class HideDevice {
        public bool present {get;set;} public bool gamingDevice {get;set;}
        public string deviceInstancePath {get;set;} public string baseContainerDeviceInstancePath {get;set;}
        public string[] nativeAncestors {get;set;} public string nativeContainerId {get;set;} public string[] nativeXusbPaths {get;set;} public string xusbDeviceInstancePath {get;set;} public string usage {get;set;} public string symbolicLink {get;set;}
    }
    public sealed class HideContainer {
        public string friendlyName {get;set;} public HideDevice[] devices {get;set;}
    }
    internal sealed class HideCandidate {
        public string Name; public string[] Ids; public string[] Links; public string Transport;
    }
    public sealed class HideJournal {
        public string Token {get;set;} public string App {get;set;} public bool AddApp {get;set;} public string[] Ids {get;set;}
    }
    internal static class IsolationSystem {
        static readonly string Root=Store.Root;
        static readonly string Journal=Path.Combine(Root,"isolation-recovery.json");
        static string Cli {get{string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Nefarius Software Solutions","HidHide");string modern=Path.Combine(dir,"HidHideCLI.exe");return File.Exists(modern)?modern:Path.Combine(dir,"x64","HidHideCLI.exe");}}
        public static bool Pending {get{return File.Exists(Journal);}}
        static string ConsentFile {get{return Path.Combine(Root,"auto-isolation-consent-v1.txt");}}
        public static bool Consent {get{return File.Exists(ConsentFile);}}
        public static void GrantConsent(){Directory.CreateDirectory(Root);File.WriteAllText(ConsentFile,"approved");}
        public static void RevokeConsent(){if(File.Exists(ConsentFile))File.Delete(ConsentFile);}
        static string Mark(string name){return Path.Combine(Root,"isolation-installed-"+name+".txt");}
        static bool ServiceExists(string name){using(var k=Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\"+name))return k!=null;}
        public static bool DriversReady {get{return File.Exists(Cli)&&ServiceExists("HidHide")&&ServiceExists("ViGEmBus");}}
        public static bool OwnDrivers {get{return File.Exists(Mark("HidHide"))||File.Exists(Mark("ViGEmBus"));}}
        static string Quote(string s){if(String.IsNullOrEmpty(s)||s.IndexOfAny(new[]{'"','\r','\n','\0'})>=0||s.EndsWith("\\"))throw new InvalidOperationException("Некорректный путь компонента.");return "\""+s+"\"";}
        static string Run(string args){
            if(!File.Exists(Cli))throw new InvalidOperationException("Компонент изоляции не установлен.");
            using(var p=new Process()){
                p.StartInfo=new ProcessStartInfo(Cli,args){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
                p.Start();var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();
                if(!p.WaitForExit(15000)){try{p.Kill();}catch{}throw new TimeoutException("Компонент изоляции не ответил.");}
                string err=error.Result.Trim(),result=output.Result.Trim();
                if(p.ExitCode!=0||err.Length!=0)throw new InvalidOperationException("Компонент изоляции: "+err+" ("+p.ExitCode+")");
                return result;
            }
        }
        static string[] Entries(string text,string prefix){
            if(String.IsNullOrWhiteSpace(text))return new string[0];
            var result=new List<string>();
            foreach(string l in text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
                string line=l.Trim();
                if(!line.StartsWith(prefix+" \"",StringComparison.Ordinal)||!line.EndsWith("\""))throw new InvalidOperationException("Неизвестный ответ компонента изоляции.");
                result.Add(line.Substring(prefix.Length+2,line.Length-prefix.Length-3));
            }return result.ToArray();
        }
        static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
        static bool Contains(string[] items,string v){return items.Any(x=>Same(x,v));}
        static bool DeviceId(string s,string prefix){return !String.IsNullOrWhiteSpace(s)&&s.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&s.IndexOfAny(new[]{'"','\r','\n','\0'})<0;}
        static bool Virtual(string s){return !String.IsNullOrEmpty(s)&&(s.IndexOf("VIGEM",StringComparison.OrdinalIgnoreCase)>=0||s.IndexOf("ROOT\\",StringComparison.OrdinalIgnoreCase)==0||s.IndexOf("SWD\\",StringComparison.OrdinalIgnoreCase)==0);}
        internal static HideCandidate Candidate(string json){
            return SelectCandidate(ParseInventory(json));
        }
        internal static HideContainer[] ParseInventory(string json){
            // A successful CLI exit is not proof of a complete inventory (localized device text can truncate stdout).
            if(String.IsNullOrWhiteSpace(json)||!json.Trim().EndsWith("]",StringComparison.Ordinal))throw new FormatException("HidHide returned an incomplete device inventory.");
            HideContainer[] groups;
            try{groups=new JavaScriptSerializer{MaxJsonLength=16*1024*1024}.Deserialize<HideContainer[]>(json);}
            catch(ArgumentException ex){throw new FormatException("HidHide returned invalid device JSON.",ex);}
            catch(InvalidOperationException ex){throw new FormatException("HidHide returned invalid device JSON.",ex);}
            if(groups==null||groups.Any(g=>g==null||g.devices==null||g.devices.Any(d=>d==null||d.present&&String.IsNullOrWhiteSpace(d.deviceInstancePath))))throw new FormatException("HidHide returned an incomplete device inventory.");
            return groups;
        }
        internal static HideCandidate SelectCandidate(HideContainer[] groups){
            var rows=groups.Where(g=>g!=null&&g.devices!=null).SelectMany(g=>g.devices.Where(d=>d!=null&&d.present).Select(d=>new{Device=d,Name=g.friendlyName})).ToArray();
            var pads=rows.Where(x=>x.Device.gamingDevice&&DeviceId(x.Device.deviceInstancePath,"HID\\")&&!Virtual(x.Device.deviceInstancePath)&&!Virtual(x.Device.baseContainerDeviceInstancePath)).ToArray();
            var byBase=pads.GroupBy(x=>String.IsNullOrEmpty(x.Device.baseContainerDeviceInstancePath)?x.Device.deviceInstancePath:x.Device.baseContainerDeviceInstancePath,StringComparer.OrdinalIgnoreCase).ToArray();
            if(byBase.Length!=1)throw new InvalidOperationException("Оставьте подключённым только один физический геймпад. Обнаружено: "+byBase.Length);
            var selected=byBase[0];var ids=new List<string>();
            // A complete native PnP inventory lets us hide a game function, rather than a whole composite receiver.
            // Every non-game HID node and all its ancestors are protected, including unrelated keyboards/mice.
            bool nativeComplete=rows.All(r=>r.Device.nativeAncestors!=null&&r.Device.nativeAncestors.Length>0&&Same(r.Device.nativeAncestors[0],r.Device.deviceInstancePath));
            var protectedNodes=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if(nativeComplete)foreach(var row in rows.Where(r=>!r.Device.gamingDevice))
                foreach(string path in row.Device.nativeAncestors)protectedNodes.Add(path);
            foreach(var x in selected){
                var d=x.Device;
                if(protectedNodes.Contains(d.deviceInstancePath))throw new InvalidOperationException("Игровой интерфейс используется другим HID-устройством.");
                ids.Add(d.deviceInstancePath);
                if(DeviceId(d.baseContainerDeviceInstancePath,"USB\\")){
                    var other=rows.Where(r=>(Same(r.Device.baseContainerDeviceInstancePath,d.baseContainerDeviceInstancePath)||NativeHidInventory.SameContainer(r.Device.nativeContainerId,d.nativeContainerId))&&!r.Device.gamingDevice).ToArray();
                    bool shared=other.Length>0||protectedNodes.Contains(d.baseContainerDeviceInstancePath);
                    if(shared&&!nativeComplete)throw new InvalidOperationException("Геймпад использует общий USB-контейнер с другим HID-устройством. Безопасное скрытие невозможно.");
                    if(!shared)ids.Add(d.baseContainerDeviceInstancePath);
                    else{
                        PadDiagnostics.Event("shared USB parent left visible: "+d.baseContainerDeviceInstancePath+"; protected HID="+String.Join(" | ",other.Select(r=>r.Device.deviceInstancePath)));
                        // Intermediate USB game functions (IG/MI) may be isolated only if no non-game HID descends from them.
                        foreach(string path in d.nativeAncestors.TakeWhile(p=>!Same(p,d.baseContainerDeviceInstancePath))){
                            if(DeviceId(path,"USB\\")&&!Virtual(path)&&!protectedNodes.Contains(path)&&
                                (path.IndexOf("&IG_",StringComparison.OrdinalIgnoreCase)>=0||path.IndexOf("&MI_",StringComparison.OrdinalIgnoreCase)>=0))ids.Add(path);
                        }
                    }
                }
                if((DeviceId(d.xusbDeviceInstancePath,"USB\\")||DeviceId(d.xusbDeviceInstancePath,"HID\\"))&&!protectedNodes.Contains(d.xusbDeviceInstancePath))ids.Add(d.xusbDeviceInstancePath);
                if(d.nativeXusbPaths!=null)foreach(string path in d.nativeXusbPaths){
                    if(protectedNodes.Contains(path)){PadDiagnostics.Event("XUSB node left visible because it is shared: "+path);continue;}
                    if(!Virtual(path)&&(DeviceId(path,"USB\\")||DeviceId(path,"HID\\")))ids.Add(path);
                }
            }
            return new HideCandidate{Name=selected.First().Name??"Геймпад",Ids=ids.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),Links=selected.Select(x=>x.Device.symbolicLink).Where(x=>!String.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),Transport=selected.Any(x=>DeviceId(x.Device.baseContainerDeviceInstancePath,"USB\\"))?"USB/радиоприёмник":"Bluetooth/HID"};
        }
        public static HideCandidate Detect(){
            HideContainer[] groups;
            try{groups=ParseInventory(Run("--dev-all"));}
            catch(FormatException ex){
                PadDiagnostics.Event("HidHide inventory invalid ("+ex.Message+"); using native Windows HID inventory");
                groups=NativeHidInventory.Read();
                PadDiagnostics.Event("native HID inventory groups="+groups.Length+" present interfaces="+groups.Sum(g=>g.devices.Length));
            }
            var result=SelectCandidate(groups);
            PadDiagnostics.Event("candidate hide IDs: "+String.Join(" | ",result.Ids));
            return result;
        }
        static string[] Hidden(){return Entries(Run("--dev-list"),"--dev-hide");}
        static string[] Apps(){return Entries(Run("--app-list"),"--app-reg");}
        static void Save(HideJournal j){Store.Atomic(Journal,f=>{var bytes=System.Text.Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(j));f.Write(bytes,0,bytes.Length);});}
        static HideJournal Read(){
            var j=new JavaScriptSerializer().Deserialize<HideJournal>(File.ReadAllText(Journal));
            Guid guid;
            if(j==null||!Guid.TryParseExact(j.Token,"N",out guid)||j.Ids==null||j.Ids.Length==0||j.Ids.Length>32||j.Ids.Any(x=>!DeviceId(x,"HID\\")&&!DeviceId(x,"USB\\"))||j.Ids.Any(Virtual)||String.IsNullOrEmpty(j.App)||!Path.IsPathRooted(j.App)||!j.App.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))throw new InvalidOperationException("Недействительный журнал восстановления.");
            return j;
        }
        static T Locked<T>(Func<T> action){
            using(var m=new Mutex(false,@"Local\GameSwitch_Isolation_Config")){
                bool acquired=false;try{try{acquired=m.WaitOne(30000);}catch(AbandonedMutexException){acquired=true;}if(!acquired)throw new TimeoutException("Восстановление уже выполняется.");return action();}finally{if(acquired)m.ReleaseMutex();}
            }
        }
        public static void Begin(HideCandidate c){
            Locked(()=>{
                if(Pending)throw new InvalidOperationException("Сначала восстановите обычное управление.");
                if(Run("--cloak-state")!="--cloak-off"||Run("--inv-state")!="--inv-off"||Hidden().Length!=0)throw new InvalidOperationException("Уже существует другая конфигурация изоляции. GameSwitch её не изменит.");
                string app=Application.ExecutablePath;var apps=Apps();
                if(apps.Any(x=>!Same(x,app)&&!Same(x,Cli)))throw new InvalidOperationException("Обнаружена конфигурация другого приложения. GameSwitch её не изменит.");
                var now=Detect();if(!new HashSet<string>(c.Ids,StringComparer.OrdinalIgnoreCase).SetEquals(now.Ids))throw new InvalidOperationException("Подключённые устройства изменились. Повторите.");
                var j=new HideJournal{Token=Guid.NewGuid().ToString("N"),App=app,AddApp=!Contains(apps,app),Ids=c.Ids};Save(j);
                // The same executable acts as a watchdog; it is started before any hide operation.
                using(var ready=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\GameSwitch_Isolation_"+j.Token))
                using(var parent=Process.GetCurrentProcess())
                using(var child=Process.Start(new ProcessStartInfo(app,"--isolation-watch "+parent.Id+" "+parent.StartTime.ToUniversalTime().Ticks+" "+j.Token){UseShellExecute=false,CreateNoWindow=true})){
                    if(child==null||!ready.WaitOne(5000)||child.HasExited)throw new InvalidOperationException("Не запущено аварийное восстановление.");
                    string args=(j.AddApp?"--app-reg "+Quote(app)+" ":"")+String.Join(" ",j.Ids.Select(x=>"--dev-hide "+Quote(x)).ToArray())+" --cloak-on";
                    Run(args);
                    if(Run("--cloak-state")!="--cloak-on"||!j.Ids.All(x=>Contains(Hidden(),x))||!Contains(Apps(),app))throw new InvalidOperationException("Не удалось подтвердить изоляцию.");
                }return true;
            });
        }
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
        static extern uint CM_Locate_DevNode(out uint node,string id,uint flags);
        internal static bool AllNodesAbsent(HideCandidate candidate){
            if(candidate==null||candidate.Ids==null||candidate.Ids.Length==0)throw new InvalidOperationException("Неизвестны исходные игровые интерфейсы.");
            bool absent=true;
            foreach(string id in candidate.Ids){
                uint node;uint result=CM_Locate_DevNode(out node,id,0);
                if(result==0)absent=false;
                else if(result!=0x0d)throw new InvalidOperationException("Windows: не удалось проверить наличие игрового интерфейса ("+result+").");
            }
            return absent;
        }
        public static HideCandidate VerifyRetained(HideCandidate expected){
            return Locked(()=>{
                if(!Pending)throw new InvalidOperationException("Журнал изоляции отсутствует.");
                var j=Read();var now=Detect();
                if(!PadBridge.SameReconnectCandidate(expected,now)||!new HashSet<string>(j.Ids,StringComparer.OrdinalIgnoreCase).SetEquals(now.Ids))
                    throw new InvalidOperationException("Подключён другой контроллер или изменились игровые интерфейсы.");
                if(!Same(j.App,Application.ExecutablePath)||Run("--cloak-state")!="--cloak-on"||Run("--inv-state")!="--inv-off"||
                    !new HashSet<string>(j.Ids,StringComparer.OrdinalIgnoreCase).SetEquals(Hidden())||!Contains(Apps(),j.App))
                    throw new InvalidOperationException("Сохранённая изоляция больше не подтверждается.");
                return now;
            });
        }
        public static bool Restore(string token=null){
            return Locked(()=>{
                if(!Pending)return true;var j=Read();if(token!=null&&!Same(j.Token,token))return true;
                var hidden=Hidden();var remaining=hidden.Where(x=>!Contains(j.Ids,x)).ToArray();
                var args=new List<string>();
                foreach(string id in j.Ids.Where(x=>Contains(hidden,x)))args.Add("--dev-unhide "+Quote(id));
                if(remaining.Length==0)args.Add("--cloak-off");
                if(j.AddApp&&Contains(Apps(),j.App))args.Add("--app-unreg "+Quote(j.App));
                if(args.Count!=0)Run(String.Join(" ",args.ToArray()));
                if(Hidden().Any(x=>Contains(j.Ids,x))||remaining.Length==0&&Run("--cloak-state")!="--cloak-off"||j.AddApp&&Contains(Apps(),j.App))throw new InvalidOperationException("Не удалось подтвердить восстановление.");
                File.Delete(Journal);Store.Log("Isolation restored");return true;
            });
        }
        public static void RecoverStartup(){if(Pending)try{Restore();}catch(Exception ex){Store.Log("Isolation recovery: "+ex);MessageBox.Show("Не удалось восстановить геймпад: "+ex.Message+"\nПовторите в настройках изоляции.","GameSwitch",MessageBoxButtons.OK,MessageBoxIcon.Warning);}}
        public static void Watch(string[] args){
            int pid;long ticks;Guid token;
            if(args.Length!=4||!Int32.TryParse(args[1],out pid)||!Int64.TryParse(args[2],out ticks)||!Guid.TryParseExact(args[3],"N",out token))return;
            try{
                if(!Pending||!Same(Read().Token,args[3]))return;
                try{using(var p=Process.GetProcessById(pid)){
                    if(p.StartTime.ToUniversalTime().Ticks==ticks){using(var ready=EventWaitHandle.OpenExisting(@"Local\GameSwitch_Isolation_"+args[3]))ready.Set();p.WaitForExit();}
                }}catch(ArgumentException){}
                Restore(args[3]);
            }catch(Exception ex){Store.Log("Isolation watchdog: "+ex);}
        }
        static int Setup(string name,string url,string expected){
            Directory.CreateDirectory(Root);string work=Path.Combine(Root,"setup-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(work);
            try{
                string exe=Path.Combine(work,name+".exe");
                using(var client=new WebClient()){ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;client.DownloadFile(url,exe);}
                string hash;using(var file=File.OpenRead(exe))using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","");
                if(!Same(hash,expected))throw new InvalidOperationException("Контрольная сумма "+name+" не совпала. Установка отменена.");
                using(var p=Process.Start(new ProcessStartInfo(exe,"/exenoui /qn /norestart"){UseShellExecute=true,Verb="runas",WorkingDirectory=work})){
                    if(p==null)throw new InvalidOperationException("Не удалось открыть установщик.");
                    p.WaitForExit();int exit=p.ExitCode;
                    if(exit!=0&&exit!=3010&&exit!=1641)throw new InvalidOperationException(name+": код установки "+exit);
                    File.WriteAllText(Mark(name),"installed");return exit;
                }
            }finally{try{Directory.Delete(work,true);}catch{}}
        }
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
        public sealed class HidProbeRequest {public string[] Links {get;set;} public bool Hidden {get;set;}}
        public static void VerifySonyAccess(HideCandidate candidate,bool hidden){
            if(candidate.Links==null||candidate.Links.Length==0)throw new InvalidOperationException("Не найден интерфейс HID для проверки PlayStation.");
            VerifyProbe(new HidProbeRequest{Links=candidate.Links,Hidden=hidden});
        }
        public static void VerifyXInputHidden(){VerifyProbe(null);}
        public static void VerifyVirtualNeutral(){VerifyProbe(null,true);}
        static void VerifyProbe(HidProbeRequest request,bool virtualNeutral=false){
            Directory.CreateDirectory(Root);var dir=Path.Combine(Root,"probe-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
            try{
                string exe=Path.Combine(dir,"GameSwitch-probe.exe");File.Copy(Application.ExecutablePath,exe);
                if(request!=null)File.WriteAllText(Path.Combine(dir,"probe-hid.json"),new JavaScriptSerializer().Serialize(request));
                if(virtualNeutral)File.WriteAllText(Path.Combine(dir,"probe-virtual-neutral.txt"),"verify");
                using(var p=Process.Start(new ProcessStartInfo(exe,"--isolation-probe"){UseShellExecute=false,CreateNoWindow=true})){
                    if(p==null)throw new InvalidOperationException("Не удалось проверить изоляцию.");
                    if(!p.WaitForExit(10000)){try{p.Kill();}catch{}throw new TimeoutException("Проверка изоляции не ответила.");}
                    string result=Path.Combine(dir,"probe-result.txt");
                    if(File.Exists(result))PadDiagnostics.Event("public XInput sample: "+File.ReadAllText(result));
                    PadDiagnostics.Event("independent probe "+(virtualNeutral?"virtual neutral":request==null?"XInput hidden":"HID hidden="+request.Hidden)+" exit="+p.ExitCode);
                    if(p.ExitCode!=0)throw new InvalidOperationException(virtualNeutral?"Обычные приложения не подтвердили единственный нейтральный виртуальный XInput.":request==null?"Физический XInput всё ещё виден обычным приложениям. Изоляция отменена.":"Проверка доступа к физическому HID не пройдена. Код: "+p.ExitCode);
                }
            }finally{try{Directory.Delete(dir,true);}catch{}}
        }
        public static int Probe(){
            try{
                if(File.Exists(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath),"probe-virtual-neutral.txt"))){
                    string detail="not sampled";int consecutive=0;
                    for(int attempt=0;attempt<60;attempt++){
                        if(PadBridge.ExactlyOneNeutral(out detail))consecutive++;else consecutive=0;
                        if(consecutive>=3)break;
                        Thread.Sleep(25);
                    }
                    File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.ExecutablePath),"probe-result.txt"),detail+"; stable samples="+consecutive);
                    return consecutive>=3?0:8;
                }
                string file=Path.Combine(Path.GetDirectoryName(Application.ExecutablePath),"probe-hid.json");
                if(!File.Exists(file))return PadBridge.SingleXInput()<0?0:1;
                var r=new JavaScriptSerializer().Deserialize<HidProbeRequest>(File.ReadAllText(file));
                if(r==null||r.Links==null||r.Links.Length==0||r.Links.Length>32)return 3;
                foreach(string link in r.Links){
                    if(String.IsNullOrEmpty(link)||!link.StartsWith(@"\\?\HID#",StringComparison.OrdinalIgnoreCase))return 4;
                    using(var h=CreateFile(link,0x80000000,3,IntPtr.Zero,3,0,IntPtr.Zero)){
                        int error=Marshal.GetLastWin32Error();
                        if(r.Hidden){if(!h.IsInvalid)return 5;if(error!=5)return 6;}
                        else if(h.IsInvalid)return 7;
                    }
                }return 0;
            }catch{return 2;}
        }
        public static void Install(){
            if(!ServiceExists("ViGEmBus"))Setup("ViGEmBus","https://github.com/nefarius/ViGEmBus/releases/download/v1.22.0/ViGEmBus_1.22.0_x64_x86_arm64.exe","89220A7865076B342892F98865F3499FB7C4CFD673159E89D352C360FD014C6A");
            if(!ServiceExists("HidHide")&&!File.Exists(Cli))Setup("HidHide","https://github.com/nefarius/HidHide/releases/download/v1.5.230.0/HidHide_1.5.230_x64.exe","F4BBBCB82E6258641B887C74BC81C4C5F66E4AA811808DFC304347687B7605F6");
        }
        static string Product(string name,string version){
            using(var root=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")){
                if(root==null)return null;foreach(string key in root.GetSubKeyNames()){
                    Guid id;if(!Guid.TryParse(key,out id))continue;
                    using(var sub=root.OpenSubKey(key)){
                        if(sub==null)continue;string title=sub.GetValue("DisplayName","") as string,pub=sub.GetValue("Publisher","") as string,ver=sub.GetValue("DisplayVersion","") as string;
                        if(!String.IsNullOrEmpty(title)&&title.StartsWith(name,StringComparison.OrdinalIgnoreCase)&&!String.IsNullOrEmpty(pub)&&pub.IndexOf("Nefarius",StringComparison.OrdinalIgnoreCase)>=0&&ver!=null&&(ver==version||ver==version+".0")&&Convert.ToString(sub.GetValue("WindowsInstaller","0"))=="1")return id.ToString("B");
                    }
                }
            }return null;
        }
        public static void RemoveInstalled(){
            if(Pending)throw new InvalidOperationException("Сначала выключите изоляцию.");
            if(File.Exists(Cli)&&(Hidden().Length!=0||Run("--cloak-state")!="--cloak-off"))throw new InvalidOperationException("Есть активная конфигурация другого приложения. Удаление отменено.");
            foreach(var pair in new[]{new[]{"HidHide","HidHide","1.5.230"},new[]{"ViGEmBus","ViGEm Bus","1.22.0"}}){
                if(!File.Exists(Mark(pair[0])))continue;
                string product=Product(pair[1],pair[2]);if(product==null&&pair[0]=="ViGEmBus")product=Product("ViGEmBus",pair[2]);
                if(product==null)throw new InvalidOperationException("Не удалось безопасно определить пакет "+pair[0]+". Не удалён.");
                using(var p=Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"msiexec.exe"),"/x "+product+" /qn /norestart"){UseShellExecute=true,Verb="runas"})){
                    if(p==null)throw new InvalidOperationException("Не удалось открыть удаление.");
                    p.WaitForExit();if(p.ExitCode!=0&&p.ExitCode!=3010&&p.ExitCode!=1641)throw new InvalidOperationException("Удаление: "+p.ExitCode);
                }File.Delete(Mark(pair[0]));
            }
        }
    }
}


