using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Windows.Interop;
namespace LittleCountdown {
 internal static class AppDiagnostics { internal static void Log(string s) {Console.WriteLine(s);} }
 internal class DesktopTests {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,int op);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(NativeMethods.POINT p);
    [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr h, int msg, IntPtr w,IntPtr l);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern ushort RegisterClass(ref WNDCLASS wc);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex,string cls,string name,uint style,int x,int y,int w,int height,IntPtr parent,IntPtr menu,IntPtr instance,IntPtr param);
    [DllImport("user32")] static extern bool DestroyWindow(IntPtr h);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct WNDCLASS {public int style; public Proc proc; public int c,w; public IntPtr instance,icon,cursor,brush;public string menu,name;}
    delegate IntPtr Proc(IntPtr h,int msg,IntPtr w,IntPtr l);
    static Proc proc = DefWindowProc;
    static int fails;
    static void Test(string name,bool result) {if(!result)fails++;Console.WriteLine("{0} {1}",result?"PASS":"FAIL",name);}
    static void Wait(int msec) {
        var frame=new DispatcherFrame();
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(msec)};
        timer.Tick+=delegate{timer.Stop();frame.Continue=false;};
        timer.Start(); Dispatcher.PushFrame(frame);
    }
    static IntPtr Overlay(string cls) {
        var wc = new WNDCLASS{proc=proc,instance=Marshal.GetHINSTANCE(typeof(DesktopTests).Module),name=cls};
        if(RegisterClass(ref wc)==0)throw new Exception("Cannot register "+cls);
        var h=CreateWindowEx(0x08000080,cls,"",0x80000000,24,24,132,100,IntPtr.Zero,IntPtr.Zero,wc.instance,IntPtr.Zero);
        if(h==IntPtr.Zero)throw new Exception("Cannot simulate "+cls);
        NativeMethods.SetWindowPos(h,IntPtr.Zero,24,24,132,100,0x50);
        return h;
    }
    static IntPtr Hit() {return WindowFromPoint(new NativeMethods.POINT{X=80,Y=70});}
    // A private, non-interactive desktop isolates hit testing from games,
    // overlays and notifications. Never switch the user's input desktop.
    [DllImport("user32.dll", CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateDesktop(string name,IntPtr device,IntPtr mode,uint flags,uint rights,IntPtr security);
    [STAThread] static int Main(string[] args) {
        if(args.Length==1 && args[0]=="isolated"){
            try{return Run();}catch(Exception ex){Console.WriteLine(ex);return 11;}
        }
        return StartIsolatedTest();
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct StartInfo {
       internal int size; public string reserved, desktop, title;
       public int x,y,width,height,columns,rows,fill,flags;
       public short show,cb; public IntPtr reserved2,input,output,error;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct ProcInfo { public IntPtr process,thread;public int pid,tid; }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateProcess(string app,string cmd,IntPtr pa,IntPtr ta,bool inherit,uint flags,IntPtr env,string dir,ref StartInfo start,out ProcInfo result);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h,uint timeout);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h,out int code);
    static int StartIsolatedTest() {
        string name="TileUITests"+Guid.NewGuid().ToString("N");
        IntPtr desk=CreateDesktop(name,IntPtr.Zero,IntPtr.Zero,0,0xC3,IntPtr.Zero);
        if(desk==IntPtr.Zero){Console.WriteLine("Desktop error "+Marshal.GetLastWin32Error());return 10;}
        try {
           var start=new StartInfo{size=Marshal.SizeOf(typeof(StartInfo)),desktop=name};
           ProcInfo launch;
           string path=typeof(DesktopTests).Assembly.Location;
           if(!CreateProcess(path,"\""+path+"\" isolated",IntPtr.Zero,IntPtr.Zero,true,0,IntPtr.Zero,null,ref start,out launch)){
               Console.WriteLine("Launch error "+Marshal.GetLastWin32Error());return 11;
           }
           try {
               int result;
               if(WaitForSingleObject(launch.process,35000)!=0 || !GetExitCodeProcess(launch.process,out result)) return 12;
               return result;
           } finally {CloseHandle(launch.process);CloseHandle(launch.thread);}
        }finally {CloseDesktop(desk);}
    }
    static int Run() {
        var app=new Application();
        var w=new Window {WindowStyle=WindowStyle.None,AllowsTransparency=true,ShowInTaskbar=false,ShowActivated=false,
             ResizeMode=ResizeMode.NoResize,Background=new SolidColorBrush(Color.FromArgb(18,32,120,200)),Left=24,Top=24,Width=132,Height=100};
        DesktopHost host=new DesktopHost();
        w.SourceInitialized+=delegate {host.PrepareWindow(w);};
        int activations=0;
        w.Activated+=delegate {activations++;};
        w.Show(); Wait(200);
        var h=new IntPtr(host.WindowHandleValue);
        Test("visible baseline",NativeMethods.IsWindowVisible(h) && Hit()==h);
        IntPtr desktop=Overlay("WorkerW"); Wait(50);
        Test("covered but reports visible",w.IsVisible && NativeMethods.IsWindowVisible(h) && Hit()==desktop);
        Wait(1700);Test("behind desktop with another app focused",Hit()==h); DestroyWindow(desktop);
        var other=Overlay("OrdinaryTestWindow");Wait(1100);Test("normal program stays above",Hit()==other);
        desktop=Overlay("Progman"); Wait(60);
        NativeMethods.SetWindowPos(other,IntPtr.Zero,0,0,44,100,0x12);
        Wait(1300);
        Test("restored below ordinary overlay, above shell",Hit()==h && WindowFromPoint(new NativeMethods.POINT{X=36,Y=70})==other);
        DestroyWindow(desktop);
        DestroyWindow(other);
        desktop=Overlay("SHELLDLL_DefView");
        other=Overlay("FullWindow");
        Wait(5800);
        IntPtr cursor=desktop;
        for(int i=0; i<256 && cursor!=IntPtr.Zero && cursor!=h; i++) cursor=GetWindow(cursor,3);
        Console.WriteLine("covered hit={0} app={1} prev={2} tile={3} cursor={4}",Hit(),other,GetWindow(desktop,3),h,cursor);
        Test("repair under fully covering app", Hit()==other && cursor==h);
        DestroyWindow(other);
        Test("tile visible immediately after app closes", Hit()==h);
        DestroyWindow(desktop);
        NativeMethods.ShowWindow(h,0); Wait(1650);
        Test("native SW_HIDE",NativeMethods.IsWindowVisible(h) && w.IsVisible);
        NativeMethods.ShowWindow(h,4);
        other=Overlay("OrdinaryDuringMinimize");
        NativeMethods.ShowWindow(h,7);
        Console.WriteLine("minimized previous={0} top app={1} foreground={2}",GetWindow(h,3),other,GetForegroundWindow());
        Wait(1650);
        Console.WriteLine("restored previous={0} top app={1} foreground={2}",GetWindow(h,3),other,GetForegroundWindow());
        Test("minimize does not cover another app",Hit()==other);
        DestroyWindow(other);
        Test("minimized",!NativeMethods.IsIconic(h));
        NativeMethods.ShowWindow(h,4);
        NativeMethods.SetWindowPos(h,IntPtr.Zero,27000,27000,0,0,0x15); Wait(1750);
        NativeMethods.RECT r;NativeMethods.GetWindowRect(h,out r);
        Test("lost monitor",r.Left>=0 && r.Top>=0 && r.Right<=SystemParameters.PrimaryScreenWidth && r.Bottom<=SystemParameters.PrimaryScreenHeight);
        Test("recovery preserves focus",activations==0 && !w.IsActive && GetForegroundWindow()!=h);
        Test("no permanent topmost",(NativeMethods.GetWindowLongPtr(h,-20).ToInt64() & 8)==0);
        var flag=typeof(DesktopHost).GetProperty("HiddenToTray");
        if(flag!=null)flag.SetValue(host,true,null);
        w.Hide();Wait(1250);
        Test("explicit hide respected",!w.IsVisible && !NativeMethods.IsWindowVisible(h));
        if(flag!=null)flag.SetValue(host,false,null);
        Wait(1300);
        Test("unexpected WPF hide recovers",w.IsVisible && NativeMethods.IsWindowVisible(h));
        w.Close(); app.Shutdown(); Console.WriteLine("failures="+fails);return fails;
    }
 }
}
