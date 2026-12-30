using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using Ahnentafel.App.Services;
using Ahnentafel.Core;

namespace Ahnentafel.App;

public partial class App : Application
{
    private Mutex? _instance;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var culture = CultureInfo.GetCultureInfo("de-DE");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));

        DispatcherUnhandledException += OnUnhandledException;

        var dataPath = Path.Combine(AppContext.BaseDirectory, "Daten");

        // Eine laufende Instanz je Anwendungsordner.
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(dataPath.ToUpperInvariant())));
        _instance = new Mutex(initiallyOwned: true, "Ahnentafel-" + key, out var isFirst);
        if (!isFirst)
        {
            Ui.Info("Ahnentafel läuft bereits.");
            Shutdown();
            return;
        }

        AppState state;
        try
        {
            state = new AppState(new FamilyArchive(dataPath, new WindowsRemover()));
        }
        catch (Exception ex)
        {
            Ui.Error($"Der Datenordner \"{dataPath}\" kann nicht geöffnet werden. Liegt die Anwendung in einem " +
                     $"beschreibbaren Ordner (nicht unter C:\\Programme)?\n\n{ex.Message}");
            Shutdown();
            return;
        }

        MainWindow = new MainWindow(state);
        MainWindow.Show();
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Ui.Error("Unerwarteter Fehler:\n\n" + e.Exception.Message);
        e.Handled = true;
    }
}
