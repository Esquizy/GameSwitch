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
            if(bridge!=null){var previous=bridge;bridge=null;try{previous.Dispose();}catch(Exception ex){Store.Log("Bridge dispose: "+ex);}}
            if(controllers!=null)controllers.ExcludedXInputIndex=-1;
            if(IsolationSystem.Pending)try{IsolationSystem.Restore();}catch(Exception ex){Store.Log("Isolation restore failed: "+ex);if(!IsDisposed)Report("Не удалось восстановить геймпад. Повторите в настройках изоляции.",true);}
            Store.Log("DEV isolation stopped");
        }
        void MuteIsolation(bool value){if(bridge!=null)bridge.Mute(value);}
        void ShowIsolationSettings(){
            if(!VersionInfo.IsDev||busy||controllers==null)return;
            using(var f=new Form{Text="GameSwitch · Изоляция DEV",StartPosition=FormStartPosition.CenterScreen,ClientSize=new Size(650,445),FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=Theme.Bg,ForeColor=Theme.Ink}){
                var flow=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.TopDown,WrapContents=false,Padding=new Padding(20),AutoScroll=true};f.Controls.Add(flow);
                flow.Controls.Add(Theme.Label("Изоляция геймпада",18,true));
                var desc=Theme.Label("Быстрое меню управляет режимами, не передавая нажатия в Steam. Все системные компоненты настраиваются здесь; обычные режимы работают и без них.",10);desc.MaximumSize=new Size(590,0);flow.Controls.Add(desc);
                var hint=Theme.Label("DEV · Один подключённый геймпад. Первый запуск требует установки двух системных драйверов и перезагрузки. Вибрация и дополнительные функции PlayStation пока не передаются.",10,false,Theme.Warn);hint.MaximumSize=new Size(590,0);flow.Controls.Add(hint);
                var status=Theme.Label("",10,true);status.MaximumSize=new Size(590,0);flow.Controls.Add(status);
                var start=Theme.Button("Включить изоляцию",true);start.Width=260;flow.Controls.Add(start);
                var end=Theme.Button("Выключить / восстановить");end.Width=260;flow.Controls.Add(end);
                var remove=Theme.Button("Удалить установленные компоненты");remove.Width=325;flow.Controls.Add(remove);
                var close=Theme.Button("Закрыть");close.Width=150;close.Click+=(s,e)=>f.Close();flow.Controls.Add(close);
                bool working=false,reboot=false;
                Action refreshStatus=()=>{
                    if(!working)status.Text=bridge!=null?bridge.Failure??"Изоляция включена":IsolationSystem.Pending?"Требуется восстановление":reboot?"Перезагрузите компьютер":IsolationSystem.DriversReady?"Изоляция выключена":"Компоненты ещё не установлены";
                    start.Text=IsolationSystem.DriversReady?"Включить изоляцию":"Установить компоненты";
                    start.Enabled=!working&&!reboot&&bridge==null&&!IsolationSystem.Pending;
                    end.Enabled=!working&&(bridge!=null||IsolationSystem.Pending);
                    remove.Enabled=!working&&!reboot&&bridge==null&&!IsolationSystem.Pending&&IsolationSystem.OwnDrivers;
                    close.Enabled=!working;
                };
                f.FormClosing+=(s,e)=>{if(working)e.Cancel=true;};
                start.Click+=async(s,e)=>{
                    working=true;refreshStatus();
                    try{
                        if(!IsolationSystem.DriversReady){
                            if(MessageBox.Show(f,"Для изоляции GameSwitch установит два подписанных системных компонента: HidHide 1.5.230 и ViGEmBus 1.22.0 (проект больше не поддерживается). Потребуются права администратора и перезагрузка. Продолжить?","Установка компонентов",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                            status.Text="Загрузка и установка системных компонентов…";
                            await System.Threading.Tasks.Task.Run(()=>IsolationSystem.Install());reboot=true;
                            MessageBox.Show(f,"Перезагрузите компьютер, затем откройте GameSwitch и включите изоляцию. Настраивать сторонние программы не нужно.","GameSwitch");
                            return;
                        }
                        status.Text="Поиск физического геймпада…";
                        var candidate=await System.Threading.Tasks.Task.Run(()=>IsolationSystem.Detect());
                        int before=PadBridge.SingleXInput();
                        if(before<0&&(lastSony==IntPtr.Zero||(DateTime.UtcNow-lastSonyTime).TotalSeconds>=10))throw new InvalidOperationException("Нажмите кнопку на геймпаде и повторите.");
                        if(MessageBox.Show(f,"Обнаружен: "+candidate.Name+"\n\nGameSwitch временно скроет этот контроллер от других приложений и создаст виртуальный. Продолжить?","Изоляция геймпада",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
                        status.Text="Настройка изоляции…";await System.Threading.Tasks.Task.Run(()=>IsolationSystem.Begin(candidate));
                        lastSony=IntPtr.Zero;
                        if(MessageBox.Show(f,"Переподключите радиоприёмник или кабель геймпада (для Bluetooth — отключите и подключите геймпад). Нажмите любую кнопку на нём, затем нажмите OK мышью. Отмена вернёт обычное управление.","Переподключите геймпад",MessageBoxButtons.OKCancel,MessageBoxIcon.Information)!=DialogResult.OK){StopIsolation();return;}
                        int physical=PadBridge.SingleXInput();IntPtr sony=IntPtr.Zero;
                        if(physical<0&&(DateTime.UtcNow-lastSonyTime).TotalSeconds<10)sony=lastSony;
                        if(before>=0){if(physical<0)throw new InvalidOperationException("Физический XInput не обнаружен после переподключения.");status.Text="Проверка скрытия физического контроллера…";await System.Threading.Tasks.Task.Run(()=>IsolationSystem.VerifyXInputHidden());}
                        bridge=new PadBridge(physical,sony,lastSonyReport);controllers.ExcludedXInputIndex=bridge.VirtualSlot;controllers.Reset();
                        Store.Log("DEV managed isolation enabled; virtual slot "+bridge.VirtualSlot+" physical "+physical);
                    }catch(Exception ex){StopIsolation();Store.Log("DEV managed isolation failed: "+ex);MessageBox.Show(f,ex.Message,"Изоляция DEV",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
                    finally{working=false;refreshStatus();}
                };
                end.Click+=(s,e)=>{StopIsolation();refreshStatus();};
                remove.Click+=async(s,e)=>{
                    if(MessageBox.Show(f,"Удалить только системные компоненты, установленные GameSwitch? Другие приложения могут также использовать эти драйверы. Может понадобиться перезагрузка.","Удаление компонентов",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
                    working=true;refreshStatus();status.Text="Удаление компонентов…";
                    try{await System.Threading.Tasks.Task.Run(()=>IsolationSystem.RemoveInstalled());reboot=true;MessageBox.Show(f,"Удаление завершено. Перезагрузите компьютер.","GameSwitch");}catch(Exception ex){MessageBox.Show(f,ex.Message,"GameSwitch",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
                    finally{working=false;refreshStatus();}
                };
                using(var t=new System.Windows.Forms.Timer{Interval=500}){t.Tick+=(s,e)=>refreshStatus();refreshStatus();t.Start();f.ShowDialog(this);}
            }
        }
    }
}
