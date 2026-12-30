using System.IO;
using System.Runtime.InteropServices;
using Ahnentafel.Core;

namespace Ahnentafel.App.Services;

/// <summary>
/// Verschiebt in den Windows-Papierkorb. Auf Laufwerken ohne Papierkorb wird endgültig
/// gelöscht; dafür muss vorher ausdrücklich nachgefragt werden (<see cref="ConfirmRemoval"/>).
/// </summary>
public sealed class WindowsRemover : IRemover
{
    private const uint FoDelete = 0x0003;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoErrorUi = 0x0400;
    private const ushort FofWantNukeWarning = 0x4000;

    [StructLayout(LayoutKind.Sequential)]
    private struct ShFileOpStruct
    {
        public IntPtr Window;
        public uint Function;
        public IntPtr From;
        public IntPtr To;
        public ushort Flags;
        public int AnyOperationsAborted;
        public IntPtr NameMappings;
        public IntPtr ProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
    private static extern int ShFileOperation(ref ShFileOpStruct operation);

    public static bool HasRecycleBin(string path)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(path))!;
        return !root.StartsWith(@"\\") && new DriveInfo(root).DriveType == DriveType.Fixed;
    }

    public static bool ConfirmRemoval(string what, string dataPath) => Ui.Confirm(HasRecycleBin(dataPath)
        ? $"{what} löschen?\n\nDateien werden in den Windows-Papierkorb verschoben. Die Angaben in der Datenbank werden entfernt."
        : $"{what} ENDGÜLTIG löschen?\n\nAuf diesem Laufwerk gibt es keinen Papierkorb. Dies kann nicht rückgängig gemacht werden.");

    public void Remove(string path)
    {
        if (!HasRecycleBin(path))
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            else File.Delete(path);
            return;
        }

        var from = Marshal.StringToHGlobalUni(Path.GetFullPath(path) + "\0");
        try
        {
            var operation = new ShFileOpStruct
            {
                Function = FoDelete,
                From = from,
                Flags = FofAllowUndo | FofNoConfirmation | FofSilent | FofNoErrorUi | FofWantNukeWarning,
            };
            var result = ShFileOperation(ref operation);
            if (result != 0 || operation.AnyOperationsAborted != 0 || File.Exists(path) || Directory.Exists(path))
                throw new ArchiveException(
                    $"\"{Path.GetFileName(path)}\" konnte nicht gelöscht werden. Ist eine Datei noch geöffnet?");
        }
        finally
        {
            Marshal.FreeHGlobal(from);
        }
    }
}
