// Click.exe "<window title>" x y  - left click at (x, y) in the window's client area, in unscaled (96 dpi) units
using System;using System.Runtime.InteropServices;using System.Threading;
class Click{
 [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr v);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindow(string c,string t);
 [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
 [StructLayout(LayoutKind.Sequential)] struct P{public int x,y;}
 [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h,ref P p);
 [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] static extern void mouse_event(uint f,int x,int y,uint d,IntPtr e);
 static int Main(string[] a){SetProcessDpiAwarenessContext(new IntPtr(-4));var h=FindWindow(null,a[0]);if(h==IntPtr.Zero){Console.WriteLine("window not found");return 1;}
  float s=GetDpiForWindow(h)/96f;var p=new P{x=(int)(float.Parse(a[1])*s),y=(int)(float.Parse(a[2])*s)};ClientToScreen(h,ref p);SetForegroundWindow(h);Thread.Sleep(150);
  SetCursorPos(p.x,p.y);Thread.Sleep(80);mouse_event(2,0,0,0,IntPtr.Zero);Thread.Sleep(60);mouse_event(4,0,0,0,IntPtr.Zero);Console.WriteLine("clicked "+p.x+","+p.y);return 0;}}
