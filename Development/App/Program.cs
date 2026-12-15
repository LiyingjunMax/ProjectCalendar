using System;
using System.Threading;
using System.Windows;

namespace ProjectCalendar
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            // Launching the executable again opens the existing flyout, even when its icon is in overflow.
            using(var gate=new Mutex(true,@"Local\ProjectCalendar-4bbdc5ed",out bool primary))
            using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\ProjectCalendar-4bbdc5ed-Activate"))
            {
                if(!primary) { signal.Set(); return; }
                try {
                    var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
                    using(var controller=new Controller(Preferences.Load()))
                    {
                        var wait=ThreadPool.RegisterWaitForSingleObject(signal,(state,timedOut)=>{
                            if(!app.Dispatcher.HasShutdownStarted) app.Dispatcher.BeginInvoke((Action)controller.Activate);
                        },null,Timeout.Infinite,false);
                        app.Startup+=(s,e)=>controller.Start();
                        app.SessionEnding+=(s,e)=>controller.Dispose();
                        app.Exit+=(s,e)=>controller.Dispose();
                        try { app.Run(); } finally { wait.Unregister(null); }
                    }
                }
                catch(Exception e) { MessageBox.Show("项目日历遇到错误。\n"+e.Message,"项目日历",MessageBoxButton.OK,MessageBoxImage.Error); }
                finally { gate.ReleaseMutex(); }
            }
        }
    }
}
