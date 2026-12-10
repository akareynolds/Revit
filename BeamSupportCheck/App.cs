using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;

namespace BeamSupportCheck
{
    /// <summary>
    /// Adds a "Beam Support Check" button to the Structural Tools panel on the Add-Ins tab.
    ///
    /// Revit loads add-ins alphabetically, so this one starts before Stud Counter. Stud Counter
    /// calls CreateRibbonPanel("Structural Tools") unconditionally, which throws if the panel
    /// already exists. To avoid breaking it, this add-in never creates the panel during OnStartup:
    /// it waits until every add-in has started (ApplicationInitialized) and then reuses the
    /// panel if it exists, or creates it if it doesn't.
    /// </summary>
    public class App : IExternalApplication
    {
        private const string PanelName = "Structural Tools";
        private UIControlledApplication _uiApp;
        private bool _buttonAdded;

        public Result OnStartup(UIControlledApplication application)
        {
            _uiApp = application;

            // If the panel already exists (another add-in loaded first), add the button now.
            RibbonPanel existing = FindPanel(application);
            if (existing != null)
            {
                TryAddButton(existing);
                return Result.Succeeded;
            }

            // Otherwise wait until all add-ins have started, so we don't take the panel name first.
            application.ControlledApplication.ApplicationInitialized += OnApplicationInitialized;
            return Result.Succeeded;
        }

        private void OnApplicationInitialized(object sender, ApplicationInitializedEventArgs e)
        {
            _uiApp.ControlledApplication.ApplicationInitialized -= OnApplicationInitialized;
            try
            {
                RibbonPanel panel = FindPanel(_uiApp) ?? _uiApp.CreateRibbonPanel(PanelName);
                TryAddButton(panel);
            }
            catch (Exception ex)
            {
                Log("Ribbon setup after startup failed: " + ex);
            }
        }

        private static RibbonPanel FindPanel(UIControlledApplication application)
        {
            try
            {
                return application.GetRibbonPanels()
                    .FirstOrDefault(p => string.Equals(p.Name, PanelName, StringComparison.OrdinalIgnoreCase));
            }
            catch
            {
                return null;
            }
        }

        private void TryAddButton(RibbonPanel panel)
        {
            if (_buttonAdded) return;
            var button = new PushButtonData(
                "BeamSupportCheck",
                "Beam Support\nCheck",
                Assembly.GetExecutingAssembly().Location,
                typeof(CheckCommand).FullName)
            {
                ToolTip = "Checks that beams supporting other beams are deeper, or the same nominal depth. Same-depth framing is flagged for bottom flange coping."
            };
            panel.AddItem(button);

            var clear = new PushButtonData(
                "BeamSupportClearColors",
                "Clear Beam\nColors",
                Assembly.GetExecutingAssembly().Location,
                typeof(ClearColorsCommand).FullName)
            {
                ToolTip = "Removes the red, orange and blue Beam Support Check colors from the current view or all views. Works after the results window is closed or Revit is restarted."
            };
            panel.AddItem(clear);
            _buttonAdded = true;
        }

        private static void Log(string message)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BeamSupportCheck");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "log.txt"), DateTime.Now.ToString("s") + "  " + message + Environment.NewLine);
            }
            catch
            {
                // logging must never break Revit startup
            }
        }

        public Result OnShutdown(UIControlledApplication application) => Result.Succeeded;
    }
}
