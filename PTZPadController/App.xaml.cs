using PTZPadController.DataAccessLayer;
using PTZPadController.PresentationLayer.Simulation;
using PTZPadController.Simulation;
using PTZPadController.ViewModel;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace PTZPadController
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        static App()
        {
            //DispatcherHelper.Initialize();

            // Make sure a crash always leaves its exception in the log.
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                PTZLogger.Log.Fatal(e.ExceptionObject as Exception, "Unhandled exception (terminating: {0})", e.IsTerminating);
                PTZLogger.Shutdown();
            };
            TaskScheduler.UnobservedTaskException += (s, e) =>
                PTZLogger.Log.Error(e.Exception, "Unobserved task exception");
        }

        static public Window Win;

        private void Application_Startup(object sender, StartupEventArgs e)
        {
            PTZLogger.Log.Info("PTZPad Controller application start");

            // Studio mode unless --simulation (or PTZPAD_SIMULATION=1) is given.
            StartupOptions.Current = StartupOptions.Parse(e.Args, Environment.GetEnvironmentVariable(StartupOptions.EnvironmentVariable));
            if (StartupOptions.Current.IsSimulation)
                PTZLogger.Log.Warn("SIMULATION mode: virtual studio, no connection to the real ATEM and cameras ({0})", StartupOptions.Current.ConfigurationFile);

            //Load configuration
            var locator = this.FindResource("Locator") as ViewModelLocator;

            locator.Initialize(StartupOptions.Current);

            // The main window is created right after this event: show the virtual studio next to it.
            if (StartupOptions.Current.IsSimulation)
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(SimulationHost.ShowWindow));
        }

        private void Application_Exit(object sender, ExitEventArgs e)
        {
            SimulationHost.Stop();
            PTZLogger.Shutdown();
        }

    }
}
