using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace GameSwitch {
    internal static class SelfTests {
        static void Assert(bool ok,string name){if(!ok)throw new Exception("Test failed: "+name);}
        static ScreenTarget Target(int id,int[] sources){
            var t=new ScreenTarget{Name="Test "+id,Id=null};
            foreach(var source in sources){var path=new byte[DisplayProfile.PathSize];Buffer.BlockCopy(BitConverter.GetBytes(source),0,path,8,4);Buffer.BlockCopy(BitConverter.GetBytes(id),0,path,28,4);t.Id=BitConverter.ToString(path,20,12);t.Routes.Add(path);}
            return t;
        }
        static void TestDropDown(){
            using(var host=new Form{ShowInTaskbar=false,Width=320,Height=180})
            using(var combo=new DarkCombo()){
                combo.Items.Add("first");combo.Items.Add("second");combo.SelectedIndex=0;
                host.Controls.Add(combo);host.Show();
                var menu=combo.Open();Assert(menu!=null,"dropdown opens");
                bool aliveAtClose=false;menu.Closed+=(sender,args)=>aliveAtClose=!menu.IsDisposed;
                menu.Items[1].PerformClick();menu.Close();
                Assert(aliveAtClose&&!menu.IsDisposed&&combo.SelectedIndex==0,"dropdown survives close and defers selection");
                Application.DoEvents();Assert(combo.SelectedIndex==1,"deferred selection");
                var again=combo.Open();Assert(Object.ReferenceEquals(menu,again)&&!again.IsDisposed,"popup reused");
                again.Close();combo.Dispose();Assert(menu.IsDisposed,"popup disposed with owner");
                host.Close();
            }
        }
        static void TestFeedbackHeader(){
            int feedbackClicks=0,refreshClicks=0;
            using(var host=new Form{ShowInTaskbar=false,ClientSize=new System.Drawing.Size(1100,69)})
            using(var state=new Panel{Dock=DockStyle.Fill})
            using(var refresh=Theme.Button("Обновить экраны"))
            using(var header=MainForm.BuildHomeHeader(state,refresh,()=>feedbackClicks++)){
                refresh.Click+=(s,e)=>refreshClicks++;
                host.Controls.Add(header);host.Show();
                var feedback=(Button)header.Controls["FeedbackButton"];
                Assert(feedback!=null&&feedback.Text=="Обратная связь","feedback button exists");
                Assert(feedback.BackColor.R>feedback.BackColor.G*2,"feedback button is red");
                Uri address;Assert(Uri.TryCreate(MainForm.FeedbackUrl,UriKind.Absolute,out address)&&address.Scheme=="https"&&address.Host=="docs.google.com"&&address.AbsolutePath.EndsWith("/viewform"),"feedback opens Google respondent form");
                foreach(int width in new[]{1100,680,660,1100}){
                    host.ClientSize=new System.Drawing.Size(width,69);Application.DoEvents();header.PerformLayout();
                    Assert(header.ClientRectangle.Contains(feedback.Bounds)&&header.ClientRectangle.Contains(refresh.Bounds)&&!feedback.Bounds.IntersectsWith(refresh.Bounds),"feedback and refresh fit at "+width);
                    Assert(feedback.Visible&&feedback.Width>=TextRenderer.MeasureText(feedback.Text,feedback.Font).Width+16&&refresh.Width>=TextRenderer.MeasureText(refresh.Text,refresh.Font).Width+16,"header action labels fit at "+width);
                }
                feedback.PerformClick();refresh.PerformClick();Assert(feedbackClicks==1&&refreshClicks==1,"independent feedback and refresh callbacks");
                host.Close();
            }
        }
        static void TestUpdateNavigation(){
            int clicks=0;
            using(var host=new Form{ShowInTaskbar=false,ClientSize=new System.Drawing.Size(1100,100)})
            using(var strip=new NavigationStrip(Theme.Button("Режимы"),Theme.Button("Настройки"),Theme.Button("Что нового"),()=>clicks++)){
                host.Controls.Add(strip);host.Show();
                strip.SetNotice("0.2.1-dev.99",true,true);
                foreach(int width in new[]{1100,960,680,520,1100}){
                    host.ClientSize=new System.Drawing.Size(width,46);Application.DoEvents();strip.PerformLayout();
                    var b=strip.UpdateButton;Assert(b.Visible&&b.Width>=TextRenderer.MeasureText("Обновить",b.Font).Width+16&&b.Height>0&&strip.ClientRectangle.Contains(b.Bounds),"update button entirely in viewport at "+width);
                    foreach(Control control in strip.Controls)if(control!=b)Assert(!b.Bounds.IntersectsWith(control.Bounds),"update button does not overlap tabs at "+width);
                }
                strip.UpdateButton.PerformClick();Assert(clicks==1,"update button invokes installer");
                strip.SetNotice(null,false,true);Assert(!strip.UpdateButton.Visible,"hide update notice when current");
                strip.SetNotice("0.2.2",true,false);Assert(strip.UpdateButton.Visible&&!strip.UpdateButton.Enabled,"show unavailable action while busy");
                host.Close();
            }
        }
        static void TestTrayLaunch(bool openLater){
            using(var host=new Form{ShowInTaskbar=false,Width=320,Height=180})
            using(var timeout=new Timer{Interval=3000}){
                bool initialized=false,wasHidden=false,opened=false,timedOut=false;
                int visibleCount=0;
                host.VisibleChanged+=(s,e)=>{if(host.Visible)visibleCount++;};
                var handle=host.Handle;
                host.BeginInvoke(new Action(()=>{
                    initialized=true;wasHidden=!host.Visible&&visibleCount==0;
                    if(openLater){host.Show();opened=host.Visible;host.Hide();}
                    host.Close();
                }));
                timeout.Tick+=(s,e)=>{timedOut=true;timeout.Stop();Application.ExitThread();};
                timeout.Start();
                Program.RunWindow(host,true);
                timeout.Stop();
                Assert(!timedOut&&initialized&&wasHidden,"tray initializes without a visible window");
                Assert(openLater?opened&&visibleCount==1:visibleCount==0,"tray permits explicit open, and exits while hidden");
            }
        }
        public static int Run(){
            try{
                var initialNow=new DateTime(2026,1,1);
                var initialGate=new InitialReconnectGate(initialNow);
                Assert(!initialGate.Ready(false,true),"initial reconnect refuses already-present pad");
                Assert(!initialGate.Ready(false,false),"XInput sleep without PnP removal is insufficient");
                Assert(!initialGate.Ready(false,true),"return without physical removal refused");
                Assert(!initialGate.Ready(true,false),"actual interface removal starts wait");
                Assert(!initialGate.Ready(false,false),"return without physical input refused");
                Assert(initialGate.Ready(false,true),"detected physical reconnect can be independently verified");
                Assert(!initialGate.Expired(initialNow.AddSeconds(44))&&initialGate.Expired(initialNow.AddSeconds(45)),"initial wait bounded to 45 seconds");
                Assert(VersionInfo.ControllerIsolation,"controller isolation enabled in both release channels");
                // Reconnect is allowed only after the physical source disappears, with the
                // known virtual device still present; ambiguous or unknown slots fail closed.
                Assert(PadBridge.OnlyVirtualRemains(new Dictionary<int,string>{{3,"virtual"}},"virtual"),"reconnect after physical disconnect");
                Assert(!PadBridge.OnlyVirtualRemains(new Dictionary<int,string>{{0,"physical"},{1,"virtual"}},"virtual"),"no reconnect for slot reorder");
                Assert(!PadBridge.OnlyVirtualRemains(new Dictionary<int,string>{{1,"other"}},"virtual"),"no reconnect for unknown remaining controller");
                Assert(!PadBridge.OnlyVirtualRemains(new Dictionary<int,string>(), "virtual"),"no reconnect for vanished virtual controller");
                var originalPad=new HideCandidate{Ids=new[]{@"HID\VID_1234&PID_5678\a",@"USB\VID_1234&PID_5678\b"}};
                Assert(PadBridge.SameReconnectCandidate(originalPad,new HideCandidate{Ids=new[]{@"usb\vid_1234&pid_5678\B",@"hid\vid_1234&pid_5678\A"}}),"same reconnect identity regardless of ID order/case");
                Assert(!PadBridge.SameReconnectCandidate(originalPad,new HideCandidate{Ids=new[]{@"HID\VID_1234&PID_5678\different"}}),"different physical reconnect rejected");
                // Regression: HidHide 1.5.230 on localized Windows can exit successfully with a cut-off JSON string.
                bool truncated=false;try{IsolationSystem.ParseInventory("[{\"friendlyName\":\"Actions DP-HS-1015\",\"devices\":[{\"description\":\"HID-");}catch(FormatException){truncated=true;}
                Assert(truncated,"truncated HidHide inventory rejected without using partial rows");
                Assert(NativeHidInventory.IsGaming(new[]{"HID_DEVICE_UP:0001_U:0005"})&&NativeHidInventory.IsGaming(new[]{"HID_DEVICE_UP:0001_U:0004"})&&!NativeHidInventory.IsGaming(new[]{"HID_DEVICE_SYSTEM_KEYBOARD","HID_DEVICE_UP:000C_U:0001"}),"native HID usage classification independent of locale");
                var usbBase=@"USB\VID_1234&PID_5678\1";
                Assert(NativeHidInventory.PhysicalBase(new[]{@"HID\VID_1234&PID_5678&MI_00\1",@"USB\VID_1234&PID_5678&MI_00\1",usbBase,@"USB\VID_FFFF&PID_FFFF\HUB"})==usbBase,"native composite receiver grouping");
                var vaderBase=@"USB\VID_37D7&PID_2401\RECEIVER";
                var vaderFunction=@"USB\VID_37D7&PID_2401&IG_00\INSTANCE";
                Assert(NativeHidInventory.PhysicalBase(new[]{@"HID\VID_37D7&PID_2401&IG_00\HID",vaderFunction,vaderBase})==vaderBase,"Vader IG function is not physical USB receiver");
                Assert(NativeHidInventory.PhysicalBase(new[]{vaderFunction,@"USB\VID_1111&PID_2222\HUB"})==vaderFunction,"never climb to a different USB hub");
                string container="12345678-9abc-4def-8123-456789abcdef";
                var gameNode=new HideDevice{present=true,gamingDevice=true,baseContainerDeviceInstancePath=vaderFunction,nativeContainerId=container};
                var xusbNode=new HideDevice{present=true,gamingDevice=true,deviceInstancePath=vaderBase,baseContainerDeviceInstancePath=vaderBase,nativeContainerId=container};
                Assert(NativeHidInventory.MatchXusb(gameNode,new[]{xusbNode}).SequenceEqual(new[]{vaderBase}),"container ID matches XUSB across separate USB function branches");
                Assert(!NativeHidInventory.SameContainer("00000000-0000-0000-ffff-ffffffffffff","00000000-0000-0000-ffff-ffffffffffff"),"system container rejected");
                var btBase=@"BTHENUM\DEV_123456789012\1";
                Assert(NativeHidInventory.PhysicalBase(new[]{@"HID\VID_054C&PID_0CE6\1",btBase,usbBase})==btBase,"Bluetooth controller never hides USB radio");
                Assert(NativeHidInventory.PhysicalBase(new[]{@"HID\VID_045E&PID_028E\1",@"ROOT\VIGEMBUS\0000"})==null,"native virtual pad excluded");
                var onePad=new[]{new HideContainer{friendlyName="Test controller",devices=new[]{new HideDevice{present=true,gamingDevice=true,deviceInstancePath=@"HID\VID_1234&PID_5678\1",baseContainerDeviceInstancePath=@"USB\VID_1234&PID_5678\1"}}}};
                var candidate=IsolationSystem.Candidate(new JavaScriptSerializer().Serialize(onePad));
                var xusbId=@"USB\VID_1234&PID_5678&MI_00\1";
                var matchedXusb=NativeHidInventory.MatchXusb(onePad[0].devices[0],new[]{
                    new HideDevice{present=true,gamingDevice=true,deviceInstancePath=xusbId,baseContainerDeviceInstancePath=usbBase},
                    new HideDevice{present=true,gamingDevice=true,deviceInstancePath=@"USB\VID_1234&PID_5678&MI_00\2",baseContainerDeviceInstancePath=@"USB\VID_1234&PID_5678\2"},
                    new HideDevice{present=false,deviceInstancePath=@"USB\VID_1234&PID_5678&MI_01\1",baseContainerDeviceInstancePath=usbBase}});
                Assert(matchedXusb.Length==1&&matchedXusb[0]==xusbId,"XUSB matches the exact physical receiver only");
                onePad[0].devices[0].nativeXusbPaths=matchedXusb;
                Assert(IsolationSystem.SelectCandidate(onePad).Ids.Contains(xusbId),"native XUSB included in actual hide set");
                onePad[0].devices[0].nativeXusbPaths=null;
                Assert(candidate.Ids.Length==2,"HID and USB matching container");
                var shared=new[]{new HideContainer{friendlyName="Test shared",devices=new[]{onePad[0].devices[0],new HideDevice{present=true,gamingDevice=false,deviceInstancePath=@"HID\VID_1234&PID_5678\2",baseContainerDeviceInstancePath=@"USB\VID_1234&PID_5678\1",usage="Keyboard"}}}};
                bool refused=false;try{IsolationSystem.Candidate(new JavaScriptSerializer().Serialize(shared));}catch(InvalidOperationException){refused=true;}Assert(refused,"shared keyboard container is rejected");
                // Real composite Vader topology from DEV.7: game function and sibling control HID.
                var vRoot=@"USB\VID_37D7&PID_2401\FLYDIGI_VADER_5_PRO";
                var vMi=@"USB\VID_37D7&PID_2401&MI_00\A";
                var vIg=@"USB\VID_37D7&PID_2401&IG_00\B";
                var vHid=@"HID\VID_37D7&PID_2401&IG_00\C";
                var otherHid=@"HID\VID_37D7&PID_2401&MI_01\D";
                var otherMi=@"USB\VID_37D7&PID_2401&MI_01\E";
                var gameFunction=new HideDevice{present=true,gamingDevice=true,deviceInstancePath=vHid,baseContainerDeviceInstancePath=vRoot,nativeAncestors=new[]{vHid,vIg,vMi,vRoot},nativeXusbPaths=new[]{vMi}};
                var sibling=new HideDevice{present=true,gamingDevice=false,deviceInstancePath=otherHid,baseContainerDeviceInstancePath=vRoot,nativeAncestors=new[]{otherHid,otherMi,vRoot}};
                var composite=new[]{new HideContainer{devices=new[]{gameFunction,sibling}}};
                var safeIds=IsolationSystem.SelectCandidate(composite).Ids;
                Assert(safeIds.Contains(vHid)&&safeIds.Contains(vIg)&&safeIds.Contains(vMi)&&!safeIds.Contains(vRoot)&&!safeIds.Contains(otherMi)&&!safeIds.Contains(otherHid),"isolates only the Vader game branch, leaves sibling and receiver visible");
                sibling.nativeAncestors=new[]{otherHid,vMi,vRoot};
                safeIds=IsolationSystem.SelectCandidate(composite).Ids;
                Assert(safeIds.Contains(vHid)&&!safeIds.Contains(vMi)&&!safeIds.Contains(vRoot),"XUSB ancestor with nongame HID is never hidden");
                var twoPads=new[]{onePad[0],new HideContainer{friendlyName="Other",devices=new[]{new HideDevice{present=true,gamingDevice=true,deviceInstancePath=@"HID\VID_1234&PID_5678\3",baseContainerDeviceInstancePath=@"USB\VID_1234&PID_5678\3"}}}};
                refused=false;try{IsolationSystem.Candidate(new JavaScriptSerializer().Serialize(twoPads));}catch(InvalidOperationException){refused=true;}Assert(refused,"ambiguous selection rejected");
                int physicalSlot,virtualSlot;
                var localXinput=new Dictionary<int,string>{{0,"VADER"},{1,"VIRTUAL"}};
                Assert(PadBridge.ResolveSlots(localXinput,"VADER",false,out physicalSlot,out virtualSlot)&&physicalSlot==0&&virtualSlot==1,"local XInput virtual slot independent of ViGEm global index");
                localXinput=new Dictionary<int,string>{{0,"VIRTUAL"},{2,"VADER"}};
                Assert(PadBridge.ResolveSlots(localXinput,"VADER",false,out physicalSlot,out virtualSlot)&&physicalSlot==2&&virtualSlot==0,"physical slot reassignment correctly mapped");
                Assert(!PadBridge.ResolveSlots(new Dictionary<int,string>{{0,"VADER"},{1,"VADER"}},"VADER",false,out physicalSlot,out virtualSlot),"ambiguous same identity rejected");
                Assert(!PadBridge.ResolveSlots(new Dictionary<int,string>{{0,"VADER"}},"VADER",false,out physicalSlot,out virtualSlot),"missing virtual slot rejected");
                Assert(PadBridge.ResolveSlots(new Dictionary<int,string>{{2,"VIRTUAL"}},null,true,out physicalSlot,out virtualSlot)&&physicalSlot==-1&&virtualSlot==2,"Sony bridge only local virtual XInput");
                Assert(new PadReport{LX=-1,RY=128}.ObservedNeutral&&!new PadReport{LX=129}.ObservedNeutral&&!new PadReport{Buttons=0x1000}.ObservedNeutral&&!new PadReport{LT=1}.ObservedNeutral,"public neutral check tolerates stick rounding but never buttons or triggers");
                Assert(System.Runtime.InteropServices.Marshal.SizeOf(typeof(PadReport))==12,"XInput and ViGEm report ABI");
                // ViGEm startup regression: repeating the cached zero never replaces its seeded report.
                var cachedReport=new PadReport();
                var exposedReport=new PadReport{LX=-3356,LY=-1869,RX=-3255,RY=-848};
                var primeReports=new List<PadReport>();
                VirtualPad.PrimeReports(report=>{primeReports.Add(report);if(!report.Equals(cachedReport)){cachedReport=report;exposedReport=report;}},ms=>{});
                Assert(primeReports.Count==2&&primeReports[0].LX==1&&primeReports[0].ObservedNeutral&&primeReports[1].Zero&&exposedReport.Zero,"ViGEm prime defeats duplicate zero suppression without buttons or triggers");
                var isolationGate=new IsolationGate();var pressed=new PadReport{Buttons=0x1000,LT=200,LX=16000};var neutral=new PadReport();
                Assert(isolationGate.Filter(pressed).Buttons==0,"bridge waits for initial neutral");
                Assert(isolationGate.Phase=="waiting-release"&&new PadReport().Zero&&!pressed.Zero,"initial neutral and phase");
                isolationGate.Filter(neutral);Assert(isolationGate.Filter(pressed).LX==16000,"bridge normal forwarding");
                isolationGate.SetMuted(true);Assert(isolationGate.Filter(pressed).Zero&&isolationGate.Phase=="menu-muted","bridge suppresses buttons and axes");
                isolationGate.SetMuted(false);Assert(isolationGate.Filter(pressed).Neutral,"held buttons not leaked after menu");
                isolationGate.Filter(neutral);Assert(isolationGate.Filter(pressed).Buttons==0x1000&&isolationGate.Phase=="forwarding","bridge resumes after release");
                Assert(System.Runtime.InteropServices.Marshal.SizeOf(typeof(PadReport))==12,"XUSB report layout");
                var sonyBytes=new byte[64];sonyBytes[0]=1;sonyBytes[1]=128;sonyBytes[2]=128;sonyBytes[3]=128;sonyBytes[4]=128;sonyBytes[5]=20;sonyBytes[8]=0x28;
                PadReport sonyReport;Assert(PadReport.Sony("HID:054C:0CE6",sonyBytes,out sonyReport)&&sonyReport.Buttons==0x1000&&sonyReport.LT==20,"DualSense USB mapping");
                sonyBytes[0]=0xff;Assert(!PadReport.Sony("HID:054C:0CE6",sonyBytes,out sonyReport),"unknown Sony report ignored");
                var a=Target(1,new[]{1,2});var b=Target(2,new[]{1});var p=Discovery.Profile(new List<ScreenTarget>{a,b},null);
                Assert(p.Count==2&&p.Modes.Length==0,"generated topology");
                Displays.VerifyTargets(p,p);
                var partial=Discovery.Profile(new List<ScreenTarget>{a},null);
                bool mismatch=false;try{Displays.VerifyTargets(p,partial);}catch(InvalidOperationException){mismatch=true;}
                Assert(mismatch,"incomplete final topology rejected before saving");
                mismatch=false;try{Displays.VerifyTargets(p,null);}catch(InvalidOperationException){mismatch=true;}
                Assert(mismatch,"missing final topology rejected before saving");
                var unstable=new Queue<DisplayProfile>(new[]{p,partial,p,p,partial,p,p,p});int polls=0;
                Assert(Displays.WaitForStable(p,false,()=>{polls++;return unstable.Dequeue();},ms=>{},8)==p&&polls==8,"transient matching display targets must not pass early");
                bool settleFailed=false;try{Displays.WaitForStable(p,false,()=>partial,ms=>{},4);}catch(InvalidOperationException){settleFailed=true;}
                Assert(settleFailed,"partial topology cannot settle or commit");
                Assert(BitConverter.ToInt32(p.Paths,8)==2&&BitConverter.ToInt32(p.Paths,DisplayProfile.PathSize+8)==1,"independent source matching");
                Assert(BitConverter.ToUInt32(p.Paths,12)==UInt32.MaxValue&&BitConverter.ToUInt32(p.Paths,32)==UInt32.MaxValue,"invalidated source and target mode indices");
                b.Score=100;a.Score=-15;Assert(Discovery.SuggestTv(new List<ScreenTarget>{a,b})==b,"TV suggestion");
                a.Score=100;Assert(Discovery.SuggestTv(new List<ScreenTarget>{a,b})==null,"ambiguous TV is not guessed");
                a.DevicePath="monitor-a";a.Model="model-a";a.Serial="A1";
                b.DevicePath="monitor-b";b.Model="model-b";b.Serial="B1";
                var old=Discovery.Profile(new List<ScreenTarget>{a,b},null);
                var moved=Target(3,new[]{3});moved.DevicePath="monitor-a-new";moved.Model="model-a";moved.Serial="A1";
                Dictionary<string,string> ids;var rebound=Discovery.Rebind(old,new List<ScreenTarget>{moved,b},out ids);
                Assert(rebound!=null&&rebound.Targets.Contains(moved.Id)&&ids[a.Id]==moved.Id,"rebind by EDID serial");
                var duplicate=Target(4,new[]{4});duplicate.DevicePath="other";duplicate.Model=moved.Model;duplicate.Serial=moved.Serial;
                Assert(Discovery.Rebind(old,new List<ScreenTarget>{moved,duplicate,b},out ids)==null,"ambiguous serial rejected");
                Assert(Discovery.Rebind(old,new List<ScreenTarget>{a},out ids)==null,"missing monitor preserves profile");
                Assert(Discovery.ResolveIdentity(old.Identities[a.Id],new List<ScreenTarget>{a,moved})==a,"exact device path wins");
                var extra=Target(5,new[]{5});extra.DevicePath="unassigned-screen";extra.Model="unassigned";extra.Serial="C1";
                var refreshed=Discovery.Rebind(old,new List<ScreenTarget>{a,b,extra},out ids);
                Assert(Object.ReferenceEquals(refreshed,old)&&!refreshed.Targets.Contains(extra.Id),"automatic refresh never assigns new screen roles");
                Assert(Discovery.Rebind(old,new List<ScreenTarget>(),out ids)==null&&old.Targets.Length==2,"no detected screens preserves saved profile");
                Assert(Discovery.Rebind(null,new List<ScreenTarget>{a,b},out ids)==null,"automatic refresh never creates unconfigured profile");
                Assert(Displays.ApplyFlags(0x20,true)==0x2a0&&Displays.ApplyFlags(0x20,false)==0xa0&&Displays.ApplyFlags(0x10,false)==0x90,"only full PC persistence adds database flag");
                bool rejected=false;try{Displays.ApplyFlags(0x10,true);}catch(InvalidOperationException){rejected=true;}Assert(rejected,"path-only database saving rejected");
                var pcFull=new DisplayProfile{Paths=p.Paths,Modes=new byte[DisplayProfile.ModeSize*2]};
                var tvOnly=Discovery.Profile(new List<ScreenTarget>{extra},null);
                Assert(Displays.CanPersistPc(pcFull,p,tvOnly),"exact PC targets may persist");
                Assert(!Displays.CanPersistPc(p,p,tvOnly)&&!Displays.CanPersistPc(pcFull,tvOnly,p)&&!Displays.CanPersistPc(pcFull,p,p)&&!Displays.CanPersistPc(pcFull,null,tvOnly),"reject incomplete, mismatched and TV-overlapping layouts");
                var bootSerializer=new JavaScriptSerializer();
                Assert(bootSerializer.Deserialize<Config>("{}").PreferPcAtBoot&&!bootSerializer.Deserialize<Config>("{\"PreferPcAtBoot\":false}").PreferPcAtBoot,"boot priority migration and explicit opt-out");
                var hp=new AudioDevice{Id="hp",Name="Headphones",State=1,FormFactor=3};
                var tv=new AudioDevice{Id="tv",Name="Yandex TV",State=8,FormFactor=9};
                var ghost=new AudioDevice{Id="ghost",Name="NVIDIA Output",State=8,FormFactor=9};
                var list=new List<AudioDevice>{hp,tv,ghost};
                Assert(AudioHints.Guess(list,"hp","Yandex TV","hp")==hp,"headphone proposal");
                Assert(AudioHints.Guess(list,"tv","Yandex TV",null)==tv,"TV audio proposal");
                Assert(AudioHints.Filter(list,"tv","Yandex TV",null,false).Count==1,"unused output hidden");
                var h=new AudioDevice{Id="headset",Name="Headphones (Flydigi Test)",State=1,Container="head"};
                var m=new AudioDevice{Id="mic",Name="Microphone (Flydigi Test)",State=1,Container="head"};
                var webcam=new AudioDevice{Id="cam",Name="Webcam",State=1};
                Assert(AudioHints.GuessMic(new List<AudioDevice>{m,webcam},h,"cam")==m,"headset microphone prior to current webcam");
                m.Container=null;h.Container=null;
                Assert(AudioHints.GuessMic(new List<AudioDevice>{m,webcam},h,"cam")==m,"headset family mic matching");
                Assert(AudioHints.GuessMic(new List<AudioDevice>{m,webcam},null,null)==null,"ambiguous microphone not guessed");
                Assert(ControllerInput.DescribeBinding("HID:054C:0CE6",0x12).Contains("Крестик")&&ControllerInput.DescribeBinding("HID:054C:0CE6",0x12).Contains("L1"),"DualSense labels");
                var cfg=new Config();cfg.PadHoldMs=3500;cfg.Microphones[2]="keep";cfg.Pads[4]=new PadBinding{Device="XINPUT",Mask="300",Label="LB + RB"};
                var ser=new JavaScriptSerializer();var roundtrip=ser.Deserialize<Config>(ser.Serialize(cfg));
                Assert(roundtrip.Pads[4].Buttons==0x300&&roundtrip.Keys.Length==8&&roundtrip.PadHoldMs==3500&&roundtrip.Microphones[2]=="keep","gamepad configuration roundtrip");
                var legacy=new Config{Keys=new[]{1,2,3,4,5},Pads=new PadBinding[5]};legacy.Pads[0]=new PadBinding{Mask="3"};Store.Normalize(legacy);Assert(legacy.Keys[0]==1&&legacy.Keys[5]==0x00030077&&legacy.Pads[0].Buttons==3&&legacy.Pads.Length==8,"legacy migration");
                Assert(legacy.Microphones.Length==4&&legacy.Outputs.Length==4&&legacy.Keys[7]==0,"dev4 settings migration");
                var modes=new[]{new DisplayModes.Mode{Width=3840,Height=2160,Hz=60},new DisplayModes.Mode{Width=3840,Height=2160,Hz=144},new DisplayModes.Mode{Width=1920,Height=1080,Hz=240}};
                Assert(DisplayModes.Choose(modes,3840,2160,-1).Hz==144&&DisplayModes.Choose(modes,3840,2160,120)==null,"refresh selection constrained to resolution");
                Assert(DisplayModes.IsExtended(p),"extended unique sources");
                cfg.CustomProfiles.Add(new CustomScreenProfile{Name="TV plus monitor",Paths=p.Paths,Modes=p.Modes,Primary=a.Id,Output="keep",Mic="keep"});
                var customRoundtrip=ser.Deserialize<Config>(ser.Serialize(cfg));Assert(customRoundtrip.CustomProfiles[0].Snapshot().SameTargets(p),"custom profile serialization");
                Assert(new Config().Keys.Count(k=>k!=0)==3,"minimal default hotkeys");
                var freshConfig=new Config();var quick=freshConfig.Pads[4];
                Assert(freshConfig.Pads.Count(x=>x!=null)==1&&ControllerInput.Matches(quick,"XINPUT",0x330)&&ControllerInput.Matches(quick,"HID:054C:0CE6",0x330),"single cross-controller default quick switch");
                Assert(!ControllerInput.Matches(quick,"XINPUT",0x300)&&!ControllerInput.Matches(quick,"XINPUT",0x1330)&&!ControllerInput.Matches(quick,"HID:1234:5678",0x330),"exact safe default chord");
                var blank=new Config{Pads=new PadBinding[8]};Store.Normalize(blank);Assert(blank.Pads.All(x=>x==null),"cleared controller hotkeys stay cleared");
                var freshRoundtrip=ser.Deserialize<Config>(ser.Serialize(freshConfig));Assert(ControllerInput.Matches(freshRoundtrip.Pads[4],"XINPUT",0x330),"default chord config roundtrip");
                Assert(new Config().PadHoldMs==2000&&new Config().Microphones.All(x=>x=="auto"),"new default settings");
                Assert(HolidayPanel.InSeason(new DateTime(2026,12,25))&&HolidayPanel.InSeason(new DateTime(2027,1,7))&&!HolidayPanel.InSeason(new DateTime(2027,1,15)),"season dates");
                var portable=new PortableSettings{Format=2,Settings=new Config(),MonitorCount=2,Custom=new List<PortableMode>{new PortableMode{Name="TV",Screens=new[]{"tv"}}}};
                var parsed=ser.Deserialize<PortableSettings>(ser.Serialize(portable));Assert(parsed.Format==2&&parsed.MonitorCount==2&&parsed.Custom[0].Screens[0]=="tv"&&!parsed.Settings.ExtraModes,"portable profile roundtrip");
                var mapped=new Config{Remaps=new List<PadRemap>{new PadRemap{Binding=new PadBinding{Device="HID:1234:5678",Mask="10000"},Key=77,Action=-1},new PadRemap{Binding=new PadBinding{Device="XINPUT",Mask="3"},Action=6}}};
                var restored=ser.Deserialize<Config>(ser.Serialize(mapped));Store.Normalize(restored);
                Assert(VersionInfo.IsDev?(restored.Remaps.Count==1&&restored.Remaps[0].Key==77&&PadRemap.Single(restored.Remaps[0].Binding.Buttons)):restored.Remaps.Count==0,"DEV mapping roundtrip and single-button validation");
                Assert(MainForm.FrameHit(new System.Drawing.Point(1,1),new System.Drawing.Size(800,600),7)==13&&MainForm.FrameHit(new System.Drawing.Point(799,599),new System.Drawing.Size(800,600),7)==17&&MainForm.FrameHit(new System.Drawing.Point(400,300),new System.Drawing.Size(800,600),7)==1,"custom frame hit zones");
                Assert(HolidayPanel.SnowBounds(new System.Drawing.Rectangle(10,10,20,20))==new System.Drawing.Rectangle(8,8,24,24),"snow exclusion padding");
                Version channelVersion;
                Assert(Updates.TryReleaseVersion("v0.2.2-dev.1",true,out channelVersion)==VersionInfo.IsDev,"DEV update channel");
                Assert(Updates.TryReleaseVersion("v0.2.2",false,out channelVersion)==!VersionInfo.IsDev,"stable update channel");
                Assert(!Updates.TryReleaseVersion("v0.2.2-dev.1",false,out channelVersion)&&!Updates.TryReleaseVersion("garbage",true,out channelVersion),"wrong tag rejected");
                var gate=new MenuInputGate();gate.Reset(0x330,0);
                Assert(gate.Update(0x330,0)==0&&gate.Update(0x1330,3)==0&&gate.Update(0,0)==0,"opening chord does not select");
                Assert(gate.Update(1,1)==1&&gate.Update(1,1)==0&&gate.Update(0,0)==0,"menu navigation on edge");
                Assert(gate.Update(0x1100,3)==0&&gate.Update(0x100,0)==3&&gate.Update(0x100,0)==0,"confirm on A release despite held shoulder");
                Assert(gate.Update(0x2000,4)==0&&gate.Update(0,0)==4,"cancel on B release");
                var otherGate=new MenuInputGate();otherGate.Reset(0x1000,3);gate.Reset(0,0);
                Assert(otherGate.Update(0x1000,3)==0&&gate.Update(2,2)==2,"held secondary controller does not block navigation");
                Assert(ControllerInput.MenuDevice("XINPUT")&&ControllerInput.MenuDevice("HID:054C:0CE6")&&!ControllerInput.MenuDevice("HID:1234:5678"),"ignore unrelated HID in menu release");
                Assert(MainForm.SteamModeCommand(0,true,false,true,true,false,false)==-1,"emergency return closes running Big Picture even if disabled");
                Assert(MainForm.SteamModeCommand(0,false,true,true,true,false,false)==-1&&MainForm.SteamModeCommand(0,false,false,true,false,false,true)==-1,"PC return closes tracked or detected Big Picture");
                Assert(MainForm.SteamModeCommand(0,true,true,false,true,true,true)==0,"never starts Steam on PC return");
                Assert(MainForm.SteamModeCommand(1,false,true,true,false,false,false)==1&&MainForm.SteamModeCommand(2,false,true,true,true,true,true)==0,"TV starts only when needed");
                Assert(MainForm.IsBigPictureTitle("Steam Big Picture Mode")&&!MainForm.IsBigPictureTitle("Steam"),"desktop window is not Big Picture");
                int selected=-1;
                using(var popup=new QuickMenu(new[]{"PC","TV"},i=>selected=i)){
                    popup.Navigate(2);popup.Navigate(3);
                    Assert(selected==1,"quick menu selects without window focus or native button activation");
                }
                var work=new System.Drawing.Rectangle(0,0,2560,1440);
                var desktop=MainForm.SteamNormalBounds(work,new System.Drawing.Size(3840,2160));
                Assert(work.Contains(desktop)&&desktop.Width<=2048&&desktop.Height<=1152&&desktop.Top>0&&desktop.Bottom<work.Bottom,"Steam fullscreen placement clamped with taskbar clearance");
                var otherWork=new System.Drawing.Rectangle(-1920,40,1920,1040);
                var small=MainForm.SteamNormalBounds(otherWork,new System.Drawing.Size(1000,700));
                Assert(otherWork.Contains(small)&&small.Size==new System.Drawing.Size(1000,700),"Steam retains moderate window size on nonzero work area");
                var fallback=MainForm.SteamNormalBounds(work,System.Drawing.Size.Empty);
                Assert(work.Contains(fallback)&&fallback.Width==1920&&fallback.Height==1080,"Steam normal bounds without prior snapshot");
                TestDropDown();TestUpdateNavigation();TestFeedbackHeader();
                using(var icon=Theme.MakeIcon()){Assert(icon!=null,"embedded icon");}
                TestTrayLaunch(false);TestTrayLaunch(true);
                return 0;
            }catch(Exception ex){Console.Error.WriteLine(ex.ToString());return 1;}
        }
    }
}





