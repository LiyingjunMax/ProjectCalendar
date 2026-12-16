using System;
using System.Threading;
using System.Threading.Tasks;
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
                var log=new RunLog();
                log.Start();
                AppDomain.CurrentDomain.UnhandledException+=(s,e)=>{
                    log.Write(e.IsTerminating ? "未处理异常，进程即将终止" : "线程异常",e.ExceptionObject as Exception);
                    if(e.IsTerminating) log.Finish("异常退出");
                };
                TaskScheduler.UnobservedTaskException+=(s,e)=>log.Write("后台任务出现未观察的异常",e.Exception);
                Exception dispatcherError=null;
                try {
                    var app=new Application { ShutdownMode=ShutdownMode.OnExplicitShutdown };
                    app.DispatcherUnhandledException+=(s,e)=>{
                        if(log.Write("界面异常",e.Exception)) dispatcherError=e.Exception;
                        // Leave WPF's normal exception propagation intact.
                    };
                    using(var controller=new Controller(Preferences.Load(),log))
                    {
                        var wait=ThreadPool.RegisterWaitForSingleObject(signal,(state,timedOut)=>{
                            if(!app.Dispatcher.HasShutdownStarted) app.Dispatcher.BeginInvoke((Action)controller.Activate);
                        },null,Timeout.Infinite,false);
                        app.Startup+=(s,e)=>{
                            controller.Start();
                            log.Write(controller.Prefs.ShowDesktop ? "启动完成，显示桌面日历" : "启动完成，仅显示托盘");
                        };
                        // A session-end request can be cancelled. Dispose only on actual exit.
                        app.SessionEnding+=(s,e)=>log.Write("Windows 请求结束会话 "+e.ReasonSessionEnding);
                        app.Exit+=(s,e)=>controller.Dispose();
                        try { app.Run(); } finally { wait.Unregister(null); }
                    }
                    log.Finish("正常退出");
                }
                catch(Exception e)
                {
                    bool saved=ReferenceEquals(dispatcherError,e) || log.Write("主程序异常",e);
                    log.Finish("异常退出");
                    Environment.ExitCode=1;
                    MessageBox.Show("项目日历遇到错误。\n"+e.Message+(saved ? "\n\n日志位置\n"+log.FileName : ""),
                        "项目日历",MessageBoxButton.OK,MessageBoxImage.Error);
                }
                finally { gate.ReleaseMutex(); }
            }
        }
    }
}
