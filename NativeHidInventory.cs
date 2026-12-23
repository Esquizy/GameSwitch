using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace GameSwitch {
    // Read-only inventory independent of HidHide CLI stdout and the system language.
    internal static class NativeHidInventory {
        const int NoMoreItems=259, InsufficientBuffer=122, InvalidData=13, NotFound=1168;
        [StructLayout(LayoutKind.Sequential)]
        struct InterfaceData {public uint Size;public Guid Class;public uint Flags;public IntPtr Reserved;}
        [StructLayout(LayoutKind.Sequential)]
        struct DeviceData {public uint Size;public Guid Class;public uint DevInst;public IntPtr Reserved;}
        [StructLayout(LayoutKind.Sequential)]
        struct PropertyKey {public Guid Format;public uint Id;}
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool SetupDiGetDeviceProperty(IntPtr set,ref DeviceData device,ref PropertyKey key,out uint type,[Out] byte[] value,uint size,out uint required,uint flags);
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid guid,string enumerator,IntPtr parent,uint flags);
        [DllImport("setupapi.dll",SetLastError=true)]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr set,IntPtr device,ref Guid guid,uint index,ref InterfaceData data);
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set,ref InterfaceData data,IntPtr detail,uint size,out uint required,ref DeviceData device);
        [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]
        static extern bool SetupDiGetDeviceRegistryProperty(IntPtr set,ref DeviceData device,uint property,out uint type,[Out] byte[] value,uint size,out uint required);
        [DllImport("setupapi.dll",SetLastError=true)]
        static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);
        [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]
        static extern uint CM_Get_Device_ID(uint node,StringBuilder id,uint size,uint flags);
        [DllImport("cfgmgr32.dll")]
        static extern uint CM_Get_Parent(out uint parent,uint node,uint flags);

        static bool Starts(string id,string prefix){return id.StartsWith(prefix,StringComparison.OrdinalIgnoreCase);}
        static bool Has(string id,string part){return id.IndexOf(part,StringComparison.OrdinalIgnoreCase)>=0;}
        static Exception Fail(string operation,int error){return new InvalidOperationException("Windows HID: "+operation+" ("+error+").",new Win32Exception(error));}
        static string Instance(uint node){
            var b=new StringBuilder(512);uint result=CM_Get_Device_ID(node,b,(uint)b.Capacity,0);
            if(result!=0||b.Length==0)throw new InvalidOperationException("Windows HID: device instance unavailable ("+result+").");
            return b.ToString();
        }
        static string[] Ancestors(uint node){
            var ids=new List<string>();
            for(int i=0;i<64;i++){
                string id=Instance(node);ids.Add(id);
                if(Starts(id,@"HTREE\ROOT\"))return ids.ToArray();
                uint parent;uint cr=CM_Get_Parent(out parent,node,0);
                if(cr!=0||parent==node)throw new InvalidOperationException("Windows HID: incomplete device ancestry ("+cr+").");
                node=parent;
            }
            throw new InvalidOperationException("Windows HID: device ancestry too deep.");
        }
        // Never climb through a Bluetooth radio to its USB adapter, or through a USB hub
        // to an unrelated parent. USB composite interfaces share the physical receiver ID.
        static bool UsbFunction(string id){return Has(id,"&MI_")||Has(id,"&IG_");}
        static string UsbModel(string id){
            if(!Starts(id,@"USB\VID_")||id.Length<21||!String.Equals(id.Substring(12,5),"&PID_",StringComparison.OrdinalIgnoreCase))return null;
            return id.Substring(0,21);
        }
        internal static string PhysicalBase(string[] ids){
            if(ids.Any(id=>Has(id,"VIGEM")))return null;
            string bluetooth=null,usbFunction=null;
            foreach(string id in ids){
                if(Starts(id,@"ROOT\")||Starts(id,@"SWD\"))return bluetooth??usbFunction;
                if(Starts(id,@"BTHENUM\")||Starts(id,@"BTHLEDEVICE\")||Starts(id,@"BTHLE\")){
                    if(bluetooth==null)bluetooth=id;
                    if(Starts(id,@"BTHENUM\DEV_")||Starts(id,@"BTHLE\DEV_")||Starts(id,@"BTHLEDEVICE\DEV_"))return id;
                }
                if(Starts(id,@"USB\")){
                    if(bluetooth!=null)return bluetooth;
                    string model=UsbModel(id);
                    if(model==null)return usbFunction;
                    if(usbFunction!=null&&!String.Equals(UsbModel(usbFunction),model,StringComparison.OrdinalIgnoreCase))return usbFunction;
                    if(UsbFunction(id)){if(usbFunction==null)usbFunction=id;continue;}
                    return id;
                }
            }
            return bluetooth??usbFunction;
        }
        static readonly Guid SystemContainer=new Guid("00000000-0000-0000-ffff-ffffffffffff");
        static string ContainerId(IntPtr set,ref DeviceData device){
            var key=new PropertyKey{Format=new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"),Id=2};
            var value=new byte[16];uint type,size;
            if(!SetupDiGetDeviceProperty(set,ref device,ref key,out type,value,16,out size,0)){
                int error=Marshal.GetLastWin32Error();
                if(error==NotFound||error==InvalidData)return null;
                throw Fail("container ID",error);
            }
            if(type!=13||size!=16)throw new InvalidOperationException("Windows HID: invalid container ID.");
            Guid id=new Guid(value);return id==Guid.Empty||id==SystemContainer?null:id.ToString("D");
        }
        internal static bool SameContainer(string a,string b){
            Guid x,y;return Guid.TryParse(a,out x)&&Guid.TryParse(b,out y)&&x!=Guid.Empty&&x!=SystemContainer&&x==y;
        }
        static string[] Property(IntPtr set,ref DeviceData data,uint property){
            var buffer=new byte[65536];uint type,size;
            if(!SetupDiGetDeviceRegistryProperty(set,ref data,property,out type,buffer,(uint)buffer.Length,out size)){
                int error=Marshal.GetLastWin32Error();
                if(error==InvalidData||error==NotFound)return new string[0];
                throw Fail("property "+property,error);
            }
            if(size>buffer.Length||size%2!=0||(type!=1&&type!=7))throw new InvalidOperationException("Windows HID: invalid device property.");
            return Encoding.Unicode.GetString(buffer,0,(int)size).Split(new[]{'\0'},StringSplitOptions.RemoveEmptyEntries);
        }
        internal static bool IsGaming(string[] ids){
            return ids.Any(id=>String.Equals(id,"HID_DEVICE_UP:0001_U:0004",StringComparison.OrdinalIgnoreCase)||
                String.Equals(id,"HID_DEVICE_UP:0001_U:0005",StringComparison.OrdinalIgnoreCase)||
                String.Equals(id,"HID_DEVICE_SYSTEM_GAME",StringComparison.OrdinalIgnoreCase));
        }
        internal static string[] MatchXusb(HideDevice pad,HideDevice[] xusb){
            if(!pad.gamingDevice||String.IsNullOrEmpty(pad.baseContainerDeviceInstancePath))return new string[0];
            return xusb.Where(x=>x.present&&x.gamingDevice&&!String.IsNullOrEmpty(x.deviceInstancePath)&&
                (String.Equals(x.baseContainerDeviceInstancePath,pad.baseContainerDeviceInstancePath,StringComparison.OrdinalIgnoreCase)||SameContainer(x.nativeContainerId,pad.nativeContainerId))&&
                (Starts(x.deviceInstancePath,@"USB\")||Starts(x.deviceInstancePath,@"HID\"))&&!Has(x.deviceInstancePath,"VIGEM"))
                .Select(x=>x.deviceInstancePath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }
        internal static HideContainer[] Read(){
            Guid guid;HidD_GetHidGuid(out guid);
            var hid=ReadInterfaces(guid,false);
            var xusb=ReadInterfaces(new Guid("ec87f1e3-c13b-4100-b5f7-8b84d54260cb"),true).SelectMany(g=>g.devices).ToArray();
            PadDiagnostics.Event("native XUSB inventory interfaces="+xusb.Length);
            foreach(var x in xusb)PadDiagnostics.Event("native XUSB id="+x.deviceInstancePath+" base="+x.baseContainerDeviceInstancePath+" container="+x.nativeContainerId+" physical="+x.gamingDevice);
            foreach(var d in hid.SelectMany(g=>g.devices).Where(d=>d.gamingDevice)){
                d.nativeXusbPaths=MatchXusb(d,xusb);
                PadDiagnostics.Event("native controller HID="+d.deviceInstancePath+" base="+d.baseContainerDeviceInstancePath+" container="+d.nativeContainerId+" XUSB="+String.Join(" | ",d.nativeXusbPaths));
            }
            return hid;
        }
        static HideContainer[] ReadInterfaces(Guid guid,bool xusb){
            IntPtr set=SetupDiGetClassDevs(ref guid,null,IntPtr.Zero,0x12); // PRESENT | DEVICEINTERFACE
            if(set==new IntPtr(-1))throw Fail("enumeration",Marshal.GetLastWin32Error());
            var rows=new List<HideContainer>();
            try{
                for(uint index=0;;index++){
                    var inter=new InterfaceData{Size=(uint)Marshal.SizeOf(typeof(InterfaceData))};
                    if(!SetupDiEnumDeviceInterfaces(set,IntPtr.Zero,ref guid,index,ref inter)){
                        int error=Marshal.GetLastWin32Error();if(error==NoMoreItems)break;throw Fail("interface",error);
                    }
                    var dev=new DeviceData{Size=(uint)Marshal.SizeOf(typeof(DeviceData))};
                    uint bytes;
                    bool query=SetupDiGetDeviceInterfaceDetail(set,ref inter,IntPtr.Zero,0,out bytes,ref dev);
                    int queryError=Marshal.GetLastWin32Error();
                    if(query||queryError!=InsufficientBuffer||bytes<8||bytes>65536)throw Fail("interface size",queryError);
                    IntPtr detail=Marshal.AllocHGlobal((int)bytes);
                    try{
                        Marshal.WriteInt32(detail,IntPtr.Size==8?8:6);
                        dev.Size=(uint)Marshal.SizeOf(typeof(DeviceData));
                        if(!SetupDiGetDeviceInterfaceDetail(set,ref inter,detail,bytes,out bytes,ref dev))throw Fail("interface detail",Marshal.GetLastWin32Error());
                        string link=Marshal.PtrToStringUni(IntPtr.Add(detail,4));
                        if(String.IsNullOrEmpty(link))throw new InvalidOperationException("Windows HID: empty device interface.");
                        string[] chain=Ancestors(dev.DevInst);
                        string id=chain[0],baseId=PhysicalBase(chain),container=ContainerId(set,ref dev);
                        bool game=xusb||IsGaming(Property(set,ref dev,1)); // SPDRP_HARDWAREID, not localized descriptions
                        if(!xusb&&game&&baseId==null&&!chain.Any(x=>Has(x,"VIGEM")))throw new InvalidOperationException("Windows HID: не удалось однозначно определить физический контейнер геймпада.");
                        if(game)PadDiagnostics.Event("native "+(xusb?"XUSB":"HID")+" ancestry: "+String.Join(" > ",chain));
                        string name=Property(set,ref dev,12).FirstOrDefault()??Property(set,ref dev,0).FirstOrDefault()??id;
                        rows.Add(new HideContainer{friendlyName=name,devices=new[]{new HideDevice{
                            present=true,gamingDevice=game&&baseId!=null,deviceInstancePath=id,
                            baseContainerDeviceInstancePath=baseId,nativeContainerId=container,nativeAncestors=chain,symbolicLink=link}}});
                    }finally{Marshal.FreeHGlobal(detail);}
                }
            }finally{SetupDiDestroyDeviceInfoList(set);}
            return rows.ToArray();
        }
    }
}
