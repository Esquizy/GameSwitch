using System;
using System.IO;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace GameSwitch {
    [StructLayout(LayoutKind.Sequential)] internal struct PadReport {
        public ushort Buttons; public byte LT,RT; public short LX,LY,RX,RY;
        public bool Neutral {get{return Buttons==0&&LT<20&&RT<20&&Math.Abs((int)LX)<8000&&Math.Abs((int)LY)<8000&&Math.Abs((int)RX)<8000&&Math.Abs((int)RY)<8000;}}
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
        public void Dispose(){
            if(added){try{Send(new PadReport());}catch{}try{remove(client,target);}catch{}added=false;}
            if(target!=IntPtr.Zero){freeTarget(target);target=IntPtr.Zero;}
            if(connected){disconnect(client);connected=false;}
            if(client!=IntPtr.Zero){freeClient(client);client=IntPtr.Zero;}
            if(lib!=IntPtr.Zero){FreeLibrary(lib);lib=IntPtr.Zero;}
            if(folder!=null)try{Directory.Delete(folder,true);}catch{}
        }
    }
    internal sealed class PadBridge : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct XState {public uint Packet;public PadReport Report;}
        [DllImport("xinput1_4.dll")] static extern uint XInputGetState(uint index,out XState state);
        readonly object sync=new object();readonly IsolationGate gate=new IsolationGate();
        VirtualPad pad;Thread worker;bool stop;string failure;
        readonly int physical;readonly IntPtr sony;PadReport latest;long last;
        public static int SingleXInput(){int slot=-1;for(uint i=0;i<4;i++){XState x;if(XInputGetState(i,out x)==0){if(slot>=0)throw new InvalidOperationException("Оставьте подключённым только один физический XInput-геймпад.");slot=(int)i;}}return slot;}
        public int VirtualSlot {get{return pad.Slot;}}
        public string Failure {get{lock(sync)return failure;}}
        public PadBridge(int slot,IntPtr sonyHandle,PadReport report){
            if(slot<0&&sonyHandle==IntPtr.Zero)throw new InvalidOperationException("Нажмите кнопку на подключённом геймпаде и повторите.");
            physical=slot;sony=sonyHandle;latest=report;last=Stopwatch.GetTimestamp();
            pad=new VirtualPad();if(slot==pad.Slot){pad.Dispose();throw new InvalidOperationException("Конфликт физического и виртуального слотов.");}
            worker=new Thread(Run){IsBackground=true,Name="GameSwitch virtual pad"};worker.Start();
        }
        public void Raw(IntPtr handle,PadReport report){if(handle!=sony||physical>=0)return;lock(sync){latest=report;last=Stopwatch.GetTimestamp();}}
        public void Removed(IntPtr handle){if(physical<0&&handle==sony)lock(sync){last=0;failure="PlayStation отключён. Перезапустите изоляцию.";}}
        public void Mute(bool yes){lock(sync){gate.SetMuted(yes);try{pad.Send(new PadReport());}catch(Exception ex){failure=ex.Message;}}}
        void Run(){
            while(true){
                lock(sync){
                    if(stop)return;
                    try{
                        PadReport value=new PadReport();
                        if(failure==null){
                            if(physical>=0){XState x;if(XInputGetState((uint)physical,out x)!=0)failure="XInput отключён. Перезапустите изоляцию.";else value=x.Report;}
                            else if(last!=0&&(Stopwatch.GetTimestamp()-last)*1000.0/Stopwatch.Frequency<300)value=latest;
                        }
                        pad.Send(failure==null?gate.Filter(value):new PadReport());
                    }catch(Exception ex){failure=ex.Message;try{pad.Send(new PadReport());}catch{}return;}
                }
                Thread.Sleep(4);
            }
        }
        public void Dispose(){lock(sync){stop=true;}worker.Join();lock(sync){pad.Dispose();}}
    }
    internal sealed partial class MainForm {
        PadBridge bridge;IntPtr lastSony;PadReport lastSonyReport;DateTime lastSonyTime;
        void ObserveSony(IntPtr handle,string device,byte[] bytes){
            PadReport value;if(!PadReport.Sony(device,bytes,out value))return;
            lastSony=handle;lastSonyReport=value;lastSonyTime=DateTime.UtcNow;
            if(bridge!=null)bridge.Raw(handle,value);
        }
        void StopIsolation(){
            if(bridge==null)return;var previous=bridge;bridge=null;
            previous.Dispose();if(controllers!=null)controllers.ExcludedXInputIndex=-1;
            Store.Log("DEV isolation stopped");
        }
        void MuteIsolation(bool value){if(bridge!=null)bridge.Mute(value);}
        void ShowIsolationSettings(){
            if(!VersionInfo.IsDev||busy||controllers==null)return;
            using(var f=new Form{Text="GameSwitch · Изоляция DEV",StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(650,520),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Theme.Bg,ForeColor=Theme.Ink}){
                var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(20),AutoScroll=true};f.Controls.Add(flow);
                flow.Controls.Add(Theme.Label("Изоляция геймпада",18,true));
                var desc=Theme.Label("Эксперимент: Steam получает ввод виртуального Xbox, пока быстрое меню закрыто. Нужны отдельно установленные ViGEmBus и HidHide. GameSwitch не меняет настройки драйверов.",10);desc.MaximumSize=new Size(590,0);flow.Controls.Add(desc);
                var hint=Theme.Label("В HidHide добавьте текущий GameSwitch.exe в Applications, затем скройте ТОЛЬКО физический геймпад (не виртуальный), включите hiding и переподключите контроллер. Если программа закрыта или произошёл сбой, отключите hiding в HidHide вручную. Не скрывайте клавиатуру или мышь. Оставьте подключённым один геймпад.",10,false,Theme.Warn);hint.MaximumSize=new Size(590,0);flow.Controls.Add(hint);
                var link=Theme.Button("Инструкция и драйверы");link.Width=210;link.Click+=(s,e)=>{try{Process.Start("https://github.com/Esquizy/GameSwitch/tree/dev#изоляция-геймпада-dev");}catch{}};flow.Controls.Add(link);
                var status=Theme.Label("",10,true);status.MaximumSize=new Size(590,0);flow.Controls.Add(status);
                var confirm=new CheckBox{Text="HidHide настроен; понимаю, как отключить скрытие",ForeColor=Theme.Ink,AutoSize=true};flow.Controls.Add(confirm);
                var start=Theme.Button("Запустить изоляцию",true);start.Width=250;flow.Controls.Add(start);
                var end=Theme.Button("Остановить изоляцию");end.Width=250;flow.Controls.Add(end);
                var close=Theme.Button("Закрыть");close.Width=150;close.Click+=(s,e)=>f.Close();flow.Controls.Add(close);
                Action refreshStatus=()=>{status.Text=bridge==null?"Выключено":bridge.Failure??"Виртуальный Xbox подключён · слот "+(bridge.VirtualSlot+1);start.Enabled=bridge==null&&confirm.Checked;end.Enabled=bridge!=null;};
                confirm.CheckedChanged+=(s,e)=>refreshStatus();
                start.Click+=(s,e)=>{
                    try{
                        int physical=PadBridge.SingleXInput();IntPtr sony=IntPtr.Zero;
                        if(physical<0&&(DateTime.UtcNow-lastSonyTime).TotalSeconds<10)sony=lastSony;
                        bridge=new PadBridge(physical,sony,lastSonyReport);controllers.ExcludedXInputIndex=bridge.VirtualSlot;controllers.Reset();
                        Store.Log("DEV isolation enabled; virtual slot "+bridge.VirtualSlot+" physical "+physical);
                    }catch(Exception ex){Store.Log("DEV isolation failed: "+ex);MessageBox.Show(f,ex.Message,"Изоляция DEV",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
                    refreshStatus();
                };
                end.Click+=(s,e)=>{StopIsolation();refreshStatus();MessageBox.Show(f,"Если физический геймпад скрыт в HidHide, снимите скрытие перед обычной игрой.","Изоляция DEV");};
                using(var t=new System.Windows.Forms.Timer{Interval=500}){t.Tick+=(s,e)=>refreshStatus();refreshStatus();t.Start();f.ShowDialog(this);}
            }
        }
    }
}
