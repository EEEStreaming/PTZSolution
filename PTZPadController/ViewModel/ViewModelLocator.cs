/*
  In App.xaml:
  <Application.Resources>
      <vm:ViewModelLocator xmlns:vm="clr-namespace:PTZPadController"
                           x:Key="Locator" />
  </Application.Resources>
  
  In the View:
  DataContext="{Binding Source={StaticResource Locator}, Path=ViewModelName}"

  You can also use Blend to do all this with the tool's support.
  See http://www.galasoft.ch/mvvm
*/

using GalaSoft.MvvmLight;
using GalaSoft.MvvmLight.Ioc;
using PTZPadController.BusinessLayer;
using PTZPadController.DataAccessLayer;
using PTZPadController.Design;
using PTZPadController.PresentationLayer;
using PTZPadController.PresentationLayer.Simulation;
using PTZPadController.Simulation;
using System.Linq;

namespace PTZPadController.ViewModel
{
    /// <summary>
    /// This class contains static references to all the view models in the
    /// application and provides an entry point for the bindings.
    /// </summary>
    public class ViewModelLocator
    {
        /// <summary>
        /// Initializes a new instance of the ViewModelLocator class.
        /// </summary>
        public ViewModelLocator()
        {
            //ServiceLocator.SetLocatorProvider(() => SimpleIoc.Default);

            if (ViewModelBase.IsInDesignModeStatic)
            {
                SimpleIoc.Default.Register<IPTZManager, DesignPTZManager>();
            }
            else
            {
                SimpleIoc.Default.Register<IPTZManager, PTZManager>();

                //Load Configuration
            }

            SimpleIoc.Default.Register<IDisplayMessage, DisplayMessage>();

            SimpleIoc.Default.Register<PTZMainViewModel>();

        }


        public PTZMainViewModel Main
        {
            get
            {
                return SimpleIoc.Default.GetInstance<PTZMainViewModel>();
            }
        }

        public static void Cleanup()
        {
            // TODO Clear the ViewModels
        }

        /// <summary>
        /// Initialize the whole system
        /// </summary>
        /// <param name="options">Studio mode (default) or simulation mode (virtual studio, see README).</param>
        internal void Initialize(StartupOptions options)
        {
            //Load configuration
            options.EnsureConfigurationFile();
            var cfg = ConfigurationFileParser.LoadConfigurationFile(options.ConfigurationFile);

            var ptzManager = SimpleIoc.Default.GetInstance<IPTZManager>();

            ptzManager.InitSeetings(cfg, options.ConfigurationFile);

            // Simulation only: virtual cameras and fake ATEM replace the studio devices.
            VirtualStudio studio = null;
            if (options.IsSimulation)
            {
                studio = VirtualStudio.Start(cfg.Cameras.Select(c => c.CameraName).ToList(), new CameraPresetStore(options.SimulationPresetsPath));
                SimulationHost.Start(studio);
            }

            //Create and connect connection to ATEM
            var atemHandler = new AtemSwitcherHandler();
            ISwitcherParser atemParser = studio != null ? studio.Switcher : new AtemSwitcherParser(cfg.AtemHost);
            atemHandler.Initialize(atemParser);
            ptzManager.SetSwitcherHandler(atemHandler);

            //Create How many Camera
            for (int i = 0; i < cfg.Cameras.Count; i++)
            {
                var camcfg = cfg.Cameras[i];
                // In simulation the production socket connects to the virtual camera listening on the loopback.
                string host = studio != null ? studio.Rigs[i].Server.Host : camcfg.CameraHost;
                int port = studio != null ? studio.Rigs[i].Server.Port : camcfg.CameraPort;

                var cam = new CameraHandler();
                var camParser = new CameraPTC140Parser();
                var socket = new SocketAutoConnectParser();
                socket.Initialize(camcfg.CameraName, host, port, camParser);
                camParser.Initialize(socket);
                cam.Initialize(camParser);
                ptzManager.AddCameraHandler(cam);

            }

            //Create pad
            var pad = new GamePadHandler();
            var hidParser = new HIDParser();
           
            hidParser.Initialize(cfg.GamePads, pad);
            // Settings window of the pads: controls used and mapping changes.
            if (SimpleIoc.Default.IsRegistered<IHIDParser>())
                SimpleIoc.Default.Unregister<IHIDParser>();
            SimpleIoc.Default.Register<IHIDParser>(() => hidParser);
            pad.Initialize(hidParser, ptzManager, cfg.CamSpeed);
            ptzManager.AddGamePad(pad);
        }


    }

}