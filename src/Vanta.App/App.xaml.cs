using System.Windows;
using Vanta.Core;

namespace Vanta.App;
public partial class App:Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        SmartAutoOptIn.Enabled=e.Args.Contains(SmartAutoOptIn.Flag);
        VerificationTierOptIn.Tier=e.Args.Contains(VerificationTierOptIn.Flag)?Vanta.Core.VerificationTier.Fast:Vanta.Core.VerificationTier.Full;
        if(e.Args.Length==1&&e.Args[0]=="--check-dependencies")
        {
            // No window, no preferences, no installation or network activity.
            using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(30));
            // Run discovery outside the WPF Dispatcher context to avoid sync-over-async deadlock.
            try{Task.Run(()=>Toolchain.DiscoverAsync(deadline.Token)).GetAwaiter().GetResult();Shutdown(0);}
            catch(Exception){Shutdown(2);}
            return;
        }
        MainWindow=CreateWorkspace(e.Args,UiLanguage.Load());MainWindow.Show();
    }
    // Normal startup owns exactly one workspace; the old window is an explicit compatibility option.
    // Only real files become queue candidates: an option the app does not know is
    // never opened as a path.
    internal static Window CreateWorkspace(string[] args,bool korean,bool persistLanguage=true)
    {
        var paths=args.Where(arg=>!arg.StartsWith("--",StringComparison.Ordinal)).ToArray();
        return args.Length==1&&args[0]=="--single"
            ?new MainWindow(korean,persistLanguage,true)
            :new BatchWindow(paths.Length==0?null:paths,korean,automaticGpuCheck:true,primaryWorkspace:true,persistLanguage:persistLanguage);
    }
}
